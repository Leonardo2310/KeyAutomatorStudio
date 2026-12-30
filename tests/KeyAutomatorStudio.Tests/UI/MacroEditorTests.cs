using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests.UI;

public sealed class MacroEditorTests
{
    private static MacroEditorViewModel Example(int index = 0) => new(MacroSamples.Create()[index]);

    [Fact]
    public void SequenceAndTimelineAreProjectionsOfOneDefinition()
    {
        var vm = Example();
        var original = vm.Definition;
        Assert.Equal(new double[]{0,1,3,7,9}, vm.Rows.Select(r=>r.Action.Start.TotalSeconds));
        vm.Timeline = true;
        Assert.Same(original,vm.Definition);
        vm.Select(vm.Rows[1]);
        vm.TimeMode = 2;
        Assert.Equal("920",vm.StartText);
        vm.TimeMode = 1;
        Assert.Equal("1000",vm.StartText);
        vm.Unit = 1;
        vm.StartText = "1,25";
        Assert.False(vm.Valid);
        vm.Apply("apply");
        vm.Timeline = false;
        Assert.Equal(1.25,vm.Rows[1].Action.Start.TotalSeconds);
        Assert.Same(vm.Definition.Tracks[0].Actions[1],vm.Rows[1].Action);
        Assert.True(vm.Valid);
    }

    [Theory]
    [InlineData("500",0,0.5)]
    [InlineData("1.75",1,1.75)]
    [InlineData("2",2,120)]
    [InlineData("0.5",3,1800)]
    public void TimeUnits(string value,int unit,double seconds)
    {
        var span = EditorTime.Parse(value,unit);
        Assert.Equal(TimeSpan.FromSeconds(seconds),span);
        Assert.Equal(span,EditorTime.Parse(EditorTime.Format(span,unit),unit));
    }

    [Fact]
    public void BadDraftDoesNotMutateOrExecute()
    {
        var vm = Example();
        var previous = vm.Definition;
        vm.DurationText = "-1";
        vm.Apply("apply");
        Assert.False(vm.Valid);
        Assert.Same(previous,vm.Definition);
        Assert.NotEmpty(vm.Notice);
        vm.Select(vm.Rows[0]);
        Assert.True(vm.Valid);
    }

    [Fact]
    public void RippleMoveUndoRedoAndInsert()
    {
        var vm = Example();
        vm.Ripple = true;
        vm.DurationText = "180";
        vm.Apply("apply");
        Assert.Equal(1.1,vm.Rows[1].Action.Start.TotalSeconds);
        vm.Move("down");
        Assert.Equal("O",vm.Rows[0].Label);
        Assert.Equal("H",vm.Rows[1].Label);
        vm.Undo();
        Assert.Equal("H",vm.Rows[0].Label);
        vm.Redo();
        Assert.Equal("O",vm.Rows[0].Label);
        vm.Select(vm.Rows[0]);
        vm.Kind = MacroActionKind.Delay;
        vm.DurationText = "250";
        vm.Apply("insert");
        Assert.Equal(6,vm.Rows.Length);
        Assert.Equal(0.25,vm.Rows[1].Action.Start.TotalSeconds);
    }

    [Fact]
    public void TimelineEditMaintainsCompatibleOverlapAndProgress()
    {
        var vm = Example(4);
        var row = vm.Rows[1];
        vm.Replace(row,row.Action with { Start=TimeSpan.FromSeconds(.5), Duration=TimeSpan.FromSeconds(2) },1);
        vm.Timeline = true;
        vm.Timeline = false;
        Assert.True(vm.Valid);
        Assert.True(vm.Rows[1].Overlap);
        Assert.Equal(.5,vm.Rows[1].Action.Start.TotalSeconds);
        vm.Seek(1);
        Assert.Equal(2,vm.Rows.Count(r=>r.Playing));
        vm.Seek(-1);
        Assert.DoesNotContain(vm.Rows,r=>r.Playing);
    }

