using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Errors;
using NeedleBase.Domain.Common;
using NeedleBase.Domain.Enums;
using NeedleBase.Mobile.Configuration;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.Data.Sync;

namespace NeedleBase.Mobile.Services;

public sealed class AuthService : IAuthService
{
    public const string AccessTokenKey = "access_token";
    public const string RefreshTokenKey = "refresh_token";
    public const string BusinessIdKey = "business_id";
    public const string BusinessNameKey = "business_name";
    public const string BusinessPhoneKey = "business_phone";
    public const string UserIdKey = "user_id";
    public const string EmailKey = "email";
    public const string FirstNameKey = "first_name";
    public const string SurnameKey = "surname";
    public const string RoleKey = "role";

    /// <summary>"1" when Free (phone only) is active — no access/refresh tokens.</summary>
    public const string FreeModeKey = "free_mode";

    /// <summary>
    /// JSON blob while Free→online upgrade is in flight (survives kill between register and remap/session).
    /// </summary>
    public const string FreeUpgradePendingKey = "free_upgrade_pending";

    /// <summary>
    /// Free BusinessId written before <c>register-business</c> so a kill after the server creates the shop
    /// but before the pending blob is written can still finish via sign-in + remap (no wipe).
    /// </summary>
    public const string FreeUpgradeIntentKey = "free_upgrade_intent";

    /// <summary>
    /// Email used on the Go online form. Welcome Sign in only remaps when it matches, so a stale intent
    /// cannot quietly attach Free rows to a different shop.
    /// </summary>
    public const string FreeUpgradeIntentEmailKey = "free_upgrade_intent_email";

    /// <summary>Who the local SQLite data belongs to ("userId|businessId"). Not cleared when a session expires.</summary>
    public const string LocalDataOwnerKey = "local_data_owner";

    /// <summary>
    /// Set when refresh says the account is deactivated / no longer a member; cleared only after the local wipe.
    /// Survives a crash or kill, so the next start finishes the wipe.
    /// </summary>
    public const string AccessRevokedKey = "access_revoked";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly SemaphoreSlim RefreshLock = new(1, 1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISecureStorageService _secureStorage;
    private readonly ILocalDatabaseService _localDatabase;
    private readonly IFreeModeLocalService _freeMode;
    private readonly IFreeUpgradeLocalService _freeUpgrade;
    private readonly ApiSettings _apiSettings;

    public AuthService(
        IHttpClientFactory httpClientFactory,
        ISecureStorageService secureStorage,
        ILocalDatabaseService localDatabase,
        IFreeModeLocalService freeMode,
        IFreeUpgradeLocalService freeUpgrade,
        IOptions<ApiSettings> apiSettings)
    {
        _httpClientFactory = httpClientFactory;
        _secureStorage = secureStorage;
        _localDatabase = localDatabase;
        _freeMode = freeMode;
        _freeUpgrade = freeUpgrade;
        _apiSettings = apiSettings.Value;
    }

    public string? LastErrorMessage { get; private set; }

    public async Task<AuthUserDto?> RegisterBusinessAsync(
        RegisterBusinessRequest request,
        CancellationToken cancellationToken = default)
    {
        var client = CreateAuthClient();
        using var response = await client.PostAsJsonAsync(
            "api/auth/register-business",
            request,
            JsonOptions,
            cancellationToken);

        LastErrorMessage = null;
        if (!response.IsSuccessStatusCode)
        {
            LastErrorMessage = AuthErrorMessages.ForRegister(await ApiProblem.ReadAsync(response, cancellationToken));
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
        if (payload?.AccessToken is null || payload.RefreshToken is null || payload.User is null)
        {
            return null;
        }

        if (!await AcceptOwnerChangeAsync(payload.User, payload.RefreshToken, cancellationToken))
        {
            return null;
        }

        await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));
        await StoreSessionAsync(payload.User);
        return payload.User;
    }

    public async Task<NeedleBase.Application.Contracts.Staff.InvitePreviewDto?> PreviewInviteAsync(string code, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;
        using var response = await CreateAuthClient().PostAsJsonAsync(
            "api/auth/invite-preview", new InviteCodeRequest { Code = code }, JsonOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            LastErrorMessage = StaffErrorMessages.ForProblem(await ApiProblem.ReadAsync(response, cancellationToken));
            return null;
        }

        return await response.Content.ReadFromJsonAsync<NeedleBase.Application.Contracts.Staff.InvitePreviewDto>(JsonOptions, cancellationToken);
    }

