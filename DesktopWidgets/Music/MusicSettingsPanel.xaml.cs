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
        LayoutBox.ItemsSource = new[] { "Horizontal", L.T("Vertikal", "Vertical") };
        LookBox.ItemsSource = new[] { L.T("Moderne Karten", "Modern cards"), L.T("LCD-Station", "LCD station"), L.T("Glas", "Glass") };
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        HeightSlider.Value = settings.Height;
        HeightLabel.Text = L.T($"Höhe (vertikal): {settings.Height}", $"Height (vertical): {settings.Height}");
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
        HeightLabel.Text = L.T($"Höhe (vertikal): {settings.Height}", $"Height (vertical): {settings.Height}");
        settings.Save();
    }

    private async Task SearchAsync()
    {
        SearchStatus.Text = L.T("Suche …", "Searching …");
        try
        {
            var found = await RadioDirectory.SearchAsync(SearchBox.Text.Trim(), (string?)CountryBox.SelectedValue ?? "");
            ResultsBox.ItemsSource = found;
            SearchStatus.Text = found.Count == 0 ? L.T("Nichts gefunden", "Nothing found") : L.T("Doppelklick = Favorit", "Double-click = favourite");
        }
        catch (Exception)
        {
            SearchStatus.Text = L.T("Suche gerade nicht erreichbar", "Search not reachable right now");
        }
    }

    private void Add(RadioStation? station)
    {
        if (station is null) return;
        var settings = MusicSettings.Current;
        if (settings.Favorites.Any(f => f.Url == station.Url))
        {
            SearchStatus.Text = L.T("Schon bei den Favoriten", "Already a favourite");
            return;
        }
        settings.Favorites.Add(station);
        settings.Save();
        ShowFavorites();
        SearchStatus.Text = L.T("Hinzugefügt", "Added");
    }

    private void AddOwn()
    {
        var url = OwnUrlBox.Text.Trim();
        if (!RadioDirectory.IsStream(url))
        {
            SearchStatus.Text = L.T("Die Adresse muss mit http:// oder https:// beginnen.", "The address must start with http:// or https://.");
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
