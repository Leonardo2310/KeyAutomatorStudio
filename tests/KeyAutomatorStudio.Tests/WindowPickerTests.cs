using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.UI;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests;

public sealed class WindowPickerTests : IAsyncDisposable
{
    private static readonly AutomationTarget First = new(200, 1, "Informe") { ApplicationName = "Editor", ProcessStart = 15 };
    private static readonly AutomationTarget Second = new(201, 2, "Informe") { ApplicationName = "Notas" };
    private readonly FakeWindows _api = new() { Windows = [First, Second] };
    private readonly WindowsInputSession _session;
    private readonly MainWindowViewModel _vm;
    private WindowPickerViewModel Picker => _vm.WindowPicker;

    public WindowPickerTests()
    {
        _session = new(_api, _api, _api, _api);
        _vm = new(_session, new(_api), new FakeLayouts());
    }

    public async ValueTask DisposeAsync()
    {
        _vm.Dispose();
        await _session.DisposeAsync();
    }

    [Fact]
    public async Task SpecificLoadsAutomaticallyAndGlobalStopsWatching()
    {
        _vm.OpenMacro(_vm.Library[1]);
        _vm.RefreshWindows();
        Assert.Equal(0, _api.Enumerations);
        _vm.Editor.DestinationIndex = (int)DestinationMode.SpecificWindow;
        await Picker.Pending;
        Assert.Equal(2, Picker.Filtered.Length);
        Assert.Null(_vm.Target);
        Picker.IsOpen = true;
        await Picker.Pending;
        _vm.Editor.DestinationIndex = (int)DestinationMode.Global;
        _api.Raise(FakeWindows.ShellMessage, 1);
        _vm.RefreshWindows();
        await Picker.Pending;
        Assert.False(Picker.IsOpen);
        Assert.Equal(2, _api.Enumerations);
    }

    [Fact]
    public async Task OpeningFocusAndManualRefreshPreserveIdentityAcrossTitleChanges()
    {
        _vm.Page = 2;
        await Picker.Pending;
        Picker.SelectCommand.Execute(Picker.Filtered.Single(x => x.Target == First));
        _api.Windows = [Second, First with { Title = "Revisión" }];
        Picker.IsOpen = true;
        await Picker.Pending;
        Assert.Equal("Revisión", _vm.Target?.Title);
        Picker.Query = "NOTAS";
        Assert.Equal(Second, Assert.Single(Picker.Filtered).Target);
        Picker.Query = "revi";
        Assert.Equal(_vm.Target, Assert.Single(Picker.Filtered).Target);
        Picker.Query = "ausente";
        Assert.Empty(Picker.Filtered);
        Assert.Contains("Sin resultados", Picker.EmptyMessage);
        Assert.Equal(2, _api.Enumerations);
        _vm.RefreshWindows();
        await Picker.Pending;
        Picker.RefreshCommand.Execute(null);
        await Picker.Pending;
        Assert.Equal(4, _api.Enumerations);
        Assert.True(First.SameIdentity(_vm.Target!));
        Assert.DoesNotContain("0x", _vm.Target!.Label);
    }

    [Fact]
    public async Task ShellBurstCoalescesAndDisappearanceCancelsConfirmationWithoutReplacement()
    {
        _vm.Page = 2;
        await Picker.Pending;
        _vm.Target = First;
        _vm.ReviewExecutionCommand.Execute(null);
        Assert.True(_vm.Confirming);
        _api.Windows = [Second];
        _api.Raise(FakeWindows.ShellMessage, 2, First.Handle);
        _api.Raise(FakeWindows.ShellMessage, 1, Second.Handle);
        _api.Raise(FakeWindows.ShellMessage, 2, 123);
        await Picker.Pending;
        Assert.Equal(2, _api.Enumerations);
        Assert.Null(_vm.Target);
        Assert.False(_vm.Confirming);
        Assert.False(_vm.Editor.Locked);
        Assert.Contains("Selecciona otra", Picker.Notice);
        Assert.Single(Picker.Filtered);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task ReusedHandleIsRejectedEvenAfterReview()
    {
        _vm.Page = 2;
        await Picker.Pending;
        _vm.Target = First;
        _vm.ReviewExecutionCommand.Execute(null);
        Assert.True(_vm.Confirming);
        _api.Windows = [First with { ProcessStart = 16 }];
        await _vm.ExecuteEditorCommand.ExecuteAsync(null);
        await Picker.Pending;
        Assert.Null(_vm.Target);
        Assert.False(_vm.Confirming);
        Assert.Throws<InvalidOperationException>(() => { _ = _session.RunAsync(MacroSamples.Create()[0], destination: First); });
        Assert.Throws<InvalidOperationException>(() => _session.PrepareRecording(First, new()));
        Assert.Null(_api.Registered);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task RecorderIsIndependentAndReportsNoWindows()
    {
        _vm.Target = Second;
        _vm.Page = 3;
        var recorder = _vm.Recorder.WindowPicker;
        await recorder.Pending;
        recorder.SelectCommand.Execute(recorder.Filtered.Single(x => x.Target == First));
        Assert.Equal(First, _vm.Recorder.Target);
        _api.Windows = [];
        _vm.RefreshWindows();
        await recorder.Pending;
        Assert.Null(_vm.Recorder.Target);
        Assert.Equal(Second, _vm.Target);
        Assert.Contains("No hay ventanas", recorder.EmptyMessage);
        Assert.NotEmpty(recorder.Notice);
    }

    [Fact]
    public async Task SwitchingToGlobalDiscardsPendingChange()
    {
        _vm.Page = 2;
        await Picker.Pending;
        _vm.Target = First;
        _api.Windows = [First with { ProcessId = 42 }];
        _api.Raise(FakeWindows.ShellMessage, 2, First.Handle);
        _vm.Editor.DestinationIndex = (int)DestinationMode.Global;
        await Picker.Pending;
        Assert.Equal(1, _api.Enumerations);
        _vm.Editor.DestinationIndex = (int)DestinationMode.SpecificWindow;
        await Picker.Pending;
        Assert.Null(_vm.Target);
        Assert.NotEmpty(Picker.Notice);
    }
}
