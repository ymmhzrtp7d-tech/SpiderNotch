// IslandAppearance.cs
// The island's glass look and its size, as saved settings. A port of the Mac
// app's IslandAppearance.swift: same names, same numbers, same rules.
//
// Readability rule: the island's text is white. However light and clear the
// glass is set, Resolved() keeps a dark "contrast floor" behind the content, so
// text stays readable even over a white page.
//
// About blur on Windows: Windows can't blur what's behind a free-form,
// see-through window like the island. So the Windows app asks for
// Resolved(blurAvailable: false): the readability floor then assumes a plain
// white page shows through, and the glass is shaded a little darker instead.

namespace SpiderNotch.Core;

public enum GlassTransparency { Transparent, Clear, Medium, Frosted, Opaque, Solid }

public enum GlassTint { Dark, Neutral, Light, White }

public static class GlassNames
{
    public static string Title(GlassTransparency value) => value switch
    {
        GlassTransparency.Transparent => "Fully Transparent",
        GlassTransparency.Clear => "Clear Glass",
        GlassTransparency.Medium => "Medium",
        GlassTransparency.Frosted => "Frosted Glass",
        GlassTransparency.Opaque => "More Opaque",
        _ => "Solid (Classic Black)",
    };

    /// <summary>What picking a transparency sets the blur and opacity sliders to.</summary>
    public static (double Blur, double Opacity) PresetValues(GlassTransparency value) => value switch
    {
        GlassTransparency.Transparent => (0.0, 0.0),
        GlassTransparency.Clear => (0.0, 0.2),
        GlassTransparency.Medium => (1.0, 0.15),
        GlassTransparency.Frosted => (1.0, 0.4),
        GlassTransparency.Opaque => (1.0, 0.75),
        _ => (0.0, 1.0),
    };

    public static string Title(GlassTint value) => value switch
    {
        GlassTint.Dark => "Dark",
        GlassTint.Neutral => "Neutral",
        GlassTint.Light => "Light",
        _ => "Bright White",
    };

    /// <summary>How white the tint is (0 = black, 1 = white).</summary>
    public static double Level(GlassTint value) => value switch
    {
        GlassTint.Dark => 0.02,
        GlassTint.Neutral => 0.22,
        GlassTint.Light => 0.62,
        _ => 0.95,
    };
}

public sealed record GlassSettings
{
    public GlassTransparency Transparency { get; init; } = GlassTransparency.Frosted;
    public GlassTint Tint { get; init; } = GlassTint.Dark;
    public double Intensity { get; init; } = 0.6;
    public double Blur { get; init; } = 1.0;
    public double Opacity { get; init; } = 0.45;
    public double WhiteTint { get; init; }
    public double Border { get; init; } = 0.45;
    public double Reflection { get; init; } = 0.45;
    public double Shadow { get; init; } = 0.5;
    public double CornerRadius { get; init; } = 30;

    public static readonly IReadOnlyList<string> Keys = new[]
    {
        Preferences.Key.GlassTransparency, Preferences.Key.GlassTint, Preferences.Key.GlassIntensity,
        Preferences.Key.GlassBlur, Preferences.Key.GlassOpacity, Preferences.Key.GlassWhiteTint,
        Preferences.Key.GlassBorder, Preferences.Key.GlassReflection, Preferences.Key.GlassShadow,
        Preferences.Key.GlassCornerRadius,
    };

    public static IReadOnlyDictionary<string, object> DefaultValues
    {
        get
        {
            var d = new GlassSettings();
            return new Dictionary<string, object>
            {
                [Preferences.Key.GlassTransparency] = Names.Of(d.Transparency),
                [Preferences.Key.GlassTint] = Names.Of(d.Tint),
                [Preferences.Key.GlassIntensity] = d.Intensity,
                [Preferences.Key.GlassBlur] = d.Blur,
                [Preferences.Key.GlassOpacity] = d.Opacity,
                [Preferences.Key.GlassWhiteTint] = d.WhiteTint,
                [Preferences.Key.GlassBorder] = d.Border,
                [Preferences.Key.GlassReflection] = d.Reflection,
                [Preferences.Key.GlassShadow] = d.Shadow,
                [Preferences.Key.GlassCornerRadius] = d.CornerRadius,
            };
        }
    }

