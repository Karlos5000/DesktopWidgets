using System.Windows;
using System.Windows.Controls;
using DesktopWidgets.Todos;

namespace DesktopWidgets.Agenda;

public partial class AccountsPanel : UserControl
{
    private CancellationTokenSource? _signIn;

    public AccountsPanel()
    {
        InitializeComponent();
        GoogleIdBox.Text = Accounts.Of(Service.Google).ClientId;
        GoogleSecretBox.Password = Secrets.Unprotect(Accounts.Of(Service.Google).Secret);
        OutlookIdBox.Text = Accounts.Of(Service.Outlook).ClientId;
        ShowState(Service.Google);
        ShowState(Service.Outlook);

        GoogleButton.Click += async (_, _) =>
            await ToggleAsync(Service.Google, GoogleIdBox.Text.Trim(), GoogleSecretBox.Password.Trim(), GoogleStatus);
        OutlookButton.Click += async (_, _) =>
            await ToggleAsync(Service.Outlook, OutlookIdBox.Text.Trim(), "", OutlookStatus);

        NextcloudServerBox.Text = NextcloudAccount.Current.Server;
        NextcloudUserBox.Text = NextcloudAccount.Current.User;
        ShowNextcloud(NextcloudAccount.IsConnected ? L.T("Verbunden", "Connected") : L.T("Nicht verbunden", "Not connected"));
        NextcloudButton.Click += async (_, _) => await ToggleNextcloudAsync();

        // The calendar names arrive with the first download.
        Loaded += (_, _) =>
        {
            CalendarService.Updated += ShowCalendars;
            ShowCalendars();
        };
        Unloaded += (_, _) => CalendarService.Updated -= ShowCalendars;
    }

    private void ShowNextcloud(string status)
    {
        NextcloudButton.Content = NextcloudAccount.IsConnected ? L.T("Trennen", "Disconnect") : L.T("Verbinden", "Connect");
        NextcloudStatus.Text = status;
    }

    private async Task ToggleNextcloudAsync()
    {
        if (NextcloudAccount.IsConnected)
        {
            NextcloudAccount.Disconnect();
            ShowNextcloud(L.T("Nicht verbunden", "Not connected"));
            return;
        }
        var server = NextcloudServerBox.Text.Trim();
        var user = NextcloudUserBox.Text.Trim();
        var password = NextcloudPasswordBox.Password.Trim();
        if (server == "" || user == "" || password == "")
        {
            ShowNextcloud(L.T("Bitte zuerst die Felder ausfüllen.", "Please fill in the fields first."));
            return;
        }

        NextcloudButton.IsEnabled = false;
        ShowNextcloud(L.T("Verbinden …", "Connecting …"));
        try
        {
            var lists = await NextcloudAccount.ConnectAsync(server, user, password);
            NextcloudPasswordBox.Clear();
            ShowNextcloud($"{L.T("Verbunden", "Connected")}, {lists} {(lists == 1 ? L.T("Liste", "list") : L.T("Listen", "lists"))}");
        }
        catch (Exception e)
        {
            ShowNextcloud(L.T($"Nicht verbunden: {NextcloudAccount.Explain(e)}", $"Not connected: {NextcloudAccount.Explain(e)}"));
        }
        finally
        {
            NextcloudButton.IsEnabled = true;
        }
    }

    // One checkbox per calendar; the setup hint is only needed before signing in.
    private void ShowCalendars()
    {
        foreach (var service in Enum.GetValues<Service>())
        {
            var (list, hint) = service == Service.Google ? (GoogleCalendars, GoogleHint) : (OutlookCalendars, OutlookHint);
            hint.Visibility = Accounts.IsConnected(service) ? Visibility.Collapsed : Visibility.Visible;
            list.Children.Clear();
            if (!Accounts.IsConnected(service)) continue;

            foreach (var calendar in CalendarService.CalendarsOf(service))
            {
                var box = new CheckBox
                {
                    // A TextBlock, so "_" in a name is not taken as a shortcut.
                    Content = new TextBlock { Text = calendar.Name, TextWrapping = TextWrapping.Wrap },
                    IsChecked = !CalendarSettings.Current.HiddenCalendars.Contains(calendar.Key),
                };
                box.Click += (_, _) =>
                {
                    var settings = CalendarSettings.Current;
                    settings.HiddenCalendars.Remove(calendar.Key);
                    if (box.IsChecked != true) settings.HiddenCalendars.Add(calendar.Key);
                    settings.Save();
                };
                list.Children.Add(box);
            }
        }
    }

    private void ShowState(Service service)
    {
        var connected = Accounts.IsConnected(service);
        var (button, status) = service == Service.Google ? (GoogleButton, GoogleStatus) : (OutlookButton, OutlookStatus);
        button.Content = connected ? L.T("Abmelden", "Sign out") : L.T("Anmelden", "Sign in");
        status.Text = connected ? L.T("Verbunden", "Connected") : L.T("Nicht verbunden", "Not connected");
    }

    private async Task ToggleAsync(Service service, string clientId, string secret, TextBlock status)
    {
        if (Accounts.IsConnected(service))
        {
            Accounts.Disconnect(service);
            ShowState(service);
            ShowCalendars();
            return;
        }
        if (clientId == "" || (service == Service.Google && secret == ""))
        {
            status.Text = L.T("Bitte zuerst die Felder ausfüllen.", "Please fill in the fields first.");
            return;
        }

        // A second click gives up on an unfinished sign-in and starts over.
        _signIn?.Cancel();
        _signIn = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        status.Text = L.T("Im Browser anmelden …", "Sign in using the browser …");
        try
        {
            await Accounts.ConnectAsync(service, clientId, secret, _signIn.Token);
            ShowState(service);
        }
        catch (OperationCanceledException)
        {
            status.Text = L.T("Anmeldung abgebrochen.", "Sign-in cancelled.");
        }
        catch (Exception e)
        {
            status.Text = L.T($"Anmeldung fehlgeschlagen: {e.Message}", $"Sign-in failed: {e.Message}");
        }
    }
}
