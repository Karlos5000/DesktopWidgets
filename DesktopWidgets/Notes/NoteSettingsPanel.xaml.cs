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
        LayoutBox.ItemsSource = new[] { "Horizontal", L.T("Vertikal", "Vertical") };
        LookBox.ItemsSource = new[] { L.T("Moderne Karten", "Modern cards"), L.T("LCD-Station", "LCD station"), L.T("Glas", "Glass") };
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        HeightSlider.Value = settings.Height;
        HeightLabel.Text = L.T($"Höhe: {settings.Height}", $"Height: {settings.Height}");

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
        HeightLabel.Text = L.T($"Höhe: {settings.Height}", $"Height: {settings.Height}");
        settings.Save();
    }
}
