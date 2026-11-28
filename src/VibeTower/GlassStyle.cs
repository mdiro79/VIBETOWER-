using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Path = System.Windows.Shapes.Path;

namespace VibeTower;

internal enum PanelTone { Library, Media, Pulse, Alarm }

internal static class GlassStyle
{
    public static Brush Gradient(params (string Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(.18, 0), EndPoint = new Point(.82, 1) };
        foreach (var stop in stops) brush.GradientStops.Add(new GradientStop(Ui.Brush(stop.Color).Color, stop.Offset));
        brush.Freeze();
        return brush;
    }

    public static Brush Rim(PanelTone tone = PanelTone.Library) => tone switch
    {
        PanelTone.Media => Gradient(("#8EE8FF", 0), ("#545F9E", .5), ("#B698FF", 1)),
        PanelTone.Pulse when Ui.Dark => Gradient(("#79F5C6", 0), ("#4E7F7B", .6), ("#5EBBA8", 1)),
        PanelTone.Pulse when !Ui.Dark => Gradient(("#FFFFFF", 0), ("#DDE9EC", .45), ("#F8FFFF", 1)),
        PanelTone.Alarm => Gradient(("#FFF9FC", 0), ("#FF91A6", .74), ("#FFD7E0", 1)),
        _ when Ui.Dark => Gradient(("#DADDFF", 0), ("#6975A9", .48), ("#9A7DE4", .83), ("#C3B2FF", 1)),
        _ => Gradient(("#FFFFFF", 0), ("#D0CDF5", .42), ("#F8F4FF", .68), ("#FFFFFF", 1))
    };

    public static Brush Surface(PanelTone tone, string tint = "") => tone switch
    {
        PanelTone.Media => Gradient(("#262C57", 0), ("#171936", .58), ("#211B42", 1)),
        PanelTone.Pulse when Ui.Dark => Gradient(("#173B3E", 0), ("#162532", .62), ("#162E36", 1)),
        PanelTone.Pulse when !Ui.Dark => Gradient(("#F9FFFFFF", 0), ("#F4F0F2F9", .61), ("#F2DBEFEC", 1)),
        PanelTone.Alarm when !Ui.Dark => Gradient(("#FFFFFDFE", 0), ("#FFFBE6EE", .72), ("#FFFDF7F9", 1)),
        _ => Ui.Glass(tint)
    };

    public static Brush Heading(PanelTone tone) => tone switch
    {
        PanelTone.Media => Gradient(("#424F82", 0), ("#2C2853", 1)),
        PanelTone.Pulse when Ui.Dark => Gradient(("#26544E", 0), ("#1A363C", 1)),
        PanelTone.Pulse when !Ui.Dark => Gradient(("#D9F9FFFF", 0), ("#29BCCEE4", 1)),
        PanelTone.Alarm when !Ui.Dark => Gradient(("#FFFFFF", 0), ("#FFFFEDF3", 1)),
        _ when Ui.Dark => Gradient(("#343B66", 0), ("#28244C", 1)),
        _ => Gradient(("#F0F1FF", 0), ("#AEC5B9F0", .52), ("#47E3DCF8", 1))
    };

    public static Brush Ink(PanelTone tone) => tone == PanelTone.Media ? Ui.Brush("#F4F4FF") : Ui.Ink;

    public static DropShadowEffect Glow(string color, double opacity, double blur = 15, double depth = 2) =>
        new() { Color = Ui.Brush(color).Color, Opacity = opacity, BlurRadius = blur, ShadowDepth = depth };

