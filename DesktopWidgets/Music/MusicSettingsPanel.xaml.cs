using System.Windows.Controls;
using System.Windows.Input;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Music;

public partial class MusicSettingsPanel : UserControl
{
    public MusicSettingsPanel()
    {
        InitializeComponent();
        var settings = MusicSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        HeightSlider.Value = settings.Height;
        HeightLabel.Text = $"Höhe (vertikal): {settings.Height}";
        CountryBox.ItemsSource = SettingsWindow.Countries();
        CountryBox.SelectedValue = StationSettings.Current.Country; // the country of the weather
        ShowFavorites();

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        HeightSlider.ValueChanged += (_, _) => Apply();
        SearchButton.Click += async (_, _) => await SearchAsync();
        SearchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) await SearchAsync();
        };
        AddButton.Click += (_, _) => Add(ResultsBox.SelectedItem as RadioStation);
        ResultsBox.MouseDoubleClick += (_, _) => Add(ResultsBox.SelectedItem as RadioStation);
        OwnButton.Click += (_, _) => AddOwn();
        UpButton.Click += (_, _) => MoveUp();
        RemoveButton.Click += (_, _) => Remove();
    }

    private void Apply()
    {
        var settings = MusicSettings.Current;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.Height = (int)HeightSlider.Value;
        HeightLabel.Text = $"Höhe (vertikal): {settings.Height}";
        settings.Save();
    }

    private async Task SearchAsync()
    {
        SearchStatus.Text = "Suche …";
        try
        {
            var found = await RadioDirectory.SearchAsync(SearchBox.Text.Trim(), (string?)CountryBox.SelectedValue ?? "");
            ResultsBox.ItemsSource = found;
            SearchStatus.Text = found.Count == 0 ? "Nichts gefunden" : "Doppelklick = Favorit";
        }
        catch (Exception)
        {
            SearchStatus.Text = "Suche gerade nicht erreichbar";
        }
    }

    private void Add(RadioStation? station)
    {
        if (station is null) return;
        var settings = MusicSettings.Current;
        if (settings.Favorites.Any(f => f.Url == station.Url))
        {
            SearchStatus.Text = "Schon bei den Favoriten";
            return;
        }
        settings.Favorites.Add(station);
        settings.Save();
        ShowFavorites();
        SearchStatus.Text = "Hinzugefügt";
    }

    private void AddOwn()
    {
        var url = OwnUrlBox.Text.Trim();
        if (!RadioDirectory.IsStream(url))
        {
            SearchStatus.Text = "Die Adresse muss mit http:// oder https:// beginnen.";
            return;
        }
        var name = OwnNameBox.Text.Trim();
        Add(new RadioStation(name == "" ? new Uri(url).Host : name, url, ""));
        OwnNameBox.Clear();
        OwnUrlBox.Clear();
    }

    private void MoveUp()
    {
        var list = MusicSettings.Current.Favorites;
        var index = FavoritesBox.SelectedIndex;
        if (index <= 0) return;
        (list[index - 1], list[index]) = (list[index], list[index - 1]);
        MusicSettings.Current.Save();
        ShowFavorites();
        FavoritesBox.SelectedIndex = index - 1;
    }

    private void Remove()
    {
        var index = FavoritesBox.SelectedIndex;
        if (index < 0) return;
        MusicSettings.Current.Favorites.RemoveAt(index);
        MusicSettings.Current.Save();
        ShowFavorites();
    }

    private void ShowFavorites() => FavoritesBox.ItemsSource = MusicSettings.Current.Favorites.ToList();
}
