using Microsoft.EntityFrameworkCore;
using NeedleBase.Application.Abstractions;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Production;
using NeedleBase.Application.Licensing;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;

namespace NeedleBase.Application.Production;

public interface IShopDisplayService
{
    Task<ProductionCall<IReadOnlyList<DisplayTokenDto>>> ListTokensAsync(CancellationToken cancellationToken = default);

    Task<ProductionCall<DisplayTokenCreatedDto>> CreateTokenAsync(
        CreateDisplayTokenRequest request, CancellationToken cancellationToken = default);

    Task<ProductionCall<DisplayTokenDto>> RevokeTokenAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Anonymous board by plaintext token. Looks up by hash with IgnoreQueryFilters.</summary>
    Task<ProductionCall<ShopDisplayBoardDto>> BoardAsync(string? plaintextToken, CancellationToken cancellationToken = default);
}

/// <summary>
/// Shop display tokens and TV board (web-production P6). Create/list/revoke need Owner/Manager + ShopDisplay.
/// The board GET is anonymous: hash lookup, then orders for that BusinessId only (no CurrentBusinessId).
/// </summary>
public sealed class ShopDisplayService : IShopDisplayService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly IPlanAccess _plans;

    public ShopDisplayService(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, IPlanAccess plans)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _plans = plans;
    }

    public async Task<ProductionCall<IReadOnlyList<DisplayTokenDto>>> ListTokensAsync(
        CancellationToken cancellationToken = default)
    {
        if (await DenyManageAsync<IReadOnlyList<DisplayTokenDto>>(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var rows = await _db.DisplayTokens.AsNoTracking()
            .Where(t => t.RevokedAtUtc == null)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenBy(t => t.Id)
            .Select(t => new DisplayTokenDto(t.Id, t.Name, t.CreatedAtUtc, t.LastUsedAtUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return ProductionCall<IReadOnlyList<DisplayTokenDto>>.Ok(rows);
    }

    public async Task<ProductionCall<DisplayTokenCreatedDto>> CreateTokenAsync(
        CreateDisplayTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await DenyManageAsync<DisplayTokenCreatedDto>(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var businessId = EnsureBusiness();
        var active = await _db.DisplayTokens.CountAsync(t => t.RevokedAtUtc == null, cancellationToken)
            .ConfigureAwait(false);
        if (active >= DisplayToken.MaxActivePerShop)
        {
            return ProductionCall<DisplayTokenCreatedDto>.Fail(
                ShopDisplayRules.LimitCode, ShopDisplayRules.LimitMessage);
        }

        var plaintext = ShopDisplayRules.NewPlaintextToken();
        var entity = DisplayToken.Create(
            IdGenerator.NewId(),
            businessId,
            ShopDisplayRules.NormalizeName(request.Name),
            ShopDisplayRules.HashToken(plaintext),
            _currentUser.UserId ?? "",
            _clock.UtcNow);
        _db.DisplayTokens.Add(entity);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ProductionCall<DisplayTokenCreatedDto>.Ok(new DisplayTokenCreatedDto(
            entity.Id,
            entity.Name,
            plaintext,
            ShopDisplayRules.UrlPath(plaintext),
            entity.CreatedAtUtc));
    }

    public async Task<ProductionCall<DisplayTokenDto>> RevokeTokenAsync(
        string id, CancellationToken cancellationToken = default)
    {
        if (await DenyManageAsync<DisplayTokenDto>(cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return ProductionCall<DisplayTokenDto>.Fail(
                ShopDisplayRules.NotFoundCode, ShopDisplayRules.NotFoundMessage);
        }

        var entity = await _db.DisplayTokens.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            return ProductionCall<DisplayTokenDto>.Fail(
                ShopDisplayRules.NotFoundCode, ShopDisplayRules.NotFoundMessage);
        }

        entity.Revoke(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductionCall<DisplayTokenDto>.Ok(
            new DisplayTokenDto(entity.Id, entity.Name, entity.CreatedAtUtc, entity.LastUsedAtUtc));
    }

    public async Task<ProductionCall<ShopDisplayBoardDto>> BoardAsync(
        string? plaintextToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plaintextToken))
        {
            return ProductionCall<ShopDisplayBoardDto>.Fail(
                ShopDisplayRules.SwitchedOffCode, ShopDisplayRules.SwitchedOffMessage);
        }

        var hash = ShopDisplayRules.HashToken(plaintextToken);
        var token = await _db.DisplayTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (token is null || !token.IsActive)
        {
            return ProductionCall<ShopDisplayBoardDto>.Fail(
                ShopDisplayRules.SwitchedOffCode, ShopDisplayRules.SwitchedOffMessage);
        }

        var entitlements = await _plans.GetEntitlementsAsync(token.BusinessId, cancellationToken)
            .ConfigureAwait(false);
        if (!OfficeToolsRules.HasShopDisplay(entitlements))
        {
            return ProductionCall<ShopDisplayBoardDto>.Fail(
                ShopDisplayRules.SwitchedOffCode, ShopDisplayRules.SwitchedOffMessage);
        }

        var now = _clock.UtcNow;
        token.Touch(now);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var today = BusinessTime.Today(now);
        var shopName = await _db.Businesses.AsNoTracking()
            .Where(b => b.Id == token.BusinessId)
            .Select(b => b.Name)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? "NeedleBase";

        var open = _db.Orders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.BusinessId == token.BusinessId
                        && o.Status != OrderStatus.Collected
                        && o.Status != OrderStatus.Cancelled);

        var dueQ = open.Where(o => o.DueDate == today);
        var overdueQ = open.Where(o => o.DueDate != null && o.DueDate < today);
        var readyQ = open.Where(o => o.Status == OrderStatus.Ready);

        var dueTotal = await dueQ.CountAsync(cancellationToken).ConfigureAwait(false);
        var overdueTotal = await overdueQ.CountAsync(cancellationToken).ConfigureAwait(false);
        var readyTotal = await readyQ.CountAsync(cancellationToken).ConfigureAwait(false);

        var dueToday = await TakeBoardAsync(dueQ, BoardSort.Customer, cancellationToken).ConfigureAwait(false);
        var overdue = await TakeBoardAsync(overdueQ, BoardSort.Due, cancellationToken).ConfigureAwait(false);
        var ready = await TakeBoardAsync(readyQ, BoardSort.ReadyAt, cancellationToken).ConfigureAwait(false);

        return ProductionCall<ShopDisplayBoardDto>.Ok(new ShopDisplayBoardDto(
            shopName,
            today,
            now,
            dueToday,
            dueTotal,
            dueTotal > ShopDisplayRules.BoardRowCap,
            overdue,
            overdueTotal,
            overdueTotal > ShopDisplayRules.BoardRowCap,
            ready,
            readyTotal,
            readyTotal > ShopDisplayRules.BoardRowCap));
    }

    private async Task<IReadOnlyList<ShopDisplayOrderDto>> TakeBoardAsync(
        IQueryable<Order> orders, BoardSort sort, CancellationToken cancellationToken)
    {
        var joined =
            from o in orders
            join c in _db.Customers.IgnoreQueryFilters().AsNoTracking() on o.CustomerId equals c.Id
            where c.BusinessId == o.BusinessId
            select new { o.DisplayRef, c.Name, o.DueDate, o.ReadyAtUtc, o.DateModifiedUtc, o.Id };

        var ordered = sort switch
        {
            BoardSort.Due => joined.OrderBy(x => x.DueDate).ThenBy(x => x.Id),
            BoardSort.ReadyAt => joined
                .OrderBy(x => x.ReadyAtUtc ?? x.DateModifiedUtc)
                .ThenBy(x => x.Id),
            _ => joined.OrderBy(x => x.Name).ThenBy(x => x.Id)
        };

        var rows = await ordered.Take(ShopDisplayRules.BoardRowCap).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(x => new ShopDisplayOrderDto(
            x.DisplayRef,
            PersonName.FirstName(x.Name) ?? "Customer",
            x.DueDate)).ToList();
    }

    private async Task<ProductionCall<T>?> DenyManageAsync<T>(CancellationToken cancellationToken) where T : class
    {
        if (!ShopDisplayRules.CanManage(_currentUser.Role))
        {
            return ProductionCall<T>.Fail(ShopDisplayRules.ForbiddenCode, ShopDisplayRules.ForbiddenMessage);
        }

        var businessId = EnsureBusiness();
        var entitlements = await _plans.GetEntitlementsAsync(businessId, cancellationToken).ConfigureAwait(false);
        if (!OfficeToolsRules.HasShopDisplay(entitlements))
        {
            return ProductionCall<T>.Fail(
                OfficeToolsRules.ShopDisplayNotAllowedCode,
                OfficeToolsRules.ShopDisplayNotAllowedMessageFor(_currentUser.Role));
        }

        return null;
    }

    private string EnsureBusiness()
    {
        if (string.IsNullOrEmpty(_currentUser.BusinessId))
        {
            throw new InvalidOperationException("Business context is required.");
        }

        return _currentUser.BusinessId;
    }

    private enum BoardSort { Customer, Due, ReadyAt }
}
