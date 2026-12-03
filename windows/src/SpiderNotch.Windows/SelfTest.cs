// SelfTest.cs
// "SpiderNotch.exe --self-test": a quick run through the app on a real
// Windows desktop, for CI (the Windows side of scripts/smoke-test.sh, which
// only checks that the Mac app keeps running). It opens every Settings page,
// drops the character, opens the island in each mode, makes and deletes a
// photo sticker and a picture sticker, then quits. The exit code is 0 when
// nothing went wrong, 1 otherwise; details go to the log.
//
// Run it with SPIDERNOTCH_SUPPORT_FOLDER pointing at an empty folder, so your
// own settings and stickers are never touched.

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SpiderNotch.Core;
using SpiderNotch.Windows.Settings;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows;

internal static class SelfTest
{
    public static bool IsRunning { get; private set; }
    private static int failures;

    /// <summary>Something went wrong somewhere in the app (counted while the self-test runs).</summary>
    public static void Failed(string what)
    {
        if (!IsRunning) return;
        failures++;
        Log.Write($"Self-test: FAILED: {what}");
    }

    public static void Start(App app)
    {
        IsRunning = true;
        Log.Write("Self-test: starting");
        var steps = new List<(string Name, Action Run)>();
        foreach (var section in new[] { "characters", "stickers", "style", "island", "nowplaying", "cocoon", "general", "updates", "about" })
        {
            steps.Add(($"Settings → {section}", () => SettingsWindow.ShowSection(section)));
        }
        steps.Add(("Make a photo sticker", MakePhotoSticker));
        steps.Add(("Settings → stickers (with a sticker)", () => SettingsWindow.ShowSection("stickers")));
        steps.Add(("Make a picture sticker", MakePictureSticker));
        steps.Add(("Use the picture sticker", () => Characters.Select(AppServices.Stickers.Stickers.First(s => !s.IsPhoto).CharacterID)));
        steps.Add(("Drop the character", () => AppServices.PostDemo()));
        steps.Add(("Delete the stickers", DeleteStickers));
        steps.Add(("Settings → characters (back to the spider)", () => SettingsWindow.ShowSection("characters")));
        steps.Add(("Island: Quick Settings", AppServices.PostQuickSettings));
        steps.Add(("Island: Cocoon", AppServices.PostCocoon));
        steps.Add(("Island: app switcher", AppServices.PostAppSwitcher));
        steps.Add(("Reset customization", () => Preferences.ResetCustomization(AppServices.Settings)));

        var index = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1.2) };
        timer.Tick += (_, _) =>
        {
            if (index >= steps.Count)
            {
                timer.Stop();
                foreach (var window in app.Windows.OfType<Window>().ToList())
                {
                    if (window is SettingsWindow) window.Close();
                }
                Log.Write(failures == 0 ? "Self-test: passed" : $"Self-test: {failures} problem(s)");
                app.Quit(failures == 0 ? 0 : 1);
                return;
            }
            var (name, run) = steps[index++];
            Log.Write($"Self-test: {name}");
            try
            {
                run();
            }
            catch (Exception error)
            {
                Failed($"{name}: {error}");
            }
        };
        timer.Start();
    }

    /// <summary>A made-up "photo": a colourful gradient with a face-ish circle (no real photo needed).</summary>
    private static BitmapSource TestPhoto(int width, int height, bool seeThrough)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            if (!seeThrough)
            {
                context.DrawRectangle(new LinearGradientBrush(Colors.SkyBlue, Colors.Orange, 45), null, new Rect(0, 0, width, height));
            }
            context.DrawEllipse(Brushes.Gold, new Pen(Brushes.Black, 6), new Point(width / 2.0, height / 2.0), width * 0.3, height * 0.3);
            context.DrawEllipse(Brushes.Black, null, new Point(width * 0.4, height * 0.45), width * 0.03, width * 0.03);
            context.DrawEllipse(Brushes.Black, null, new Point(width * 0.6, height * 0.45), width * 0.03, width * 0.03);
        }
        return StickerArt.Render(visual, width, height);
    }

    private static void MakePhotoSticker()
    {
        var edit = new PhotoStickerEdit { Zoom = 1.3, OffsetX = 0.05, OffsetY = -0.04, RingStyle = "dotted", RingColor = "#FF8FB4" };
        var sticker = StickerTools.SavePhotoSticker(null, "Self-test photo", TestPhoto(1200, 900, seeThrough: false), edit);
        Check(File.Exists(AppServices.Stickers.StickerPath(sticker.ID)), "the photo sticker's picture was written");
        Check(sticker.SourceFile == "source.jpg", "the photo was kept as JPEG");
        Check(Characters.Thumbnail(sticker.CharacterID) != null, "the photo sticker has a thumbnail");
        var loaded = Characters.LoadSticker(sticker.CharacterID, BorderStyle.White);
        Check(loaded.IsPhoto, "a photo sticker loads as a photo (never squashed)");
        Check(Math.Abs(loaded.AspectRatio - 1) < 0.05, "a photo sticker stays round");
    }

    private static void MakePictureSticker()
    {
        var path = Path.Combine(Path.GetTempPath(), $"SpiderNotch self-test {Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, StickerArt.PngData(TestPhoto(400, 500, seeThrough: true)));
        try
        {
            var sticker = StickerTools.AddPicture(path);
            Check(!sticker.IsPhoto, "a picture sticker isn't a photo");
            Check(Characters.Exists(sticker.CharacterID), "the picture sticker can be found");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void DeleteStickers()
    {
        foreach (var sticker in AppServices.Stickers.Stickers.ToList()) StickerTools.Delete(sticker);
        Check(AppServices.Stickers.Stickers.Count == 0, "the stickers were deleted");
        Check(Characters.CurrentID == Preferences.Default.CharacterID, "deleting the character in use goes back to the spider");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) Failed(what);
    }
}
