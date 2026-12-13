using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        private void InstallControlStyles(Grid root)
        {
            if (_pal.IsHighContrast) return;
            // The template is static. All brush tokens come from this window's palette.
            const string source = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='13'/>
    <Setter Property='MinWidth' Value='13'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
              <Track.DecreaseRepeatButton><RepeatButton Focusable='False' Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
              <Track.Thumb>
                <Thumb MinHeight='28'>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'>
                      <Border Background='Transparent'>
                        <Border Name='bar' Margin='4,2,4,2' CornerRadius='3' Background='@muted' Opacity='.68'/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bar' Property='Opacity' Value='1'/></Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
              <Track.IncreaseRepeatButton><RepeatButton Focusable='False' Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <ControlTemplate TargetType='RepeatButton' x:Key='Meter'>
    <Border Background='Transparent'>
      <Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}'/>
    </Border>
  </ControlTemplate>
  <Style TargetType='Slider'>
    <Setter Property='MinHeight' Value='25'/>
    <Setter Property='IsMoveToPointEnabled' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Slider'>
          <Grid Background='Transparent' Height='24'>
            <Track x:Name='PART_Track' Focusable='False'>
              <Track.DecreaseRepeatButton>
                <RepeatButton Command='Slider.DecreaseLarge' Template='{StaticResource Meter}' Background='@accent' Focusable='False'/>
              </Track.DecreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width='18' Height='18'>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'>
                      <Border BorderBrush='@accent' BorderThickness='4' Background='@card' CornerRadius='9'/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command='Slider.IncreaseLarge' Template='{StaticResource Meter}' Background='@line' Focusable='False'/>
              </Track.IncreaseRepeatButton>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
            string xaml = source.Replace("@muted",ToggleOffBg.Color.ToString())
                .Replace("@line",BorderSubtle.Color.ToString()).Replace("@accent",AccentBrush.Color.ToString())
                .Replace("@card",BgCard.Color.ToString());
            root.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml));
        }
    }
}
