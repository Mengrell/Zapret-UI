namespace Zapret;

internal sealed partial class MainWindow
{
    Release? available;
    AppRelease? appAvailable;
    XrayRelease? xrayAvailable;
    long checkedAppAt, checkedFlowAt, checkedXrayAt;

    // Если пользователь только что подтвердил предложение, уже есть свежие метаданные и SHA-256.
    static bool NeedsRefresh(long checkedAt) => Environment.TickCount64 - checkedAt >= 30_000;

    async Task<string?> CheckRelease(string cmd)
    {
        if (cmd == "checkXray")
        {
            xrayAvailable = null;
            xrayAvailable = await XrayFiles.Check();
            checkedXrayAt = Environment.TickCount64;
            return xrayAvailable?.Tag;
        }
        if (cmd == "checkApp")
        {
            appAvailable = null;
            appAvailable = await AppUpdates.Check();
            checkedAppAt = Environment.TickCount64;
            return appAvailable?.Version;
        }
        available = null;
        available = await project.Check();
        checkedFlowAt = Environment.TickCount64;
        return available?.Version;
    }

    async Task UpdateApplication(string version, UpdateSplash splash)
    {
        var appRelease = appAvailable;
        if (appRelease == null || appRelease.Version != version ||
            (NeedsRefresh(checkedAppAt) && appRelease != await AppUpdates.Check()))
            throw new InvalidOperationException("Релиз Zapret UI изменился. Повторите проверку.");
        var progress = new Progress<string>(splash.SetStage);
        IProgress<int> percent = new Progress<int>(splash.UpdatePercent);
        await Task.Run(() => AppRestart.Install(appRelease,progress,percent.Report,available != null,project.LocalDir));
    }

    async Task<XrayRelease> ConfirmXray(string version)
    {
        if (vpn.Active || vpn.Starting)
            throw new InvalidOperationException("Перед обновлением Xray-core отключите VPN и прокси.");
        var release = xrayAvailable;
        if (release == null || release.Tag != version ||
            (NeedsRefresh(checkedXrayAt) && release != await XrayFiles.Check()))
            throw new InvalidOperationException("Релиз Xray-core изменился. Повторите проверку.");
        return release;
    }

    async Task UpdateXray(XrayRelease release, UpdateSplash splash)
    {
        IProgress<int> percent = new Progress<int>(splash.UpdatePercent);
        IProgress<string> stage = new Progress<string>(splash.SetStage);
        await Task.Run(() => XrayFiles.Download(XrayFiles.Root, release, percent.Report, stage.Report, CancellationToken.None));
        xrayAvailable = null;
    }

    async Task UpdateFlowseal(string version, UpdateSplash splash)
    {
        var release = available;
        if (release == null || release.Version != version ||
            (NeedsRefresh(checkedFlowAt) && release != await project.Check()))
            throw new InvalidOperationException("Данные релиза изменились. Повторите проверку.");
        var downloaded = new Progress<int>(splash.UpdatePercent);
        var stage = new Progress<string>(splash.SetStage);
        await Task.Run(() => project.Update(release,downloaded,stage));
        available = null;
    }
}
