// IslandSection.cs
// Settings → Island & Glass (the Windows side of the Mac's IslandSettings):
// the glass look and the island's size, with a live preview over a busy
// "desktop" so you can see the text stays readable.
//
// Windows can't blur what's behind a window the way macOS does, so the glass
// is drawn as tinted, see-through glass. GlassSettings.Resolved(blurAvailable:
// false) keeps the same contrast floor, so the white text stays readable at
// every setting (the same rule as on the Mac).

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SpiderNotch.Core;
using SpiderNotch.Windows.Island;

namespace SpiderNotch.Windows.Settings;

internal static class IslandSection
{
    private static SettingsStore Store => AppServices.Settings;

    public static void Build(StackPanel page, Action<Action> addCleanup)
    {
        page.Children.Add(UI.Title("Island & Glass"));
        page.Children.Add(UI.Subtitle("How the island looks when it opens from the top of your screen. Changes show here and at the top of the screen straight away."));

        var preview = new IslandPreview();
        page.Children.Add(preview);

        // Glass.
        System.Windows.Controls.Slider? opacity = null;
        page.Children.Add(UI.Heading("Liquid Glass"));
        page.Children.Add(UI.Card(
            UI.Choice("Transparency", Preferences.Key.GlassTransparency,
                      Enum.GetValues<GlassTransparency>().Select(t => (Names.Of(t), GlassNames.Title(t))),
                      changed: value =>
                      {
                          // A preset also sets the opacity (as on the Mac).
                          GlassSettings.Choose(Names.Parse(value, GlassTransparency.Frosted), Store);
                          if (opacity != null) opacity.Value = Store.GetDouble(Preferences.Key.GlassOpacity);
                      }),
            UI.Segmented("Glass", Enum.GetValues<GlassTint>().Select(t => (t, GlassNames.Title(t))).ToList(),
                         () => Names.Parse(Store.GetString(Preferences.Key.GlassTint), GlassTint.Dark),
                         t => Store.Set(Preferences.Key.GlassTint, Names.Of(t))),
            UI.Slider("Effect intensity", Preferences.Key.GlassIntensity, 0, 1, UI.Percent),
            UI.Note("Text always stays readable, even over a white page: light and clear settings keep a soft dark shade behind the content. "
                    + "Windows can't blur what's behind the island, so the glass is see-through and tinted rather than frosted.")));

        page.Children.Add(UI.Heading("Fine-tune the glass"));
        page.Children.Add(UI.Card(
            UI.Slider("Glass opacity", Preferences.Key.GlassOpacity, 0, 1, UI.Percent, out var opacitySlider, "Clear … Solid"),
            UI.Slider("White tint", Preferences.Key.GlassWhiteTint, 0, 1, UI.Percent, "None … White"),
            UI.Slider("Border brightness", Preferences.Key.GlassBorder, 0, 1, UI.Percent, "Off … Bright"),
            UI.Slider("Reflection", Preferences.Key.GlassReflection, 0, 1, UI.Percent, "Off … Strong"),
            UI.Slider("Shadow", Preferences.Key.GlassShadow, 0, 1, UI.Percent, "Off … Deep"),
            UI.Slider("Corner roundness", Preferences.Key.GlassCornerRadius, 12, 44, UI.Points, "Square … Round")));
        opacity = opacitySlider;

        // Size.
        var applyingPreset = false;
        var sizeNote = UI.Note(SizeDescription(IslandSize.Current(Store).Preset));
        System.Windows.Controls.Slider? scale = null, width = null, height = null;
        SegmentedRefresh? presetRow = null;
        void MarkCustom(double _)
        {
            if (applyingPreset) return;
            Store.Set(Preferences.Key.IslandPreset, Names.Of(IslandPreset.Custom));
            sizeNote.Text = SizeDescription(IslandPreset.Custom);
            presetRow?.Refresh();
        }
        var presets = UI.Segmented("Size", Enum.GetValues<IslandPreset>().Select(p => (p, IslandNames.Title(p))).ToList(),
            () => IslandSize.Current(Store).Preset,
            p =>
            {
                applyingPreset = true;
                IslandSize.Choose(p, Store);
                var size = IslandSize.Current(Store);
                if (scale != null) scale.Value = size.Scale;
                if (width != null) width.Value = size.Width;
                if (height != null) height.Value = size.Height;
                sizeNote.Text = SizeDescription(p);
                applyingPreset = false;
            });
        presetRow = new SegmentedRefresh(presets);
        page.Children.Add(UI.Heading("Island size"));
        page.Children.Add(UI.Card(
            presets,
            sizeNote,
            UI.Slider("Overall scale", Preferences.Key.IslandScale, IslandSize.ScaleMin, IslandSize.ScaleMax, UI.Percent, out var scaleSlider, changed: MarkCustom),
            UI.Slider("Width", Preferences.Key.IslandWidth, 0, 2, UI.Percent, out var widthSlider, "Narrow … Wide", changed: MarkCustom),
            UI.Slider("Height", Preferences.Key.IslandHeight, 0, 2, UI.Percent, out var heightSlider, "Short … Tall", changed: MarkCustom),
            UI.Note("The island keeps its proportions and always grows down from the top of the screen. If a size wouldn't fit your screen, it's scaled down to fit.")));
        scale = scaleSlider;
        width = widthSlider;
        height = heightSlider;

        page.Children.Add(UI.Heading("Animation"));
        page.Children.Add(UI.Card(
            UI.Choice("Opening", Preferences.Key.IslandExpansion, Enum.GetValues<IslandExpansion>().Select(e => (Names.Of(e), IslandNames.Title(e)))),
            UI.Slider("Animation speed", Preferences.Key.IslandAnimationSpeed, 0.5, 2, UI.Times)));

        page.Children.Add(UI.Buttons(
            UI.Button("Try It at the Top of the Screen", AppServices.PostQuickSettings, accent: true),
            UI.Button("Reset Island to Defaults", () =>
            {
                foreach (var key in GlassSettings.Keys.Concat(IslandSize.Keys)) Store.Remove(key);
                (Window.GetWindow(page) as SettingsWindow)?.Reload();
            })));

        void OnChanged(string key)
        {
            if (GlassSettings.Keys.Contains(key) || IslandSize.Keys.Contains(key)) preview.Reload();
        }
        Store.Changed += OnChanged;
        addCleanup(() => Store.Changed -= OnChanged);
    }

