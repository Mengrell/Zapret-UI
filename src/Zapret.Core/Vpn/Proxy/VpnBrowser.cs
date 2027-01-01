using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;

namespace Zapret;

internal static class BrowserWindow
{
    internal static string Name(string path)
    {
        string name=Path.GetFileName(path).ToLowerInvariant();
        if (name is not ("chrome.exe" or "msedge.exe" or "brave.exe" or "opera.exe" or "browser.exe" or "firefox.exe"))
            throw new InvalidDataException("Выберите Chrome, Edge, Brave, Opera, Яндекс Браузер или Firefox.");
        return name;
    }

    internal static string Profile(string path,string folder)
    {
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..20];
        return Path.Combine(folder,"BrowserProfiles","ZapretUI-"+key);
    }

    internal static string Arguments(string name,string profile,int port)
    {
        if (name=="firefox.exe")
        {
            Directory.CreateDirectory(profile);
            var file=Path.Combine(profile,"user.js");
            if (File.Exists(file) && File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            File.WriteAllText(file,"user_pref(\"network.proxy.type\", 1);\n"+
                "user_pref(\"network.proxy.http\", \"127.0.0.1\");\n"+
                "user_pref(\"network.proxy.ssl\", \"127.0.0.1\");\n"+
                $"user_pref(\"network.proxy.http_port\", {port});\nuser_pref(\"network.proxy.ssl_port\", {port});\n");
            return $"-no-remote -profile \"{profile}\" about:blank";
        }
        return $"--user-data-dir=\"{profile}\" --proxy-server=http://127.0.0.1:{port} --no-first-run --no-default-browser-check --disable-background-mode --disable-quic about:blank";
    }

    internal static Process? Find(string exe,string profile)
    {
        // Запрашиваем только PID окна с уникальным каталогом Zapret UI, без чтения адресов открытых вкладок.
        dynamic locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!;
        dynamic service=locator.ConnectServer(".",@"root\cimv2");
        string query="SELECT ProcessId FROM Win32_Process WHERE Name='"+Name(exe)+
            "' AND CommandLine LIKE '%"+Path.GetFileName(profile)+"%' AND NOT CommandLine LIKE '%--type=%'";
        foreach (dynamic row in service.ExecQuery(query))
        {
            try
            {
                Process p=Process.GetProcessById(Convert.ToInt32(row.Properties_.Item("ProcessId").Value));
                if (p.MainModule?.FileName?.Equals(exe,StringComparison.OrdinalIgnoreCase)==true) return p;
                p.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or COMException or System.ComponentModel.Win32Exception) {}
        }
        return null;
    }

    internal static void Launch(string exe,string args)
    {
        // Запуск через Проводник сохраняет обычные права браузера.
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        object location=0,root=0;
        int handle=0;
        dynamic desktop=shell.Windows().FindWindowSW(ref location,ref root,8,out handle,1);
        desktop.Document.Application.ShellExecute(exe,args,Path.GetDirectoryName(exe),"open",1);
    }

    internal static async Task<Process> Open(string exe,string folder,int port,CancellationToken ct)
    {
        var name=Name(exe);
        var profile=Profile(exe,folder);
        using var prior=await Task.Run(()=>Find(exe,profile),ct);
        if (prior!=null) throw new InvalidDataException("Закройте предыдущее окно браузера Zapret UI и повторите запуск.");
        if (!File.Exists(exe) || exe.StartsWith(@"\\") || !Path.IsPathFullyQualified(exe))
            throw new InvalidDataException("Файл браузера не найден.");
        Directory.CreateDirectory(profile);
        if (File.GetAttributes(profile).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        var args=Arguments(name,profile,port);
        ct.ThrowIfCancellationRequested();
        Launch(exe,args);
        for (int i=0;i<30;i++)
        {
            await Task.Delay(350);
            var process=await Task.Run(()=>Find(exe,profile));
            if (process!=null) return process;
        }
        throw new InvalidDataException("Не удалось подтвердить запуск отдельного окна браузера. Закройте его, если оно появилось.");
    }
}
