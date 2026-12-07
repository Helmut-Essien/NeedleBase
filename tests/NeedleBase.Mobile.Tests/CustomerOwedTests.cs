using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Application.Common;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Application.Contracts.Customers;
using NeedleBase.Application.Contracts.Orders;
using NeedleBase.Application.Contracts.Payments;
using NeedleBase.Domain.Entities;
using NeedleBase.Domain.Enums;
using NeedleBase.Mobile.Data.Data;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.Services;
using NeedleBase.Mobile.ViewModels;

namespace NeedleBase.Mobile.Tests;

/// <summary>OW7: the phone's "Owes GH₵ X across N orders" line — offline from this device (SQLite).</summary>
public class CustomerOwedTests
{
    private const string Biz = "biz-owed-1";

    [Fact]
    public async Task Owed_SumsPositiveBalances_VoidedAndCancelledExcluded_OverpaidNeverNetted()
    {
        await using var provider = await BuildAsync();
        var customers = provider.GetRequiredService<ICustomerLocalService>();
        var orders = provider.GetRequiredService<IOrderLocalService>();
        var payments = provider.GetRequiredService<IPaymentLocalService>();

        var (customer, _) = await customers.SaveAsync(Biz, new CreateCustomerRequest("Efua Mensah", "+233245550123", null, null));
        var customerId = customer!.Id;

        // Order 1: GH₵ 500 total; 200 paid for real, 50 paid then voided → 300 owed.
        var order1 = await NewOrder(orders, customerId, 500m);
        var kept = await payments.RecordAsync(Biz, order1, new RecordPaymentRequest { Amount = 200m, Method = "Cash" });
        Assert.True(kept.IsSuccess, kept.Message);
        var voided = await payments.RecordAsync(Biz, order1, new RecordPaymentRequest { Amount = 50m, Method = "Cash" });
        var voidResult = await payments.VoidAsync(Biz, voided.Value!.Id, "Wrong amount");
        Assert.True(voidResult.IsSuccess, voidResult.Message);

        // Order 2: GH₵ 300, nothing paid → 300 owed.
        await NewOrder(orders, customerId, 300m);

        // Order 3: cancelled → never counted.
        var cancelled = await NewOrder(orders, customerId, 999m);
        var cancelResult = await orders.UpdateStatusAsync(Biz, cancelled, OrderStatus.Cancelled);
        Assert.True(cancelResult.IsSuccess, cancelResult.Message);

        // Order 4: overpaid (can only arrive via sync; the record screen blocks overpaying) → not netted.
        var overpaid = await NewOrder(orders, customerId, 100m);
        var now = DateTimeOffset.UtcNow;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            db.Payments.Add(Payment.Create(IdGenerator.NewId(), Biz, overpaid, customerId, 150m, "Cash", null, now, now));
            await db.SaveChangesAsync();
        }

        // Order 5: paid in full → balance exactly zero → not counted.
        var paidInFull = await NewOrder(orders, customerId, 120m);
        var full = await payments.RecordAsync(Biz, paidInFull, new RecordPaymentRequest { Amount = 120m, Method = "Cash" });
        Assert.True(full.IsSuccess, full.Message);

        // Another customer's order → not this customer's problem.
        var (other, _) = await customers.SaveAsync(Biz, new CreateCustomerRequest("Adwoa Serwaa", "+233245550124", null, null));
        await NewOrder(orders, other!.Id, 777m);

