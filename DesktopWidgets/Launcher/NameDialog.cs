using System.Windows;
using System.Windows.Controls;

namespace DesktopWidgets.Launcher;

// Asks for the name of an entry or group; null if cancelled.
internal static class NameDialog
{
    public static string? Ask(string title, string name)
    {
        var box = new TextBox { Text = name, Width = 280 };
        var ok = new Button { Content = "OK", Padding = new Thickness(20, 4, 20, 4), IsDefault = true };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(box);
        panel.Children.Add(buttons);

        var window = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
        };
#pragma warning disable WPF0001
        window.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) =>
        {
            window.Activate();
            box.Focus();
            box.SelectAll();
        };
        return window.ShowDialog() == true && box.Text.Trim() != "" ? box.Text.Trim() : null;
    }
}
