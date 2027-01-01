using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Zapret;

internal sealed partial class Project(string root)
{
    internal string PathOf(string relative) => Path.Combine(root, relative);
    internal string Read(string file) => File.Exists(PathOf(file)) ? File.ReadAllText(PathOf(file)) : "";
    internal const string Game = "utils/game_filter.enabled", Youtube = "utils/youtube_ws.enabled",
        Automatic = "utils/check_updates.enabled", IPSet = "lists/ipset-all.txt", Backup = IPSet + ".backup";
    internal static readonly string[] UserLists = ["list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt"];
    const string NoIP = "203.0.113.113/32";
    internal static string VersionOf(string script) =>
        Regex.Match(script, @"(?im)^set ""?LOCAL_VERSION=([^""\r\n]+)").Groups[1].Value.Trim();
    internal string Version => VersionOf(Read("service.bat"));
    internal const string DisableAppChecks = ".ui-checks-disabled";
    internal string XrayChecks => Path.Combine(LocalDir,".xray-checks-enabled");
    internal bool Auto => File.Exists(PathOf(Automatic));
    internal string[] Strategies => Directory.GetFiles(root, "*.bat")
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Where(n => !n.StartsWith("service", StringComparison.OrdinalIgnoreCase))
        .OrderBy(n => n == "general" ? "" : Regex.Replace(n, @"\d+", m => m.Value.PadLeft(8, '0')), StringComparer.OrdinalIgnoreCase).ToArray();
    internal string[] Modes => Regex.Matches(Read("service.bat"), @"(?im)^call :youtube_ws_mode ([a-z0-9-]+)")
        .Select(m => m.Groups[1].Value.ToLowerInvariant()).Distinct().ToArray();
    string[] Fakes => Directory.GetFiles(PathOf("bin"), "*.bin")
        .Select(f => Path.GetFileName(f)).Where(f => !f.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f).ToArray();
    internal static string IpMode(string data) => string.IsNullOrWhiteSpace(data) ? "any" : data.Contains(NoIP) ? "none" : "loaded";
    internal static string Ports(string input)
    {
        string value = input.Replace(" ", "");
        if (value.Length <= 1024 && value.Split(',').All(part =>
        {
            if (!Regex.IsMatch(part, @"\A[1-9][0-9]{0,4}(-[1-9][0-9]{0,4})?\z")) return false;
            var pair = part.Split('-');
            return int.Parse(pair[0]) <= int.Parse(pair[^1]) && int.Parse(pair[^1]) <= 65535;
        })) return value;
        throw new InvalidDataException("Укажите порты от 1 до 65535 или диапазоны через запятую, например 443,1024-1934.");
    }
    internal (string mode, string tcp, string udp) GameSettings()
    {
        string mode = "disabled", tcp = "1024-65535", udp = tcp;
        foreach (var line in Read(Game).ToLowerInvariant().Split('\n'))
        {
            var item = line.Trim().Split('=', 2);
            if (item.Length == 1 && item[0] is "udp" or "tcp" or "all") mode = item[0];
            if (item.Length != 2) continue;
            try
            {
                if (item[0] == "mode" && item[1] is "disabled" or "udp" or "tcp" or "all") mode = item[1];
                if (item[0] == "tcp") tcp = Ports(item[1]);
                if (item[0] == "udp") udp = Ports(item[1]);
            }
            catch (InvalidDataException) { } // Оставляем те же значения по умолчанию, что и в service.bat.
        }
        return (mode, tcp, udp);
    }

    internal string ListDigest(string list)
    {
        string path = PathOf("lists/" + list);
        return File.Exists(path) ? AppUpdates.FileDigest(path) : "";
    }

