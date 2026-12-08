using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesktopWidgets.Agenda;

// Encrypted for this Windows user (DPAPI).
public static class Secrets
{
    public static string Protect(string text) => text == "" ? "" : Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

    // Empty if the file was copied from another PC or account.
    public static string Unprotect(string secret)
    {
        try
        {
            return secret == "" ? "" : Encoding.UTF8.GetString(
                ProtectedData.Unprotect(Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return "";
        }
    }
}

public class Account
{
    public string ClientId { get; set; } = "";
    public string Secret { get; set; } = ""; // encrypted, Google only
    public string Token { get; set; } = "";  // encrypted refresh token; empty = not signed in
}

// The signed-in calendar accounts, stored in accounts.json.
public static class Accounts
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "accounts.json");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly Dictionary<Service, Account> All = Load();
    private static readonly Dictionary<Service, CloudCalendar> Open = [];

    public static event Action? Changed;

    public static Account Of(Service service) => All.TryGetValue(service, out var a) ? a : All[service] = new Account();

    public static bool IsConnected(Service service) => Of(service).Token != "";

    private static Endpoints EndpointsOf(Service service) =>
        service == Service.Google ? Endpoints.Google : Endpoints.Outlook;

    public static async Task ConnectAsync(Service service, string clientId, string clientSecret, CancellationToken cancel)
    {
        var token = await CloudCalendar.SignInAsync(EndpointsOf(service), clientId, clientSecret,
            url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }), Http, cancel);
        var account = Of(service);
        account.ClientId = clientId;
        account.Secret = Secrets.Protect(clientSecret);
        account.Token = Secrets.Protect(token);
        Open.Remove(service);
        Save();
        Changed?.Invoke();
    }

    public static void Disconnect(Service service)
    {
        Of(service).Token = "";
        Open.Remove(service);
        Save();
        Changed?.Invoke();
    }

    // Runs a call and keeps a renewed token.
    public static async Task<T> UseAsync<T>(Service service, Func<CloudCalendar, Task<T>> call)
    {
        var account = Of(service);
        if (!Open.TryGetValue(service, out var calendar))
            Open[service] = calendar = new CloudCalendar(EndpointsOf(service), account.ClientId,
                Secrets.Unprotect(account.Secret), Secrets.Unprotect(account.Token), Http);
        var before = calendar.RefreshToken;
        try
        {
            return await call(calendar);
        }
        finally
        {
            if (calendar.RefreshToken != before && account.Token != "")
            {
                account.Token = Secrets.Protect(calendar.RefreshToken);
                Save();
            }
        }
    }

    private static void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(All));
    }

    private static Dictionary<Service, Account> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<Service, Account>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (JsonException)
        {
            // Damaged file: sign in again.
        }
        return [];
    }
}
