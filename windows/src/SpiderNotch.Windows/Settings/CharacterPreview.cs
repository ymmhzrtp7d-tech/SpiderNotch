// CharacterPreview.cs
// The little live preview in Settings: a pretend notch at the top of a box with
// the character hanging from it, moving with your current style settings.
// Hover it to bump the character, click it to make it hop (like the Mac).

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpiderNotch.Core;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows.Settings;

internal sealed class CharacterPreview : Border
{
    private readonly StageView stage = new();
    private readonly Canvas holder = new() { ClipToBounds = true };
    private readonly SizeD size;
    private string characterID;
    private Point? lastPointer;
    private bool loaded;

    public CharacterPreview(string characterID, double width = 420, double height = 230)
    {
        this.characterID = characterID;
        size = new SizeD(width, height);
        Width = width;
        Height = height;
        CornerRadius = new CornerRadius(10);
        ClipToBounds = true;
        // A soft "desktop" so the white sticker edge and the thread both show.
        var wallpaper = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0x5B, 0x6E, 0xC9), 0));
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0xB0, 0x7C, 0xC6), 0.55));
        wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(0xF2, 0xA9, 0x8B), 1));
        wallpaper.Freeze();
        Background = wallpaper;
        holder.Width = width;
        holder.Height = height;
        holder.Children.Add(stage);
        Child = holder;
        Cursor = Cursors.Hand;
        ToolTip = "Hover to bump it, click to make it hop";

        Loaded += (_, _) =>
        {
            loaded = true;
            Reload(drop: true);
        };
        Unloaded += (_, _) =>
        {
            loaded = false;
            stage.HideNow(); // stops its animation loop
        };
        MouseMove += OnMouseMove;
        MouseLeave += (_, _) => lastPointer = null;
        MouseLeftButtonDown += (_, e) =>
        {
            if (stage.IsOut) stage.Celebrate();
            else stage.DropCharacter();
            e.Handled = true;
        };
    }

    /// <summary>Shows another character.</summary>
    public void Show(string id)
    {
        characterID = id;
        if (loaded) Reload(drop: true);
    }

    /// <summary>Picks up new style settings (size, motion, edge…).</summary>
    public void Reload(bool drop = false)
    {
        if (!loaded) return;
        var settings = SpiderSettings.Current(AppServices.Settings);
        var art = Characters.LoadSticker(characterID, settings.Border);
        // With "Sticker animation" off it hangs still here too, as it will at the top of the screen.
        var layout = StageLayout.Preview(size, settings.EffectiveMotion, art.Shape);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        stage.CharacterHidden = false;
        stage.Configure(layout, art, scale <= 0 ? 1 : scale);
        if (drop) stage.DropCharacter();
        else stage.ShowHanging();
    }

    private bool wasOnCharacter;
    private DateTime lastPoke = DateTime.MinValue;

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        // Like at the notch: bumping into the character (entering it) gives it a push.
        var point = e.GetPosition(stage);
        var onCharacter = stage.IsOut && stage.StickerContainsLocal(point);
        if (onCharacter && !wasOnCharacter && lastPointer is { } previous && (DateTime.UtcNow - lastPoke).TotalSeconds > 0.3)
        {
            lastPoke = DateTime.UtcNow;
            stage.Poke(point.X - previous.X);
        }
        wasOnCharacter = onCharacter;
        lastPointer = point;
    }
}
