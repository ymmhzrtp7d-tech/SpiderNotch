// CocoonActions.cs
// What the Cocoon's buttons do with files (the Windows side of the Mac's
// CocoonActions): open, show in File Explorer, copy, share (Windows' own
// Share sheet: Nearby Sharing, mail, apps… in place of AirDrop), drag out to
// another app, and pick files to add.

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Interop;
using SpiderNotch.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;

namespace SpiderNotch.Windows.Island;

internal static class CocoonActions
{
    public static void Open(IEnumerable<CocoonItem> items)
    {
        foreach (var item in items)
        {
            if (CocoonModel.CurrentPath(item) is { } path) AppServices.Open(path);
        }
    }

    /// <summary>Shows the files in File Explorer, selected.</summary>
    public static void Reveal(IEnumerable<CocoonItem> items)
    {
        foreach (var item in items.Take(5))
        {
            if (CocoonModel.CurrentPath(item) is not { } path) continue;
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            catch (Exception error)
            {
                Log.Write($"Couldn't show {path}: {error.Message}");
            }
        }
    }

    /// <summary>Copies the files, ready to paste in File Explorer or an app.</summary>
    public static void Copy(IEnumerable<CocoonItem> items)
    {
        var paths = new StringCollection();
        foreach (var item in items)
        {
            if (CocoonModel.CurrentPath(item) is { } path) paths.Add(path);
        }
        if (paths.Count == 0) return;
        try
        {
            System.Windows.Clipboard.SetFileDropList(paths);
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't copy: {error.Message}");
        }
    }

    /// <summary>Opens Windows' Share sheet for the files.</summary>
    public static void Share(IReadOnlyList<string> paths, Window owner)
    {
        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (existing.Count == 0) return;
        try
        {
            var hwnd = new WindowInteropHelper(owner).EnsureHandle();
            var manager = DataTransferManagerInterop.GetForWindow(hwnd);
            TypedEventHandler<DataTransferManager, DataRequestedEventArgs>? handler = null;
            handler = async (_, args) =>
            {
                manager.DataRequested -= handler;
                var deferral = args.Request.GetDeferral();
                try
                {
                    var request = args.Request.Data;
                    request.Properties.Title = existing.Count == 1 ? Path.GetFileName(existing[0]) : $"{existing.Count} items";
                    var storage = new List<IStorageItem>();
                    foreach (var path in existing)
                    {
                        storage.Add(Directory.Exists(path)
                            ? await StorageFolder.GetFolderFromPathAsync(path)
                            : await StorageFile.GetFileFromPathAsync(path));
                    }
                    request.SetStorageItems(storage);
                }
                catch (Exception error)
                {
                    args.Request.FailWithDisplayText("These files can't be shared.");
                    Log.Write($"Share failed: {error.Message}");
                }
                finally
                {
                    deferral.Complete();
                }
            };
            manager.DataRequested += handler;
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
        }
        catch (Exception error)
        {
            Log.Write($"Share sheet unavailable: {error.Message}");
            // Older Windows without the Share sheet: show the files instead.
            foreach (var path in existing.Take(3)) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
    }

    /// <summary>Drags tiles out of the island into another app (File Explorer, mail, a chat…).</summary>
    public static void DragOut(DependencyObject source, IEnumerable<CocoonItem> items)
    {
        var paths = items.Select(CocoonModel.CurrentPath).OfType<string>().ToArray();
        if (paths.Length == 0) return;
        var data = new DataObject(DataFormats.FileDrop, paths);
        try
        {
            DragDrop.DoDragDrop(source, data, DragDropEffects.Copy | DragDropEffects.Link | DragDropEffects.Move);
        }
        catch (Exception error)
        {
            Log.Write($"Drag failed: {error.Message}");
        }
    }

    public static IReadOnlyList<string> PickFiles(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add to the Cocoon",
            Multiselect = true,
            CheckFileExists = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : Array.Empty<string>();
    }

    /// <summary>The files in a drop (File Explorer, the desktop, most apps).</summary>
    public static IReadOnlyList<string> Paths(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files) return files;
        return Array.Empty<string>();
    }
}
