// QuickSettingsView.cs
// Quick Settings: the slider tab in the island (the Windows side of the Mac's
// QuickSettingsView). The few settings you change most (character on/off,
// glass, island size) with links to the full Settings for everything else.
// (The Mac's Performance Center reads Apple hardware, so it isn't here.)

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Island;

/// <summary>Quick Settings' state that isn't saved.</summary>
internal sealed class QuickSettingsModel
{
    public static QuickSettingsModel Shared { get; } = new();

    /// <summary>You're dragging a slider: stay open.</summary>
    public bool IsInteracting { get; set; }
    /// <summary>You clicked inside: wait longer before closing.</summary>
    public bool Engaged { get; set; }

    public void WillAppear() => Engaged = false;

    public void DidDisappear()
    {
        Engaged = false;
        IsInteracting = false;
    }
}

internal sealed class QuickSettingsView : Grid
{
    public static readonly SizeD ContentSize = ContentSizes.QuickSettings;

    private readonly QuickSettingsModel model = QuickSettingsModel.Shared;
    private readonly Image characterImage = new() { Width = 44, Height = 44, Stretch = Stretch.Uniform };
    private readonly TextBlock characterName = IslandStyle.Label("", 12, IslandStyle.White, FontWeights.SemiBold);
    private readonly IslandButton showToggle = Chip("Show");
    private readonly IslandButton animateToggle = Chip("Animate");
    private readonly WrapPanel transparency = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel tint = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel sizes = new() { Orientation = Orientation.Horizontal };
    private readonly IslandSlider glassStrength = new() { Width = 150 };

