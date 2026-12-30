using System.Windows;

namespace KeyAutomatorStudio.UI;

public partial class MainWindow : Window
{
    public MainWindow() : this(new Infrastructure.Storage.LocalPaths()) { }

    public MainWindow(Core.IStoragePaths paths, Infrastructure.Storage.LocalLog? log = null)
    {
        _paths = paths;
        _log = log ?? new(paths);
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }
}
