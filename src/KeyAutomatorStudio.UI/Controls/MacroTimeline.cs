using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KeyAutomatorStudio.UI.ViewModels;

namespace KeyAutomatorStudio.UI.Controls;

public sealed class MacroTimeline : FrameworkElement
{
    private const double Header = 112, Lane = 62;
    private readonly List<(ActionRow Row,Rect Box)> _blocks = [];
    private readonly Dictionary<ActionRow,double> _labels = [];
    private ScrollViewer? _viewport;
    private readonly List<(string Name,double Y)> _tracks = [];
    private MacroEditorViewModel? Model => DataContext as MacroEditorViewModel;
    private double _scale, _grid;
    private ActionRow? _drag;
    private bool _resize;
    private double _origin;
    private TimeSpan _value;
    private static readonly Typeface Font = new("Segoe UI");

    public MacroTimeline()
    {
        Loaded += (_,_) =>
        {
            for (DependencyObject? parent = VisualTreeHelper.GetParent(this); parent != null; parent = VisualTreeHelper.GetParent(parent))
                if (parent is ScrollViewer viewer)
                {
                    _viewport = viewer;
                    viewer.ScrollChanged += Scrolled;
                    break;
                }
        };
        Unloaded += (_,_) =>
        {
            if (_viewport != null) _viewport.ScrollChanged -= Scrolled;
            _viewport = null;
        };
        DataContextChanged += (_,e) =>
        {
            if (e.OldValue is MacroEditorViewModel old) PropertyChangedEventManager.RemoveHandler(old,Changed,"");
            if (Model != null) PropertyChangedEventManager.AddHandler(Model,Changed,"");
            LayoutBlocks();
        };
        IsEnabledChanged += (_,_) => { if (!IsEnabled) ReleaseMouseCapture(); };
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e) => InvalidateVisual();

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "Rows" or "Zoom") LayoutBlocks();
        if (e.PropertyName is "Selected" or "Position" or "Rows" or "Zoom") InvalidateVisual();
    }

    private void LayoutBlocks()
    {
        if (Model is not { } vm) return;
        _blocks.Clear();
        _labels.Clear();
        _tracks.Clear();
        _scale = Math.Min(vm.Zoom, 250000 / Math.Max(1,vm.Length.TotalSeconds));
        _grid = Math.Pow(10,Math.Ceiling(Math.Log10(45/_scale)));
        double y = 38;
        for (int track=0;track<vm.Tracks.Length;track++)
        {
            _tracks.Add((vm.Tracks[track],y));
            var ends = new PriorityQueue<int,double>();
            var free = new PriorityQueue<int,int>();
            var last = new List<(ActionRow Row, double Right)>();
            foreach (var row in vm.Rows.Where(r=>r.Track == track))
            {
                var x = Header + row.Action.Start.TotalSeconds*_scale;
                var width = Math.Max(18,row.Action.Duration.TotalSeconds*_scale);
                while (ends.TryPeek(out var available, out var right) && right+3 <= x)
                {
                    ends.Dequeue();
                    free.Enqueue(available,available);
                }
                if (free.TryDequeue(out var lane,out _))
                {
                    var previous = last[lane];
                    _labels[previous.Row] = Math.Min(55,x-previous.Right-5);
                    last[lane] = (row,x+width);
                }
                else
                {
                    lane = last.Count;
                    last.Add((row,x+width));
                }
                ends.Enqueue(lane,x+width);
                _blocks.Add((row,new Rect(x,y+lane*Lane+10,width,Lane-20)));
            }
            y += Math.Max(1,last.Count)*Lane;
        }
        Width = Header + Math.Max(540,vm.Length.TotalSeconds*_scale+140);
        Height = y+12;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Model is not { } vm) return;
        Brush Color(string key) => (Brush)FindResource(key);
        void Text(string text,double x,double y,double width,string color="Ink")
        {
            var line = new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                Font,12,Color(color),VisualTreeHelper.GetDpi(this).PixelsPerDip)
                { MaxTextWidth=Math.Max(1,width), MaxLineCount=1, Trimming=TextTrimming.CharacterEllipsis };
            dc.DrawText(line,new Point(x,y));
        }
        dc.DrawRectangle(Color("Well"),null,new Rect(RenderSize));
        var guide = new Pen(Color("Line"),1);
        var visible = _viewport is { ViewportWidth: > 0, ViewportHeight: > 0 } v
            ? new Rect(v.HorizontalOffset,v.VerticalOffset,v.ViewportWidth,v.ViewportHeight)
            : new Rect(RenderSize);
        visible.Inflate(80,Lane);
        for (int i=0; i*_grid*_scale < Width-Header; i++)
        {
            double x = Header+i*_grid*_scale;
            if (x < visible.Left - _grid*_scale || x > visible.Right) continue;
            dc.DrawLine(guide,new(x,32),new(x,Height));
            Text($"{i*_grid:0.###} s",x+3,7,_scale*_grid-3,"Muted");
        }
        foreach (var (name,y) in _tracks)
        {
            dc.DrawLine(guide,new(0,y),new(Width,y));
            Text(name,10,y+21,Header-16);
        }
        foreach (var (row,box) in _blocks)
        {
            var r = box;
            if (row == _drag)
            {
                if (_resize) r.Width=Math.Max(18,_value.TotalSeconds*_scale);
                else r.X=Header+_value.TotalSeconds*_scale;
            }
            if (!visible.IntersectsWith(r)) continue;
            bool active = row == vm.Selected || row.Marked;
            var accent = Color(row.Playing ? "Good" : "Accent");
            dc.DrawRoundedRectangle(Color(active || row.Playing ? "Tint" : "Field"),
                new Pen(active || row.Playing ? accent : Color("Line"),active ? 2:1),r,6,6);
            dc.DrawRoundedRectangle(accent,null,new Rect(r.X+2,r.Y+4,3,r.Height-8),2,2);
            if (r.Width > 42) Text(row.Label,r.X+9,r.Y+12,r.Width-17);
            else if (_labels.GetValueOrDefault(row,55) is var space && space > 5)
                Text(row.Label,r.Right+4,r.Y+12,space,"Muted");
            if (MacroEditorViewModel.IsTimed(row.Action.Kind))
                dc.DrawLine(new Pen(accent,1.5),new(r.Right-5,r.Y+13),new(r.Right-5,r.Bottom-13));
        }
        if (vm.Position >= 0)
        {
            double x = Header+vm.Position*_scale;
            dc.DrawLine(new Pen(Color("Good"),2),new(x,0),new(x,Height));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Model is not { } vm) return;
        var point = e.GetPosition(this);
        var (row,box) = _blocks.FirstOrDefault(b=>b.Box.Contains(point));
        if (row == null) return;
        Focus();
        vm.Select(row);
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { row.Marked=!row.Marked; InvalidateVisual(); return; }
        _drag = row;
        _origin = point.X;
        _resize = point.X >= box.Right-7 && MacroEditorViewModel.IsTimed(row.Action.Kind);
        _value = _resize ? row.Action.Duration : row.Action.Start;
        CaptureMouse();
        e.Handled=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p=e.GetPosition(this);
        if (_drag == null)
        {
            var (row,r) = _blocks.FirstOrDefault(b=>b.Box.Contains(p));
            Cursor = row == null ? Cursors.Arrow : p.X>=r.Right-7 && MacroEditorViewModel.IsTimed(row.Action.Kind)
                ? Cursors.SizeWE : Cursors.SizeAll;
            ToolTip = row == null ? null : $"{row.Label} · {row.Start} · {row.Duration}";
            return;
        }
        if (Math.Abs(p.X - _origin) < SystemParameters.MinimumHorizontalDragDistance)
        {
            _value = _resize ? _drag.Action.Duration : _drag.Action.Start;
            InvalidateVisual();
            return;
        }
        double seconds = (_resize ? _drag.Action.Duration : _drag.Action.Start).TotalSeconds+(p.X-_origin)/_scale;
        if (Model!.Snap) seconds = Math.Round(seconds*10)/10;
        _value = TimeSpan.FromSeconds(Math.Clamp(seconds,0,TimeSpan.MaxValue.TotalSeconds-1));
        Model.Notice = $"{(_resize ? "Duración" : "Inicio")} · {_value.TotalSeconds:0.###} s";
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag is not { } row) return;
        ReleaseMouseCapture();
        var action = _resize ? row.Action with {Duration=_value} : row.Action with {Start=_value};
        if (action != row.Action && action.Start <= TimeSpan.MaxValue-action.Duration)
            Model!.Replace(row,action,row.Track);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _drag=null;
        InvalidateVisual();
    }
}
