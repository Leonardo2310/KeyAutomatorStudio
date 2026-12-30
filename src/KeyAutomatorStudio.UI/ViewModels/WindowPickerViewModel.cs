using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed record WindowChoice(AutomationTarget Target, ImageSource? Icon);

public sealed partial class WindowPickerViewModel(WindowsInputSession session) : ObservableObject
{
    private WindowChoice[] _windows = [];
    internal const string MissingWindow = "La ventana ya no está disponible. Selecciona otra.";
    private CancellationTokenSource? _pending;
    private readonly SemaphoreSlim _gate = new(1);
    private bool _active;
    public Task Pending { get; private set; } = Task.CompletedTask;
    public event Action? SelectionLost;

    [ObservableProperty] private bool isOpen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private bool isLoading;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Filtered)), NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private string query = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Current))]
    private AutomationTarget? selected;
    [ObservableProperty] private string notice = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private string loadError = "";

    public WindowChoice? Current => Selected is { } target
        ? _windows.FirstOrDefault(w => w.Target.SameIdentity(target)) ?? new(target, null) : null;
    public WindowChoice[] Filtered => string.IsNullOrWhiteSpace(Query) ? _windows :
        _windows.Where(w => w.Target.Label.Contains(Query.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
    public bool IsEmpty => _windows.Length == 0;
    public string EmptyMessage => IsLoading ? "Actualizando ventanas…" :
        LoadError.Length != 0 ? LoadError :
        _windows.Length == 0 ? "No hay ventanas disponibles." :
        Filtered.Length == 0 ? "Sin resultados para esta búsqueda." : "";

    partial void OnSelectedChanged(AutomationTarget? value) => Notice = "";
    partial void OnIsOpenChanged(bool value)
    {
        Query = "";
        if (value) Refresh();
    }

    internal void SetActive(bool value)
    {
        if (_active == value) return;
        _active = value;
        if (value) Refresh();
        else
        {
            IsOpen = false;
            _pending?.Cancel();
            IsLoading = false;
        }
    }

    [RelayCommand]
    public void Refresh() => Schedule(false);
    internal void WindowsChanged() => Schedule(true);

    private void Schedule(bool debounce)
    {
        if (!_active) return;
        _pending?.Cancel();
        _pending = new();
        Pending = LoadAsync(_pending, debounce);
    }

    private async Task LoadAsync(CancellationTokenSource request, bool debounce)
    {
        var token = request.Token;
        try
        {
            if (debounce) await Task.Delay(TimeSpan.FromMilliseconds(220), token);
            IsLoading = true;
            LoadError = "";
            await _gate.WaitAsync(token);
            WindowChoice[] snapshot;
            try
            {
                var previous = _windows;
                snapshot = await Task.Run(() => ReadWindows(previous, token), token);
            }
            finally { _gate.Release(); }
            token.ThrowIfCancellationRequested();
            _windows = snapshot;
            if (Selected is { } selectedTarget)
            {
                if (snapshot.FirstOrDefault(w => selectedTarget.SameIdentity(w.Target)) is { } current)
                    Selected = current.Target;
                else Invalidate();
            }
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(Filtered));
            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Win32Exception)
        {
            if (!token.IsCancellationRequested) LoadError = "No se pudo actualizar. Vuelve a intentarlo.";
        }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
                IsLoading = false;
            }
            request.Dispose();
        }
    }

    private WindowChoice[] ReadWindows(WindowChoice[] previous, CancellationToken token)
    {
        var result = new List<WindowChoice>();
        foreach (var target in session.AvailableWindows())
        {
            token.ThrowIfCancellationRequested();
            var prior = previous.FirstOrDefault(w => target.SameIdentity(w.Target));
            result.Add(new(target, prior != null ? prior.Icon : CopyIcon(target)));
        }
        return result.OrderBy(w => w.Target.ApplicationName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(w => w.Target.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static ImageSource? CopyIcon(AutomationTarget target)
    {
        try
        {
            return target.ReadIcon(handle =>
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(24, 24));
                image.Freeze();
                return image;
            });
        }
        catch (Exception ex) when (ex is ArgumentException or COMException or Win32Exception or InvalidOperationException)
        {
            return null; // The application can close while the icon is being copied.
        }
    }

    [RelayCommand]
    private void Select(WindowChoice choice)
    {
        if (!_windows.Contains(choice) || !session.IsAvailable(choice.Target))
        {
            Refresh();
            Notice = "Esa ventana ya no está disponible. Elige otra.";
            return;
        }
        Selected = choice.Target;
        Notice = "";
        IsOpen = false;
    }

    internal bool ValidateSelection()
    {
        if (Selected == null) return false;
        if (session.IsAvailable(Selected)) return true;
        Invalidate();
        Refresh();
        return false;
    }

    private void Invalidate()
    {
        Selected = null;
        Notice = MissingWindow;
        SelectionLost?.Invoke();
    }
}
