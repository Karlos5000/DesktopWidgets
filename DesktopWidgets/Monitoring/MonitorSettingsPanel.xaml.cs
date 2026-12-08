using System.Windows.Controls;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Monitoring;

public partial class MonitorSettingsPanel : UserControl
{
    private static MonitorSettings Settings => MonitorSettings.Current;

    public MonitorSettingsPanel()
    {
        InitializeComponent();

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        CurveBox.ItemsSource = new[] { "Balken", "Verlaufskurve (1 Minute)" };
        LayoutBox.SelectedIndex = (int)Settings.Layout;
        LookBox.SelectedIndex = (int)Settings.Look;
        CurveBox.SelectedIndex = Settings.Curves ? 1 : 0;
        GpuBox.IsChecked = Settings.ShowGpu;
        NetworkBox.IsChecked = Settings.ShowNetwork;
        DrivesBox.IsChecked = Settings.ShowDrives;
        ProgramsBox.IsChecked = Settings.ShowPrograms;

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        CurveBox.SelectionChanged += (_, _) => Apply();
        foreach (var box in new[] { GpuBox, NetworkBox, DrivesBox, ProgramsBox })
            box.Click += (_, _) => Apply();
    }

    private void Apply()
    {
        Settings.Layout = (Layout)LayoutBox.SelectedIndex;
        Settings.Look = (Look)LookBox.SelectedIndex;
        Settings.Curves = CurveBox.SelectedIndex == 1;
        Settings.ShowGpu = GpuBox.IsChecked == true;
        Settings.ShowNetwork = NetworkBox.IsChecked == true;
        Settings.ShowDrives = DrivesBox.IsChecked == true;
        Settings.ShowPrograms = ProgramsBox.IsChecked == true;
        Settings.Save();
    }
}
