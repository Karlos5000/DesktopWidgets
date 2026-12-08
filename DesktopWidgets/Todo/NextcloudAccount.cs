using System.IO;
using System.Net.Http;
using System.Security.Authentication;
using System.Text.Json;
using DesktopWidgets.Agenda;

namespace DesktopWidgets.Todos;

// The one Nextcloud account, stored in nextcloud.json.
public static class NextcloudAccount
{
    public class Data
    {
        public string Server { get; set; } = "";
        public string User { get; set; } = "";
        public string Password { get; set; } = ""; // encrypted app password; empty = not connected
    }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "nextcloud.json");

    private static readonly HttpClient Http = Nextcloud.NewClient();
    private static Nextcloud? _client;

    public static Data Current { get; private set; } = Load();
    public static bool IsConnected => Current.Password != "";
    public static event Action? Changed;

    public static Nextcloud Client => _client ??=
        new Nextcloud(Current.Server, Current.User, Secrets.Unprotect(Current.Password), Http);

    // Stored only if the server answers; returns the number of task lists.
    public static async Task<int> ConnectAsync(string server, string user, string password)
    {
        var address = Nextcloud.BaseAddress(server);
        var client = new Nextcloud(address, user, password, Http);
        var lists = await client.ListTasksAsync();
        Current = new Data { Server = address, User = user, Password = Secrets.Protect(password) };
        _client = client;
        Save();
        Changed?.Invoke();
        return lists.Count;
    }

    public static void Disconnect()
    {
        Current.Password = "";
        _client = null;
        Save();
        Changed?.Invoke();
    }

    // What went wrong, in words.
    public static string Explain(Exception e) => e switch
    {
        HttpRequestException { InnerException: AuthenticationException } => L.T("Zertifikat nicht vertrauenswürdig.", "Certificate is not trusted."),
        HttpRequestException { StatusCode: null } => L.T("Server nicht erreichbar.", "Server not reachable."),
        TaskCanceledException => L.T("Server antwortet nicht.", "Server does not answer."),
        System.Xml.XmlException => L.T("Das ist keine Nextcloud-Antwort. Adresse prüfen.", "That is not a Nextcloud answer. Check the address."),
        _ => e.Message,
    };

    private static void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(Current));
    }

    private static Data Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (JsonException)
        {
            // Damaged file: connect again.
        }
        return new();
    }
}
