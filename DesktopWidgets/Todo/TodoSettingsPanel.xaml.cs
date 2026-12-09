using System.Windows;
using System.Windows.Controls;
using DesktopWidgets.Weather;

namespace DesktopWidgets.Todos;

public partial class TodoSettingsPanel : UserControl
{
    private static readonly string[] Times = ["", "07:00", "08:00", "09:00", "12:00", "18:00"];

    public TodoSettingsPanel()
    {
        InitializeComponent();
        var settings = TodoSettings.Current;

        // Index order matches the enums.
        LayoutBox.ItemsSource = new[] { "Horizontal", L.T("Vertikal", "Vertical") };
        LookBox.ItemsSource = new[] { L.T("Moderne Karten", "Modern cards"), L.T("LCD-Station", "LCD station"), L.T("Glas", "Glass") };
        ReminderBox.ItemsSource = Times.Select(t => t == "" ? L.T("Aus", "Off") : L.T($"um {t}", $"at {t}")).ToList();
        LayoutBox.SelectedIndex = (int)settings.Layout;
        LookBox.SelectedIndex = (int)settings.Look;
        ReminderBox.SelectedIndex = Math.Max(0, Array.IndexOf(Times, settings.ReminderTime));

        HeightSlider.Value = settings.Height;
        HeightLabel.Text = L.T($"Höhe: {settings.Height}", $"Height: {settings.Height}");

        // Attached after the initial values, so opening the window saves nothing.
        HeightSlider.ValueChanged += (_, _) =>
        {
            TodoSettings.Current.Height = (int)HeightSlider.Value;
            HeightLabel.Text = L.T($"Höhe: {TodoSettings.Current.Height}", $"Height: {TodoSettings.Current.Height}");
            TodoSettings.Current.Save();
        };
        LayoutBox.SelectionChanged += (_, _) => Apply();
        LookBox.SelectionChanged += (_, _) => Apply();
        ReminderBox.SelectionChanged += (_, _) => Apply();
        AddListButton.Click += (_, _) => AddList();
        RemoveListButton.Click += (_, _) => RemoveList();

        // The account lists arrive with the first download.
        Loaded += (_, _) =>
        {
            TodoService.Updated += ShowLists;
            ShowLists();
        };
        Unloaded += (_, _) => TodoService.Updated -= ShowLists;
    }

    private void Apply()
    {
        var settings = TodoSettings.Current;
        settings.Layout = (Layout)LayoutBox.SelectedIndex;
        settings.Look = (Look)LookBox.SelectedIndex;
        settings.ReminderTime = Times[ReminderBox.SelectedIndex];
        settings.Save();
    }

    private void AddList()
    {
        var name = ListNameBox.Text.Trim();
        if (name == "") return;
        TodoSettings.Current.Lists.Add(new LocalList { Id = Guid.NewGuid().ToString("N"), Name = name });
        ListNameBox.Clear();
        TodoSettings.Current.Save();
    }

    private void RemoveList()
    {
        var lists = TodoSettings.Current.Lists;
        if (ListsBox.SelectedItem is not LocalList list || lists.Count == 1) return;
        var open = list.Tasks.Count(t => !t.Done);
        if (open > 0 && MessageBox.Show(L.T($"Liste \"{list.Name}\" mit {open} offenen Aufgaben löschen?", $"Delete list \"{list.Name}\" with {open} open tasks?"), L.T("Liste löschen", "Delete list"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        lists.Remove(list);
        TodoSettings.Current.Save();
    }

    private void ShowLists()
    {
        var selected = ListsBox.SelectedItem;
        ListsBox.ItemsSource = TodoSettings.Current.Lists.ToList();
        ListsBox.SelectedItem = selected;
        StatusText.Text = TodoService.Status;

        ShownLists.Children.Clear();
        foreach (var group in TodoService.Groups)
        {
            var key = group.List.Key;
            var box = new CheckBox
            {
                // A TextBlock, so "_" in a name is not taken as a shortcut.
                Content = new TextBlock { Text = TodoWindow.Label(group.List), TextWrapping = TextWrapping.Wrap },
                IsChecked = !TodoSettings.Current.HiddenLists.Contains(key),
            };
            box.Click += (_, _) =>
            {
                var settings = TodoSettings.Current;
                settings.HiddenLists.Remove(key);
                if (box.IsChecked != true) settings.HiddenLists.Add(key);
                settings.Save();
            };
            ShownLists.Children.Add(box);
        }
    }
}
