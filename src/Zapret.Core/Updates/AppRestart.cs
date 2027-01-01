using System.Diagnostics;

namespace Zapret;

// Windows разрешает переименовать запущенный EXE, но не перезаписать его.
// Старый процесс ждёт, пока новое окно подтвердит готовность интерфейса.
internal static class AppRestart
{
    static string EventName(Guid id) => @"Local\Zapret.UI.Ready." + id.ToString("N");
    static string Backup(string exe, Guid id) => exe + "." + id.ToString("N") + ".previous";
    internal static EventWaitHandle? OpenSignal(string[] args)
    {
        if (args is not ["--after-update", var token] || !Guid.TryParseExact(token, "N", out var id)) return null;
        return EventWaitHandle.TryOpenExisting(EventName(id),out var signal) ? signal : null;
    }

    internal static async Task Install(AppRelease release, IProgress<string> progress, Action<int> percent, bool recheckFlow, string localDir)
    {
        string cache = Path.Combine(localDir, "updates", "ui");
        await StageAndRestart(release, progress, stage => AppUpdates.Download(release,stage,percent,cache), recheckFlow);
        ReleaseTransfer.Remove(Path.Combine(cache,release.Digest+".part"));
    }

    internal static async Task StageAndRestart(AppRelease release, IProgress<string> progress, Func<string,Task> stageFile, bool recheckFlow = false)
    {
        string exe = Environment.ProcessPath!;
        Guid id = Guid.NewGuid();
        string stage = exe + "." + id.ToString("N") + ".download";
        try
        {
            await stageFile(stage);
            progress.Report("Запускаем обновлённое приложение…");
            using var signal = new EventWaitHandle(false,EventResetMode.ManualReset,EventName(id));
            await Replace(exe,stage,Backup(exe,id),release,async () =>
            {
                var start = new ProcessStartInfo(exe) {
                    UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)!,
                    ArgumentList={"--after-update",id.ToString("N")}
                };
                if (recheckFlow) start.Environment["ZAPRET_UI_RESUME_FLOW"] = id.ToString("N");
                using var process = Process.Start(start) ?? throw new IOException("Windows не запустила новую версию.");
                var deadline = Stopwatch.StartNew();
                while (deadline.Elapsed < TimeSpan.FromSeconds(45) && !process.HasExited)
                {
                    if (signal.WaitOne(0)) return;
                    await Task.Delay(150);
                }
                if (!process.HasExited && signal.WaitOne(0)) return;
                if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); }
                throw new IOException("Новая версия не запустилась. Возвращаем прежний файл.");
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException("Нет прав на замену EXE. Переместите Zapret UI в доступную для записи папку и повторите.",ex);
        }
        finally
        {
            try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static async Task Replace(string exe, string stage, string backup, AppRelease release, Func<Task> launch)
    {
        // По исходному пути Windows может вернуть версию ещё работающего EXE.
        // Поэтому версию проверяем до замены, а после неё повторно сверяем хеш под блокировкой.
        using (var staged = File.OpenRead(stage)) AppUpdates.Validate(staged,release);
        File.Move(exe,backup);
        bool moved = false;
        try
        {
            File.Move(stage,exe);
            moved = true;
            // До запуска новой копии оставляем файл открытым только для чтения.
            using var check = File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
            AppUpdates.ValidateBytes(check,release);
            await launch();
        }
        catch (Exception problem)
        {
            try
            {
                if (moved) File.Move(exe,stage);
                File.Move(backup,exe);
            }
            catch (Exception rollback)
            {
                throw new IOException("Не удалось восстановить EXE. Прежняя копия сохранена в " + backup,rollback);
            }
            throw new IOException(problem.Message + " Сохранена прежняя версия Zapret UI.",problem);
        }
    }

    internal static void SaveBackup(string token, string dir)
    {
        if (!Guid.TryParseExact(token,"N",out var id)) return;
        var source = Backup(Environment.ProcessPath!,id);
        try
        {
            Directory.CreateDirectory(dir);
            File.Move(source,Path.Combine(dir,"Zapret-UI.previous.bak"),true);
        }
        catch (IOException) { } // Если файл занят, резервная копия останется рядом с новым EXE.
        catch (UnauthorizedAccessException) { }
    }
}