    [Fact]
    public void CopyPastePreservesTracksAndIntervals()
    {
        var vm = Example(4);
        vm.Rows[0].Marked = vm.Rows[1].Marked = true;
        vm.Copy();
        vm.Paste();
        Assert.Equal(6,vm.Rows.Length);
        Assert.Equal(0,vm.Rows[4].Track);
        Assert.Equal(1,vm.Rows[5].Track);
        Assert.Equal(TimeSpan.FromSeconds(1),vm.Rows[5].Action.Start-vm.Rows[4].Action.Start);
        vm.Rows[4].Marked = vm.Rows[5].Marked = true;
        vm.Delete();
        Assert.Equal(4,vm.Rows.Length);
        vm.Duplicate();
        Assert.Equal(5,vm.Rows.Length);
    }

    [Fact]
    public void DuplicateTrackExposesConflictAndCanBeRepaired()
    {
        var vm = Example(2);
        vm.TrackOperation("copy");
        Assert.Equal(2,vm.Tracks.Length);
        Assert.False(vm.Valid);
        Assert.Contains("Conflicto",vm.Validation);
        vm.StartText="5000";
        vm.Apply("apply");
        Assert.True(vm.Valid);
        vm.TrackOperation("delete");
        Assert.Single(vm.Tracks);
        vm.TrackOperation("add");
        vm.TrackName = "Ratón";
        vm.TrackOperation("rename");
        Assert.Equal("Ratón",vm.Tracks[1]);
    }

    [Fact]
    public void CapturedAndVirtualKeysRetainTheirIdentity()
    {
        var service = new FakeLayouts();
        using var board = new KeyboardViewModel(service);
        var vm = new MacroEditorViewModel(MacroSamples.Empty("Nueva"));
        board.Select(board.Keys.Single(k=>k.Slot.Id.Code==39));
        vm.Identification = 1;
        vm.UseInput(board);
        vm.Apply("apply");
        vm.NewAction();
        board.Accept(new(new(InputKind.ScanCode,29,true,Modifier.Control),163,29,"Ctrl",DeviceKind.Keyboard,7,true));
        vm.Identification = 0;
        vm.UseInput(board);
        vm.Apply("apply");
        service.Change(2);
        Assert.Equal(new InputDescriptor(InputKind.VirtualKey,186),vm.Rows[0].Action.Inputs!.Single());
        Assert.Equal(new InputDescriptor(InputKind.ScanCode,29,true,Modifier.Control),vm.Rows[1].Action.Inputs!.Single());
    }

    [Fact]
    public void MouseCoordinatesWheelAndButton()
    {
        using var board = new KeyboardViewModel(new FakeLayouts());
        var vm = new MacroEditorViewModel(MacroSamples.Empty("Mouse"));
        vm.Kind=MacroActionKind.MouseMove;
        vm.Absolute=true;
        vm.X="-124";
        vm.Y="7";
        vm.Apply("apply");
        Assert.True(vm.Rows[0].Action.Absolute);
        vm.NewAction();
        board.SelectWheelCommand.Execute("horizontal");
        vm.UseInput(board);
        vm.Apply("apply");
        Assert.Equal(120,vm.Rows[1].Action.DeltaX);
        vm.NewAction();
        board.Select(board.Mouse[4]);
        vm.UseInput(board);
        vm.Apply("apply");
        Assert.Equal(5,vm.Rows[2].Action.Inputs!.Single().Code);
        Assert.True(vm.Valid);
    }

    [Fact]
    public async Task LibraryOperationsAreIndependentAndNeverSendInputs()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api,api,api,api);
        using var vm = new MainWindowViewModel(session,new(api),new FakeLayouts());
        Assert.Equal(5,vm.Library.Count);
        Assert.All(vm.Library,macro=>Assert.True(macro.Valid,macro.Validation));
        vm.CreateMacro();
        vm.Editor.Name = "Nueva";
        Assert.Equal(2,vm.Page);
        vm.OpenMacro(vm.Library[0]);
        vm.DuplicateMacro(vm.Editor);
        var copy = vm.Library.Last();
        copy.Delete();
        Assert.Equal(5,vm.Editor.Rows.Length);
        vm.DeleteMacro(copy);
        Assert.Equal("Nueva",vm.Library.Last().Name);
        Assert.Empty(api.Calls);
    }
}
