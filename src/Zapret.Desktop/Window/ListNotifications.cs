namespace Zapret;

internal sealed partial class MainWindow
{
    // Редактор может записать файл в несколько приёмов или заменить его целиком. После паузы сверяем хеши.
    readonly Dictionary<string,string> listHashes = new(StringComparer.OrdinalIgnoreCase);
    void WatchLists()
    {
        foreach (var list in ZapretProfile.UserLists) RememberList(list);
        var watcher = new FileSystemWatcher(project.PathOf("lists"), "*.txt") { SynchronizingObject=this };
        var delay = new System.Windows.Forms.Timer { Interval=450 };
        int retries = 0;
        void OnChange(object sender, FileSystemEventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (!listHashes.ContainsKey(e.Name ?? "") &&
                !(e is RenamedEventArgs renamed && listHashes.ContainsKey(renamed.OldName ?? ""))) return;
            retries = 0;
            delay.Stop();
            delay.Start();
        }
        watcher.Changed += OnChange;
        watcher.Created += OnChange;
        watcher.Deleted += OnChange;
        watcher.Renamed += OnChange;
        delay.Tick += (_,_) =>
        {
            if (busy) return;
            delay.Stop();
            bool changed = false;
            foreach (var list in ZapretProfile.UserLists)
            {
                if (!RememberList(list,out bool updated) && ++retries < 6) delay.Start();
                changed |= updated;
            }
            if (changed && !web.IsDisposed) web.CoreWebView2.PostWebMessageAsJson("{\"listsChanged\":true}");
        };
        Disposed += (_,_) => { watcher.Dispose(); delay.Dispose(); };
        watcher.EnableRaisingEvents = true;
    }

    void RememberList(string name) => RememberList(name,out _);
    bool RememberList(string name,out bool updated)
    {
        updated = false;
        try
        {
            string digest = project.ListDigest(name);
            updated = listHashes.TryGetValue(name,out var old) && old != digest;
            listHashes[name] = digest;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
