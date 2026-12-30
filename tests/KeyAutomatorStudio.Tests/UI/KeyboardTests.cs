using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests.UI;

internal sealed class FakeLayouts : IKeyboardLayouts
{
    public nint ActiveLayout { get; set; } = 1;
    public event Action<nint>? Changed;
    public int Listeners => Changed?.GetInvocationList().Length ?? 0;
    public void Change(nint handle)
    {
        ActiveLayout = handle;
        Changed?.Invoke(handle);
    }
    public KeyboardLayout[] Installed() => [new(1, "US"), new(2, "Latinoamericano")];
    public KeyLegend Legend(InputDescriptor key, nint layout) =>
        key.Kind == InputKind.VirtualKey ? new(key.Code,"","","") :
        key.Code == 39 ? layout == 1 ? new(186,";",":","") : new(192,"ñ","Ñ","") :
        key.Code == 26 && layout == 2 ? new(219,"´","¨","~",true) : new(65,"a","A","");
}

public class KeyboardTests
{
    public static IEnumerable<object[]> Profiles =>
        from profile in Enum.GetValues<KeyboardProfile>() from iso in new[] { false, true }
        select new object[] { profile, iso };

    [Theory, MemberData(nameof(Profiles))]
    public void GeometryHasDistinctKeysAndNoOverlaps(KeyboardProfile profile, bool iso)
    {
        var keys = KeyboardGeometry.Build(profile, iso);
        Assert.Equal(keys.Length, keys.DistinctBy(k => k.Id).Count());
        foreach (var key in keys)
        {
            Assert.True(key.X >= 0 && key.Y >= 0 && key.Width > 0 && key.Height > 0);
            foreach (var other in keys.Where(o => o != key))
            {
                double x = Math.Max(key.X,other.X);
                double y = Math.Max(key.Y,other.Y);
                if (key.IsoEnter && y >= key.Y+1) x = Math.Max(x, key.X+.25);
                if (other.IsoEnter && y >= other.Y+1) x = Math.Max(x, other.X+.25);
                Assert.True(x >= Math.Min(key.X+key.Width, other.X+other.Width)-.0001 ||
                    y >= Math.Min(key.Y+key.Height, other.Y+other.Height)-.0001, $"{key} / {other}");
            }
        }
        if (profile == KeyboardProfile.Pad) return;
        KeySlot Scan(int code) => keys.Single(k => k.Id.Kind == InputKind.ScanCode && k.Id.Code == code && !k.Id.Extended);
        Assert.True(Scan(16).X < Scan(30).X && Scan(30).X < Scan(44).X);
        Assert.Equal(iso, Scan(28).IsoEnter);
        Assert.True(Scan(57).Width > 5);
        Assert.Equal(2, keys.Count(k => k.Id.Modifier == Modifier.Control));
        Assert.Equal(2, keys.Count(k => k.Id.Modifier == Modifier.Shift));
        Assert.Equal(2, keys.Count(k => k.Id.Modifier == Modifier.Alt));
    }

    [Fact]
    public void AutomaticRefreshRetainsGeometryAndPhysicalSelection()
    {
        FakeLayouts service = new();
        using var vm = new KeyboardViewModel(service) { Profile = 3, Shape = 1 };
        Assert.True(vm.Automatic);
        Assert.False(vm.Expanded);
        var old = vm.Keys.Select(k => k.Slot).ToArray();
        var key = vm.Keys.Single(k => k.Slot.Id.Code == 39);
        vm.SelectCommand.Execute(key);
        Assert.Equal(";", vm.Selected!.Face);
        service.Change(2);
        Assert.Equal(old, vm.Keys.Select(k => k.Slot));
        Assert.Equal("Ñ", vm.Selected!.Face);
        Assert.Equal(key.Slot.Id, vm.Selected.Slot.Id);
        var dead = vm.Keys.Single(k => k.Slot.Id.Code == 26);
        Assert.True(dead.Legend.Dead);
        Assert.Contains("~",dead.Secondary);
        service.ActiveLayout = 1;
        vm.Refresh();
        Assert.Equal(";", vm.Selected!.Face);
    }

    [Fact]
    public void ManualLayoutAndCatalogSurviveWindowsChanges()
    {
        FakeLayouts service = new();
        using var vm = new KeyboardViewModel(service) { Automatic = false };
        vm.Layout = vm.Layouts.Last();
        service.Change(1);
        Assert.Equal(2, vm.Layout!.Handle);
        Assert.Equal(12, vm.Extras.Count(k => k.Slot.Id.Kind == InputKind.VirtualKey && k.Slot.Id.Code is >= 124 and <= 135));
        vm.Automatic = true;
        Assert.Equal(1, vm.Layout!.Handle);
        var input = new InputDescriptor(InputKind.VirtualKey, 126);
        vm.Accept(new(input,126,102,"F15",DeviceKind.Keyboard,7,true));
        Assert.True(vm.Expanded);
        Assert.Equal(input,vm.Selected!.Slot.Id);
    }

    [Fact]
    public void UnknownCaptureRetainsOriginalCodes()
    {
        using var vm = new KeyboardViewModel(new FakeLayouts());
        vm.Accept(new(new(InputKind.ScanCode,220,true),240,220,"OEM",DeviceKind.Keyboard,77,true));
        Assert.Null(vm.Selected);
        Assert.Contains("0xDC",vm.Details);
        Assert.Contains("0xF0",vm.Details);
        Assert.Contains("0x4D",vm.Details);
    }

    [Fact]
    public void InstalledWindowsLayoutsTranslateWithoutChangingTheActiveLayout()
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive) return;
        var layouts = new WindowsKeyboardLayoutService();
        var active = layouts.ActiveLayout;
        foreach (var layout in layouts.Installed())
        {
            var legend = layouts.Legend(new(InputKind.ScanCode,39), layout.Handle);
            switch (unchecked((uint)layout.Handle) >> 16)
            {
                case 0x409: Assert.Equal(";", legend.Normal); break;
                case 0x80A or 0x40A: Assert.Equal("ñ", legend.Normal); break;
            }
        }
        Assert.Equal(active, layouts.ActiveLayout);
    }
}
