using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Storage;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed partial class MacroEditorViewModel
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public DateTimeOffset Created { get; private set; } = DateTimeOffset.UtcNow;
    private DateTimeOffset _modified = DateTimeOffset.UtcNow;
    public DateTimeOffset Modified { get => _modified; internal set => SetProperty(ref _modified, value); }
    [ObservableProperty] private string description = "";
    [ObservableProperty] private string category = "";
    [ObservableProperty] private string tags = "";
    [ObservableProperty] private bool favorite;
    [ObservableProperty] private bool unsaved;
    public bool DraftPending => _dirty;

    public MacroDocument Snapshot() => new(Id, Description, Category, Tags.Split(',', StringSplitOptions.RemoveEmptyEntries |
        StringSplitOptions.TrimEntries), Favorite, Created, Modified, Definition, Options());

    internal void RestoreDocument(MacroDocument d)
    {
        Id = d.Id;
        Description = d.Description;
        Category = d.Category;
        Tags = string.Join(", ", d.Tags);
        Favorite = d.Favorite;
        Created = d.Created;
        Modified = d.Modified;
        var config = d.Execution;
        DestinationIndex = (int)config.Destination;
        FocusPolicyIndex = (int)config.FocusLoss;
        Countdown = EditorTime.Format(config.Countdown, 1);
        Interval = config.CyclePeriod.HasValue ? 1 : 0;
        Spacing = EditorTime.Format(config.CyclePeriod ?? config.BetweenCycles, 1);
        Cycles = (config.Cycles ?? 1).ToString();
        Repeat = config.Cycles == null ? 2 : config.Cycles == 1 && Interval == 0 && config.BetweenCycles == default ? 0 : 1;
        Unsaved = false;
    }
}

public enum DuplicateChoice { Copy, Replace, Skip }

public partial class MainWindowViewModel
{
    private IMacroRepository? _repository;
    private bool _writable;
    private bool _loading;
    private int _changes, _saved, _checkpoint;
    private readonly SemaphoreSlim _writer = new(1, 1);
    public bool Unsaved => _saved != _changes;
    [ObservableProperty] private bool autosave = true;
    [ObservableProperty] private int defaultCountdown = 5;
    [ObservableProperty] private string query = "";
    [ObservableProperty] private string categoryFilter = "";
    [ObservableProperty] private string tagFilter = "";
    [ObservableProperty] private bool favoritesOnly;
    [ObservableProperty] private int sort;
    public string[] Sorts { get; } = ["Modificación", "Creación", "Nombre"];
    public IEnumerable<MacroEditorViewModel> Filtered
    {
        get
        {
            var list = Library.Where(m => (!FavoritesOnly || m.Favorite) &&
                m.Name.Contains(Query, StringComparison.CurrentCultureIgnoreCase) &&
                m.Category.Contains(CategoryFilter, StringComparison.CurrentCultureIgnoreCase) &&
                m.Tags.Contains(TagFilter, StringComparison.CurrentCultureIgnoreCase));
            return Sort switch
            {
                1 => list.OrderByDescending(m => m.Created),
                2 => list.OrderBy(m => m.Name),
                _ => list.OrderByDescending(m => m.Modified)
            };
        }
    }
    private void RefreshList() => OnPropertyChanged(nameof(Filtered));
    partial void OnQueryChanged(string value) => RefreshList();
    partial void OnSortChanged(int value) => RefreshList();
    partial void OnTagFilterChanged(string value) => RefreshList();
    partial void OnCategoryFilterChanged(string value) => RefreshList();
    partial void OnFavoritesOnlyChanged(bool value) => RefreshList();

    private void WatchLibrary()
    {
        foreach (var d in Library) d.PropertyChanged += DocumentChanged;
        Library.CollectionChanged += (_, e) =>
        {
            if (e.OldItems != null) foreach (MacroEditorViewModel d in e.OldItems) d.PropertyChanged -= DocumentChanged;
            if (e.NewItems != null) foreach (MacroEditorViewModel d in e.NewItems)
            {
                d.PropertyChanged += DocumentChanged;
                d.Unsaved = true;
            }
            Changed();
            if (!_loading) RefreshList();
        };
    }