    public QuickSettingsView()
    {
        Width = ContentSize.Width;
        Height = ContentSize.Height;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });

        // Character.
        var character = new StackPanel();
        character.Children.Add(Heading("Character"));
        var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
        RenderOptions.SetBitmapScalingMode(characterImage, BitmapScalingMode.HighQuality);
        who.Children.Add(characterImage);
        characterName.VerticalAlignment = VerticalAlignment.Center;
        characterName.Margin = new Thickness(8, 0, 0, 0);
        characterName.MaxWidth = 96;
        who.Children.Add(characterName);
        character.Children.Add(who);
        var toggles = new StackPanel { Orientation = Orientation.Horizontal };
        showToggle.Margin = new Thickness(0, 0, 6, 0);
        toggles.Children.Add(showToggle);
        toggles.Children.Add(animateToggle);
        character.Children.Add(toggles);
        var change = IslandStyle.PillButton("", "Change…", 22);
        change.HorizontalAlignment = HorizontalAlignment.Left;
        change.Margin = new Thickness(0, 6, 0, 0);
        change.Pressed += () => AppServices.PostOpenSettings("characters");
        character.Children.Add(change);
        SetColumn(character, 0);
        Children.Add(character);

        // Glass.
        var glass = new StackPanel();
        glass.Children.Add(Heading("Glass"));
        transparency.Margin = new Thickness(0, 4, 0, 4);
        glass.Children.Add(transparency);
        glass.Children.Add(tint);
        var strengthRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var strengthLabel = IslandStyle.Label("Effect", 11, IslandStyle.Secondary);
        strengthLabel.Width = 44;
        strengthLabel.VerticalAlignment = VerticalAlignment.Center;
        strengthRow.Children.Add(strengthLabel);
        strengthRow.Children.Add(glassStrength);
        glass.Children.Add(strengthRow);
        SetColumn(glass, 2);
        Children.Add(glass);

        // Island size and links.
        var island = new StackPanel();
        island.Children.Add(Heading("Island size"));
        sizes.Margin = new Thickness(0, 4, 0, 8);
        island.Children.Add(sizes);
        foreach (var (glyph, text, action) in new (string, string, Action)[]
                 {
                     (IslandStyle.GlyphApps, "App Switcher", AppServices.PostAppSwitcher),
                     (IslandStyle.GlyphSettings, "Settings…", () => AppServices.PostOpenSettings("island")),
                 })
        {
            var button = IslandStyle.PillButton(glyph, text, 24);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 0, 5);
            button.Pressed += action;
            island.Children.Add(button);
        }
        SetColumn(island, 4);
        Children.Add(island);

        showToggle.Pressed += () => Toggle(Preferences.Key.StickerVisible);
        animateToggle.Pressed += () => Toggle(Preferences.Key.StickerAnimated);
        glassStrength.Interaction += active => model.IsInteracting = active;
        glassStrength.ValueChanging += value =>
        {
            model.Engaged = true;
            AppServices.Settings.Set(Preferences.Key.GlassIntensity, value);
        };
    }

    private static TextBlock Heading(string text) => IslandStyle.Label(text.ToUpperInvariant(), 10, IslandStyle.Tertiary, FontWeights.SemiBold);

    private static IslandButton Chip(string text) => new(true)
    {
        Height = 22,
        Padding = new Thickness(10, 0, 10, 0),
        CornerRadius = new CornerRadius(11),
        Child = IslandStyle.Label(text, 11, IslandStyle.White, FontWeights.SemiBold),
    };

    private void Toggle(string key)
    {
        model.Engaged = true;
        AppServices.Settings.Set(key, !AppServices.Settings.GetBool(key));
        Refresh();
    }

    public void WillAppear()
    {
        model.WillAppear();
        Refresh();
    }

    public void DidHide() => model.DidDisappear();

    public void Refresh()
    {
        var settings = AppServices.Settings;
        var id = Characters.CurrentID;
        characterImage.Source = Characters.Thumbnail(id);
        characterName.Text = Characters.DisplayName(id);
        SetChip(showToggle, settings.GetBool(Preferences.Key.StickerVisible));
        SetChip(animateToggle, settings.GetBool(Preferences.Key.StickerAnimated));

        var glass = GlassSettings.Current(settings);
        transparency.Children.Clear();
        foreach (var choice in Enum.GetValues<GlassTransparency>())
        {
            var chip = SmallChip(GlassNames.Title(choice), glass.Transparency == choice);
            chip.Pressed += () =>
            {
                model.Engaged = true;
                GlassSettings.Choose(choice, settings);
                Refresh();
            };
            transparency.Children.Add(chip);
        }
        tint.Children.Clear();
        foreach (var choice in Enum.GetValues<GlassTint>())
        {
            var level = (byte)Math.Round(GlassNames.Level(choice) * 255);
            var swatch = new IslandButton(true)
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 6, 0),
                Resting = IslandStyle.Frozen(Color.FromRgb(level, level, level)),
                BorderBrush = glass.Tint == choice ? Brushes.White : IslandStyle.Tertiary,
                BorderThickness = new Thickness(glass.Tint == choice ? 2 : 1),
                ToolTip = GlassNames.Title(choice),
            };
            swatch.Pressed += () =>
            {
                model.Engaged = true;
                settings.Set(Preferences.Key.GlassTint, Names.Of(choice));
                Refresh();
            };
            tint.Children.Add(swatch);
        }
        glassStrength.Value = glass.Intensity;

        var size = IslandSize.Current(settings);
        sizes.Children.Clear();
        foreach (var (preset, label) in new[] { (IslandPreset.Minimal, "S"), (IslandPreset.Balanced, "M"), (IslandPreset.Large, "L"), (IslandPreset.ExtraLarge, "XL") })
        {
            var chip = SmallChip(label, size.Preset == preset);
            chip.Width = 30;
            chip.ToolTip = IslandNames.Title(preset);
            chip.Pressed += () =>
            {
                model.Engaged = true;
                IslandSize.Choose(preset, settings);
                        Refresh();
            };
            sizes.Children.Add(chip);
        }
    }

    private static IslandButton SmallChip(string text, bool chosen)
    {
        var chip = new IslandButton(true)
        {
            Height = 20,
            Padding = new Thickness(7, 0, 7, 0),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 4, 4),
            Child = IslandStyle.Label(text, 10.5, chosen ? Brushes.Black : IslandStyle.White, FontWeights.SemiBold),
        };
        chip.Child.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        if (chosen) chip.Resting = Brushes.White;
        return chip;
    }

    private static void SetChip(IslandButton chip, bool on)
    {
        chip.Resting = on ? Brushes.White : IslandStyle.Fill;
        if (chip.Child is TextBlock text) text.Foreground = on ? Brushes.Black : IslandStyle.White;
    }
}