    internal object Snapshot()
    {
        if (Version == "" || !Directory.Exists(PathOf("bin")) || !Directory.Exists(PathOf("lists")) || !Directory.Exists(PathOf("utils")))
            throw new InvalidDataException("В папке профиля отсутствуют файлы Zapret. Проверьте папку %APPDATA%\\ZapretDesktop.");
        var (game, tcp, udp) = GameSettings();
        string yt = File.Exists(PathOf(Youtube)) ? Read(Youtube).Trim().ToLowerInvariant().Replace("mode=", "") : "ws-disorder";
        var modes = Modes;
        var files = Fakes;
        string Current(string type)
        {
            string target = PathOf($"bin/ACTIVE_{type}_UDP.bin");
            if (!File.Exists(target)) return "";
            byte[] bytes = File.ReadAllBytes(target);
            return files.FirstOrDefault(f => File.ReadAllBytes(PathOf("bin/" + f)).SequenceEqual(bytes)) ?? "";
        }
        string list = Read(IPSet);
        return new
        {
            appVersion = AppUpdates.Current, autoApp = !File.Exists(PathOf(DisableAppChecks)),
            autoXray = VpnStore.Supported && File.Exists(XrayChecks), xraySupported=VpnStore.Supported,
            xrayVersion = XrayFiles.InstalledVersion,
            version = Version, auto = Auto, strategies = Strategies, game, tcp, udp, modes,
            youtube = modes.Contains(yt) ? yt : "disabled", ip = IpMode(list), count = list.Count(c => c == '\n') + (list.Length > 0 && !list.EndsWith('\n') ? 1 : 0),
            files, discord = Current("DISCORD"), games = Current("GAME"), lists = UserLists,
            external = StrategiesInSession.Find(), ipHash = ListDigest("ipset-all.txt"),
            status = Service("zapret"), driver = Service("WinDivert"), process = Running("winws2"),
            hasDriver = File.Exists(PathOf("bin/WinDivert64.sys")), hasEngine = File.Exists(PathOf("bin/winws2.exe")),
            hasLeftovers = Running("winws") || Service("WinDivert14") != "absent",
            installed = Installed, reports = ReportSummary(), reportLimit = HistoryLimit
        };
    }

    internal void Write(string file, string data) => WriteBytes(file, Encoding.UTF8.GetBytes(data));
    void WriteBytes(string file, byte[] bytes)
    {
        string target = PathOf(file), tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(tmp, bytes); File.Move(tmp, target, true); }
        finally { File.Delete(tmp); }
    }

    internal void SetGame(string mode, string tcp, string udp)
    {
        if (mode is not ("disabled" or "all" or "tcp" or "udp")) throw new InvalidDataException("Неизвестный режим.");
        Write(Game, $"mode={mode}\r\ntcp={Ports(tcp)}\r\nudp={Ports(udp)}\r\n");
    }
    internal void SetYoutube(string mode)
    {
        if (!Modes.Contains(mode)) throw new InvalidDataException("Неизвестный режим YouTube WS.");
        Write(Youtube, $"mode={mode}\r\n");
    }
    internal void SetIp(string mode)
    {
        var list = Read(IPSet);
        if (mode == IpMode(list)) return;
        if (mode == "loaded")
        {
            var saved = Read(Backup);
            if (IpMode(saved) != "loaded") throw new InvalidDataException("Нет сохранённого списка. Обновите IPSet в разделе «Обновления».");
            Write(IPSet, saved);
            return;
        }
        if (mode is not ("any" or "none")) throw new InvalidDataException("Неизвестный режим IPSet.");
        if (IpMode(list) == "loaded") Write(Backup, list);
        Write(IPSet, mode == "any" ? "" : NoIP + "\r\n");
    }
    internal void SetFake(string type, string file)
    {
        if (type is not ("DISCORD" or "GAME") || !Fakes.Contains(file)) throw new InvalidDataException("Выберите файл из папки bin.");
        WriteBytes($"bin/ACTIVE_{type}_UDP.bin", File.ReadAllBytes(PathOf("bin/" + file)));
    }

    static string Installed => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret", "zapret-discord-youtube", "") as string ?? "";
    internal static bool Running(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var p in processes) p.Dispose();
        return processes.Length != 0;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenSCManager(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenService(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll")]
    static extern bool QueryServiceStatus(IntPtr service, [Out] uint[] status);
    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr handle);
    internal static string Service(string name)
    {
        var scm = OpenSCManager(null, null, 1);
        if (scm == IntPtr.Zero) return "unknown";
        var service = OpenService(scm, name, 4);
        try
        {
            if (service == IntPtr.Zero) return Marshal.GetLastWin32Error() == 1060 ? "absent" : "unknown";
            var status = new uint[7];
            if (!QueryServiceStatus(service, status)) return "unknown";
            return status[1] switch { 1 => "stopped", 4 => "running", 7 => "paused", _ => "pending" };
        }
        finally
        {
            if (service != IntPtr.Zero) CloseServiceHandle(service);
            CloseServiceHandle(scm);
        }
    }
    internal static void RequireStopped()
    {
        if (Service("zapret") is not ("stopped" or "absent") || Running("winws2") || Running("winws"))
            throw new InvalidOperationException("Сначала остановите службу Zapret и закройте запущенные стратегии. Затем повторите обновление.");
    }
}
