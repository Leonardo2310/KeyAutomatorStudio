using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.Infrastructure.Windows;
using KeyAutomatorStudio.UI.Services;

namespace KeyAutomatorStudio.UI.ViewModels;

public sealed record KeyItem(KeySlot Slot, string Face, string Secondary, KeyLegend Legend)
{
    public string Name => Slot.Id == new InputDescriptor(InputKind.ScanCode, 57) ? "Espacio" :
        string.IsNullOrWhiteSpace(Face) ? $"Scan {Slot.Id.Code:X2}" : Face;
    public string Hint => $"{Name}   ·   {Slot.Id.Kind} 0x{Slot.Id.Code:X2}" +
        (Slot.Id.Extended ? " · E0" : "") + (Legend.Dead ? " · Tecla muerta" : "") +
        (Legend.Shift.Length > 0 ? $"   Shift: {Legend.Shift}" : "") +
        (Legend.AltGr.Length > 0 ? $"   Alt Gr: {Legend.AltGr}" : "");
}

public partial class KeyboardViewModel : ObservableObject, IDisposable
{
    private readonly IKeyboardLayouts _service;
    public CapturedInput? LastCapture { get; private set; }
    private bool _showCapture;
    public CapturedInput? DisplayedCapture => _showCapture ? LastCapture : null;
    public string[] Profiles { get; } = ["Portátil", "Completo", "TKL", "75%", "65%", "60%", "Numérico"];
    public string[] Shapes { get; } = ["ANSI", "ISO"];
    [ObservableProperty] private int profile;
    [ObservableProperty] private int shape;
    [ObservableProperty] private bool automatic = true;
    [ObservableProperty] private KeyboardLayout[] layouts = [];
    [ObservableProperty] private KeyboardLayout? layout;
    [ObservableProperty] private KeyItem[] keys = [];
    [ObservableProperty] private KeyItem[] extras = [];
    [ObservableProperty] private KeyItem[] media = [];
    [ObservableProperty] private KeyItem? selected;
    [ObservableProperty] private string details = "Selecciona una tecla o un botón para ver sus códigos.";
    [ObservableProperty] private bool expanded;
    [ObservableProperty] private bool showMedia;
    [ObservableProperty] private string? wheel;
    public KeyItem[] Mouse { get; } = new[] { "Izquierdo", "Derecho", "Central", "X1", "X2" }
        .Select((s,i) => new KeyItem(new(new(InputKind.MouseButton,i+1), s, 0, 0), s, "", new(null,"","",""))).ToArray();

    public KeyboardViewModel(IKeyboardLayouts service)
    {
        _service = service;
        service.Changed += OnWindowsChanged;
        Refresh();
    }

    public void Refresh() => OnWindowsChanged(_service.ActiveLayout);
    private void OnWindowsChanged(nint handle)
    {
        var previous = Layout;
        var list = _service.Installed();
        if (!list.Any(x => x.Handle == handle)) list = [..list, new(handle, $"HKL {handle:X}")];
        var target = Automatic ? handle : previous?.Handle ?? handle;
        if (!Layouts.SequenceEqual(list)) Layouts = list;
        Layout = Layouts.FirstOrDefault(x => x.Handle == target) ?? Layouts.First(x => x.Handle == handle);
    }

    partial void OnAutomaticChanged(bool value) { if (value) Refresh(); }
    partial void OnLayoutChanged(KeyboardLayout? value) { if (value != null) Rebuild(); }
    partial void OnProfileChanged(int value) => Rebuild();
    partial void OnShapeChanged(int value) => Rebuild();

    private IEnumerable<KeyItem> All => Keys.Concat(Extras).Concat(Media).Concat(Mouse);

    private void Rebuild()
    {
        if (Layout == null || Profile < 0) return;
        var slots = KeyboardGeometry.Build((KeyboardProfile)Profile, Shape == 1);
        KeyItem Make(KeySlot slot)
        {
            var legend = _service.Legend(slot.Id, Layout.Handle);
            if (slot.Face != "") return new(slot, slot.Face, "", legend);
            var face = legend.Normal;
            var shift = legend.Shift;
            if (face.Length == 1 && char.IsLetter(face[0]) && string.Equals(face, shift, StringComparison.OrdinalIgnoreCase))
            {
                face = shift;
                shift = "";
            }
            return new(slot, face, string.Join("  ", new[]{shift, legend.AltGr}.Where(x => x != "")), legend);
        }
        var generated = slots.Select(Make).ToArray();
        if (generated.Any(item => item.Legend.AltGr.Length > 0))
        {
            int rightAlt = Array.FindIndex(generated, k => k.Slot.Id is { Modifier:Modifier.Alt, Extended:true });
            if (rightAlt >= 0) generated[rightAlt] = generated[rightAlt] with { Face = "Alt Gr" };
        }
        Keys = generated;
        Extras = KeyboardGeometry.Extras(slots).Select(Make).ToArray();
        Media = KeyboardGeometry.Media.Select(Make).ToArray();
        if (_showCapture && LastCapture != null) Accept(LastCapture);
        else if (Selected != null) Select(All.FirstOrDefault(k => k.Slot.Id == Selected.Slot.Id) ?? Selected);
    }

    [RelayCommand]
    private void SelectWheel(string axis)
    {
        _showCapture = false;
        Selected = null;
        Wheel = axis;
        Details = $"Rueda {axis}   ·   Desplazamiento";
    }

    [RelayCommand]
    public void Select(KeyItem item)
    {
        Wheel = null;
        _showCapture = false;
        Selected = item;
        var id = item.Slot.Id;
        Details = id.Kind == InputKind.MouseButton ? $"{item.Name}   ·   Botón {id.Code}"
            : Describe(item.Name, id with { Extended = id.Extended || item.Legend.Extended },
                item.Legend.Vk, id.Kind == InputKind.ScanCode ? id.Code : item.Legend.Scan);
    }

    public void Accept(CapturedInput input)
    {
        Wheel = null;
        LastCapture = input;
        _showCapture = true;
        OnPropertyChanged(nameof(LastCapture));
        var id = input.Input;
        Selected = All.FirstOrDefault(k => k.Slot.Id.Kind == id.Kind && k.Slot.Id.Code == id.Code &&
            k.Slot.Id.Extended == id.Extended) ?? All.FirstOrDefault(k => k.Slot.Id.Kind == InputKind.VirtualKey &&
            k.Slot.Id.Code == input.VirtualKey);
        if (Selected == null && id.Kind == InputKind.VirtualKey)
            Selected = All.FirstOrDefault(k => k.Slot.Id.Kind == InputKind.ScanCode &&
                k.Legend.Vk == input.VirtualKey && k.Slot.Id.Extended == id.Extended);
        if (Selected != null && Extras.Contains(Selected)) Expanded = true;
        if (Selected != null && Media.Contains(Selected)) ShowMedia = true;
        Details = Describe(input.Name, id, input.VirtualKey, input.ScanCode) + $"   ·   Dispositivo 0x{input.Device:X}" +
            (Selected == null ? "   ·   Fuera del mapa" : "");
    }

    private static string Describe(string name, InputDescriptor id, int? vk, int? scan)
    {
        static string Code(int? code) => code.HasValue ? $"0x{code:X2}" : "—";
        return $"{name}   ·   {id.Kind}   ·   VK {Code(vk)}   ·   Scan {Code(scan)}" +
            $"   ·   E0 {(id.Extended ? "sí" : "no")}" + (id.Modifier == Modifier.None ? "" : $"   ·   {id.Modifier}");
    }

    public void Dispose() => _service.Changed -= OnWindowsChanged;
}