    public static GlassSettings Current(SettingsStore store)
    {
        var d = new GlassSettings();
        double Number(string key, double fallback, double low, double high) =>
            store.GetNumberOrNull(key) is double value ? MathX.Clamp(value, low, high) : fallback;
        return new GlassSettings
        {
            Transparency = Names.Parse(store.GetString(Preferences.Key.GlassTransparency), d.Transparency),
            Tint = Names.Parse(store.GetString(Preferences.Key.GlassTint), d.Tint),
            Intensity = Number(Preferences.Key.GlassIntensity, d.Intensity, 0, 1),
            Blur = Number(Preferences.Key.GlassBlur, d.Blur, 0, 1),
            Opacity = Number(Preferences.Key.GlassOpacity, d.Opacity, 0, 1),
            WhiteTint = Number(Preferences.Key.GlassWhiteTint, d.WhiteTint, 0, 1),
            Border = Number(Preferences.Key.GlassBorder, d.Border, 0, 1),
            Reflection = Number(Preferences.Key.GlassReflection, d.Reflection, 0, 1),
            Shadow = Number(Preferences.Key.GlassShadow, d.Shadow, 0, 1),
            CornerRadius = Number(Preferences.Key.GlassCornerRadius, d.CornerRadius, 12, 44),
        };
    }

    /// <summary>Picks a transparency preset: it also sets the blur and opacity sliders.</summary>
    public static void Choose(GlassTransparency transparency, SettingsStore store)
    {
        var (blur, opacity) = GlassNames.PresetValues(transparency);
        store.Set(Preferences.Key.GlassTransparency, Names.Of(transparency));
        store.Set(Preferences.Key.GlassBlur, blur);
        store.Set(Preferences.Key.GlassOpacity, opacity);
    }

    /// <summary>What to draw. <paramref name="blurAvailable"/> is false on Windows (see the top of this file).</summary>
    public ResolvedGlass Resolved(bool blurAvailable = true)
    {
        var strength = 0.35 + Intensity * 0.65; // the intensity slider scales the whole effect
        var solid = Transparency == GlassTransparency.Solid;
        var usesBlur = blurAvailable && !solid && Blur >= 0.5;
        var light = Tint is GlassTint.Light or GlassTint.White;
        var level = GlassNames.Level(Tint);
        var tintLevel = Math.Min(1, level + WhiteTint * (1 - level));
        var tintAlpha = solid ? 1 : Math.Min(1, Opacity * (0.75 + strength * 0.35));
        // How light the glass can get with a white page behind it.
        var behind = usesBlur ? ResolvedGlass.MaterialLightness(light) : 1;
        var lightness = behind * (1 - tintAlpha) + tintLevel * tintAlpha;
        var floor = lightness > ResolvedGlass.MaxLightness ? 1 - ResolvedGlass.MaxLightness / lightness : 0;
        return new ResolvedGlass(
            UsesMaterial: usesBlur,
            LightMaterial: light,
            TintWhite: tintLevel,
            TintAlpha: tintAlpha,
            ContrastFloor: MathX.Clamp(floor, 0, 0.95),
            BorderAlpha: solid ? Border * 0.25 : Border * strength * 0.55,
            ReflectionAlpha: solid ? 0 : Reflection * strength * 0.35,
            ShadowOpacity: Shadow * 0.55,
            CornerRadius: CornerRadius);
    }
}

/// <summary>The glass, worked out into what to draw.</summary>
public readonly record struct ResolvedGlass(
    bool UsesMaterial,
    bool LightMaterial,
    double TintWhite,
    double TintAlpha,
    double ContrastFloor,
    double BorderAlpha,
    double ReflectionAlpha,
    double ShadowOpacity,
    double CornerRadius)
{
    /// <summary>The lightest the glass may look behind white text (0 = black, 1 = white).</summary>
    public const double MaxLightness = 0.35;

    /// <summary>How light the system blur material looks over a white page.</summary>
    public static double MaterialLightness(bool light) => light ? 0.5 : 0.27;

    /// <summary>How light the glass looks over a white page, after the contrast floor.</summary>
    public double WorstCaseLightness
    {
        get
        {
            var behind = UsesMaterial ? MaterialLightness(LightMaterial) : 1;
            var glass = behind * (1 - TintAlpha) + TintWhite * TintAlpha;
            return glass * (1 - ContrastFloor);
        }
    }
}

public enum IslandPreset { Minimal, Balanced, Large, ExtraLarge, Custom }

