using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.Tests.UI;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests;

public sealed class PeriodAndTargetTests
{
    [Fact]
    public async Task F15UsesAbsoluteStartPeriodsEvenWithSimulatorLatency()
    {
        var clock = new FakeClock();
        var input = new FakeInputSimulator(clock) { OnSend = _=>clock.Advance(TimeSpan.FromMilliseconds(4)) };
        var log = new ProgressLog();
        var options = new MacroExecutionOptions(4) { CyclePeriod = TimeSpan.FromMinutes(1) };
        var result = await new MacroExecutionEngine(input,clock).ExecuteAsync(MacroSamples.Create()[1],options,log);
        Assert.Equal(4,result.CompletedCycles);
        Assert.Equal(new double[]{0,60,120,180},input.Times.Where((_,i)=>i%2==0).Select(t=>t.TotalSeconds));
        Assert.All(input.Events,e=>Assert.Equal(126,e.Input!.Code));
        Assert.Equal(MacroExecutionState.Completed,log.Updates.Last().State);
    }

    [Fact]
    public async Task ConflictingOrShortPeriodsFailBeforeFirstDown()
    {
        var clock = new FakeClock();
        var input = new FakeInputSimulator(clock);
        var engine = new MacroExecutionEngine(input,clock);
        var sample = MacroSamples.Create()[2];
        await Assert.ThrowsAsync<ArgumentException>(()=>engine.ExecuteAsync(sample,
            new(2){ CyclePeriod=TimeSpan.FromSeconds(4) }));
        await Assert.ThrowsAsync<ArgumentException>(()=>engine.ExecuteAsync(sample,
            new(2, BetweenCycles:TimeSpan.FromSeconds(1)){ CyclePeriod=TimeSpan.FromSeconds(6) }));
        Assert.Empty(input.Events);
    }

    [Fact]
    public async Task LosingForegroundDuringHoldCancelsAndReleases()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api,api,api,api);
        TaskCompletionSource down = new(TaskCreationOptions.RunContinuationsAsynchronously);
        api.Result = _=> { down.TrySetResult(); return (1,0); };
        var plan = MacroSamples.Create()[2];
        var run = session.RunAsync(plan,destination:new(200,1,"Test"));
        await down.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Throws<InvalidOperationException>(()=> { _ = session.RunAsync(plan); });
        api.Foreground = false;
        var result = await run.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(MacroExecutionState.Cancelled,result.State);
        Assert.Equal(2,api.Calls.Count);
        Assert.Equal(KeyFlags.Up,api.Calls[1].Single().Data.Keyboard.Flags);
        Assert.Null(api.Registered);
    }

    private sealed class Consent(bool confirm) : IEditorConsent
    {
        public bool Confirm(string name, string target, TimeSpan delay, string stop) => confirm;
    }

    [Fact]
    public async Task EditorGuardsConsentValidityTargetAndHotkey()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api,api,api,api);
        using var vm = new MainWindowViewModel(session,new(api),new FakeLayouts());
        vm.Editor.Countdown = "0";
        await vm.ExecuteEditorCommand.ExecuteAsync(new Consent(true));
        vm.Target = new(200,1,"Example");
        await vm.ExecuteEditorCommand.ExecuteAsync(new Consent(false));
        api.Conflict = true;
        await vm.ExecuteEditorCommand.ExecuteAsync(new Consent(true));
        Assert.Contains("F11",vm.Status);
        api.Conflict = false;
        vm.Editor.StartText = "-3";
        await vm.ExecuteEditorCommand.ExecuteAsync(new Consent(true));
        Assert.False(vm.Busy);
        Assert.Empty(api.Calls);
    }
}
