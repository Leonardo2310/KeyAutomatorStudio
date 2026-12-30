using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;
using static KeyAutomatorStudio.Core.InputEventKind;

namespace KeyAutomatorStudio.Tests;

public class RecordingTests
{
    private static readonly InputDescriptor Key = new(InputKind.ScanCode, 35);
    private static readonly InputDescriptor Button = new(InputKind.MouseButton, 1);
    private static readonly AutomationTarget Target = new(200, 1, "Test");
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    private sealed class Clock : TimeProvider
    {
        public long Time { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Time;
    }

    [Fact]
    public void PauseSubtractsIdleTimeAndCancelClearsEvents()
    {
        Clock clock = new();
        var buffer = new RecordingBuffer(clock);
        buffer.Start();
        buffer.Append(new(default, Down, Key));
        clock.Time = 50;
        buffer.Pause();
        buffer.Append(new(default, Down, Button));
        clock.Time = 3050;
        buffer.Start();
        clock.Time = 3150;
        buffer.Append(new(default, Up, Key));
        buffer.Stop();
        Assert.Equal(2, buffer.Events.Count);
        Assert.Equal(Ms(150), buffer.Elapsed);
        Assert.Equal(Ms(150), buffer.Events[1].Offset);
        buffer.Cancel();
        Assert.Empty(buffer.Events);
    }

    [Fact]
    public async Task RepeatKeepsOriginalDownAndSingleRelease()
    {
        var result = RecordingConverter.Convert([new(default,Down,Key),new(Ms(300),Down,Key),
            new(Ms(600),Up,Key)], Ms(620), 0);
        var clock = new FakeClock();
        var simulator = new FakeInputSimulator(clock);
        await new MacroExecutionEngine(simulator, clock).ExecuteAsync(result.Definition);
        Assert.Equal([Down, Repeat, Up], simulator.Events.Select(x => x.Kind));
        Assert.Equal([Ms(0), Ms(300), Ms(600)], simulator.Times);
        Assert.Equal(MacroActionKind.KeyHold, result.Definition.Tracks[0].Actions[0].Kind);
        Assert.Throws<ArgumentException>(() => new MacroCompiler().Validate(new("r", [new("r",[
            new(MacroActionKind.KeyRepeat,default,default,[Key])])])));
    }

    [Fact]
    public void SimultaneousTracksAndUnfinishedInputs()
    {
        var result = RecordingConverter.Convert([new(default,Up,Key),new(Ms(2),Down,Button),
            new(Ms(3),Down,Key),new(Ms(500),Up,Key)], Ms(800), 0);
        Assert.Equal(1, result.Incomplete);
        Assert.Equal(1, result.Ignored);
        Assert.Equal(2, result.Definition.Tracks.Count);
        var plan = new MacroCompiler().Compile(result.Definition);
        Assert.Equal([Down, Down, Up, Up], plan.Events.Select(e => e.Kind));
        Assert.Equal(Ms(800), plan.Duration);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SamplingPreservesFirstLastAndDrag(bool absolute)
    {
        InputEvent Point(int x) => new(Ms(x), Move, null, x, 0) { Absolute = absolute };
        InputEvent[] events = [Point(1), Point(2), Point(3), new(Ms(4), Down, Button), Point(5), Point(6), Point(7), new(Ms(8), Up, Button)];
        var result = RecordingConverter.Convert(events, Ms(9), 2);
        var moves = result.Definition.Tracks.Single(t => t.Name == "Movimiento").Actions;
        Assert.Equal([1, absolute ? 3 : 5, 5, 6, 7], moves.Select(a => a.DeltaX));
        Assert.Equal(6, RecordingConverter.Convert(events, Ms(9), 0).Definition.Tracks.Last().Actions.Count);
    }

    [Fact]
    public void SamplingRetainsAbsoluteTurns()
    {
        InputEvent Point(int t, int x) => new(Ms(t), Move, null, x, 20) { Absolute = true };
        var result = RecordingConverter.Convert([Point(1, 0), Point(2, 10), Point(3, 5), Point(4, 1)], Ms(5), 2);
        Assert.Equal([0, 10, 1], result.Definition.Tracks.Single().Actions.Select(a => a.DeltaX));
    }

    [Fact]
    public async Task LogicalRecordingPairsByScanEvenWhenLayoutChanges()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        var buffer = session.PrepareRecording(Target, new(Logical: true));
        session.StartSegment();
        api.Packet = new(7, DeviceKind.Keyboard, 0, 21, 89, 0);
        api.Raise(255, 1);
        api.Packet = new(7, DeviceKind.Keyboard, 1, 21, 90, 0);
        api.Raise(255, 1);
        session.EndRecording(false);
        var result = RecordingConverter.Convert(buffer.Events, buffer.Elapsed, 0);
        Assert.Equal(0, result.Ignored + result.Incomplete);
        var plan = new MacroCompiler().Compile(result.Definition);
        Assert.Equal([Down, Up], plan.Events.Select(e => e.Kind));
        Assert.All(plan.Events, e => Assert.True(e.Input is { Kind: InputKind.VirtualKey, Code: 89, RecordedScanCode: 21 }));
    }

    [Fact]
    public async Task RawPacketsAreScopedAndOwnMarkerIsIgnored()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        var buffer = session.PrepareRecording(Target, new(Movement: true, Absolute: false));
        Assert.False(api.Sink);
        session.StartSegment();
        Assert.True(api.Sink);
        api.Packet = new(7, DeviceKind.Keyboard, 2, 29, 17, INPUT.Marker);
        api.Raise(255, 1);
        Assert.Empty(buffer.Events);
        api.Packet = new(7, DeviceKind.Keyboard, 2, 29, 17, 0);
        api.Raise(255, 1);
        Assert.Equal(163, buffer.Events.Single().Input!.RecordedVirtualKey);
        Assert.Equal(29, buffer.Events.Single().Input!.RecordedScanCode);
        api.Packet = new(8, DeviceKind.Mouse, 0x504, 0, 0, 0, 4, -2, 120);
        api.Raise(255, 1);
        Assert.Equal([Down, Move, Down, Down, Scroll], buffer.Events.Select(e => e.Kind));
        Assert.Equal(120, buffer.Events.Last().DeltaY);
        api.Password = true;
        api.Raise(255, 1);
        Assert.False(api.Sink);
        Assert.Equal(RecorderState.Paused, buffer.State);
        Assert.Equal(5, buffer.Events.Count);
        api.Password = false;
        session.StartSegment();
        api.Foreground = false;
        Assert.False(session.CheckRecording());
        Assert.False(api.Sink);
        session.EndRecording(true);
        Assert.Empty(buffer.Events);
    }