    private static string SizeDescription(IslandPreset preset) => preset switch
    {
        IslandPreset.Minimal => "Compact: snug and a little smaller.",
        IslandPreset.Balanced => "Standard: the original size.",
        IslandPreset.Large => "Expanded: bigger and roomier.",
        IslandPreset.ExtraLarge => "Extra large: easiest to read and click.",
        _ => "Custom: your own scale, width and height.",
    };

    /// <summary>Re-checks the right button of a Segmented row after a setting changed elsewhere.</summary>
    private sealed class SegmentedRefresh
    {
        private readonly Grid row;
        public SegmentedRefresh(Grid row) => this.row = row;

        public void Refresh()
        {
            if (row.Children.OfType<StackPanel>().FirstOrDefault() is not { } panel) return;
            var preset = IslandSize.Current(Store).Preset;
            var buttons = panel.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().ToList();
            var values = Enum.GetValues<IslandPreset>();
            for (var i = 0; i < buttons.Count && i < values.Length; i++) buttons[i].IsChecked = values[i] == preset;
        }
    }
}

/// <summary>The top of a pretend screen with the island open over it (Now Playing), drawn with the saved glass and size.</summary>
internal sealed class IslandPreview : Border
{
    private const double ScreenWidth = 1000;
    private const double ScreenHeight = 300;

    private readonly Canvas screen = new() { Width = ScreenWidth, Height = ScreenHeight, ClipToBounds = true };
    private readonly IslandBackdrop backdrop = new();
    private readonly Grid content = new();

