using System.Text.Json;
using System.Text.Json.Nodes;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.Tests.UI;
using KeyAutomatorStudio.Tests.Windows;
using KeyAutomatorStudio.UI.Services;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.Tests;

public sealed class StorageTests : IDisposable, IStoragePaths
{
    private readonly string _folder = Directory.CreateTempSubdirectory("KAS-").FullName;
    public string Root => Path.Combine(_folder, "data");
    private string FileName => Path.Combine(Root, "library.json");
    private readonly JsonStorage _store;
    public StorageTests() => _store = new(this);
    public void Dispose() => Directory.Delete(_folder, true);

    private static MacroDocument Document()
    {
        var vm = new MacroEditorViewModel(MacroSamples.Create()[1]);
        var row = vm.Rows[0];
        vm.Replace(row, row.Action with
        {
            Start = TimeSpan.FromTicks(123),
            Inputs = [
            new InputDescriptor(InputKind.ScanCode,29,true,Modifier.Control){RecordedScanCode=29,RecordedVirtualKey=163}]
        }, 0);
        vm.Category = "Trabajo";
        vm.Tags = "teclado, prueba";
        vm.Favorite = true;
        return vm.Snapshot() with { Execution = new(null, TimeSpan.FromTicks(987)) { CyclePeriod = TimeSpan.FromTicks(600000007) } };
    }

