using static Zapret.WindowsServices;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    internal object Snapshot()
    {
        var script = Read("service.bat");
        var version = VersionOf(script);
        if (version == "" || !Directory.Exists(PathOf("bin")) || !Directory.Exists(PathOf("lists")) || !Directory.Exists(PathOf("utils")))
            throw new InvalidDataException("В папке профиля отсутствуют файлы Zapret. Проверьте папку %APPDATA%\\ZapretDesktop.");
        var (game, tcp, udp) = GameSettings();
        string yt = File.Exists(PathOf(Youtube)) ? Read(Youtube).Trim().ToLowerInvariant().Replace("mode=", "") : "ws-disorder";
        var modes = YoutubeModes(script);
        var strategies = Strategies;
        var files = Fakes;
        var (discord, games) = ActiveFilters(files);
        string list = Read(IPSet);
        var ip = IpMode(list);
        return new
        {
            appVersion = AppUpdates.Current, autoApp = !File.Exists(PathOf(DisableAppChecks)),
            autoXray = VpnStore.Supported && File.Exists(XrayChecks), xraySupported = VpnStore.Supported,
            xrayVersion = XrayFiles.InstalledVersion,
            version, auto = Auto, strategies, game, tcp, udp, modes,
            youtube = modes.Contains(yt) ? yt : "disabled", ip, count = list.Count(c => c == '\n') + (list.Length > 0 && !list.EndsWith('\n') ? 1 : 0),
            files, discord, games, lists = UserLists,
            external = StrategiesInSession.Find(), ipHash = ListDigest("ipset-all.txt"),
            status = Service("zapret"), driver = Service("WinDivert"), process = Running("winws2"),
            hasDriver = File.Exists(PathOf("bin/WinDivert64.sys")), hasEngine = File.Exists(PathOf("bin/winws2.exe")),
            hasLeftovers = Running("winws") || Service("WinDivert14") != "absent",
            installed = Installed, reports = ReportSummary(version,ip,strategies), reportLimit = HistoryLimit
        };
    }

}
