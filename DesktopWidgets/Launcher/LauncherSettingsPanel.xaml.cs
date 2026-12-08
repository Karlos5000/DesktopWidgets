using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Launcher;

public partial class LauncherSettingsPanel : UserControl
{
    // Installed apps (name, target), read when the search box is first used.
    private List<KeyValuePair<string, string>>? _apps;

    private static LauncherSettings Settings => LauncherSettings.Current;

    public LauncherSettingsPanel()
    {
        InitializeComponent();

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", "Vertikal" };
        LookBox.ItemsSource = new[] { "Moderne Karten", "LCD-Station" };
        LayoutBox.SelectedIndex = (int)Settings.Layout;
        LookBox.SelectedIndex = (int)Settings.Look;
        ColumnsSlider.Value = Settings.Columns;
        HeightSlider.Value = Settings.Height;
        LengthSlider.Value = Settings.Length;
        BarSlider.Value = Settings.BarHeight;
        ShowSliders();
        ShowLists();

        // Attached after the initial values, so opening the window saves nothing.
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        ColumnsSlider.ValueChanged += (_, _) => Apply();
        HeightSlider.ValueChanged += (_, _) => Apply();
        LengthSlider.ValueChanged += (_, _) => Apply();
        BarSlider.ValueChanged += (_, _) => Apply();

        GroupsBox.SelectionChanged += (_, _) =>
        {
            if (GroupsBox.SelectedIndex < 0 || GroupsBox.SelectedIndex == Settings.Group) return;
            Settings.Group = GroupsBox.SelectedIndex; // the widget shows what is being edited
            Settings.Save();
        };
        NewGroupButton.Click += (_, _) =>
        {
            if (NameDialog.Ask("Neue Gruppe", "") is not { } name) return;
            Settings.Groups.Add(new LaunchGroup { Name = name });
            Settings.Group = Settings.Groups.Count - 1;
            Settings.Save();
        };
        RenameGroupButton.Click += (_, _) =>
        {
            if (NameDialog.Ask("Gruppe umbenennen", Settings.Shown.Name) is not { } name) return;
            Settings.Shown.Name = name;
            Settings.Save();
        };
        GroupUpButton.Click += (_, _) =>
        {
            var index = GroupsBox.SelectedIndex;
            if (index <= 0) return;
            (Settings.Groups[index - 1], Settings.Groups[index]) = (Settings.Groups[index], Settings.Groups[index - 1]);
            Settings.Group = index - 1;
            Settings.Save();
        };
        RemoveGroupButton.Click += (_, _) => RemoveGroup();

        RenameButton.Click += (_, _) =>
        {
            if (ItemsBox.SelectedItem is not LaunchItem item || NameDialog.Ask("Umbenennen", item.Name) is not { } name) return;
            item.Name = name;
            Settings.Save();
        };
        UpButton.Click += (_, _) =>
        {
            var items = Settings.Shown.Items;
            var index = ItemsBox.SelectedIndex;
            if (index <= 0) return;
            (items[index - 1], items[index]) = (items[index], items[index - 1]);
            Settings.Save();
            ItemsBox.SelectedIndex = index - 1;
        };
        RemoveButton.Click += (_, _) =>
        {
            if (ItemsBox.SelectedItem is not LaunchItem item) return;
            Settings.Shown.Items.Remove(item);
            Settings.Save();
        };

        AppSearchBox.GotKeyboardFocus += (_, _) => SearchApps();
        AppSearchBox.TextChanged += (_, _) => SearchApps();
        AddAppButton.Click += (_, _) => AddApp();
        AppsBox.MouseDoubleClick += (_, _) => AddApp();
        AddFileButton.Click += (_, _) =>
        {
            // Without following shortcuts, so their arguments and icon stay.
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, DereferenceLinks = false, Filter = "Alle Dateien|*.*" };
            if (dialog.ShowDialog() != true) return;
            foreach (var file in dialog.FileNames) Settings.Add(Settings.Shown, file);
        };
        AddFolderButton.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Multiselect = true };
            if (dialog.ShowDialog() != true) return;
            foreach (var folder in dialog.FolderNames) Settings.Add(Settings.Shown, folder);
        };
        AddWebButton.Click += (_, _) => AddWeb();
        WebBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) AddWeb();
        };

        // The widget changes entries too: drag and drop, right click.
        Loaded += (_, _) =>
        {
            Settings.Changed += ShowLists;
            ShowLists();
        };
        Unloaded += (_, _) => Settings.Changed -= ShowLists;
    }

    private void Apply()
    {
        Settings.Layout = (Layout)LayoutBox.SelectedIndex;
        Settings.Look = (Look)LookBox.SelectedIndex;
        Settings.Columns = (int)ColumnsSlider.Value;
        Settings.Height = (int)HeightSlider.Value;
        Settings.Length = (int)LengthSlider.Value;
        Settings.BarHeight = (int)BarSlider.Value;
        ShowSliders();
        Settings.Save();
    }

    private void ShowSliders()
    {
        ColumnsLabel.Text = $"Symbole nebeneinander (vertikal): {Settings.Columns}";
        LengthLabel.Text = $"Länge (horizontal): {Settings.Length} Symbole";
        BarLabel.Text = $"Höhe (horizontal): {Settings.BarHeight}";
        HeightLabel.Text = $"Höhe (vertikal): {Settings.Height}";
    }

    private void ShowLists()
    {
        var selected = ItemsBox.SelectedItem;
        GroupsBox.ItemsSource = null; // the counts in the names changed
        GroupsBox.ItemsSource = Settings.Groups.ToList();
        GroupsBox.SelectedItem = Settings.Shown;
        ItemsBox.ItemsSource = Settings.Shown.Items.ToList();
        ItemsBox.SelectedItem = selected;
    }

    private void RemoveGroup()
    {
        var group = Settings.Shown;
        if (group.Items.Count > 0 && MessageBox.Show($"Gruppe \"{group.Name}\" mit {group.Items.Count} Einträgen löschen?",
                "Gruppe löschen", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        Settings.Groups.Remove(group);
        if (Settings.Groups.Count == 0) Settings.Groups.Add(new LaunchGroup());
        Settings.Group = 0;
        Settings.Save();
    }

    private void SearchApps()
    {
        try
        {
            _apps ??= InstalledApps();
        }
        catch (Exception)
        {
            Status.Text = "Programmliste nicht lesbar. \"Datei …\" geht trotzdem.";
            return;
        }
        var words = AppSearchBox.Text.Trim();
        AppsBox.ItemsSource = _apps.Where(a => a.Key.Contains(words, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }

    // What the Start menu lists, Store apps included.
    private static List<KeyValuePair<string, string>> InstalledApps()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        var apps = new List<KeyValuePair<string, string>>();
        foreach (dynamic app in shell.NameSpace("shell:AppsFolder").Items())
            apps.Add(new((string)app.Name, @"shell:AppsFolder\" + (string)app.Path));
        return apps.OrderBy(a => a.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void AddApp()
    {
        if (AppsBox.SelectedItem is not KeyValuePair<string, string> app) return;
        Settings.Add(Settings.Shown, app.Value, app.Key);
        Status.Text = $"{app.Key} hinzugefügt";
    }

    private void AddWeb()
    {
        var address = WebBox.Text.Trim();
        if (address != "" && !address.Contains("://")) address = "https://" + address;
        if (!LauncherSettings.IsWeb(address) || !address.Contains('.'))
        {
            Status.Text = "Bitte eine Adresse wie orf.at eingeben.";
            return;
        }
        Settings.Add(Settings.Shown, address);
        WebBox.Clear();
        Status.Text = "Hinzugefügt";
    }
}