    private void Changed()
    {
        _changes++;
        OnPropertyChanged(nameof(Unsaved));
    }

    private void DocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not MacroEditorViewModel doc || e.PropertyName is not ("Definition" or "Description" or
            "Category" or "Tags" or "Favorite" or "Cycles" or "Repeat" or "Interval" or "Spacing" or "Countdown"
            or nameof(MacroEditorViewModel.DestinationIndex) or nameof(MacroEditorViewModel.FocusPolicyIndex))) return;
        doc.Modified = DateTimeOffset.UtcNow;
        doc.Unsaved = true;
        Changed();
        if (e.PropertyName == "Favorite" && FavoritesOnly || e.PropertyName == "Category" && CategoryFilter.Length > 0 ||
            e.PropertyName == "Tags" && TagFilter.Length > 0 || e.PropertyName == "Definition" && (Query.Length > 0 || Sort == 2))
            RefreshList();
    }

    private MacroEditorViewModel LoadDocument(MacroDocument d)
    {
        var vm = new MacroEditorViewModel(d.Definition, new SessionCompiler(_session));
        vm.RestoreDocument(d);
        return vm;
    }

    public void AttachStorage(IMacroRepository repository, Func<bool> recover, bool writable=true)
    {
        _repository = repository;
        _writable = false;
        var documents = repository.Load();
        MacroDocument[]? draft;
        try { draft = repository.Load(true); }
        catch when (documents != null)
        {
            // Keep the valid library accessible for export, protecting both files.
            ReplaceLibrary(documents);
            MarkSaved();
            throw;
        }
        bool recovered = draft != null && recover();
        if (recovered) documents = draft;
        else if (draft != null && writable) repository.ClearRecovery();
        if (documents != null) ReplaceLibrary(documents);
        else if (writable) repository.Save(Library.Select(d => d.Snapshot()).ToArray());
        _writable = writable;
        if (!recovered) MarkSaved();
        else Changed();
    }

    private void ReplaceLibrary(MacroDocument[] documents)
    {
        var loaded = documents.Select(LoadDocument).ToArray();
        _loading = true;
        try
        {
            foreach (var doc in Library.ToArray()) Library.Remove(doc);
            foreach (var doc in loaded) Library.Add(doc);
            Editor = Library.FirstOrDefault() ?? new MacroEditorViewModel(MacroSamples.Empty("Sin título"));
        }
        finally { _loading = false; RefreshList(); }
    }

    private void MarkSaved()
    {
        _checkpoint = _saved = _changes;
        foreach (var doc in Library) doc.Unsaved = false;
        OnPropertyChanged(nameof(Unsaved));
    }

    public async Task DiscardRecoveryAsync()
    {
        await _writer.WaitAsync();
        try { _repository?.ClearRecovery(); }
        finally { _writer.Release(); }
    }

    public async Task<bool> FlushAsync(bool recovery = false)
    {
        if (_repository == null || !_writable) { Fail("Almacenamiento no disponible. Exporta tus cambios."); return false; }
        await _writer.WaitAsync();
        try
        {
            int version = _changes;
            if (recovery && version == _checkpoint) return true;
            var docs = Library.Select(d => d.Snapshot()).ToArray();
            await Task.Run(() =>
            {
                _repository.Save(docs, recovery);
                if (!recovery) _repository.ClearRecovery();
            });
            _checkpoint = version;
            if (!recovery && version == _changes)
            {
                MarkSaved();
                Error = false;
                Status = "Biblioteca guardada";
            }
            return true;
        }
        catch (Exception e) { StorageFailure("No se guardó la biblioteca · " + e.Message); return false; }
        finally { _writer.Release(); }
    }

    [RelayCommand] private async Task SaveAsync() => await FlushAsync();

    public async Task ImportAsync(string[] files, Func<MacroDocument, DuplicateChoice> decide)
    {
        if (Busy || _repository == null) return;
        Busy = true;
        try
        {
            var incoming = await Task.Run(() =>
            {
                if (files.Length > 100 || files.Sum(f => new System.IO.FileInfo(f).Length) > 16 * 1024 * 1024)
                    throw new ArgumentException("Máximo de 100 archivos y 16 MiB por importación.");
                return files.SelectMany(f => _repository.Import(f)).ToArray();
            });
            var batch = new Dictionary<Guid, MacroDocument>();
            foreach (var d in incoming)
            {
                if (batch.TryAdd(d.Id, d)) continue;
                var choice = decide(d);
                if (choice == DuplicateChoice.Replace) batch[d.Id] = d;
                if (choice == DuplicateChoice.Copy)
                {
                    var copy = d with { Id = Guid.NewGuid() };
                    batch.Add(copy.Id, copy);
                }
            }
            Merge(batch.Values.ToArray(), decide);
            Error = false;
        }
        catch (Exception e) { StorageFailure("Error al importar · " + e.Message); }
        finally { Busy = false; }
    }

    public async Task ExportAsync(string file, MacroEditorViewModel? document)
    {
        if (Busy || _repository == null) return;
        Busy = true;
        try
        {
            var docs = document == null ? Library.Select(m => m.Snapshot()).ToArray() : [document.Snapshot()];
            await Task.Run(() => _repository.Export(file, docs));
            Status = "Exportación completada";
            Error = false;
        }
        catch (Exception e) { StorageFailure("Error al exportar · " + e.Message); }
        finally { Busy = false; }
    }

    public void Merge(MacroDocument[] incoming, Func<MacroDocument, DuplicateChoice> decide)
    {
        JsonStorage.Validate(incoming);
        var updates = new List<(MacroEditorViewModel? Old, MacroEditorViewModel New)>();
        foreach (var d in incoming)
        {
            var existing = Library.FirstOrDefault(m => m.Id == d.Id);
            var next = d;
            if (existing != null)
            {
                var choice = decide(d);
                if (choice == DuplicateChoice.Skip) continue;
                if (choice == DuplicateChoice.Copy)
                {
                    next = d with { Id = Guid.NewGuid(), Definition = d.Definition with { Name = d.Definition.Name + " · copia" } };
                    existing = null;
                }
            }
            updates.Add((existing, LoadDocument(next)));
        }
        var result = Library.Where(m => updates.All(p => p.Old != m)).Concat(updates.Select(p => p.New)).Select(m => m.Snapshot()).ToArray();
        JsonStorage.Validate(result);
        foreach (var (old, doc) in updates)
        {
            if (old == null) Library.Add(doc);
            else
            {
                Library[Library.IndexOf(old)] = doc;
                if (Editor == old) Editor = doc;
            }
        }
        Target = null;
        Status = $"Importadas {updates.Count} macros";
    }

    public UserSettings Settings(WindowPlacement? window) => new(Light, Board.Profile, Board.Shape, Board.Automatic,
        Board.Automatic ? null : Board.Layout?.Name.Split(" · ")[0], Chord, Function, Autosave, DefaultCountdown, Recorder.Options(), window,
        MinimizeToTray, CloseToTray, TrayNoticeSeen);

    public void ApplySettings(UserSettings s)
    {
        Light = s.Light;
        Board.Profile = s.Profile;
        Board.Shape = s.Shape;
        Board.Automatic = s.Automatic;
        if (!s.Automatic) Board.Layout = Board.Layouts.FirstOrDefault(l => l.Name.Split(" · ")[0] == s.Layout) ?? Board.Layout;
        Chord = s.Chord;
        Function = s.Function;
        Autosave = s.Autosave;
        MinimizeToTray = s.MinimizeToTray;
        CloseToTray = s.CloseToTray;
        TrayNoticeSeen = s.TrayNoticeSeen;
        DefaultCountdown = s.DefaultCountdown;
        Recorder.Configure(s.Recorder ?? new());
    }
}
