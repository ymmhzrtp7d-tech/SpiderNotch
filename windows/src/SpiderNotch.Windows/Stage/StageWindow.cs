// StageWindow.cs
// The see-through window under the pretend notch that holds the character's
// stage (StageView). It lets clicks pass straight through to your apps,
// except while the pointer is right on the character (NotchController
// switches that).

using SpiderNotch.Core;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows.Stage;

internal sealed class StageWindow : OverlayWindow
{
    private readonly StageView view = new();

    /// <summary>You clicked the character.</summary>
    public event Action? StickerClicked;
    /// <summary>The pointer left this window (only happens while it's clickable).</summary>
    public event Action? PointerLeft;

    public StageWindow()
    {
        Title = "SpiderNotch Character";
        ClickThrough = true;
        Content = view;
        view.StickerClicked += () => StickerClicked?.Invoke();
        view.PointerLeft += () => PointerLeft?.Invoke();
    }

    public StagePhase Phase => view.Phase;
    public bool IsOut => view.IsOut;
    public StageLayout? Layout => view.Layout;

    public bool CharacterHidden
    {
        get => view.CharacterHidden;
        set => view.CharacterHidden = value;
    }

    /// <summary>Lays everything out for a new monitor, size or character. It starts tucked away.</summary>
    public void Configure(StageLayout layout, Sticker art, MonitorInfo monitor)
    {
        Place(monitor, layout.PanelFrame);
        view.Configure(layout, art, monitor.Scale);
    }

    public void DropCharacter() => view.DropCharacter();
    public void Celebrate() => view.Celebrate();
    public void Poke(double deltaX) => view.Poke(deltaX);
    public void Climb(Action completion) => view.Climb(completion);
    public void HideNow() => view.HideNow();
    public void ShowHanging() => view.ShowHanging();

    /// <summary>Is this point (the monitor's DIPs) on the character right now, even mid-swing?</summary>
    public bool StickerContains(PointD screenPoint) => view.StickerContains(screenPoint);
}
