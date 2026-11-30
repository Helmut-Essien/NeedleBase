using Microsoft.Extensions.DependencyInjection;
using NeedleBase.Mobile.Data.Services;
using NeedleBase.Mobile.ViewModels;

namespace NeedleBase.Mobile.Tests;

/// <summary>Free walkthrough fixes on the order wizard and measurement form (real on-device services).</summary>
public partial class SyncEdgeCaseTests
{
    private static CreateOrderViewModel NewOrderVm(IServiceProvider device) =>
        new(device.GetRequiredService<IOrderLocalService>(), device.GetRequiredService<ICustomerLocalService>(),
            device.GetRequiredService<IMeasurementLocalService>(), new FakeAuth());

    [Fact]
    public async Task NewOrder_PriceTypedButNotAdded_AddsTheLineOnContinue()
    {
        await using var device = await DeviceAsync();
        var vm = NewOrderVm(device);
        vm.Step = 1;
        vm.UnitPriceText = "150";

        await vm.PrimaryCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        Assert.Equal(2, vm.Step);
        var line = Assert.Single(vm.Lines);
        Assert.Equal(150m, line.UnitPrice);
    }

    [Fact]
    public async Task NewOrder_NothingTyped_StillAsksForALine()
    {
        await using var device = await DeviceAsync();
        var vm = NewOrderVm(device);
        vm.Step = 1; // price box still has its default "0"

        await vm.PrimaryCommand.ExecuteAsync(null);

        Assert.Equal(1, vm.Step);
        Assert.Empty(vm.Lines);
        Assert.StartsWith("Add at least one garment line", vm.ErrorMessage);
    }

    [Fact]
    public async Task NewOrder_BadPriceTyped_ShowsThePriceMessage()
    {
        await using var device = await DeviceAsync();
        var vm = NewOrderVm(device);
        vm.Step = 1;
        vm.UnitPriceText = "abc";

        await vm.PrimaryCommand.ExecuteAsync(null);

        Assert.Equal(1, vm.Step);
        Assert.Empty(vm.Lines);
        Assert.StartsWith("Enter a valid unit price.", vm.ErrorMessage);
    }

    [Fact]
    public async Task Measurement_AllBlank_IsNotSaved_AndSaysWhy()
    {
        await using var device = await DeviceAsync();
        var customerId = await AddCustomerAsync(device, "Blank");
        var vm = new MeasurementEditViewModel(device.GetRequiredService<IMeasurementLocalService>(), new FakeAuth());
        vm.ReadQuery(new Dictionary<string, object> { ["customerId"] = customerId });
        await vm.InitializeAsync();
        Assert.True(vm.ReadyToSave);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(MeasurementEditViewModel.NeedOneValueMessage, vm.ErrorMessage);
        Assert.Equal(MeasurementEditViewModel.NeedOneValueMessage, vm.Fields[0].Error);
        Assert.Empty(await device.GetRequiredService<IMeasurementLocalService>().ListForCustomerAsync(Biz, customerId));

        // Typing a value clears the inline message.
        vm.Fields[0].ValueText = "90";
        Assert.Null(vm.Fields[0].Error);
    }
}