    [Fact]
    public async Task ReservationExcludesPlaybackAndCaptureAndReleasesOnClose()
    {
        var api = new FakeWindows();
        var session = new WindowsInputSession(api, api, api, api);
        var buffer = session.PrepareRecording(Target, new());
        Assert.Throws<InvalidOperationException>(() => { _ = session.RunAsync(MacroSamples.Create()[0]); });
        Assert.Throws<InvalidOperationException>(() => { _ = session.CaptureNextAsync(Ms(50)); });
        session.StartSegment();
        await session.DisposeAsync();
        Assert.False(api.Listening);
        Assert.False(api.Sink);
        Assert.Equal(RecorderState.Cancelled, buffer.State);
    }

    [Fact]
    public async Task RecorderPreviewAndConversionAreExplicit()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        MacroDefinition? opened = null;
        var vm = new RecorderViewModel(session, d => opened = d) { Countdown = 0, Target = Target, Keyboard = false };
        await vm.StartAsync();
        api.Packet = new(7, DeviceKind.Keyboard, 0, 35, 72, 0);
        api.Raise(255, 1);
        vm.Tick();
        Assert.Equal(0, vm.Count);
        api.Packet = new(8, DeviceKind.Mouse, 0x800, 0, 0, 0, Wheel: -120);
        for (int i = 0; i < 60; i++) api.Raise(255, 1);
        vm.Tick();
        Assert.Equal(40, vm.Preview.Length);
        vm.Pause();
        Assert.True(vm.Paused);
        await vm.StartAsync(true);
        vm.Stop();
        await vm.ConvertCommand.ExecuteAsync(null);
        Assert.Null(opened);
        vm.OpenCommand.Execute(null);
        Assert.Equal(60, opened!.Tracks.Single().Actions.Count);
        Assert.Empty(api.Calls);
        Assert.False(api.Sink);
    }

    [Fact]
    public async Task SensitiveTargetAndCountdownNeverEnableInput()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        Assert.Throws<ArgumentException>(() => session.PrepareRecording(Target with { Title = "Password" }, new()));
        var vm = new RecorderViewModel(session, _ => { }) { Target = Target, Countdown = 5 };
        var wait = vm.StartAsync();
        Assert.False(api.Sink);
        vm.Cancel();
        await wait;
        Assert.False(vm.Active);
        Assert.False(api.Sink);
    }
}