    public static FrameworkElement Icon(string name, double size, Brush? ink = null)
    {
        var (outline, solid) = name switch
        {
            "camera" => ("M8,5 L9.5,3.7 H14.5 L16,5 H19.5 Q22,5 22,7.5 V18 Q22,20 19.5,20 H4.5 Q2,20 2,18 V7.5 Q2,5 4.5,5 Z M16,12.5 A4,4 0 1 0 8,12.5 A4,4 0 1 0 16,12.5", ""),
            "video" => ("M4,6 H14 Q16,6 16,8 V16 Q16,18 14,18 H4 Q2,18 2,16 V8 Q2,6 4,6 Z M16,10 L22,6 V18 L16,14", ""),
            "pulse" => ("M1,13 H6 L9,4 L13,20 L16,10 L18,13 H23", ""),
            "skills" => ("M2,7 L12,2 L22,7 L12,12 Z M2,12 L12,17 L22,12 M2,17 L12,22 L22,17", ""),
            "prompt" => ("M5,4 H19 Q22,4 22,7 V17 Q22,20 19,20 H5 Q2,20 2,17 V7 Q2,4 5,4 Z M6,8 L10,12 L6,16 M12,16 H17", ""),
            "ideas" => ("M8,17 C8,14 5,13 5,9 A7,7 0 0 1 19,9 C19,13 16,14 16,17 Z M9,20 H15 M11,22 H13 M1,9 H2 M22,9 H23 M3,3 L4,4 M20,4 L21,3", ""),
            "folder" => ("M2,7 Q2,5 4,5 H9 L12,8 H20 Q22,8 22,10 V18 Q22,20 20,20 H4 Q2,20 2,18 Z", ""),
            "image" => ("M3,3 H21 V21 H3 Z M4,18 L9,12 L12,15 L16,10 L20,15", ""),
            "alert" => ("", "M12,1 C8,1 6,5 6,8 V12 C6,15 3,15 3,18 H21 C21,15 18,15 18,12 V8 C18,5 16,1 12,1 Z M9,20 H15 C15,24 9,24 9,20 Z"),
            "ringing" => ("M3,4 Q.5,8 3,12 M21,4 Q23.5,8 21,12", "M12,2 C8.5,2 6.5,5 6.5,8 V12 C6.5,15 4,16 4,18 H20 C20,16 17.5,15 17.5,12 V8 C17.5,5 15.5,2 12,2 Z M9,20 H15 C15,24 9,24 9,20 Z"),
            "settings" => ("M12,2 L14,5 L17,4 L19,6 L18,9 L22,11 V13 L18,15 L19,18 L17,20 L14,19 L12,22 L10,19 L7,20 L5,18 L6,15 L2,13 V11 L6,9 L5,6 L7,4 L10,5 Z M15,12 A3,3 0 1 0 9,12 A3,3 0 1 0 15,12", ""),
            "play" => ("", "M7,3 L21,12 L7,21 Z"),
            "pause" => ("", "M6,3 H10 V21 H6 Z M14,3 H18 V21 H14 Z"),
            "stop" => ("", "M5,5 H19 V19 H5 Z"),
            "close" => ("M5,5 L19,19 M19,5 L5,19", ""),
            "more" => ("", "M5,10 A2,2 0 1 0 5,14 A2,2 0 1 0 5,10 M12,10 A2,2 0 1 0 12,14 A2,2 0 1 0 12,10 M19,10 A2,2 0 1 0 19,14 A2,2 0 1 0 19,10"),
            "reset" => ("M3,4 V10 H9 M3,10 A9,9 0 1 1 5,18", ""),
            "plus" => ("M12,4 V20 M4,12 H20", ""),
            "check" => ("M3,12 L9,18 L21,6", ""),
            "save" => ("M12,2 V15 M7,10 L12,15 L17,10 M4,17 V21 H20 V17", ""),
            "shelf" => ("M3,4 H21 V20 H3 Z M3,14 H8 L10,17 H14 L16,14 H21", ""),
            "palette" => ("F0 M12,2 A10,10 0 1 0 12,22 Q16,22 14,18 Q13,15 17,15 H19 Q22,15 22,11 A10,9 0 0 0 12,2 Z M8,8 A1.5,1.5 0 1 0 5,8 A1.5,1.5 0 1 0 8,8 Z M13,6 A1.5,1.5 0 1 0 10,6 A1.5,1.5 0 1 0 13,6 Z M18,8 A1.5,1.5 0 1 0 15,8 A1.5,1.5 0 1 0 18,8 Z M7,14 A1.5,1.5 0 1 0 4,14 A1.5,1.5 0 1 0 7,14 Z", ""),
            _ => ("M4,7 H20 M4,12 H20 M4,17 H20", "")
        };
        var brush = ink ?? Ui.Ink;
        var canvas = new Canvas { Width = 24, Height = 24 };
        if (outline.Length > 0)
            canvas.Children.Add(new Path { Data = Geometry.Parse(outline), Stroke = brush, StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
        if (solid.Length > 0)
            canvas.Children.Add(new Path { Data = Geometry.Parse(solid), Fill = brush });
        return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    public static TextBlock MediaLabel(string value, double size = 12, bool bold = false)
    {
        var label = Ui.Label(value, size, bold);
        label.Foreground = Ink(PanelTone.Media);
        return label;
    }

    public static ComboBox MediaChoices(IEnumerable<string> options, string value)
    {
        var box = Ui.Choices(options, value);
        box.Style = MediaPicker;
        box.MinWidth = 64;
        return box;
    }

    private static Style MediaPicker => mediaPicker ??= (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
               xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Setter Property="Foreground" Value="#F5F4FF"/>
          <Setter Property="MinHeight" Value="26"/>
          <Setter Property="ItemContainerStyle">
            <Setter.Value>
              <Style TargetType="ComboBoxItem">
                <Setter Property="Foreground" Value="#F5F4FF"/>
                <Setter Property="Padding" Value="8,4"/>
                <Setter Property="Template">
                  <Setter.Value>
                    <ControlTemplate TargetType="ComboBoxItem">
                      <Border x:Name="Item" Padding="{TemplateBinding Padding}" Background="Transparent">
                        <ContentPresenter/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property="IsHighlighted" Value="True">
                          <Setter TargetName="Item" Property="Background" Value="#6754B9"/>
                        </Trigger>
                        <Trigger Property="IsSelected" Value="True">
                          <Setter TargetName="Item" Property="Background" Value="#7A5DE0"/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
              </Style>
            </Setter.Value>
          </Setter>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ComboBox">
                <Grid>
                  <ToggleButton Focusable="False" ClickMode="Press"
                      IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
                    <ToggleButton.Template>
                      <ControlTemplate TargetType="ToggleButton">
                        <Border x:Name="Edge" Background="#5A5397" BorderBrush="#8791CD" BorderThickness="1" CornerRadius="7">
                          <Path Data="M0,0 L8,0 4,4 Z" Fill="#F5F4FF" HorizontalAlignment="Right"
                                VerticalAlignment="Center" Margin="0,0,8,0"/>
                        </Border>
                        <ControlTemplate.Triggers>
                          <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Edge" Property="BorderBrush" Value="#EFE5FF"/>
                          </Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate>
                    </ToggleButton.Template>
                  </ToggleButton>
                  <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" IsHitTestVisible="False"
                                    Margin="8,0,20,0" VerticalAlignment="Center"/>
                  <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True"
                         IsOpen="{TemplateBinding IsDropDownOpen}" Focusable="False">
                    <Border Background="#28254D" BorderBrush="#9694DA" BorderThickness="1" CornerRadius="8"
                            Padding="3" MinWidth="{TemplateBinding ActualWidth}">
                      <ScrollViewer MaxHeight="190"><ItemsPresenter/></ScrollViewer>
                    </Border>
                  </Popup>
                </Grid>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);

    private static Style? mediaPicker;

    public static Button IconButton(string icon, string name, Action action, PanelTone tone = PanelTone.Library, double size = 30)
    {
        var button = Ui.Button("", action, name, tone: tone, round: true);
        button.Content = Icon(icon, size > 34 ? 17 : 14, Ink(tone));
        button.Width = button.Height = size;
        button.MinHeight = 0;
        button.Padding = new Thickness(0);
        return button;
    }
}
