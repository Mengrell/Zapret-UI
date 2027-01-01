namespace Zapret;

internal sealed partial class MainWindow
{
    Release? available;
    AppRelease? appAvailable;
    long checkedAppAt, checkedFlowAt;

    // Если пользователь только что подтвердил предложение, уже есть свежие метаданные и SHA-256.
    static bool NeedsRefresh(long checkedAt) => Environment.TickCount64 - checkedAt >= 30_000;

    async Task<string?> CheckRelease(string cmd)
    {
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
