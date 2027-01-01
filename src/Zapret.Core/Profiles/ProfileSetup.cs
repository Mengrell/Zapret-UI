using System.Reflection;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    internal static readonly Release Bundled = new("2.0.0", "",
        "D684DD566FF286A4C4FC5615E06455058859F01E98142E2853468A9509AC3D70", 1795254);
    internal static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZapretDesktop");
    internal bool IsDesktop => string.Equals(root,DataDir,StringComparison.OrdinalIgnoreCase);
    internal string LocalDir => IsDesktop
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapretDesktop") : root;
    internal static byte[] ResourceBytes(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Отсутствует ресурс " + name);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    internal void Prepare(string? previous = null)
    {
        Directory.CreateDirectory(root);
        if (new DirectoryInfo(root).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Папка профиля не должна быть ссылкой.");
        if (!File.Exists(PathOf("service.bat")))
        {
            Apply(Bundled, ResourceBytes("Flowseal.zip"), fresh: true);
            if (previous != null && File.Exists(Path.Combine(previous, "service.bat")))
                ImportPreferences(new ZapretProfile(previous));
        }
        foreach (string file in new[] {"Flowseal-LICENSE.txt", "ThirdPartyNotices.txt"})
            if (!File.Exists(PathOf(file))) WriteBytes(file, ResourceBytes(file));
#if NET6_0
        if (!File.Exists(PathOf("ThirdPartyNotices.Win7.txt")))
        {
            string[] licenses = ["WebView2.LICENSE.txt", "WebView2.NOTICE.txt", "Net6.LICENSE.TXT",
                "Net6.THIRD-PARTY-NOTICES.TXT", "Desktop6.LICENSE"];
            Write("ThirdPartyNotices.Win7.txt", string.Join("\n\n",
                licenses.Select(name => name + "\n" + System.Text.Encoding.UTF8.GetString(ResourceBytes(name)))));
        }
#endif
        Directory.CreateDirectory(PathOf(Results));
        TrimReports();
    }

    // Переносим только настройки и отчёты. Скрипты запуска и исполняемые файлы берём из архива.
    void ImportPreferences(ZapretProfile old)
    {
        if (old.Version != Version) return;
        var (mode, tcp, udp) = old.GameSettings();
        SetGame(mode, tcp, udp);
        string yt = old.Read(Youtube).Trim().Replace("mode=", "");
        if (Modes.Contains(yt)) SetYoutube(yt);
        if (!old.Auto) File.Delete(PathOf(Automatic));
        foreach (var file in UserLists.Select(name => "lists/" + name).Concat(new[] {
            IPSet, Backup, "bin/ACTIVE_GAME_UDP.bin", "bin/ACTIVE_DISCORD_UDP.bin" }))
        {
            var candidate = new FileInfo(old.PathOf(file));
            if (candidate.Exists && candidate.Length < 12_000_000 && !candidate.Attributes.HasFlag(FileAttributes.ReparsePoint))
                WriteBytes(file, File.ReadAllBytes(candidate.FullName));
        }
        Directory.CreateDirectory(PathOf(Results));
        foreach (var file in old.ReportFiles().Take(HistoryLimit))
            if (!File.Exists(PathOf(Results + "/" + file.Name))) File.Copy(file.FullName, PathOf(Results + "/" + file.Name));
    }
}
