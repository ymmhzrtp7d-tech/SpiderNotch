// CocoonModel.cs
// Everything the Cocoon shows that isn't saved (the Windows side of the Mac's
// CocoonModel): the filter and search, the selection, the drop zones while you
// drag files in, and whether it should stay open. The files themselves live in
// CocoonStore (Core), in the same Cocoon.json format as on the Mac.

using System.Runtime.InteropServices;
using System.Windows;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Island;

internal enum CocoonFilter { All, Pinned, Recent, Downloads }

/// <summary>The big drop targets while you drag files to the notch.</summary>
internal enum CocoonDropZone { Share, Keep, Pin }

internal sealed class CocoonModel
{
    public static CocoonModel Shared { get; } = new();

    public CocoonFilter Filter { get; set; } = CocoonFilter.All;
    public string Search { get; set; } = "";
    public HashSet<Guid> Selection { get; } = new();
    public CocoonDropZone? TargetedZone { get; set; }
    /// <summary>The pin button: stays open until you unpin it or press Esc.</summary>
    public bool PinnedOpen { get; set; }
    /// <summary>A tile you're dragging out to another app.</summary>
    public Guid? DraggingID { get; set; }
    /// <summary>You clicked inside: stay open a little longer when the pointer leaves.</summary>
    public bool Engaged { get; set; }
    /// <summary>Opened from the tray menu: stays until you click outside or press Esc.</summary>
    public bool StayUntilClickOutside { get; set; }
    /// <summary>Files that just arrived (they flash briefly).</summary>
    public HashSet<Guid> JustAdded { get; } = new();

    private bool isDraggingFiles;
    /// <summary>Files are being dragged towards the notch: show the drop zones.</summary>
    public bool IsDraggingFiles
    {
        get => isDraggingFiles;
        set
        {
            if (isDraggingFiles == value) return;
            isDraggingFiles = value;
            if (!value) TargetedZone = null;
            Changed?.Invoke();
        }
    }

    public IReadOnlyList<CocoonItem> Downloads { get; private set; } = Array.Empty<CocoonItem>();
    private readonly Dictionary<string, Guid> downloadIDs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Something the view shows changed.</summary>
    public event Action? Changed;

    public CocoonStore Store => AppServices.Cocoon;

    private CocoonModel()
    {
    }

    public void Attach() => Store.Changed += () => Changed?.Invoke();

    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>The drag ended (the button was let go, wherever).</summary>
    public void EndDrag()
    {
        IsDraggingFiles = false;
        TargetedZone = null;
        DraggingID = null;
    }

    /// <summary>Called every time the Cocoon opens.</summary>
    public void WillAppear()
    {
        Store.Refresh();
        RefreshDownloads();
        Selection.RemoveWhere(id => Store.Item(id) == null && Downloads.All(d => d.ID != id));
        if (Filter == CocoonFilter.Downloads && !ShowsDownloadsFilter) Filter = CocoonFilter.All;
        Changed?.Invoke();
    }

    public void DidDisappear()
    {
        Engaged = false;
        StayUntilClickOutside = false;
        isDraggingFiles = false;
        TargetedZone = null;
        DraggingID = null;
    }

    public bool ShowsDownloadsFilter => AppServices.Settings.GetBool(Preferences.Key.CocoonShowDownloads);
    public bool ShowsSearch => Store.Items.Count > 6 || Search.Length > 0;

    public void RefreshDownloads()
    {
        if (!ShowsDownloadsFilter)
        {
            Downloads = Array.Empty<CocoonItem>();
            return;
        }
        Downloads = RecentDownloads.Newest(DownloadsFolder).Select(path =>
        {
            if (!downloadIDs.TryGetValue(path, out var id))
            {
                id = Guid.NewGuid();
                downloadIDs[path] = id;
            }
            return new CocoonItem
            {
                ID = id,
                Path = path,
                Name = CocoonStore.DisplayName(path),
                IsDirectory = Directory.Exists(path),
                AddedAt = DateTime.UtcNow,
            };
        }).ToList();
    }

    // MARK: - What's shown

