using System.ComponentModel;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.Tests.Windows;

public class SessionTests
{
    private readonly FakeWindows _api = new();
    private WindowsInputSession Open() => new(_api, _api, _api, _api);
    private static readonly MacroDefinition Hold = new("hold", [new("keys", [
        new(MacroActionKind.KeyHold, default, TimeSpan.FromSeconds(20), [new(InputKind.VirtualKey, 72)])])]);

    [Fact]
    public async Task NextKeyIgnoresOwnPacketsAndStopsAfterOne()
    {
        await using var session = Open();
        _api.Raise(255);
        Assert.Equal(0, _api.Reads);
        var next = session.CaptureNextAsync(TimeSpan.FromSeconds(2), DeviceKind.Keyboard);
        _api.Packet = new(7, DeviceKind.Keyboard, 2, 29, 17, INPUT.Marker);
        _api.Raise(255);
        Assert.False(next.IsCompleted);
        _api.Packet = new(7, DeviceKind.Keyboard, 2, 29, 17, 0);
        _api.Raise(255);
        var key = await next;
        Assert.Equal(0xA3, key.VirtualKey);
        Assert.Equal(29, key.ScanCode);
        Assert.True(key.Input.Extended);
        Assert.Equal(Modifier.Control, key.Input.Modifier);
        Assert.Equal("key:11D0000", key.Name);
        Assert.Equal(7, key.Device);
        _api.Raise(255);
        Assert.Equal(2, _api.Reads);
    }

    [Fact]
    public async Task MouseReleaseAndPacketParsing()
    {
        await using var session = Open();
        var next = session.CaptureNextAsync(TimeSpan.FromSeconds(2), DeviceKind.Mouse, false);
        var bytes = new byte[24];
        bytes[5] = 2; // X2 up
        _api.Packet = User32.Decode(DeviceKind.Mouse, 8, bytes);
        _api.Raise(255);
        var mouse = await next;
        Assert.False(mouse.Pressed);
        Assert.Equal(new InputDescriptor(InputKind.MouseButton, 5), mouse.Input);
        Assert.Null(User32.Decode(DeviceKind.Mouse, 8, bytes.AsSpan(0, 10)));
        bytes = new byte[16];
        bytes[0] = 29;
        bytes[2] = 3;
        bytes[6] = 17;
        Assert.Equal(new RawPacket(5, DeviceKind.Keyboard, 3, 29, 17, 0),
            User32.Decode(DeviceKind.Keyboard, 5, bytes));
    }

    [Fact]
    public async Task CancelTimeoutAndDisposeStopCapture()
    {
        using var source = new CancellationTokenSource();
        var session = Open();
        var next = session.CaptureNextAsync(TimeSpan.FromSeconds(10), cancellationToken: source.Token);
        Assert.Throws<InvalidOperationException>(() => { _ = session.RunAsync(Hold); });
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        await Assert.ThrowsAsync<TimeoutException>(() => session.CaptureNextAsync(TimeSpan.FromMilliseconds(10)));
        var final = session.CaptureNextAsync(TimeSpan.FromSeconds(10));
        await session.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => final);
        Assert.False(_api.Listening);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task DeviceAndLayoutChanges()
    {
        var session = Open();
        Assert.True(_api.Listening);
        Assert.Equal(DeviceKind.Hid, session.Devices.Enumerate().Single().Kind);
        var changes = new List<(nint, bool)>();
        session.Devices.DeviceChanged += (handle, arrival) => changes.Add((handle, arrival));
        nint layout = 0;
        session.Layout.Changed += h => layout = h;
        _api.Raise(81, 0, 0x409);
        _api.Raise(254, 1, 7);
        _api.Raise(254, 2, 7);
        await session.DisposeAsync();
        _api.Raise(254, 1, 7);
        Assert.Equal(0x409, layout);
        Assert.Equal(new (nint, bool)[] { (7, true), (7, false) }, changes);
    }

    [Fact]
    public async Task ConflictBlocksRun()
    {
        await using var session = Open();
        _api.Conflict = true;
        Assert.Throws<Win32Exception>(() => { _ = session.RunAsync(Hold); });
        Assert.Empty(_api.Calls);
        Assert.Null(_api.Registered);
    }

    [Fact]
    public async Task EmergencyCancelsAndUnregisters()
    {
        await using var session = Open();
        TaskCompletionSource down = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Result = _ => { down.TrySetResult(); return (1, 0); };
        var execution = session.RunAsync(Hold);
        await down.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(EmergencyHotkey.Default, _api.Registered);
        _api.Raise(0x312, WindowsHotkeyService.Id);
        var result = await execution.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(MacroExecutionState.Cancelled, result.State);
        Assert.Null(_api.Registered);
        Assert.Equal(KeyFlags.Up, _api.Calls.Last().Single().Data.Keyboard.Flags);
    }

    [Fact]
    public async Task PersistentFailureBlocksAnotherRunAndCloseRetries()
    {
        var session = Open();
        _api.Result = n => n is 2 or 3 ? (0u, 5) : (1u, 0);
        var tap = new MacroAction(MacroActionKind.KeyDown, default, default,
            [new(InputKind.VirtualKey, 72)]);
        var result = await session.RunAsync(new("tap", [new("track", [tap])]));
        Assert.Equal(MacroExecutionState.Failed, result.State);
        Assert.IsType<AggregateException>(result.Error);
        Assert.Throws<InvalidOperationException>(() => { _ = session.RunAsync(Hold); });
        await session.DisposeAsync();
        Assert.Equal(4, _api.Calls.Count);
        Assert.Null(_api.Registered);
        Assert.False(_api.Listening);
    }

    [Fact]
    public async Task CloseCancelsRunningMacroAndRemovesCustomHotkey()
    {
        var session = Open();
        var key = new EmergencyHotkey(HotkeyModifiers.Control, 0x79);
        TaskCompletionSource down = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Result = _ => { down.TrySetResult(); return (1, 0); };
        var execution = session.RunAsync(Hold, emergency: key);
        await down.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(key, _api.Registered);
        await session.DisposeAsync();
        Assert.Equal(MacroExecutionState.Cancelled, (await execution).State);
        Assert.Null(_api.Registered);
        Assert.False(_api.Listening);
        Assert.Equal(KeyFlags.Up, _api.Calls.Last().Single().Data.Keyboard.Flags);
    }

    [Fact]
    public void WindowsReadOnlyQueries()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063) || !Environment.UserInteractive) return;
        var api = new User32();
        var layout = new WindowsKeyboardLayoutService(api);
        Assert.NotEqual(0, layout.ActiveLayout);
        var scan = new WindowsInputMapper(api).Physical(new(InputKind.VirtualKey, 0xA3), layout.ActiveLayout);
        Assert.Equal(InputKind.ScanCode, scan.Kind);
        Assert.True(scan.Extended);
        Assert.NotEmpty(layout.DisplayName(scan));
        Assert.DoesNotContain('\0', layout.DisplayName(scan));
        Assert.NotEmpty(api.Monitors());
        Assert.True(api.Desktop.Width > 0);
        Assert.NotNull(api.Devices());
    }
}
