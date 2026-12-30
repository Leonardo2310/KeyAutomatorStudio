using System.Runtime.InteropServices;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using static KeyAutomatorStudio.Core.InputEventKind;

namespace KeyAutomatorStudio.Tests.Windows;

public class WindowsInputTests
{
    private readonly FakeWindows _api = new();
    private static readonly InputDescriptor H = new(InputKind.VirtualKey, 0x48);
    private static readonly InputDescriptor Left = new(InputKind.MouseButton, 1);
    private static readonly MacroDefinition Mixed = new("test", [new("one", [
        new(MacroActionKind.KeyDown, default, default, [H]),
        new(MacroActionKind.MouseDown, default, default, [Left])])]);

    [Fact]
    public void NativeAbi()
    {
        bool x64 = IntPtr.Size == 8;
        Assert.Equal(x64 ? 40 : 28, Marshal.SizeOf<INPUT>());
        Assert.Equal(x64 ? 24 : 16, Marshal.SizeOf<KEYBDINPUT>());
        Assert.Equal(x64 ? 32 : 24, Marshal.SizeOf<MOUSEINPUT>());
        Assert.Equal(x64 ? 8 : 4, Marshal.OffsetOf<INPUT>(nameof(INPUT.Data)).ToInt32());
        Assert.Equal(x64 ? 16 : 12, Marshal.OffsetOf<KEYBDINPUT>(nameof(KEYBDINPUT.ExtraInfo)).ToInt32());
        Assert.Equal(x64 ? 24 : 20, Marshal.OffsetOf<MOUSEINPUT>(nameof(MOUSEINPUT.ExtraInfo)).ToInt32());
        Assert.Equal(0, Marshal.OffsetOf<InputUnion>(nameof(InputUnion.Keyboard)).ToInt32());
        Assert.Equal(0, Marshal.OffsetOf<InputUnion>(nameof(InputUnion.Mouse)).ToInt32());
    }

    [Theory]
    [InlineData(0xA0, 42, false)]
    [InlineData(0xA1, 54, false)]
    [InlineData(0xA2, 29, false)]
    [InlineData(0xA3, 29, true)]
    [InlineData(0xA4, 56, false)]
    [InlineData(0xA5, 56, true)]
    [InlineData(0x2C, 55, true)]
    [InlineData(0x60, 82, false)]
    [InlineData(0x2D, 82, true)]
    public void VkAndScan(int vk, int scan, bool extended)
    {
        var mapper = new WindowsInputMapper(_api);
        InputDescriptor key = new(InputKind.VirtualKey, vk);
        var physical = mapper.Physical(key, _api.Layout);
        Assert.Equal(new InputDescriptor(InputKind.ScanCode, scan, extended), physical);
        var down = mapper.Map(new(default, Down, key), _api.Layout).Single();
        Assert.Equal(1u, down.Type);
        Assert.Equal(vk, down.Data.Keyboard.Vk);
        Assert.Equal(extended ? KeyFlags.Extended : 0, down.Data.Keyboard.Flags);
        var up = mapper.Map(new(default, Up, physical), _api.Layout).Single().Data.Keyboard;
        Assert.Equal(0, up.Vk);
        Assert.Equal(scan, up.Scan);
        Assert.Equal(KeyFlags.Scan | KeyFlags.Up | (extended ? KeyFlags.Extended : 0), up.Flags);
    }

    [Fact]
    public void PauseAndFunctionKeysRemainVirtual()
    {
        var mapper = new WindowsInputMapper(_api);
        foreach (int vk in Enumerable.Range(0x70, 24).Append(0x13))
        {
            var e = mapper.Map(new(default, Down, new(InputKind.VirtualKey, vk)), _api.Layout).Single();
            Assert.Equal(vk, e.Data.Keyboard.Vk);
            Assert.Equal((KeyFlags)0, e.Data.Keyboard.Flags);
        }
    }

    [Theory]
    [InlineData(1, 2, 4, 0)]
    [InlineData(2, 8, 16, 0)]
    [InlineData(3, 32, 64, 0)]
    [InlineData(4, 128, 256, 1)]
    [InlineData(5, 128, 256, 2)]
    public async Task MouseButtons(int code, int down, int up, int data)
    {
        WindowsInputSimulator sim = new(_api, _api.Layout);
        InputDescriptor button = new(InputKind.MouseButton, code);
        await sim.SendAsync(new(default, Down, button), default);
        await sim.SendAsync(new(default, Up, button), default);
        Assert.Equal(new[] { down, up }, _api.Calls.Select(batch => (int)batch.Single().Data.Mouse.Flags));
        Assert.All(_api.Calls, batch => Assert.Equal((uint)data, batch.Single().Data.Mouse.Data));
    }