public enum IslandExpansion { Bouncy, Smooth, Instant }

public static class IslandNames
{
    public static string Title(IslandPreset preset) => preset switch
    {
        IslandPreset.Minimal => "Minimal",
        IslandPreset.Balanced => "Balanced",
        IslandPreset.Large => "Large",
        IslandPreset.ExtraLarge => "Extra Large",
        _ => "Custom",
    };

    public static (double Scale, double Width, double Height)? Values(IslandPreset preset) => preset switch
    {
        IslandPreset.Minimal => (0.88, 0.5, 0.6),
        IslandPreset.Balanced => (1.0, 1.0, 1.0),
        IslandPreset.Large => (1.12, 1.25, 1.2),
        IslandPreset.ExtraLarge => (1.25, 1.5, 1.4),
        _ => null,
    };

    public static string Title(IslandExpansion expansion) => expansion switch
    {
        IslandExpansion.Bouncy => "Bouncy",
        IslandExpansion.Smooth => "Smooth",
        _ => "Instant",
    };
}

public sealed record IslandSize
{
    public IslandPreset Preset { get; init; } = IslandPreset.Balanced;
    public double Scale { get; init; } = 1.0;
    public double Width { get; init; } = 1.0;
    public double Height { get; init; } = 1.0;
    public double AnimationSpeed { get; init; } = 1.0;
    public IslandExpansion Expansion { get; init; } = IslandExpansion.Bouncy;

    public const double ScaleMin = 0.8, ScaleMax = 1.35;

    public static readonly IReadOnlyList<string> Keys = new[]
    {
        Preferences.Key.IslandPreset, Preferences.Key.IslandScale, Preferences.Key.IslandWidth,
        Preferences.Key.IslandHeight, Preferences.Key.IslandAnimationSpeed, Preferences.Key.IslandExpansion,
    };

    public static IReadOnlyDictionary<string, object> DefaultValues
    {
        get
        {
            var d = new IslandSize();
            return new Dictionary<string, object>
            {
                [Preferences.Key.IslandPreset] = Names.Of(d.Preset),
                [Preferences.Key.IslandScale] = d.Scale,
                [Preferences.Key.IslandWidth] = d.Width,
                [Preferences.Key.IslandHeight] = d.Height,
                [Preferences.Key.IslandAnimationSpeed] = d.AnimationSpeed,
                [Preferences.Key.IslandExpansion] = Names.Of(d.Expansion),
            };
        }
    }

    public static IslandSize Current(SettingsStore store)
    {
        var d = new IslandSize();
        double Number(string key, double fallback, double low, double high) =>
            store.GetNumberOrNull(key) is double value ? MathX.Clamp(value, low, high) : fallback;
        return new IslandSize
        {
            Preset = Names.Parse(store.GetString(Preferences.Key.IslandPreset), d.Preset),
            Scale = Number(Preferences.Key.IslandScale, d.Scale, ScaleMin, ScaleMax),
            Width = Number(Preferences.Key.IslandWidth, d.Width, 0, 2),
            Height = Number(Preferences.Key.IslandHeight, d.Height, 0, 2),
            AnimationSpeed = Number(Preferences.Key.IslandAnimationSpeed, d.AnimationSpeed, 0.5, 2),
            Expansion = Names.Parse(store.GetString(Preferences.Key.IslandExpansion), d.Expansion),
        };
    }

    /// <summary>Picks a size preset (it also sets the sliders). Custom keeps your sliders as they are.</summary>
    public static void Choose(IslandPreset preset, SettingsStore store)
    {
        store.Set(Preferences.Key.IslandPreset, Names.Of(preset));
        if (IslandNames.Values(preset) is not { } values) return;
        store.Set(Preferences.Key.IslandScale, values.Scale);
        store.Set(Preferences.Key.IslandWidth, values.Width);
        store.Set(Preferences.Key.IslandHeight, values.Height);
    }

    /// <summary>The spring the island grows and shrinks with (null: no animation).</summary>
    public (double Stiffness, double DampingRatio)? Spring(bool bouncy)
    {
        var speed = AnimationSpeed;
        return Expansion switch
        {
            IslandExpansion.Instant => null,
            IslandExpansion.Smooth => (420 * speed * speed, 1.0),
            _ => ((bouncy ? 320 : 420) * speed * speed, bouncy ? 0.7 : 1.0),
        };
    }
}
