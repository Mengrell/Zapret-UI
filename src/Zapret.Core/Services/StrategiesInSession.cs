using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Zapret;

internal sealed record StrategyProcess(int pid, string name, string key, bool canStop);

internal static class StrategiesInSession
{
    const uint Query = 0x1000, Terminate = 1, Synchronize = 0x100000;
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle handle, uint flags, StringBuilder path, ref int length);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetProcessTimes(SafeProcessHandle handle, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool TerminateProcess(SafeProcessHandle handle, uint code);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    static int Session()
    {
        using var self = Process.GetCurrentProcess();
        return self.SessionId;
    }
    // Совпадения имени достаточно для предупреждения. Перед остановкой дополнительно проверяем путь и время запуска.
    static string Identity(SafeProcessHandle handle, string expectedName)
    {
        int length = 32768;
        var path = new StringBuilder(length);
        if (handle.IsInvalid || !QueryFullProcessImageName(handle,0,path,ref length) ||
            !GetProcessTimes(handle,out long created,out _,out _,out _)) return "";
        var image = new FileInfo(path.ToString());
        var bin = image.Directory;
        if (!image.Name.Equals(expectedName,StringComparison.OrdinalIgnoreCase) ||
            bin?.Parent == null || !bin.Name.Equals("bin",StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(bin.Parent.FullName,"service.bat")) ||
            !File.Exists(Path.Combine(bin.Parent.FullName,"general.bat"))) return "";
        return $"{created:X16}-{expectedName}";
    }

    internal static StrategyProcess[] Find()
    {
        var found = new List<StrategyProcess>();
        int session = Session();
        foreach (var name in new[]{"winws2","winws"})
        foreach (var process in Process.GetProcessesByName(name))
        using (process)
        {
            try
            {
                if (process.SessionId != session || session == 0) continue; // Службы Windows работают в нулевом сеансе.
                using var handle = OpenProcess(Query,false,process.Id);
                string key = Identity(handle,name+".exe");
                found.Add(new(process.Id,name+".exe",key,key.Length>0));
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or ArgumentException) { }
        }
        return found.OrderBy(p=>p.pid).ToArray();
    }

    internal static string? Blocker(StrategyProcess[] active) => active.FirstOrDefault() is { } p
        ? $"Закройте процесс {p.name} (PID {p.pid}) и повторите тестирование стратегий." : null;

    internal static void Stop(int pid, string key)
    {
        if (pid <= 0 || key.Length == 0) throw new InvalidOperationException("Не удалось подтвердить процесс.");
        // Проверяем и завершаем процесс через один дескриптор, даже после повышения прав. Windows может выдать тот же PID другому процессу.
        using var handle = OpenProcess(Query|Terminate|Synchronize,false,pid);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        using var process = Process.GetProcessById(pid);
        int session = Session();
        if (session == 0 || process.SessionId != session ||
            key.Length < 18 || key[17..] is not ("winws.exe" or "winws2.exe") ||
            Identity(handle,key[17..]) != key)
            throw new InvalidOperationException("Процесс изменился. Обновите «Обзор» и повторите выбор.");
        if (!TerminateProcess(handle,0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (WaitForSingleObject(handle,5000) != 0) throw new IOException("Процесс ещё не остановлен.");
    }

    internal static async Task StopConfirmed(int pid,string key)
    {
        if (!Find().Any(p=>p.pid == pid && p.canStop && p.key == key))
            throw new InvalidOperationException("Стратегия уже закрыта или изменилась. Обновите «Обзор».");
        try { Stop(pid,key); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
        {
            using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) {
                UseShellExecute=true, Verb="runas", ArgumentList={"--stop-strategy",pid.ToString(),key}
            }) ?? throw new IOException("Не удалось запросить права администратора.");
            await helper.WaitForExitAsync();
            if (helper.ExitCode != 0) throw new IOException("Не удалось подтвердить и остановить выбранную стратегию.");
        }
    }
}
