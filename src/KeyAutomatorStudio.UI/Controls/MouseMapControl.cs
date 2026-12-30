using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace KeyAutomatorStudio.UI.Controls;

public sealed class MouseMapControl : InputMap
{
    protected override void DrawMap()
    {
        Surface.Children.Clear();
        if (Board == null) return;
        Surface.Width = 200;
        Surface.Height = 318;
        void Part(int index, string path, string text)
        {
            var geometry = Geometry.Parse(path);
            string? axis = index switch { 5 => "vertical", 6 => "horizontal", _ => null };
            Place(new MapButton(Board, axis == null ? Board.Mouse[index] : null, geometry, text, axis)
                { Width=200, Height=318 },0,0);
        }
        Place(new Path
        {
            Data = Geometry.Parse("M100,4 C44,4 22,45 22,98 L22,193 C22,254 55,278 100,278 C145,278 178,254 178,193 L178,98 C178,45 156,4 100,4Z"),
            Fill = (Brush)FindResource("Shadow"), Stroke = (Brush)FindResource("Rim"), StrokeThickness = 2
        },0,0);
        Place(new Path
        {
            Data = Geometry.Parse("M28,119 H172 V196 C172,250 139,271 100,271 C61,271 28,250 28,196Z"),
            Fill = (Brush)FindResource("Cap"), Stroke = (Brush)FindResource("Rim")
        },0,0);
        Part(0, "M28,111 V92 Q28,17 96,10 V38 Q82,40 82,54 V92 Q82,103 96,106 V111Z", "L");
        Part(1, "M172,111 V92 Q172,17 104,10 V38 Q118,40 118,54 V92 Q118,103 104,106 V111Z", "R");
        Part(2, "M88,55 Q88,44 100,44 Q112,44 112,55 V88 Q112,100 100,100 Q88,100 88,88Z", "≡");
        Part(3, "M7,165 H34 V201 H7 Q3,201 3,197 V169 Q3,165 7,165Z", "X1");
        Part(4, "M7,123 H34 V159 H7 Q3,159 3,155 V127 Q3,123 7,123Z", "X2");
        Part(5, "M41,285 H94 V314 H41Z", "↕");
        Part(6, "M106,285 H159 V314 H106Z", "↔");
        Place(new Path { Data = Geometry.Parse("M88,220 L100,207 112,220 M88,230 L100,217 112,230"),
            Stroke = new SolidColorBrush(Color.FromRgb(112,165,249)), StrokeThickness = 3 },0,0);
    }
}