    private bool Matches(CocoonItem item)
    {
        var query = Search.Trim();
        return query.Length == 0 || item.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    public IReadOnlyList<CocoonItem> PinnedShown =>
        Filter is CocoonFilter.All or CocoonFilter.Pinned ? Store.Pinned.Where(Matches).ToList() : Array.Empty<CocoonItem>();

    public IReadOnlyList<CocoonItem> RecentShown =>
        Filter is CocoonFilter.All or CocoonFilter.Recent ? Store.Recent.Where(Matches).ToList() : Array.Empty<CocoonItem>();

    public IReadOnlyList<CocoonItem> DownloadsShown =>
        Filter == CocoonFilter.Downloads ? Downloads.Where(Matches).ToList() : Array.Empty<CocoonItem>();

    public bool IsMissing(CocoonItem item) => Store.Missing.Contains(item.ID);

    public bool IsStored(Guid id) => Store.Item(id) != null;

    /// <summary>The selected items, in the order they're shown.</summary>
    public IReadOnlyList<CocoonItem> SelectedItems => Store.Items.Concat(Downloads).Where(item => Selection.Contains(item.ID)).ToList();

    public bool SelectionIsPinned
    {
        get
        {
            var items = SelectedItems;
            return items.Count > 0 && items.All(i => i.Pinned);
        }
    }

    // MARK: - Clicking tiles

    public void Click(CocoonItem item, bool extend)
    {
        Engaged = true;
        if (extend)
        {
            if (!Selection.Remove(item.ID)) Selection.Add(item.ID);
        }
        else
        {
            Selection.Clear();
            Selection.Add(item.ID);
        }
        Changed?.Invoke();
    }

    public void ClearSelection()
    {
        Selection.Clear();
        Changed?.Invoke();
    }

    // MARK: - Actions

    public void Open() => CocoonActions.Open(SelectedItems);
    public void Reveal() => CocoonActions.Reveal(SelectedItems);
    public void Copy() => CocoonActions.Copy(SelectedItems);

    public void Share(Window owner)
    {
        Engaged = true;
        CocoonActions.Share(SelectedItems.Select(CurrentPath).OfType<string>().ToList(), owner);
    }

    public void TogglePin()
    {
        Engaged = true;
        var items = SelectedItems;
        if (items.Count == 0) return;
        var pin = !SelectionIsPinned;
        // Downloads become real Cocoon items when you pin them.
        var fromDownloads = items.Where(i => !IsStored(i.ID)).Select(i => i.Path).ToList();
        var added = fromDownloads.Count > 0 ? Store.Add(fromDownloads, pin: true) : Array.Empty<Guid>();
        Store.SetPinned(items.Where(i => IsStored(i.ID)).Select(i => i.ID), pin);
        foreach (var id in added) Selection.Add(id);
        Changed?.Invoke();
    }

    /// <summary>Takes the selected files out of the Cocoon (the files themselves stay where they are).</summary>
    public void Remove()
    {
        Engaged = true;
        Store.Remove(Selection.Where(IsStored).ToList());
        Selection.Clear();
        Changed?.Invoke();
    }

    public void ClearRecent()
    {
        Engaged = true;
        Store.ClearRecent();
        Selection.RemoveWhere(id => !IsStored(id));
        Changed?.Invoke();
    }

    public void AddFilesFromPicker(Window owner)
    {
        Engaged = true;
        var paths = CocoonActions.PickFiles(owner);
        if (paths.Count > 0) Keep(paths, pin: false);
    }

    /// <summary>Files dropped on the island (on a drop zone, or anywhere on the Cocoon).</summary>
    public void Drop(IReadOnlyList<string> paths, CocoonDropZone zone, Window owner)
    {
        Engaged = true;
        IsDraggingFiles = false;
        TargetedZone = null;
        if (paths.Count == 0) return;
        if (zone == CocoonDropZone.Share)
        {
            Keep(paths, pin: false);
            CocoonActions.Share(paths, owner);
            return;
        }
        Keep(paths, zone == CocoonDropZone.Pin);
    }

    private void Keep(IReadOnlyList<string> paths, bool pin)
    {
        var added = Store.Add(paths, pin);
        if (Filter == CocoonFilter.Downloads) Filter = CocoonFilter.All;
        Selection.Clear();
        JustAdded.Clear();
        foreach (var id in added) JustAdded.Add(id);
        Later.Run(1.2, () =>
        {
            JustAdded.Clear();
            Changed?.Invoke();
        });
        Changed?.Invoke();
    }

    public static string? CurrentPath(CocoonItem item) => CocoonStore.CurrentPath(item) ?? (File.Exists(item.Path) || Directory.Exists(item.Path) ? item.Path : null);

    // MARK: - The Downloads folder

    public static string DownloadsFolder
    {
        get
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var pointer) == 0)
                {
                    var path = Marshal.PtrToStringUni(pointer);
                    Marshal.FreeCoTaskMem(pointer);
                    if (!string.IsNullOrEmpty(path)) return path;
                }
            }
            catch
            {
                // Fall back to the usual place.
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
}
