using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;

namespace DesktopWidgets;

// German and English, written side by side where a text is used.
public static class L
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DesktopWidgets", "language.txt");

    // Without a choice the language of Windows decides.
    public static bool English { get; } = File.Exists(FilePath)
        ? File.ReadAllText(FilePath).Trim() == "en"
        : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de";

    // For names of days and months and for numbers.
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(English ? "en-GB" : "de-AT");

    public static string T(string german, string english) => English ? english : german;

    // Texts are set when windows are built, so the app starts again.
    public static void Switch(bool english)
    {
        if (english == English) return;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, english ? "en" : "de");
        Program.Restart = true;
        Application.Current.Shutdown();
    }
}

// The same for XAML: Text="{l:Tr 'Deutsch', 'English'}"
public sealed class TrExtension(string german, string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(german, english);
}