        var owed = await orders.GetOwedForCustomerAsync(Biz, customerId);
        Assert.Equal(600m, owed.TotalOwed);
        Assert.Equal(2, owed.OrderCount);
    }

    [Fact]
    public async Task Owed_NothingOwed_ReturnsZero()
    {
        await using var provider = await BuildAsync();
        var customers = provider.GetRequiredService<ICustomerLocalService>();
        var orders = provider.GetRequiredService<IOrderLocalService>();

        var (customer, _) = await customers.SaveAsync(Biz, new CreateCustomerRequest("No Orders", "+233245550125", null, null));

        var owed = await orders.GetOwedForCustomerAsync(Biz, customer!.Id);
        Assert.Equal(0m, owed.TotalOwed);
        Assert.Equal(0, owed.OrderCount);
    }

    [Fact]
    public async Task Detail_ShowsOwedLine_OnlyWhenSomethingIsOwed()
    {
        await using var provider = await BuildAsync();
        var customers = provider.GetRequiredService<ICustomerLocalService>();
        var orders = provider.GetRequiredService<IOrderLocalService>();

        var (customer, _) = await customers.SaveAsync(Biz, new CreateCustomerRequest("Efua Mensah", "+233245550123", null, null));
        await NewOrder(orders, customer!.Id, 450m);
        var (quiet, _) = await customers.SaveAsync(Biz, new CreateCustomerRequest("Paid Up", "+233245550126", null, null));

        var vm = new CustomerDetailViewModel(
            customers,
            provider.GetRequiredService<IMeasurementLocalService>(),
            new Auth(),
            orders: orders);
        SetCustomerId(vm, customer.Id);
        await vm.LoadAsync();
        Assert.True(vm.HasOwed);
        Assert.Equal("Owes GH₵ 450.00 across 1 order", vm.OwedText);

        var vm2 = new CustomerDetailViewModel(
            customers,
            provider.GetRequiredService<IMeasurementLocalService>(),
            new Auth(),
            orders: orders);
        SetCustomerId(vm2, quiet!.Id);
        await vm2.LoadAsync();
        Assert.False(vm2.HasOwed);
        Assert.Equal(string.Empty, vm2.OwedText);
    }

    private static void SetCustomerId(CustomerDetailViewModel vm, string id) =>
        typeof(CustomerDetailViewModel).GetProperty(nameof(CustomerDetailViewModel.CustomerId))!.SetValue(vm, id);

    private static async Task<string> NewOrder(IOrderLocalService orders, string customerId, decimal total)
    {
        var (order, error) = await orders.SaveAsync(Biz, new CreateOrderRequest
        {
            CustomerId = customerId,
            TotalAmount = total,
            Lines =
            [
                new CreateOrderLineRequest
                {
                    GarmentTemplate = GarmentTemplate.Dress,
                    Quantity = 1,
                    UnitPrice = total,
                    Unit = MeasurementUnit.Centimetres,
                    MeasurementFields = new Dictionary<string, decimal?>()
                }
            ]
        });
        Assert.Null(error);
        return order!.Id;
    }

    private static async Task<ServiceProvider> BuildAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"needlebase-owed-{Guid.NewGuid():N}.db3");
        var services = new ServiceCollection();
        services.AddDbContext<LocalDbContext>(o => o.UseSqlite($"Data Source={path};Pooling=False"));
        services.AddSingleton<ICustomerLocalService, CustomerLocalService>();
        services.AddSingleton<IMeasurementLocalService, MeasurementLocalService>();
        services.AddSingleton<IOrderLocalService, OrderLocalService>();
        services.AddSingleton<IPaymentLocalService, PaymentLocalService>();
        var provider = services.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            await LocalSchemaMigrator.MigrateAsync(db);
        }

        return provider;
    }

    private sealed class Auth : IAuthService
    {
        public Task<AuthUserDto?> RegisterBusinessAsync(RegisterBusinessRequest request, CancellationToken cancellationToken = default) => Task.FromResult<AuthUserDto?>(null);
        public Task<AuthUserDto?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) => Task.FromResult<AuthUserDto?>(null);
        public Task<TokenRefreshResult> RefreshAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> HasStoredTokensAsync() => Task.FromResult(true);
        public Task ClearTokensAsync() => Task.CompletedTask;
        public Task<bool> LogoutAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>("t");
        public Task StoreTokensAsync(TokenResponse tokens) => Task.CompletedTask;
        public Task StoreSessionAsync(AuthUserDto user) => Task.CompletedTask;
        public Task<string?> GetBusinessIdAsync() => Task.FromResult<string?>(Biz);
        public Task<AuthUserDto?> GetCachedUserAsync() => Task.FromResult<AuthUserDto?>(
            new("u1", "owner@ama-stitches.test", "Ama", "Owusu", Biz, "Ama Stitches", BusinessRole.Owner));
    }
}
