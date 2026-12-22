using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace PrePlay
{
    internal static class Theme
    {
        internal static readonly SolidColorBrush BgWindow = FromHex("#0F1117");
        internal static readonly SolidColorBrush BgCard = FromHex("#171A23");
        internal static readonly SolidColorBrush BgCardActive = FromHex("#10221D");
        internal static readonly SolidColorBrush BgCardWarn = FromHex("#2A2111");
        internal static readonly SolidColorBrush BgSurface = FromHex("#1D212E");
        internal static readonly SolidColorBrush BgRowHover = FromHex("#222738");
        internal static readonly SolidColorBrush BgRowSelected = FromHex("#1E223A");
        internal static readonly SolidColorBrush BorderSubtle = FromHex("#262C3D");
        internal static readonly SolidColorBrush BorderActive = FromHex("#16654E");
        internal static readonly SolidColorBrush BorderWarn = FromHex("#92400E");
        internal static readonly SolidColorBrush TextPrimary = FromHex("#F1F5F9");
        internal static readonly SolidColorBrush TextSecondary = FromHex("#94A3B8");
        internal static readonly SolidColorBrush TextMuted = FromHex("#8593A9");
        internal static readonly SolidColorBrush AccentIndigo = FromHex("#6366F1");
        internal static readonly SolidColorBrush AccentEmerald = FromHex("#10B981");
        // Darker fills for white text (contrast >= 4.5:1)
        internal static readonly SolidColorBrush ButtonIndigo = FromHex("#4F46E5");
        internal static readonly SolidColorBrush ButtonEmerald = FromHex("#047857");
        internal static readonly SolidColorBrush AccentAmber = FromHex("#F59E0B");

        internal static SolidColorBrush FromHex(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)(new BrushConverter().ConvertFrom(hex));
            b.Freeze();
            return b;
        }
        internal static void LoadStyles(MainWindow window)
        {
            string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

    <Style x:Key='FocusRing'>
        <Setter Property='Control.Template'>
            <Setter.Value>
                <ControlTemplate>
                    <Rectangle Margin='-3' RadiusX='8' RadiusY='8' Stroke='#C7D2FE' StrokeThickness='2' SnapsToDevicePixels='True'/>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='PrimaryButton' TargetType='Button'>
        <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
        <Setter Property='Foreground' Value='#FFFFFF'/>
        <Setter Property='FontSize' Value='14'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Padding' Value='22,12'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='BorderThickness' Value='0'/>
        <Setter Property='Background' Value='#4F46E5'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.9'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.78'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='border' Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='SubtleButton' TargetType='Button'>
        <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
        <Setter Property='Foreground' Value='#CBD5E1'/>
        <Setter Property='Background' Value='#1E2230'/>
        <Setter Property='BorderBrush' Value='#2E3548'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='FontWeight' Value='Medium'/>
        <Setter Property='Padding' Value='12,7'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            CornerRadius='8' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#282E42'/>
                            <Setter TargetName='border' Property='BorderBrush' Value='#434D6B'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#181C28'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='border' Property='Opacity' Value='0.4'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='LangPillButton' TargetType='Button'>
        <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
        <Setter Property='Foreground' Value='#94A3B8'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='BorderThickness' Value='0'/>
        <Setter Property='FontSize' Value='11'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Padding' Value='8,4'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.88'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='ToggleSwitchStyle' TargetType='CheckBox'>
        <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Foreground' Value='#E2E8F0'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='CheckBox'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <Border x:Name='track' Width='42' Height='22' CornerRadius='11'
                                Background='#2D3348' BorderBrush='#3F4863' BorderThickness='1'
                                VerticalAlignment='Center'>
                            <Border x:Name='thumb' Width='16' Height='16' CornerRadius='8'
                                    Background='#CBD5E1' HorizontalAlignment='Left' Margin='2,0,0,0'/>
                        </Border>
                        <ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center'/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='track' Property='Background' Value='#047857'/>
                            <Setter TargetName='track' Property='BorderBrush' Value='#10B981'/>
                            <Setter TargetName='thumb' Property='Background' Value='#FFFFFF'/>
                            <Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
                            <Setter TargetName='thumb' Property='Margin' Value='0,0,2,0'/>
                        </Trigger>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='track' Property='Opacity' Value='0.9'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='ModernCheckBox' TargetType='CheckBox'>
        <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Foreground' Value='#CBD5E1'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='CheckBox'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <Border x:Name='box' Width='18' Height='18' CornerRadius='5'
                                Background='#131620' BorderBrush='#3D4660' BorderThickness='1.5'>
                            <Path x:Name='checkMark' Data='M 3.5,8.5 L 6.8,11.8 L 13.5,4.8'
                                  Stroke='#FFFFFF' StrokeThickness='2' StrokeStartLineCap='Round'
                                  StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed'/>
                        </Border>
                        <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center'/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='box' Property='Background' Value='#6366F1'/>
                            <Setter TargetName='box' Property='BorderBrush' Value='#6366F1'/>
                            <Setter TargetName='checkMark' Property='Visibility' Value='Visible'/>
                        </Trigger>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='box' Property='BorderBrush' Value='#818CF8'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='ContextMenu'>
        <Setter Property='Background' Value='#171A23'/>
        <Setter Property='BorderBrush' Value='#2E3548'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='4'/>
        <Setter Property='Foreground' Value='#F1F5F9'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ContextMenu'>
                    <Border Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            CornerRadius='8' Padding='{TemplateBinding Padding}'>
                        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='MenuItem'>
        <Setter Property='Foreground' Value='#E2E8F0'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='Padding' Value='10,6'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='MenuItem'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='5' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#282E42'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Foreground' Value='#64748B'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='ScrollBar'>
        <Setter Property='Width' Value='8'/>
        <Setter Property='MinWidth' Value='8'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ScrollBar'>
                    <Grid Background='Transparent'>
                        <Track x:Name='PART_Track' IsDirectionReversed='True'>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType='Thumb'>
                                            <Border Background='#333B52' CornerRadius='4' Margin='1,2'/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>";

            ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(xaml);
            window.Resources.MergedDictionaries.Add(dict);
        }

    }
}
