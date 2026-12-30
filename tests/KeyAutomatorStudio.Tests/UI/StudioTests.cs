using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests.UI;

public class StudioTests
{
    private readonly FakeWindows _api = new();
    private readonly FakeLayouts _layouts = new();
    private WindowsInputSession Open() => new(_api, _api, _api, _api);
    private MainWindowViewModel Model(WindowsInputSession session) => new(session, new(_api), _layouts);

    [Fact]
    public async Task NavigationShortcutAndDisposal()
    {
        await using var session = Open();
        var vm = Model(session);
        Assert.Equal("Dispositivos", vm.Current.Name);
        Assert.Equal(EmergencyHotkey.Default, vm.Hotkey);
        Assert.Equal(0x7Au, vm.Hotkey.VirtualKey);
        vm.Page = 2;
        Assert.False(vm.Pending);
        vm.Page = 3;
        Assert.False(vm.Pending);
        Assert.True(vm.Recorder.Idle);
        vm.Page = 5;
        Assert.False(vm.Pending);
        vm.Chord = 1;
        vm.Function = 8;
        Assert.Equal("Ctrl + Alt + F9", vm.Shortcut);
        Assert.Equal(1,_layouts.Listeners);
        vm.Dispose();
        Assert.Equal(0,_layouts.Listeners);
        _api.Raise(254,1,90);
        Assert.Equal("Listo",vm.Status);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task CaptureFiltersDeviceAndHighlightsRightControl()
    {
        await using var session = Open();
        using var vm = Model(session);
        vm.Device = new(7, DeviceKind.Keyboard,"Teclado");
        var capture = vm.CaptureCommand.ExecuteAsync("Keyboard");
        Assert.True(vm.Busy);
        _api.Packet = new(6,DeviceKind.Keyboard,2,29,17,0);
        _api.Raise(255);
        Assert.False(capture.IsCompleted);
        _api.Packet = new(7,DeviceKind.Keyboard,2,29,17,0);
        _api.Raise(255);
        await capture;
        Assert.True(vm.Idle);
        Assert.Equal(new InputDescriptor(InputKind.ScanCode,29,true,Modifier.Control),vm.Board.Selected!.Slot.Id);
        Assert.Contains("0x7",vm.Board.Details);
    }

    [Fact]
    public async Task AsyncCancelAndInvalidFilter()
    {
        await using var session = Open();
        using var vm = Model(session);
        var capture = vm.CaptureCommand.ExecuteAsync("Mouse");
        Assert.False(vm.Idle);
        vm.StopCommand.Execute(null);
        await capture;
        Assert.True(vm.Error);
        Assert.True(vm.Idle);
        Assert.False(session.Devices.Capturing);
        vm.Device = new(7,DeviceKind.Mouse,"Mouse");
        await vm.CaptureCommand.ExecuteAsync("Keyboard");
        Assert.True(vm.Error);
        Assert.False(session.Devices.Capturing);
        Assert.Single(CaptureDevice.From([new(3,DeviceKind.Hid,null)]));
    }

    [Fact]
    public void DiagnosticTimelinesCompile()
    {
        var compiler = new MacroCompiler();
        for (int i=0; i<Diagnostic.Names.Length; i++)
        {
            var d = Diagnostic.Create(i,0,0);
            Assert.Equal(TimeSpan.FromSeconds(3),d.Options.Countdown);
            var plan = compiler.Compile(d.Macro);
            if (i == 0)
                Assert.Equal(new double[]{0,1,3,7,9}, plan.Events.Where(e => e.Kind == InputEventKind.Down).Select(e => e.Offset.TotalSeconds));
            if (i == 1)
            {
                Assert.Null(d.Options.Cycles);
                Assert.Equal(TimeSpan.FromSeconds(60),plan.Duration);
                Assert.Equal(126,plan.Events[0].Input!.Code);
            }
        }
    }

    private sealed class Surface(bool consent) : IDiagnosticSurface
    {
        public bool Confirm(string name,string stop) => consent;
        public (int X,int Y) Prepare() => (100,100);
        public bool Allows(InputEvent input) => false;
    }

    [Fact]
    public async Task ConsentAndHotkeyRequired()
    {
        await using var session = Open();
        using var vm = Model(session);
        await vm.RunCommand.ExecuteAsync(new Surface(false));
        Assert.False(vm.Busy);
        _api.Conflict = true;
        await vm.RunCommand.ExecuteAsync(new Surface(true));
        Assert.True(vm.Error);
        Assert.Contains("F11",vm.Status);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task BackgroundWindowCannotReceiveDiagnosticInput()
    {
        await using var session = Open();
        _api.Foreground = false;
        var plan = Diagnostic.Create(0, 0, 0);
        var result = await session.RunAsync(plan.Macro, allow: _ => true);
        Assert.Equal(MacroExecutionState.Cancelled, result.State);
        Assert.Empty(_api.Calls);
        Assert.Null(_api.Registered);
    }

    [Fact]
    public async Task WheelSelectionIsSeparateFromPhysicalButtons()
    {
        await using var session = Open();
        using var vm = Model(session);
        var capture = vm.CaptureCommand.ExecuteAsync("Mouse");
        _api.Packet = new(8, DeviceKind.Mouse, 0x100, 0, 0, 0);
        _api.Raise(255);
        await capture;
        Assert.Equal(vm.Board.Mouse[4], vm.Board.Selected);
        vm.Board.SelectWheelCommand.Execute("horizontal");
        Assert.Null(vm.Board.Selected);
        Assert.Equal("horizontal", vm.Board.Wheel);
        Assert.Equal(5, vm.Board.Mouse.Length);
        Assert.Equal(8, vm.Board.LastCapture!.Device);
    }

    [Fact]
    public async Task FocusGuardStopsNewInputButAllowsRelease()
    {
        await using var session = Open();
        var result = await session.RunAsync(new("guard",[new("one",[
            new(MacroActionKind.KeyDown,default,default,[new(InputKind.VirtualKey,72)]),
            new(MacroActionKind.MouseDown,default,default,[new(InputKind.MouseButton,1)])])]),
            allow: e => e.Input!.Kind != InputKind.MouseButton);
        Assert.Equal(MacroExecutionState.Cancelled,result.State);
        Assert.Equal(2,_api.Calls.Count);
        Assert.Equal(KeyFlags.Up,_api.Calls.Last().Single().Data.Keyboard.Flags);
    }

    [Fact]
    public async Task LayoutChangesDoNotReinterpretPendingReleases()
    {
        await using var session = Open();
        using var vm = Model(session);
        var vk = new InputDescriptor(InputKind.VirtualKey,72);
        var scan = new InputDescriptor(InputKind.ScanCode,30);
        var combo = new MacroAction(MacroActionKind.KeyCombination,default,default,[vk,scan]);
        _api.Result = n =>
        {
            if (n==2)
            {
                _api.Layout = 0x409;
                _api.Raise(0x51, 0, _api.Layout);
                _layouts.Change(2);
            }
            return (1,0);
        };
        var result = await session.RunAsync(new("combo",[new("test",[combo])]));
        Assert.Equal(MacroExecutionState.Completed,result.State);
        Assert.Equal(new[]{vk,scan},combo.Inputs);
        var keys = _api.Calls.Select(x => x.Single().Data.Keyboard).ToArray();
        Assert.Equal(72,keys[0].Vk);
        Assert.Equal(30,keys[1].Scan);
        Assert.Equal(keys[1].Scan,keys[2].Scan);
        Assert.Equal(keys[0].Vk,keys[3].Vk);
        Assert.Equal(KeyFlags.Scan|KeyFlags.Up,keys[2].Flags);
        Assert.Equal(KeyFlags.Up,keys[3].Flags);
    }
}