    [Fact]
    public void RoundTripUsesExplicitSchemaAndExactTime()
    {
        var d = Document();
        _store.Save([d]);
        var actual = Assert.Single(_store.Load()!);
        Assert.Equal(d.Id, actual.Id);
        Assert.Equal(d.Execution, actual.Execution);
        Assert.Equal(d.Created, actual.Created);
        Assert.Equal(d.Tags, actual.Tags);
        var action = actual.Definition.Tracks.Single().Actions.Single();
        Assert.Equal(123, action.Start.Ticks);
        Assert.Equal(d.Definition.Tracks[0].Actions[0].Inputs!.Single(), action.Inputs!.Single());
        var text = File.ReadAllText(FileName);
        Assert.Contains("schemaVersion", text);
        Assert.DoesNotContain("handle", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MigrationAndUnknownVersion()
    {
        _store.Save([Document()]);
        var json = JsonNode.Parse(File.ReadAllText(FileName))!;
        json["schemaVersion"] = 1;
        json["data"]![0]!.AsObject().Remove("favorite");
        File.WriteAllText(FileName, json.ToJsonString());
        Assert.False(_store.Load()![0].Favorite);
        json["schemaVersion"] = 42;
        File.WriteAllText(FileName, json.ToJsonString());
        Assert.Throws<NotSupportedException>(() => _store.Load());
        Assert.Throws<NotSupportedException>(() => _store.Save([]));
        Assert.Equal(json.ToJsonString(), File.ReadAllText(FileName));
    }

    [Fact]
    public void DamageRestoresBackupAndQuarantinesOriginal()
    {
        var document = Document();
        _store.Save([document]);
        _store.Save([]);
        File.WriteAllText(FileName, "{!");
        Assert.Equal(document.Id, _store.Load()!.Single().Id);
        Assert.Equal("{!", File.ReadAllText(Directory.GetFiles(Root, "*.damaged-*").Single()));
        Assert.NotNull(_store.Warning);
    }

    [Fact]
    public void UnrecoverableDataIsNeverSilentlyReplaced()
    {
        _store.Save([]);
        File.WriteAllText(FileName, "!");
        Assert.ThrowsAny<JsonException>(() => _store.Save([Document()]));
        Assert.Equal("!", File.ReadAllText(FileName));
    }

    [Fact]
    public void InterruptedReplacementLeavesExistingFileUntouched()
    {
        var d = Document();
        _store.Save([d]);
        File.WriteAllText(FileName + ".interrupted.tmp", "{");
        using (File.Open(FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => _store.Save([]));
        Assert.Equal(d.Id, _store.Load()!.Single().Id);
        Assert.Single(Directory.GetFiles(Root, "*.tmp"));
    }

    [Fact]
    public void RejectsDuplicateIdsOversizeAndExcessActions()
    {
        var d = Document();
        Assert.Throws<InvalidDataException>(() => _store.Save([d, d]));
        var file = Path.Combine(_folder, "large.json");
        using (var f = File.Create(file)) f.SetLength(17 * 1024 * 1024);
        Assert.Throws<InvalidDataException>(() => _store.Import(file));
        var huge = new MacroDefinition("L", [new("T", Enumerable.Repeat(new MacroAction(MacroActionKind.Delay, default, default), 50001).ToArray())]);
        Assert.Throws<InvalidDataException>(() => _store.Save([d with { Definition = huge }]));
    }

    [Fact]
    public void SettingsAreRestored()
    {
        UserSettings expected = new(true, 3, 1, false, "US", 1, 3, false, 9, new(Movement: true, Logical: true), new(-1024, 5, 1024, 800));
        _store.SaveSettings(expected);
        Assert.Equal(expected, _store.LoadSettings());
    }

    [Fact]
    public async Task LibraryNeverSeedsTwiceAndRecoversAppliedEdits()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        using var first = new MainWindowViewModel(session, new(api), new FakeLayouts());
        first.AttachStorage(_store, () => true);
        first.Editor.Name = "Recuperado";
        Assert.True(first.Unsaved);
        Assert.True(await first.FlushAsync(true));
        using var next = new MainWindowViewModel(session, new(api), new FakeLayouts());
        next.AttachStorage(_store, () => true);
        Assert.Equal("Recuperado", next.Editor.Name);
        Assert.Equal(5, next.Library.Count);
        Assert.True(await next.FlushAsync());
        Assert.Null(_store.Load(true));
        foreach (var d in next.Library.ToArray()) next.DeleteMacro(d);
        Assert.True(await next.FlushAsync());
        next.AttachStorage(_store, () => true);
        Assert.Empty(next.Library);
    }

    [Fact]
    public async Task BrokenRecoveryLeavesValidLibraryAvailableForExport()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        using var vm = new MainWindowViewModel(session, new(api), new FakeLayouts());
        var doc = Document();
        _store.Save([doc]);
        var recovery = Path.Combine(Root, "recovery.json");
        File.WriteAllText(recovery, "!");
        Assert.ThrowsAny<JsonException>(() => vm.AttachStorage(_store, () => true));
        Assert.Equal(doc.Id, Assert.Single(vm.Library).Id);
        vm.Editor.Name = "Nueva versión";
        Assert.False(await vm.FlushAsync());
        var file = Path.Combine(_folder, "rescued.json");
        await vm.ExportAsync(file, vm.Editor);
        Assert.Equal("Nueva versión", Assert.Single(_store.Import(file)).Definition.Name);
        Assert.Equal(doc.Definition.Name, Assert.Single(_store.Load()!).Definition.Name);
        Assert.Equal("!", File.ReadAllText(recovery));
    }

    [Fact]
    public async Task ImportResolvesCollisionsWithoutRunningOrKeepingDestination()
    {
        var api = new FakeWindows();
        await using var session = new WindowsInputSession(api, api, api, api);
        using var vm = new MainWindowViewModel(session, new(api), new FakeLayouts());
        vm.AttachStorage(_store, () => true);
        var d = Document();
        var file = Path.Combine(_folder, "export.json");
        _store.Export(file, [d]);
        vm.Target = new(123, 1, "Old");
        await vm.ImportAsync([file], _ => DuplicateChoice.Skip);
        Assert.Null(vm.Target);
        Assert.Equal(6, vm.Library.Count);
        await vm.ImportAsync([file], _ => DuplicateChoice.Copy);
        Assert.Equal(7, vm.Library.DistinctBy(m => m.Id).Count());
        vm.Merge([d with { Category = "Reemplazada" }], _ => DuplicateChoice.Replace);
        Assert.Equal("Reemplazada", vm.Library.Single(m => m.Id == d.Id).Category);
        Assert.Equal(d.Execution.CyclePeriod, vm.Library.Single(m => m.Id == d.Id).Options().CyclePeriod);
        vm.CategoryFilter = "Reemplazada";
        vm.TagFilter = "prueba";
        vm.FavoritesOnly = true;
        Assert.Single(vm.Filtered);
        Assert.Empty(api.Calls);
    }
}
