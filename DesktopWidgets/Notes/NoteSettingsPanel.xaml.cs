using System.Windows.Controls;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Notes;

public partial class NoteSettingsPanel : UserControl
{
    public NoteSettingsPanel()
    {
        InitializeComponent();
        var settings = NoteSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        HeightSlider.Value = settings.Height;
        HeightLabel.Text = $"Höhe: {settings.Height}";

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        HeightSlider.ValueChanged += (_, _) => Apply();
    }

    private void Apply()
    {
        var settings = NoteSettings.Current;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.Height = (int)HeightSlider.Value;
        HeightLabel.Text = $"Höhe: {settings.Height}";
        settings.Save();
    }
}