    public async Task<AuthUserDto?> AcceptInviteAsync(AcceptInviteRequest request, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;
        using var response = await CreateAuthClient().PostAsJsonAsync("api/auth/accept-invite", request, JsonOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            LastErrorMessage = StaffErrorMessages.ForProblem(await ApiProblem.ReadAsync(response, cancellationToken));
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
        if (payload?.AccessToken is null || payload.RefreshToken is null || payload.User is null)
        {
            LastErrorMessage = AuthErrorMessages.ServerError;
            return null;
        }

        if (!await AcceptOwnerChangeAsync(payload.User, payload.RefreshToken, cancellationToken))
        {
            return null;
        }

        await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));
        await StoreSessionAsync(payload.User);
        return payload.User;
    }

    private static bool? _emailEnabled;
    private static DateTimeOffset _emailEnabledAt;

    public async Task<bool?> EmailEnabledAsync(CancellationToken cancellationToken = default)
    {
        if (_emailEnabled is { } known && DateTimeOffset.UtcNow - _emailEnabledAt < TimeSpan.FromMinutes(5))
        {
            return known;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var options = await CreateAuthClient().GetFromJsonAsync<AuthOptionsDto>("api/auth/options", JsonOptions, timeout.Token);
            _emailEnabled = options?.EmailEnabled == true;
            _emailEnabledAt = DateTimeOffset.UtcNow;
            return _emailEnabled;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return _emailEnabled; // offline: keep the last answer (null if never known)
        }
    }

    public async Task<bool> RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;
        using var response = await CreateAuthClient().PostAsJsonAsync(
            "api/auth/forgot-password", new ForgotPasswordRequest { Email = email }, JsonOptions, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        LastErrorMessage = response.StatusCode == HttpStatusCode.TooManyRequests
            ? "Too many tries. Wait a few minutes and try again."
            : StaffErrorMessages.ForProblem(await ApiProblem.ReadAsync(response, cancellationToken));
        return false;
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;
        using var response = await CreateAuthClient().PostAsJsonAsync("api/auth/reset-password", request, JsonOptions, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        LastErrorMessage = response.StatusCode == HttpStatusCode.TooManyRequests
            ? "Too many tries. Wait a few minutes and try again."
            : StaffErrorMessages.ForProblem(await ApiProblem.ReadAsync(response, cancellationToken));
        return false;
    }

    public async Task<bool> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            var outcome = await TryChangePasswordAsync(request, cancellationToken);
            if (outcome != HttpStatusCode.Unauthorized || attempt > 0)
            {
                return outcome == HttpStatusCode.OK;
            }

            // Access token expired while the screen was open: refresh once, then try again.
            var refreshed = await RefreshAsync(cancellationToken);
            if (!refreshed.Succeeded)
            {
                LastErrorMessage = refreshed.IsTransientFailure
                    ? "Can't reach NeedleBase. Check your connection and try again."
                    : "Your session has ended. Sign in again.";
                return false;
            }
        }
    }

    private async Task<HttpStatusCode> TryChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        LastErrorMessage = null;
        // Under the refresh lock: the server deletes every refresh token, so a refresh racing this must not run.
        await RefreshLock.WaitAsync(cancellationToken);
        try
        {
            var access = await GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access))
            {
                LastErrorMessage = "Your session has ended. Sign in again.";
                return HttpStatusCode.Forbidden;
            }

            using var message = new HttpRequestMessage(HttpMethod.Post, "api/auth/change-password")
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            };
            message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", access);
            using var response = await CreateAuthClient().SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LastErrorMessage = response.StatusCode == HttpStatusCode.Unauthorized
                    ? "Your session has ended. Sign in again."
                    : StaffErrorMessages.ForProblem(await ApiProblem.ReadAsync(response, cancellationToken));
                return response.StatusCode;
            }

            var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
            if (payload?.AccessToken is null || payload.RefreshToken is null)
            {
                LastErrorMessage = AuthErrorMessages.ServerError;
                return HttpStatusCode.InternalServerError;
            }

            await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));
            if (payload.User is not null)
            {
                await StoreSessionAsync(payload.User);
            }

            return HttpStatusCode.OK;
        }
        finally
        {
            RefreshLock.Release();
        }
    }


    public async Task<bool> DeleteAccountAsync(DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            var outcome = await TryDeleteAccountAsync(request, cancellationToken);
            if (outcome != HttpStatusCode.Unauthorized || attempt > 0)
            {
                return outcome == HttpStatusCode.NoContent;
            }

            var refreshed = await RefreshAsync(cancellationToken);
            if (!refreshed.Succeeded)
            {
                LastErrorMessage = refreshed.IsTransientFailure
                    ? "Can't reach NeedleBase. Check your connection and try again."
                    : "Your session has ended. Sign in again.";
                return false;
            }
        }
    }

    private async Task<HttpStatusCode> TryDeleteAccountAsync(DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        LastErrorMessage = null;
        var access = await GetAccessTokenAsync();
        if (string.IsNullOrWhiteSpace(access))
        {
            LastErrorMessage = "Your session has ended. Sign in again.";
            return HttpStatusCode.Forbidden;
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, "api/me/delete-account")
        {
            Content = JsonContent.Create(request, options: JsonOptions)
        };
        message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", access);
        using var response = await CreateAuthClient().SendAsync(message, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            // The server has already deleted the account. Always sign out locally. If the wipe
            // fails, leave the access_revoked flag so the next start retries clearing this device.
            var wiped = await _localDatabase.WipeAsync(cancellationToken);
            await ClearTokensAsync();
            _secureStorage.Remove(LocalDataOwnerKey);
            if (!wiped)
            {
                await _secureStorage.SetAsync(AccessRevokedKey, AccessRevokedCodes.AccountDeleted);
            }
            else
            {
                _secureStorage.Remove(AccessRevokedKey);
            }

            return HttpStatusCode.NoContent;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            LastErrorMessage = "Your session has ended. Sign in again.";
            return response.StatusCode;
        }

        LastErrorMessage = response.StatusCode == HttpStatusCode.TooManyRequests
            ? "Too many tries. Wait a few minutes and try again."
            : AuthErrorMessages.ForDelete(await ApiProblem.ReadAsync(response, cancellationToken));
        return response.StatusCode;
    }

    public async Task<AuthUserDto?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var client = CreateAuthClient();
        using var response = await client.PostAsJsonAsync("api/auth/login", request, JsonOptions, cancellationToken);
        LastErrorMessage = null;
        if (!response.IsSuccessStatusCode)
        {
            LastErrorMessage = AuthErrorMessages.ForLogin(await ApiProblem.ReadAsync(response, cancellationToken));
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
        if (payload?.AccessToken is null || payload.RefreshToken is null || payload.User is null)
        {
            return null;
        }

        // Free→online orphan recovery: intent was set before register-business. Prefer remap over
        // AcceptOwnerChange wipe only when the signed-in email matches the Go online attempt.
        var upgradeIntent = await _secureStorage.GetAsync(FreeUpgradeIntentKey);
        var upgradeEmail = await _secureStorage.GetAsync(FreeUpgradeIntentEmailKey);
        if (!string.IsNullOrWhiteSpace(upgradeIntent)
            && await IsFreeModeAsync()
            && !string.IsNullOrWhiteSpace(upgradeEmail)
            && string.Equals(upgradeEmail, payload.User.Email, StringComparison.OrdinalIgnoreCase))
        {
            await WriteFreeUpgradePendingAsync(
                upgradeIntent, payload.User, payload.AccessToken, payload.RefreshToken);
            await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));
            try
            {
                await CompleteFreeUpgradeAsync(upgradeIntent, payload.User, cancellationToken);
                return payload.User;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Free upgrade via sign-in failed: {ex.Message}");
                LastErrorMessage =
                    "Your online shop was created, but moving Free records didn't finish. Close and reopen the app to complete it.";
                return null;
            }
        }

        if (!await AcceptOwnerChangeAsync(payload.User, payload.RefreshToken, cancellationToken))
        {
            return null;
        }

        await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));
        await StoreSessionAsync(payload.User);
        return payload.User;
    }

    public Task<TokenRefreshResult> RefreshAsync(CancellationToken cancellationToken = default) =>
        RefreshCoreAsync(staleAccessToken: null, onlyIfStale: false, cancellationToken);

    public Task<TokenRefreshResult> RefreshIfStaleAsync(string? staleAccessToken, CancellationToken cancellationToken = default) =>
        RefreshCoreAsync(staleAccessToken, onlyIfStale: true, cancellationToken);

    private async Task<TokenRefreshResult> RefreshCoreAsync(string? staleAccessToken, bool onlyIfStale, CancellationToken cancellationToken)
    {
        // One lock for every refresh in the app (startup, API handler, sync): refresh tokens rotate.
        await RefreshLock.WaitAsync(cancellationToken);
        try
        {
            if (onlyIfStale)
            {
                var current = await _secureStorage.GetAsync(AccessTokenKey);
                if (!string.IsNullOrWhiteSpace(current) && current != staleAccessToken)
                {
                    return TokenRefreshResult.Ok(
                        new TokenResponse(current, await _secureStorage.GetAsync(RefreshTokenKey) ?? string.Empty),
                        "Already refreshed");
                }
            }

            var refreshToken = await _secureStorage.GetAsync(RefreshTokenKey);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return TokenRefreshResult.InvalidSession("No refresh token.");
            }

            var client = CreateAuthClient();
            var body = new RefreshTokenRequest(string.Empty, refreshToken);
            using var response = await client.PostAsJsonAsync("api/auth/refresh-token", body, JsonOptions, cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                var code = ReadProblemCode(await response.Content.ReadAsStringAsync(cancellationToken));
                if (AccessRevokedCodes.IsRevoked(code))
                {
                    await _secureStorage.SetAsync(AccessRevokedKey, code!);
                }

                await ClearTokensAsync();
                return TokenRefreshResult.InvalidSession("Session expired.", code);
            }

            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return TokenRefreshResult.Transient($"Server error {(int)response.StatusCode}");
            }

            if (!response.IsSuccessStatusCode)
            {
                return TokenRefreshResult.Transient($"Refresh failed {(int)response.StatusCode}");
            }

            var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
            if (payload?.AccessToken is null || payload.RefreshToken is null)
            {
                return TokenRefreshResult.Transient("Invalid refresh payload.");
            }

            var tokens = new TokenResponse(payload.AccessToken, payload.RefreshToken);
            await StoreTokensAsync(tokens);
            if (payload.User is not null)
            {
                await StoreSessionAsync(payload.User);
            }

            return TokenRefreshResult.Ok(tokens);
        }
        catch (HttpRequestException ex)
        {
            return TokenRefreshResult.Transient(ex.Message);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            return TokenRefreshResult.Transient(ex.Message);
        }
        finally
        {
            RefreshLock.Release();
        }
    }

    public async Task<string?> GetAccessRevokedAsync()
    {
        var code = await _secureStorage.GetAsync(AccessRevokedKey);
        return string.IsNullOrWhiteSpace(code) ? null : code;
    }

    public async Task<string?> GetLocalDataBusinessIdAsync()
    {
        var owner = await _secureStorage.GetAsync(LocalDataOwnerKey);
        var bar = owner?.IndexOf('|') ?? -1;
        return bar >= 0 ? owner![(bar + 1)..] : null;
    }

    public async Task<bool> WipeRevokedAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!await _localDatabase.WipeAsync(cancellationToken))
        {
            return false; // flag kept: the next start tries again
        }

        await ClearTokensAsync();
        _secureStorage.Remove(LocalDataOwnerKey);
        _secureStorage.Remove(AccessRevokedKey);
        return true;
    }

    private static string? ReadProblemCode(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<bool> HasStoredTokensAsync()
    {
        var access = await _secureStorage.GetAsync(AccessTokenKey);
        var refresh = await _secureStorage.GetAsync(RefreshTokenKey);
        return !string.IsNullOrWhiteSpace(access) && !string.IsNullOrWhiteSpace(refresh);
    }

    public async Task<bool> IsFreeModeAsync()
    {
        var flag = await _secureStorage.GetAsync(FreeModeKey);
        return flag == "1";
    }

    public async Task<AuthUserDto?> StartFreeModeAsync(string shopName, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;
        var name = shopName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            LastErrorMessage = "Enter your shop name.";
            return null;
        }

        if (name.Length > FieldLimits.CustomerName)
        {
            LastErrorMessage = $"Shop name can be at most {FieldLimits.CustomerName} characters.";
            return null;
        }

        if (await IsFreeModeAsync())
        {
            LastErrorMessage = "You're already using Free on this phone.";
            return null;
        }

        if (await HasStoredTokensAsync())
        {
            LastErrorMessage = "Sign out of your online shop first, then you can use Free on this phone.";
            return null;
        }

        var businessId = IdGenerator.NewId();
        var userId = IdGenerator.NewId();
        var owner = userId + "|" + businessId;
        var previous = await _secureStorage.GetAsync(LocalDataOwnerKey);
        if (!string.IsNullOrEmpty(previous) && previous != owner)
        {
            var pending = await _localDatabase.CountUnsyncedAsync(cancellationToken);
            if (pending > 0 && (OtherAccountDataPrompt is null || !await OtherAccountDataPrompt(pending)))
            {
                LastErrorMessage = OtherAccountCancelledMessage;
                return null;
            }

            if (!await _localDatabase.WipeAsync(cancellationToken))
            {
                LastErrorMessage = "Local data from another account couldn't be cleared.";
                return null;
            }
        }

        // Free never stores tokens — drop any leftover online session keys first.
        await ClearTokensAsync();

        var now = DateTimeOffset.UtcNow;
        await _freeMode.CreateAsync(businessId, name, now, cancellationToken);

        await _secureStorage.SetAsync(FreeModeKey, "1");
        await _secureStorage.SetAsync(LocalDataOwnerKey, owner);
        await _secureStorage.SetAsync(BusinessIdKey, businessId);
        SetBusinessIdCache(businessId);
        await _secureStorage.SetAsync(BusinessNameKey, name);
        await _secureStorage.SetAsync(UserIdKey, userId);
        await _secureStorage.SetAsync(EmailKey, string.Empty);
        await _secureStorage.SetAsync(FirstNameKey, "Owner");
        await _secureStorage.SetAsync(SurnameKey, string.Empty);
        await _secureStorage.SetAsync(RoleKey, BusinessRole.Owner);
        LocalSubscriptionGate.SetRole(BusinessRole.Owner);
        InvalidateUserCache();
        LocalFreeModeGate.Set(businessId);

        return new AuthUserDto(userId, string.Empty, "Owner", string.Empty, businessId, name, BusinessRole.Owner);
    }

    public async Task<AuthUserDto?> UpgradeFromFreeAsync(
        RegisterBusinessRequest request, CancellationToken cancellationToken = default)
    {
        LastErrorMessage = null;

        // Pending resume runs before the Free-mode gate: CompleteFreeUpgradeAsync clears FreeModeKey
        // right after remap, so a later SecureStorage failure must still allow retry without
        // re-calling register-business (email is already taken).
        var resumed = await TryCompletePendingFreeUpgradeAsync(cancellationToken);
        if (resumed is not null)
        {
            return resumed;
        }

        if (await HasPendingFreeUpgradeAsync())
        {
            LastErrorMessage =
                "Your online shop was created, but moving Free records didn't finish. Close and reopen the app to complete it.";
            return null;
        }

        if (!await IsFreeModeAsync())
        {
            LastErrorMessage = "Go online is only for Free on this phone.";
            return null;
        }

        var fromBusinessId = await GetBusinessIdAsync();
        if (string.IsNullOrWhiteSpace(fromBusinessId))
        {
            LastErrorMessage = "Couldn't find this Free shop on the phone.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(request.LicenseKey))
        {
            LastErrorMessage = NeedleBase.Application.Licensing.LicenseErrors.MessageFor(NeedleBase.Application.Licensing.LicenseErrors.KeyRequired);
            return null;
        }

        // Intent before the network call: if the shop is created but the pending blob never lands,
        // a later REGISTER_FAILED / Welcome sign-in can finish remap without wiping Free rows.
        await _secureStorage.SetAsync(FreeUpgradeIntentKey, fromBusinessId);
        await _secureStorage.SetAsync(FreeUpgradeIntentEmailKey, request.Email.Trim());

        var client = CreateAuthClient();
        using var response = await client.PostAsJsonAsync(
            "api/auth/register-business",
            request,
            JsonOptions,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var problem = await ApiProblem.ReadAsync(response, cancellationToken);
            if (await TryFinishUpgradeViaLoginAsync(request, fromBusinessId, problem, cancellationToken) is { } recovered)
            {
                return recovered;
            }

            // Keep intent only for orphan recovery (email already registered). Other failures
            // (bad licence key, etc.) must not leave a sticky remap trigger for a later Sign in.
            if (!string.Equals(problem.Code, "REGISTER_FAILED", StringComparison.Ordinal))
            {
                ClearFreeUpgradeIntent();
            }

            LastErrorMessage = AuthErrorMessages.ForRegister(problem);
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
        if (payload?.AccessToken is null || payload.RefreshToken is null || payload.User is null)
        {
            LastErrorMessage = "Couldn't finish registering the online shop. Try again.";
            return null;
        }

        // One pending write holds user + tokens so a kill between SecureStorage keys still resumes.
        await WriteFreeUpgradePendingAsync(
            fromBusinessId, payload.User, payload.AccessToken, payload.RefreshToken);
        await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));

        try
        {
            await CompleteFreeUpgradeAsync(fromBusinessId, payload.User, cancellationToken);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Free upgrade incomplete: {ex.Message}");
            LastErrorMessage =
                "Your online shop was created, but moving Free records didn't finish. Close and reopen the app to complete it.";
            return null;
        }

        return payload.User;
    }

    public async Task<bool> HasPendingFreeUpgradeAsync() =>
        await ReadFreeUpgradePendingAsync() is not null;

    public async Task<bool> TryResumeFreeUpgradeAsync(CancellationToken cancellationToken = default) =>
        await TryCompletePendingFreeUpgradeAsync(cancellationToken) is not null;

    /// <summary>
    /// Finishes a pending Free→online upgrade when the blob (and tokens) are present.
    /// Null when nothing to do, or when completion still fails (pending kept for retry).
    /// </summary>
    private async Task<AuthUserDto?> TryCompletePendingFreeUpgradeAsync(CancellationToken cancellationToken)
    {
        var pending = await ReadFreeUpgradePendingAsync();
        if (pending is null)
        {
            return null;
        }

        if (!await HasStoredTokensAsync())
        {
            // Pending blob carries tokens so a kill after WritePending and before StoreTokens still works.
            if (string.IsNullOrWhiteSpace(pending.AccessToken) || string.IsNullOrWhiteSpace(pending.RefreshToken))
            {
                return null;
            }

            await StoreTokensAsync(new TokenResponse(pending.AccessToken, pending.RefreshToken));
        }

        try
        {
            await CompleteFreeUpgradeAsync(pending.FromBusinessId, pending.User, cancellationToken);
            return pending.User;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Free upgrade resume failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// After register failed because the email already exists (orphan shop from a prior attempt),
    /// sign in with the same password and finish remap without <see cref="StoreSessionAsync"/> wipe.
    /// </summary>
    private async Task<AuthUserDto?> TryFinishUpgradeViaLoginAsync(
        RegisterBusinessRequest request,
        string fromBusinessId,
        ApiProblem problem,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(problem.Code, "REGISTER_FAILED", StringComparison.Ordinal))
        {
            return null;
        }

        var intent = await _secureStorage.GetAsync(FreeUpgradeIntentKey);
        if (!string.Equals(intent, fromBusinessId, StringComparison.Ordinal))
        {
            return null;
        }

        var client = CreateAuthClient();
        using var response = await client.PostAsJsonAsync(
            "api/auth/login",
            new LoginRequest(request.Email.Trim(), request.Password),
            JsonOptions,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<AuthResponsePayload>(JsonOptions, cancellationToken);
        if (payload?.AccessToken is null || payload.RefreshToken is null || payload.User is null)
        {
            return null;
        }

        await WriteFreeUpgradePendingAsync(
            fromBusinessId, payload.User, payload.AccessToken, payload.RefreshToken);
        await StoreTokensAsync(new TokenResponse(payload.AccessToken, payload.RefreshToken));

        try
        {
            await CompleteFreeUpgradeAsync(fromBusinessId, payload.User, cancellationToken);
            return payload.User;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Free upgrade via login failed: {ex.Message}");
            LastErrorMessage =
                "Your online shop was created, but moving Free records didn't finish. Close and reopen the app to complete it.";
            return null;
        }
    }

    private async Task CompleteFreeUpgradeAsync(
        string fromBusinessId, AuthUserDto user, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromBusinessId);
        ArgumentException.ThrowIfNullOrWhiteSpace(user.BusinessId);

        // Idempotent: no-op when rows already use the online BusinessId.
        await _freeUpgrade.RemapBusinessIdAsync(fromBusinessId, user.BusinessId, cancellationToken)
            .ConfigureAwait(false);

        // Keep local SQLite — do not wipe. Online session replaces Free flags.
        LocalFreeModeGate.Clear();
        _secureStorage.Remove(FreeModeKey);

        var owner = user.UserId + "|" + user.BusinessId;
        await _secureStorage.SetAsync(LocalDataOwnerKey, owner);
        _secureStorage.Remove(AccessRevokedKey);
        await _secureStorage.SetAsync(BusinessIdKey, user.BusinessId);
        SetBusinessIdCache(user.BusinessId);
        await _secureStorage.SetAsync(BusinessNameKey, user.BusinessName);
        if (string.IsNullOrWhiteSpace(user.BusinessPhone))
        {
            _secureStorage.Remove(BusinessPhoneKey);
        }
        else
        {
            await _secureStorage.SetAsync(BusinessPhoneKey, user.BusinessPhone);
        }

        await _secureStorage.SetAsync(UserIdKey, user.UserId);
        await _secureStorage.SetAsync(EmailKey, user.Email);
        await _secureStorage.SetAsync(FirstNameKey, user.FirstName);
        await _secureStorage.SetAsync(SurnameKey, user.Surname);
        await _secureStorage.SetAsync(RoleKey, user.Role);
        LocalSubscriptionGate.SetRole(user.Role);
        InvalidateUserCache();
        _secureStorage.Remove(FreeUpgradePendingKey);
        ClearFreeUpgradeIntent();
    }

    private void ClearFreeUpgradeIntent()
    {
        _secureStorage.Remove(FreeUpgradeIntentKey);
        _secureStorage.Remove(FreeUpgradeIntentEmailKey);
    }

    private async Task WriteFreeUpgradePendingAsync(
        string fromBusinessId, AuthUserDto user, string accessToken, string refreshToken)
    {
        var json = JsonSerializer.Serialize(
            new FreeUpgradePending(fromBusinessId, user, accessToken, refreshToken), JsonOptions);
        await _secureStorage.SetAsync(FreeUpgradePendingKey, json);
    }

    private async Task<FreeUpgradePending?> ReadFreeUpgradePendingAsync()
    {
        var raw = await _secureStorage.GetAsync(FreeUpgradePendingKey);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            var pending = JsonSerializer.Deserialize<FreeUpgradePending>(raw, JsonOptions);
            if (pending is null
                || string.IsNullOrWhiteSpace(pending.FromBusinessId)
                || pending.User is null
                || string.IsNullOrWhiteSpace(pending.User.BusinessId)
                || string.IsNullOrWhiteSpace(pending.User.UserId)
                || string.IsNullOrWhiteSpace(pending.AccessToken)
                || string.IsNullOrWhiteSpace(pending.RefreshToken))
            {
                _secureStorage.Remove(FreeUpgradePendingKey);
                return null;
            }

            return pending;
        }
        catch (JsonException)
        {
            _secureStorage.Remove(FreeUpgradePendingKey);
            return null;
        }
    }

    /// <summary>
    /// Crash-recovery blob. Includes tokens so a single SecureStorage write survives a kill before
    /// the separate access/refresh keys are written. Cleared when the online session is ready.
    /// </summary>
    private sealed record FreeUpgradePending(
        string FromBusinessId, AuthUserDto User, string AccessToken, string RefreshToken);

    public Task ClearTokensAsync()
    {
        SetBusinessIdCache(null);
        InvalidateUserCache();
        LocalFreeModeGate.Clear();
        _secureStorage.Remove(AccessTokenKey);
        _secureStorage.Remove(RefreshTokenKey);
        _secureStorage.Remove(FreeModeKey);
        _secureStorage.Remove(FreeUpgradePendingKey);
        ClearFreeUpgradeIntent();
        _secureStorage.Remove(BusinessIdKey);
        _secureStorage.Remove(BusinessNameKey);
        _secureStorage.Remove(BusinessPhoneKey);
        _secureStorage.Remove(UserIdKey);
        _secureStorage.Remove(EmailKey);
        _secureStorage.Remove(StaffDirectory.StorageKey); // team names belong to the signed-out shop
        _secureStorage.Remove(FirstNameKey);
        _secureStorage.Remove(SurnameKey);
        _secureStorage.Remove(RoleKey);
        LocalSubscriptionGate.SetRole(null);
        return Task.CompletedTask;
    }

    public async Task<bool> LogoutAsync(CancellationToken cancellationToken = default)
    {
        // Wipe local SQLite before clearing tokens — abort logout if wipe fails
        // so the next user cannot read prior tenant PII (mobile hard rule).
        if (!await _localDatabase.WipeAsync(cancellationToken))
        {
            return false;
        }

        var refreshToken = await _secureStorage.GetAsync(RefreshTokenKey);
        try
        {
            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                var client = CreateAuthClient();
                using var response = await client.PostAsJsonAsync(
                    "api/auth/logout",
                    new LogoutRequest(refreshToken),
                    JsonOptions,
                    cancellationToken);
                _ = response;
            }
        }
        catch (HttpRequestException)
        {
            // Server revoke is best-effort when offline; local wipe already succeeded.
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        await ClearTokensAsync();
        _secureStorage.Remove(LocalDataOwnerKey);
        return true;
    }

    public Task<string?> GetAccessTokenAsync() =>
        _secureStorage.GetAsync(AccessTokenKey);

    public async Task StoreTokensAsync(TokenResponse tokens)
    {
        await _secureStorage.SetAsync(AccessTokenKey, tokens.AccessToken);
        await _secureStorage.SetAsync(RefreshTokenKey, tokens.RefreshToken);
    }

    public Func<int, Task<bool>>? OtherAccountDataPrompt { get; set; }

    public const string OtherAccountCancelledMessage =
        "Sign-in cancelled. The unsynced changes from the other account are still on this device.";

    /// <summary>
    /// A different account/business is about to replace this device's data. If that data includes unsynced
    /// changes, the user must confirm; otherwise the new session is dropped (its refresh token revoked) and the
    /// old data stays untouched.
    /// </summary>
    private async Task<bool> AcceptOwnerChangeAsync(AuthUserDto user, string refreshToken, CancellationToken cancellationToken)
    {
        var previous = await _secureStorage.GetAsync(LocalDataOwnerKey);
        if (string.IsNullOrEmpty(previous) || previous == user.UserId + "|" + user.BusinessId)
        {
            return true;
        }

        var pending = await _localDatabase.CountUnsyncedAsync(cancellationToken);
        if (pending == 0 || (OtherAccountDataPrompt is { } prompt && await prompt(pending)))
        {
            return true;
        }

        LastErrorMessage = OtherAccountCancelledMessage;
        try
        {
            using var response = await CreateAuthClient().PostAsJsonAsync(
                "api/auth/logout", new LogoutRequest(refreshToken), JsonOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Best effort: the unused token simply expires.
        }

        return false;
    }

    public async Task StoreSessionAsync(AuthUserDto user)
    {
        // Local data belongs to one account + business. Signing in again as the same one (e.g. after the
        // session expired) keeps unsynced work; a different account or business starts from a wiped database.
        var owner = user.UserId + "|" + user.BusinessId;
        var previous = await _secureStorage.GetAsync(LocalDataOwnerKey);
        if (!string.IsNullOrEmpty(previous) && previous != owner && !await _localDatabase.WipeAsync())
        {
            await ClearTokensAsync();
            throw new InvalidOperationException("Local data from another account couldn't be cleared.");
        }

        // Online account replaces Free on this phone.
        LocalFreeModeGate.Clear();
        _secureStorage.Remove(FreeModeKey);

        await _secureStorage.SetAsync(LocalDataOwnerKey, owner);
        _secureStorage.Remove(AccessRevokedKey);
        await _secureStorage.SetAsync(BusinessIdKey, user.BusinessId);
        SetBusinessIdCache(user.BusinessId);
        await _secureStorage.SetAsync(BusinessNameKey, user.BusinessName);
        if (string.IsNullOrWhiteSpace(user.BusinessPhone))
        {
            _secureStorage.Remove(BusinessPhoneKey);
        }
        else
        {
            await _secureStorage.SetAsync(BusinessPhoneKey, user.BusinessPhone);
        }

        await _secureStorage.SetAsync(UserIdKey, user.UserId);
        await _secureStorage.SetAsync(EmailKey, user.Email);
        await _secureStorage.SetAsync(FirstNameKey, user.FirstName);
        await _secureStorage.SetAsync(SurnameKey, user.Surname);
        await _secureStorage.SetAsync(RoleKey, user.Role);
        LocalSubscriptionGate.SetRole(user.Role);
        InvalidateUserCache();
    }

    // In-memory copy of the business id (SecureStorage decrypts through the Keystore on every read).
    // _businessIdGeneration guards against a slow read re-caching a value that was cleared meanwhile.
    private readonly object _businessIdLock = new();
    private string? _businessIdCache;
    private bool _businessIdCached;
    private int _businessIdGeneration;

    public async Task<string?> GetBusinessIdAsync()
    {
        int generation;
        lock (_businessIdLock)
        {
            if (_businessIdCached)
            {
                return _businessIdCache;
            }

            generation = _businessIdGeneration;
        }

        var value = await _secureStorage.GetAsync(BusinessIdKey);
        lock (_businessIdLock)
        {
            if (generation == _businessIdGeneration && !string.IsNullOrWhiteSpace(value))
            {
                _businessIdCache = value;
                _businessIdCached = true;
            }
        }

        return value;
    }

    private void SetBusinessIdCache(string? value)
    {
        lock (_businessIdLock)
        {
            _businessIdGeneration++;
            _businessIdCache = value;
            _businessIdCached = !string.IsNullOrWhiteSpace(value);
        }
    }

    // In-memory copy of the signed-in user: every screen and each Shell navigation asks for it, and each
    // SecureStorage read is a Keystore decrypt (7 reads = tens of ms on a low-end phone). Generation guards a
    // slow read from re-caching a session that was cleared or replaced meanwhile.
    private AuthUserDto? _userCache;
    private int _userCacheGeneration;

    private void InvalidateUserCache()
    {
        Interlocked.Increment(ref _userCacheGeneration);
        _userCache = null;
    }

    public async Task<AuthUserDto?> GetCachedUserAsync()
    {
        if (_userCache is { } hit)
        {
            return hit;
        }

        var generation = Volatile.Read(ref _userCacheGeneration);
        var user = await ReadUserAsync();
        if (user is not null && generation == Volatile.Read(ref _userCacheGeneration))
        {
            _userCache = user;
        }

        return user;
    }

    private async Task<AuthUserDto?> ReadUserAsync()
    {
        var userId = await _secureStorage.GetAsync(UserIdKey);
        var businessId = await _secureStorage.GetAsync(BusinessIdKey);
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(businessId))
        {
            return null;
        }

        var phone = await _secureStorage.GetAsync(BusinessPhoneKey);
        var role = await _secureStorage.GetAsync(RoleKey) ?? string.Empty;
        LocalSubscriptionGate.SetRole(role); // read-only copy on local saves follows who is signed in
        return new AuthUserDto(
            userId,
            await _secureStorage.GetAsync(EmailKey) ?? string.Empty,
            await _secureStorage.GetAsync(FirstNameKey) ?? string.Empty,
            await _secureStorage.GetAsync(SurnameKey) ?? string.Empty,
            businessId,
            await _secureStorage.GetAsync(BusinessNameKey) ?? string.Empty,
            role,
            string.IsNullOrWhiteSpace(phone) ? null : phone);
    }

    private HttpClient CreateAuthClient()
    {
        var client = _httpClientFactory.CreateClient("AuthClient");
        var baseUrl = _apiSettings.BaseUrl;
        if (!baseUrl.EndsWith('/'))
        {
            baseUrl += "/";
        }

        client.BaseAddress = new Uri(baseUrl);
        return client;
    }

    private sealed record AuthResponsePayload(
        string? AccessToken,
        string? RefreshToken,
        AuthUserDto? User);
}