    [Fact]
    public async Task ScrollPartialDeliveryPreservesCountsAndAxes()
    {
        _api.Result = _ => (1, 0);
        WindowsInputSimulator sim = new(_api, _api.Layout);
        var error = await Assert.ThrowsAsync<InputDeliveryException>(() =>
            sim.SendAsync(new(default, Scroll, null, 60, -120), default).AsTask());
        Assert.Equal(2, error.Requested);
        Assert.Equal(1u, error.Sent);
        Assert.Equal(0, error.NativeError);
        var events = _api.Calls.Single();
        Assert.Equal(MouseFlags.Wheel, events[0].Data.Mouse.Flags);
        Assert.Equal(-120, (int)events[0].Data.Mouse.Data);
        Assert.Equal(MouseFlags.HorizontalWheel, events[1].Data.Mouse.Flags);
        Assert.Equal(60, (int)events[1].Data.Mouse.Data);
    }

    [Fact]
    public void VirtualDesktopAndMovement()
    {
        WindowsDisplayService screens = new(_api);
        Assert.Equal(2, screens.Monitors.Count);
        Assert.Equal(144u, screens.Monitors[0].DpiX);
        Assert.Equal((1820, 320), screens.RelativeTo(-1920, -120));
        Assert.Equal((0, 0), screens.VirtualDesktop.Normalize(-1920, -120));
        Assert.Equal((65535, 65535), screens.VirtualDesktop.Normalize(1919, 1079));
        Assert.Throws<ArgumentOutOfRangeException>(() => screens.VirtualDesktop.Normalize(-1921, 0));
        var mapper = new WindowsInputMapper(_api);
        var absolute = new MacroAction(MacroActionKind.MouseMove, default, default) { Absolute = true };
        var e = new MacroCompiler().Compile(new("a", [new("b", [absolute])])).Events.Single();
        var mouse = mapper.Map(e, _api.Layout).Single().Data.Mouse;
        Assert.Equal(MouseFlags.Move | MouseFlags.VirtualDesktop | MouseFlags.Absolute, mouse.Flags);
        Assert.Equal(screens.VirtualDesktop.Normalize(0, 0), (mouse.X, mouse.Y));
        var relative = mapper.Map(new(default, Move, null, -4, 6), _api.Layout).Single().Data.Mouse;
        Assert.Equal(MouseFlags.Move, relative.Flags);
        Assert.Equal((-4, 6), (relative.X, relative.Y));
    }

    [Fact]
    public void RejectsPhysicalAliasesBeforeSending()
    {
        var compiler = new WindowsCompiler(new(_api), _api.Layout);
        var chord = new MacroAction(MacroActionKind.KeyCombination, default, default,
            [H, new(InputKind.ScanCode, 0x23)]);
        Assert.Throws<ArgumentException>(() => compiler.Compile(new("a", [new("b", [chord])])));
    }

    [Fact]
    public async Task FailedSecondDownOnlyReleasesFirst()
    {
        _api.Result = n => n == 2 ? (0u, 5) : (1u, 0);
        var engine = new MacroExecutionEngine(new WindowsInputSimulator(_api, _api.Layout));
        var result = await engine.ExecuteAsync(Mixed);
        Assert.Equal(5, Assert.IsType<InputDeliveryException>(result.Error).NativeError);
        Assert.Equal(3, _api.Calls.Count);
        Assert.Equal(KeyFlags.Up, _api.Calls.Last().Single().Data.Keyboard.Flags);
    }

    [Fact]
    public async Task CancelReleasesAcceptedDown()
    {
        using var cts = new CancellationTokenSource();
        _api.Result = _ => { cts.Cancel(); return (1, 0); };
        var engine = new MacroExecutionEngine(new WindowsInputSimulator(_api, _api.Layout));
        var result = await engine.ExecuteAsync(Mixed, cancellationToken: cts.Token);
        Assert.Equal(MacroExecutionState.Cancelled, result.State);
        Assert.Equal(KeyFlags.Up, _api.Calls[1].Single().Data.Keyboard.Flags);
    }

    [Fact]
    public async Task RetryOnlyFailedRelease()
    {
        _api.Result = n => n == 3 ? (0u, 0) : (1u, 0);
        WindowsInputSimulator sim = new(_api, _api.Layout);
        var result = await new MacroExecutionEngine(sim).ExecuteAsync(Mixed);
        Assert.Equal(MacroExecutionState.Failed, result.State);
        sim.RetryPending();
        sim.RetryPending();
        Assert.Equal(5, _api.Calls.Count);
        Assert.Equal(MouseFlags.LeftUp, _api.Calls.Last().Single().Data.Mouse.Flags);
    }
}
