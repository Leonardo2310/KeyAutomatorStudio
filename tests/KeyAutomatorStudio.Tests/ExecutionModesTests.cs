using System.Text.Json.Nodes;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.UI;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;
using static KeyAutomatorStudio.Core.MacroActionKind;
using static KeyAutomatorStudio.Core.InputEventKind;

namespace KeyAutomatorStudio.Tests;

public sealed class ExecutionModesTests
{
    private sealed record Paths(string Root) : IStoragePaths;
    private static readonly AutomationTarget Window = new(200, 1, "Prueba");
    private static readonly InputDescriptor Key = new(InputKind.VirtualKey, 72);
    private static readonly InputDescriptor Button = new(InputKind.MouseButton, 1);
    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);
    private static MacroDefinition Plan(params MacroAction[] actions) => new("Prueba",[new("Pista", actions)]);
    private static WindowsInputSession Open(FakeWindows api) => new(api,api,api,api);
    private static async Task Until(Func<bool> predicate)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while(!predicate()) await Task.Delay(10,timeout.Token);
    }

    [Fact]
    public async Task GlobalF15CompletesAcrossChangesOfForeground()
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        api.Result=n=> { api.Foreground=n>2; return (1,0); };
        var result=await session.RunAsync(MacroSamples.Create()[1], new(3)
            { Destination=DestinationMode.Global, CyclePeriod=Ms(70) });
        Assert.Equal(MacroExecutionState.Completed,result.State);
        Assert.Equal(3,result.CompletedCycles);
        Assert.Equal(6,api.Calls.Count);
        Assert.All(api.Calls,events=>Assert.Equal(126,events.Single().Data.Keyboard.Vk));
        Assert.Null(api.Registered);
    }

    [Theory]
    [InlineData(0x0312,0x4B41)]
    [InlineData(0x02B1,7)]
    [InlineData(0x0218,4)]
    public async Task GlobalRetainsEmergencyLockAndSuspendProtection(int message,int reason)
    {
        var api=new FakeWindows { Foreground=false };
        await using var session=Open(api);
        var down=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        api.Result=_=>{down.TrySetResult();return (1,0);};
        var run=session.RunAsync(MacroSamples.Create()[2],new(){Destination=DestinationMode.Global});
        await down.Task.WaitAsync(TimeSpan.FromSeconds(3));
        api.Raise(message,reason);
        Assert.Equal(MacroExecutionState.Cancelled,(await run.WaitAsync(TimeSpan.FromSeconds(3))).State);
        Assert.Equal(KeyFlags.Up,api.Calls.Last().Single().Data.Keyboard.Flags);
        Assert.Null(api.Registered);
    }

    [Fact]
    public async Task DiagnosticCannotUseGlobalMode()
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        Assert.Throws<ArgumentException>(()=>{_=session.RunAsync(MacroSamples.Create()[0],
            new(){Destination=DestinationMode.Global},allow:_=>true);});
        Assert.Empty(api.Calls);
        Assert.Null(api.Registered);
    }

    [Fact]
    public async Task PauseFreezesDeadlinesAndTerminatesHeldInputsOnce()
    {
        var clock=new FakeClock();
        var input=new FakeInputSimulator(clock);
        var log=new ProgressLog();
        var plan=Plan(new(KeyHold,Ms(0),Ms(300),[Key]), new(MouseHold,Ms(0),Ms(280),[Button]),
            new(KeyRepeat,Ms(150),default,[Key]), new(KeyPress,Ms(400),Ms(20),[Key]),
            new(KeyPress,Ms(500),Ms(10),[Key]));
        var result=await new MacroExecutionEngine(input,clock,access:_=>
            clock.Now>=Ms(100) && clock.Now<Ms(2100) ? ExecutionAccess.Pause : ExecutionAccess.Allow)
            .ExecuteAsync(plan,new(){FocusLoss=FocusLossPolicy.Pause},log);
        Assert.Equal(MacroExecutionState.Completed,result.State);
        Assert.Equal([Down,Down,Up,Up,Down,Up,Down,Up],input.Events.Select(e=>e.Kind));
        Assert.Equal([0,0,100,100,2400,2420,2500,2510],input.Times.Select(t=>(int)t.TotalMilliseconds));
        Assert.Equal(Button,input.Events[2].Input);
        Assert.Equal(Key,input.Events[3].Input);
        Assert.Equal(Ms(100),Assert.Single(log.Updates,p=>p.State==MacroExecutionState.Paused).ActiveElapsed);
    }

    [Fact]
    public async Task PauseBetweenPeriodsDoesNotSendOverdueCycles()
    {
        var clock=new FakeClock();
        var input=new FakeInputSimulator(clock);
        var run=new MacroExecutionEngine(input,clock,access:_=>
            clock.Now>=Ms(100) && clock.Now<Ms(3100) ? ExecutionAccess.Pause : ExecutionAccess.Allow);
        await run.ExecuteAsync(MacroSamples.Create()[1],new(3){CyclePeriod=Ms(500)});
        Assert.Equal([Ms(0),Ms(3500),Ms(4000)],input.Times.Where((_,i)=>i%2==0));
    }

    [Fact]
    public async Task SpecificWindowCancelsBeforeFirstDownIfUnfocused()
    {
        var api=new FakeWindows {Foreground=false};
        await using var session=Open(api);
        var result=await session.RunAsync(MacroSamples.Create()[1],destination:Window);
        Assert.Equal(MacroExecutionState.Cancelled,result.State);
        Assert.Empty(api.Calls);
        Assert.Null(api.Registered);
    }

    [Fact]
    public async Task PauseWaitsForWindowAndCanResumeOrStop()
    {
        var api=new FakeWindows {Foreground=false};
        await using var session=Open(api);
        using var vm=new MainWindowViewModel(session,new(api),new FakeLayouts());
        vm.OpenMacro(vm.Library[2]);
        vm.Editor.Countdown="0";
        vm.Editor.FocusPolicyIndex=1;
        vm.Target=Window;
        vm.ReviewExecutionCommand.Execute(null);
        Assert.True(vm.Confirming);
        Assert.Equal(Window,vm.PreviewRun!.Window);
        var run=vm.ExecuteEditorCommand.ExecuteAsync(null);
        await Until(()=>vm.Phase==MacroExecutionState.Paused);
        Assert.Empty(api.Calls);
        Assert.Equal("En pausa",vm.ExecutionLabel);
        Assert.Contains("Ventana específica",vm.ActiveDestination);
        api.Foreground=true;
        await Until(()=>vm.Phase==MacroExecutionState.Running);
        Assert.Single(api.Calls);
        api.Foreground=false;
        await Until(()=>vm.Phase==MacroExecutionState.Paused);
        Assert.Equal(2,api.Calls.Count);
        Assert.Equal(KeyFlags.Up,api.Calls.Last().Single().Data.Keyboard.Flags);
        vm.Stop();
        await run.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(MacroExecutionState.Cancelled,vm.Phase);
        Assert.Null(api.Registered);
        Assert.True(vm.Editor.CanEdit);
    }

    [Fact]
    public async Task ReviewRequiresExplicitConsentAndRejectsStaleOptions()
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        using var vm=new MainWindowViewModel(session,new(api),new FakeLayouts());
        vm.OpenMacro(vm.Library[1]);
        Assert.Equal(DestinationMode.Global,vm.Editor.Options().Destination);
        await vm.ExecuteEditorCommand.ExecuteAsync(null);
        vm.ReviewExecutionCommand.Execute(null);
        Assert.Contains("aplicación activa",vm.PreviewRun!.Warning);
        Assert.Contains("60 s",vm.PreviewRun.Schedule);
        Assert.False(vm.Busy);
        vm.CancelReviewCommand.Execute(null);
        Assert.False(vm.Confirming);
        Assert.False(vm.Editor.Locked);
        vm.ReviewExecutionCommand.Execute(null);
        vm.Editor.Spacing="20";
        await vm.ExecuteEditorCommand.ExecuteAsync(null);
        Assert.False(vm.Busy);
        Assert.Empty(api.Calls);
        Assert.Null(api.Registered);
    }

    [Fact]
    public async Task NavigationKeepsGlobalCycleRunningAndLocksOnlyItsDocument()
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        using var vm=new MainWindowViewModel(session,new(api),new FakeLayouts());
        var active=vm.Library[1];
        vm.OpenMacro(active);
        active.Countdown="0";
        vm.ReviewExecutionCommand.Execute(null);
        var run=vm.ExecuteEditorCommand.ExecuteAsync(null);
        await Until(()=>vm.Phase==MacroExecutionState.Waiting);
        Assert.True(vm.CanNavigate);
        Assert.Contains("Siguiente ciclo",vm.ExecutionTiming);
        Assert.Equal("F15 cada minuto",vm.ActiveName);
        vm.Page=1;
        vm.Page=5;
        vm.Page=0;
        vm.DeleteMacro(active);
        active.Name="Cambiada";
        Assert.Equal("F15 cada minuto",active.Name);
        Assert.Contains(active,vm.Library);
        vm.OpenMacro(vm.Library[0]);
        Assert.False(vm.Editor.Locked);
        Assert.True(active.Locked);
        Assert.True(vm.EditorRunning);
        Assert.NotNull(api.Registered);
        await vm.CaptureCommand.ExecuteAsync("Keyboard");
        Assert.False(session.Devices.Capturing);
        vm.StopCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(vm.Busy);
        Assert.False(active.Locked);
        Assert.Equal(2,api.Calls.Count);
    }

    [Fact]
    public async Task ModesSurviveSaveReloadAndDuplication()
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        using var vm=new MainWindowViewModel(session,new(api),new FakeLayouts());
        var path=Directory.CreateTempSubdirectory();
        try
        {
            var storage=new JsonStorage(new Paths(path.FullName));
            vm.AttachStorage(storage,()=>true);
            vm.Editor.FocusPolicyIndex=1;
            Assert.True(vm.Unsaved);
            vm.DuplicateMacro(vm.Editor);
            Assert.True(await vm.FlushAsync());
            vm.AttachStorage(storage,()=>true);
            Assert.Equal(FocusLossPolicy.Pause,vm.Editor.Options().FocusLoss);
            Assert.Equal(FocusLossPolicy.Pause,vm.Library.Last().Options().FocusLoss);
            Assert.Equal(DestinationMode.Global,vm.Library[1].Options().Destination);
            Assert.Null(vm.Target);
            Assert.False(vm.Busy);
            Assert.Empty(api.Calls);
        }
        finally { path.Delete(true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MigrationRecognizesOnlyUnmodifiedF15(int version)
    {
        var api=new FakeWindows();
        await using var session=Open(api);
        using var vm=new MainWindowViewModel(session,new(api),new FakeLayouts());
        var path=Directory.CreateTempSubdirectory();
        try
        {
            var storage=new JsonStorage(new Paths(path.FullName));
            vm.Editor.Name="F15 cada minuto";
            vm.AttachStorage(storage,()=>true);
            var filename=Path.Combine(path.FullName,"library.json");
            var json=JsonNode.Parse(File.ReadAllText(filename))!;
            json["schemaVersion"]=version;
            foreach(var doc in json["data"]!.AsArray())
            {
                var config=doc!["execution"]!.AsObject();
                config.Remove("destination");
                config.Remove("focusLoss");
                if(version==1) doc.AsObject().Remove("favorite");
            }
            File.WriteAllText(filename,json.ToJsonString());
            var docs=storage.Load()!;
            Assert.Equal(DestinationMode.Global,docs[1].Execution.Destination);
            Assert.All(docs.Where((_,i)=>i!=1),doc=>
            {
                Assert.Equal(DestinationMode.SpecificWindow,doc.Execution.Destination);
                Assert.Equal(FocusLossPolicy.Cancel,doc.Execution.FocusLoss);
            });
        }
        finally { path.Delete(true); }
    }
}
