using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Zapret;

internal static class WindowsServices
{
    internal static string Installed => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret", "zapret-discord-youtube", "") as string ?? "";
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
