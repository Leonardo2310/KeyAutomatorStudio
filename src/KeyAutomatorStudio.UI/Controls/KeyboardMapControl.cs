using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KeyAutomatorStudio.Core;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Controls;

public abstract class InputMap : Viewbox
{
    protected readonly Canvas Surface = new();
    protected KeyboardViewModel? Board => DataContext as KeyboardViewModel;
    protected InputMap()
    {
        Child = Surface;
        Stretch = Stretch.Uniform;
        DataContextChanged += (_,e) =>
        {
            if (e.OldValue is KeyboardViewModel old) PropertyChangedEventManager.RemoveHandler(old, Changed, "");
            if (Board != null) PropertyChangedEventManager.AddHandler(Board, Changed, "");
            DrawMap();
        };
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(KeyboardViewModel.Keys)) DrawMap();
        if (e.PropertyName is nameof(KeyboardViewModel.Selected) or nameof(KeyboardViewModel.Wheel))
            foreach (var key in Surface.Children.OfType<MapButton>()) key.InvalidateVisual();
    }

    protected abstract void DrawMap();
    protected void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Surface.Children.Add(element);
    }
}

public sealed class KeyboardMapControl : InputMap
{
    public const double Unit = 56;
    protected override void DrawMap()
    {
        Surface.Children.Clear();
        if (Board?.Keys.Length is not > 0) return;
        Surface.Width = Board.Keys.Max(k => k.Slot.X+k.Slot.Width)*Unit;
        Surface.Height = Board.Keys.Max(k => k.Slot.Y+k.Slot.Height)*Unit;
        MaxWidth = Surface.Width * 1.45;
        MinWidth = Surface.Width * .66;
        foreach (var key in Board.Keys)
        {
            var slot = key.Slot;
            Place(new MapButton(Board, key)
            {
                Width = slot.Width*Unit-6, Height = slot.Height*Unit-6
            }, slot.X*Unit+3, slot.Y*Unit+3);
        }
    }
}

internal sealed class MapButton : Button
{
    private readonly KeyboardViewModel _board;
    private readonly KeyItem? _key;
    private readonly string? _axis;
    private readonly Geometry? _outline;
    private readonly string? _symbol;
    private static readonly Typeface Typeface = new(new FontFamily("Segoe UI"), FontStyles.Normal,
        FontWeights.SemiBold, FontStretches.Normal);
    private static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static readonly Brush Blue = Brush("#266AD7"), Edge = Brush("#77B6FF"),
        Hover = Brush("#424E61"), Letter = Brush("#F3F6FC"), Hint = Brush("#B5C3D6");

    public MapButton(KeyboardViewModel board, KeyItem? key, Geometry? outline = null, string? symbol = null,
        string? axis = null)
    {
        _board = board;
        _key = key;
        _outline = outline;
        _symbol = symbol;
        Template = new ControlTemplate(typeof(Button));
        Style = null;
        Cursor = System.Windows.Input.Cursors.Hand;
        _axis = axis;
        Command = key == null ? board.SelectWheelCommand : board.SelectCommand;
        CommandParameter = (object?)key ?? axis;
        ToolTip = key?.Hint ?? $"Rueda {axis}";
        AutomationProperties.SetName(this, key?.Name ?? $"Rueda {axis}");
        IsMouseDirectlyOverChanged += (_,_) => InvalidateVisual();
        IsKeyboardFocusedChanged += (_,_) => InvalidateVisual();
        IsEnabledChanged += (_,_) => InvalidateVisual();
        if (key?.Slot.IsoEnter == true)
            _outline = Geometry.Parse("M6,0 H72 Q78,0 78,6 V98 Q78,104 72,104 H20 Q14,104 14,98 V50 H6 Q0,50 0,44 V6 Q0,0 6,0Z");
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        _outline != null && !_outline.FillContains(hit.HitPoint) ? null : new PointHitTestResult(this,hit.HitPoint);

    protected override void OnRender(DrawingContext dc)
    {
        bool active = _key == null ? _board.Wheel == _axis : _board.Selected == _key;
        bool hover = IsMouseOver || IsKeyboardFocused;
        var outline = _outline ?? new RectangleGeometry(new Rect(.5,.5,ActualWidth-1,ActualHeight-3),6,6);
        if (!IsEnabled) dc.PushOpacity(.55);
        dc.PushTransform(new TranslateTransform(0,2));
        dc.DrawGeometry((Brush)FindResource("Shadow"), null, outline);
        dc.Pop();
        if (IsPressed) dc.PushTransform(new TranslateTransform(0,1.5));
        dc.DrawGeometry(active ? Blue : hover ? Hover : (Brush)FindResource("Cap"),
            new Pen(active || IsKeyboardFocused ? Edge : (Brush)FindResource("Rim"), active ? 2 : 1), outline);
        var bounds = outline.Bounds;
        double cx = bounds.X+bounds.Width/2 + (_key?.Slot.IsoEnter == true ? 6 : 0);
        double cy = bounds.Y+bounds.Height/2;
        void Write(string text, double size, double x, double y, Brush color)
        {
            var line = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Typeface, size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(line, new Point(x-line.Width/2, y-line.Height/2));
        }
        var face = _symbol ?? _key?.Face ?? "";
        if (face == " " || _key?.Slot.Id == new InputDescriptor(InputKind.ScanCode,57))
            dc.DrawRoundedRectangle(Hint, null, new Rect(cx-24,cy+10,48,2),1,1);
        else if (_key is { Secondary.Length: > 0 })
        {
            Write(_key.Secondary, 12, cx, cy-10, active ? Letter : Hint);
            Write(face, 17, cx, cy+8, Letter);
        }
        else Write(face, face.Length > 1 || _key?.Slot.Height < .8 ? 13 : 17, cx, cy, Letter);
        if (IsPressed) dc.Pop();
        if (!IsEnabled) dc.Pop();
    }
}