    public IslandPreview()
    {
        CornerRadius = new CornerRadius(10);
        ClipToBounds = true;
        Margin = new Thickness(0, 0, 0, 8);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        MaxWidth = 760;

        // A busy desktop: colour on the left, a white page on the right (the hardest case for white text).
        var wallpaper = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0x2E, 0x5E, 0xAA), 0));
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0xC2, 0x5B, 0x9B), 0.5));
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0xF6, 0xB2, 0x6B), 1));
        wallpaper.Freeze();
        screen.Background = wallpaper;
        var page = new Rectangle { Width = ScreenWidth * 0.42, Height = ScreenHeight, Fill = Brushes.White };
        Canvas.SetLeft(page, ScreenWidth * 0.58);
        screen.Children.Add(page);
        for (var line = 0; line < 9; line++)
        {
            var text = new Rectangle { Width = 300 - (line % 3) * 60, Height = 7, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(Color.FromRgb(0xD5, 0xD8, 0xDE)) };
            Canvas.SetLeft(text, ScreenWidth * 0.6);
            Canvas.SetTop(text, 40 + line * 24);
            screen.Children.Add(text);
        }
        screen.Children.Add(new TextBlock
        {
            Text = "Hello from your desktop",
            FontSize = 22,
            FontWeight = FontWeights.Heavy,
            Foreground = Brushes.White,
            Margin = new Thickness(40, 230, 0, 0),
        });

        screen.Children.Add(backdrop);
        screen.Children.Add(content);
        BuildSampleContent();
        Child = new Viewbox { Child = screen, Stretch = Stretch.Uniform };
        Reload();
    }

    /// <summary>Redraws with the saved glass and size settings.</summary>
    public void Reload()
    {
        var size = IslandSize.Current(AppServices.Settings);
        var geometry = NotchGeometry.ForScreen(new RectD(0, 0, ScreenWidth, ScreenHeight), StickerPosition.Center, 0, 1);
        var metrics = IslandMetrics.ForHover(IslandMode.NowPlaying, geometry, size, 0);
        backdrop.ReloadSettings();
        backdrop.Width = metrics.PanelFrame.Width;
        backdrop.Height = metrics.PanelFrame.Height;
        Canvas.SetLeft(backdrop, metrics.PanelFrame.X);
        Canvas.SetTop(backdrop, metrics.PanelFrame.Y);
        backdrop.SetNotchHeight(metrics.NotchRect.Height);
        backdrop.SetShape(IslandOutline.Island(metrics.IslandRect, backdrop.CornerRadius * Math.Clamp(metrics.Scale, 0.85, 1.25)));

        content.Width = metrics.ContentSize.Width;
        content.Height = metrics.ContentSize.Height;
        content.RenderTransform = new ScaleTransform(metrics.Scale, metrics.Scale);
        Canvas.SetLeft(content, metrics.PanelFrame.X + metrics.ContentRect.X);
        Canvas.SetTop(content, metrics.PanelFrame.Y + metrics.ContentRect.Y);
    }

    /// <summary>Pretend Now Playing content: artwork, a song, a progress bar.</summary>
    private void BuildSampleContent()
    {
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var art = new LinearGradientBrush(Color.FromRgb(0xFF, 0x8F, 0xB4), Color.FromRgb(0x7D, 0xB8, 0xFF), 45);
        art.Freeze();
        var artwork = new Border { Width = 96, Height = 96, CornerRadius = new CornerRadius(14), Background = art, Margin = new Thickness(16, 20, 16, 20), VerticalAlignment = VerticalAlignment.Top };
        content.Children.Add(artwork);
        var text = new StackPanel { Margin = new Thickness(0, 24, 18, 0) };
        text.Children.Add(new TextBlock { Text = "Song Title", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        text.Children.Add(new TextBlock { Text = "Artist Name · Music", FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(166, 255, 255, 255)), Margin = new Thickness(0, 2, 0, 14) });
        var track = new Grid { Height = 4, Margin = new Thickness(0, 0, 0, 12) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) });
        track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 110 });
        text.Children.Add(track);
        var controls = new TextBlock
        {
            Text = $"{IslandStyle.GlyphPrevious}      {IslandStyle.GlyphPause}      {IslandStyle.GlyphNext}",
            FontFamily = IslandStyle.Icons,
            FontSize = 18,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        text.Children.Add(controls);
        Grid.SetColumn(text, 1);
        content.Children.Add(text);
    }
}
