using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using DesktopWidgets.Weather;

namespace DesktopWidgets;

// Frame, cards and texts in the style of the weather station, for the newer widgets.
internal sealed class Cards(Look look)
{
    public StationView.Theme Theme { get; } = StationView.ThemeFor(look);

    public double Corner => StationView.FrameCorner(look);

    public Border Frame(UIElement content) => new()
    {
        Width = StationView.VerticalWidth,
        Background = StationView.FrameBackground(Theme),
        BorderBrush = Theme.FrameBorder,
        BorderThickness = new Thickness(Theme.FrameBorder is null ? 0 : 1),
        CornerRadius = new CornerRadius(Corner),
        Padding = new Thickness(8),
        Child = content,
    };

    public Border Tile(UIElement child) => new()
    {
        Background = Theme.Tile,
        BorderBrush = Theme.Border,
        BorderThickness = new Thickness(Theme.Border is null ? 0 : 1),
        CornerRadius = new CornerRadius(Theme.Corner),
        Padding = new Thickness(10, 8, 10, 8),
        Margin = new Thickness(3),
        Child = child,
    };

    private static readonly ControlTemplate Bare = (ControlTemplate)XamlReader.Parse(
        """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Border x:Name="Face" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                    BorderThickness="1" CornerRadius="4">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Face" Property="Opacity" Value="0.7"/>
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    public Button Button(object content) => new()
    {
        Content = content,
        Template = Bare,
        Background = Brushes.Transparent,
        BorderBrush = Brushes.Transparent,
        Foreground = Theme.Text,
        FontFamily = Theme.Font,
        FontWeight = Theme.Weight,
        FontSize = 13,
        Focusable = false,
    };

    private static readonly Style ThinBar = (Style)XamlReader.Parse(
        """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
            <Setter Property="Width" Value="4"/>
            <Setter Property="MinWidth" Value="4"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Track x:Name="PART_Track" IsDirectionReversed="True">
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType="Thumb">
                                            <Border Background="#80808080" CornerRadius="2"/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);

    // places remembers how far each area was scrolled.
    public ScrollViewer Scroll(UIElement content, Dictionary<string, double> places, string key)
    {
        var viewer = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        viewer.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = ThinBar;
        viewer.ScrollToVerticalOffset(places.GetValueOrDefault(key));
        viewer.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange != 0) places[key] = e.VerticalOffset;
        };
        return viewer;
    }

    public TextBlock Text(string text, double size, bool muted = false,
        TextAlignment align = TextAlignment.Left) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = Theme.Font,
        FontWeight = Theme.Weight,
        Foreground = muted ? Theme.Muted : Theme.Text,
        TextAlignment = align,
        TextWrapping = TextWrapping.Wrap,
    };
}
