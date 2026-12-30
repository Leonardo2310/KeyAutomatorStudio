using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyAutomatorStudio.Infrastructure.Windows;

namespace KeyAutomatorStudio.UI.Controls;

public sealed class DesktopMap : Viewbox
{
    public DesktopMap()
    {
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not MonitorInfo[] { Length: > 0 } screens) return;
            int x = screens.Min(m => m.Bounds.X), y = screens.Min(m => m.Bounds.Y);
            var canvas = new Canvas { Width = screens.Max(m => m.Bounds.X+m.Bounds.Width)-x,
                Height = screens.Max(m => m.Bounds.Y+m.Bounds.Height)-y };
            for (int i = 0; i < screens.Length; i++)
            {
                var r = screens[i].Bounds;
                var box = new Border { Width=r.Width, Height=r.Height, BorderThickness=new Thickness(16),
                    Child=new TextBlock { Text=(i+1).ToString(), FontSize=r.Height*.4, HorizontalAlignment=HorizontalAlignment.Center }};
                box.SetResourceReference(Border.BackgroundProperty,"Tint");
                box.SetResourceReference(Border.BorderBrushProperty,"Accent");
                Canvas.SetLeft(box, r.X-x);
                Canvas.SetTop(box, r.Y-y);
                canvas.Children.Add(box);
            }
            Child=canvas;
        };
    }
}
