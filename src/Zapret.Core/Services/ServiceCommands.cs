using static Zapret.WindowsServices;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    // Используем штатные команды и диагностику из service.bat.
    // Временную копию создаём рядом с оригиналом, чтобы %~dp0 указывал на ту же папку.
    internal string Adapter(string action, string strategy)
    {
        string label = action switch
        {
            "install" or "switch" => "service_install", "remove" => "service_remove",
            "diagnostics" => "service_diagnostics", _ => throw new InvalidDataException()
        };
        string script = Read("service.bat").ReplaceLineEndings("\r\n");
        int start = script.IndexOf(":: LOAD USER LISTS", StringComparison.Ordinal);
        if (start < 0 || !script.Contains("\n:" + label + "\r") && !script.Contains("\n:" + label + "\n"))
            throw new InvalidDataException("Эта версия service.bat не поддерживается. Проверьте версию интерфейса.");
        string body = script[start..];
        if (action is "install" or "switch")
        {
            if (!Strategies.Contains(strategy) || !Regex.IsMatch(strategy, @"\A[A-Za-z0-9_(). -]+\z"))
                throw new InvalidDataException("Выберите штатную стратегию из списка.");
            if (!File.Exists(PathOf("bin/winws2.exe")) || !File.Exists(PathOf("bin/WinDivert64.sys")))
                throw new InvalidDataException("Отсутствует winws2.exe или WinDivert64.sys.");
            int select = body.IndexOf(":: Searching for .bat", StringComparison.Ordinal);
            int parse = body.IndexOf(":: Parsing args", StringComparison.Ordinal);
            if (select < 0 || parse < select || !body.Contains("!file%choice%!"))
                throw new InvalidDataException("Структура установки изменилась. Проверьте версию интерфейса.");
            body = body[..select] + $"set \"choice=1\"\r\nset \"file1={strategy}.bat\"\r\nset \"selectedFile={strategy}.bat\"\r\n" + body[parse..];
            if (action=="switch")
            {
                // Сохраняем настройки службы и драйвер. Штатный разбор аргументов остаётся прежним.
                int begin=body.IndexOf(":: Creating service with parsed args",StringComparison.Ordinal);
                int end=body.IndexOf("for %%F in (\"!file%choice%!\")",StringComparison.Ordinal);
                if (begin<0 || end<=begin || !body[begin..end].Contains("sc create %SRVCNAME% binPath="))
                    throw new InvalidDataException("Версия service.bat не поддерживает смену стратегии.");
                body=body[..begin]+"net stop zapret >nul 2>&1 || exit /b 1\r\n"+
                    "sc config zapret binPath= \"\\\"!BIN_PATH!winws2.exe\\\" !ARGS!\" || exit /b 1\r\n"+
                    "sc start zapret || exit /b 1\r\n"+body[end..];
            }
        }
        if (action != "diagnostics") body = Regex.Replace(body, @"(?im)^[ \t]*pause[ \t]*\r?$", "rem pause");
        return "@echo off\r\nsetlocal EnableDelayedExpansion\r\ncall :load_user_lists\r\ncall :game_switch_status\r\ngoto "
            + label + "\r\n:menu\r\nexit /b 0\r\n" + body;
    }

    internal async Task SwitchStrategy(string previous,string next)
    {
        const string key=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret";
        const string marker="zapret-discord-youtube";
        string Image()=>Microsoft.Win32.Registry.GetValue(key,"ImagePath",null) as string??"";
        bool Local(string image)=>image.StartsWith("\""+Path.GetFullPath(PathOf("bin/winws2.exe"))+"\" ",StringComparison.OrdinalIgnoreCase);
        var original=Image();
        if (Service("zapret")!="running" || Installed!=previous || !Local(original))
            throw new InvalidOperationException("Состояние службы изменилось или она запущена из другой папки. Проверьте подключение.");
        if (previous==next) return;
        _=Adapter("switch",next);
        await ApplyStrategy(next,name=>Run("switch",name),async ()=>{
            if (!Local(Image())) throw new InvalidOperationException();
            if (Service("zapret")=="running" && Image()==original && Installed==previous) return;
            if (Service("zapret")=="running") await Run("stop");
            if (Service("zapret")!="stopped") throw new InvalidOperationException();
            // Возвращаем именно прежние аргументы, даже если с тех пор менялись фильтры.
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"sc.exe")) {
                UseShellExecute=false,CreateNoWindow=true,ArgumentList={"config","zapret","binPath=",original}
            };
            using var proc=Process.Start(info)??throw new InvalidOperationException();
            await proc.WaitForExitAsync();
            if (proc.ExitCode!=0 || Image()!=original) throw new InvalidOperationException();
            Microsoft.Win32.Registry.SetValue(key,marker,previous);
            await Run("start");
        });
    }

    internal static async Task ApplyStrategy(string next,Func<string,Task> apply,Func<Task> restore)
    {
        try { await apply(next); }
        catch (Exception ex)
        {
            try { await restore(); }
            catch { throw new InvalidOperationException("Не удалось сменить стратегию и восстановить прежнее подключение. Проверьте состояние службы."); }
            throw new InvalidOperationException("Не удалось сменить стратегию. Прежняя стратегия активна.",ex);
        }
    }

    internal async Task Run(string action, string strategy = "")
    {
        string? temp = null;
        string system = Environment.SystemDirectory;
        var info = new ProcessStartInfo { UseShellExecute = true, Verb = "runas", WorkingDirectory = root };
        try
        {
            if (action == "disconnect")
            {
                // net stop ждёт остановки службы. Общие драйверы и сторонние стратегии не трогаем.
                info.WorkingDirectory = system;
                info.FileName = Path.Combine(system, "cmd.exe");
                info.Arguments = "/d /c net.exe stop zapret && sc.exe delete zapret";
                info.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else if (action is "start" or "stop")
            {
                info.FileName = Path.Combine(system, "sc.exe");
                info.Arguments = action + " zapret";
                info.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else
            {
                if (action is not ("install" or "switch" or "remove")) throw new InvalidDataException();
                if (root.IndexOfAny(['!', '%']) >= 0) throw new InvalidDataException("Путь к профилю содержит ! или %.");
                temp = PathOf($"service-ui-{Guid.NewGuid():N}.bat");
                File.WriteAllText(temp, Adapter(action, strategy), new UTF8Encoding(false));
                info.FileName = Path.Combine(system, "cmd.exe");
                info.Arguments = $"/d /s /c \"\"{temp}\"\"";
                info.WindowStyle = ProcessWindowStyle.Hidden;
            }
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Не удалось запустить команду.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Команда завершилась с кодом {process.ExitCode}. Проверьте состояние в разделе «Инструменты».");
            string? expected = action switch { "install" or "switch" or "start" => "running", "stop" => "stopped", "remove" or "disconnect" => "absent", _ => null };
            if (expected == null) return;
            for (int i = 0; i < 30; i++)
            {
                await Task.Delay(400);
                if (Service("zapret") != expected || action is "install" or "switch" && Installed != strategy) continue;
                if (action=="switch")
                {
                    await Task.Delay(800);
                    if (Service("zapret")!="running" || Installed!=strategy) break;
                }
                return;
            }
            throw new InvalidOperationException("Служба не перешла в ожидаемое состояние. Проверьте статус и запустите диагностику.");
        }
        finally { if (temp != null) File.Delete(temp); }
    }

    internal bool OwnDriver(string? image)
    {
        if (string.IsNullOrWhiteSpace(image)) return false;
        string path = image.Trim().Trim('"');
        if (path.StartsWith(@"\??\") || path.StartsWith(@"\\?\")) path = path[4..];
        return Path.IsPathFullyQualified(path) && string.Equals(Path.GetFullPath(path),
            Path.GetFullPath(PathOf("bin/WinDivert64.sys")), StringComparison.OrdinalIgnoreCase);
    }

    // Драйвер может использоваться другой программой. Не удаляем его и не выгружаем принудительно.
    internal async Task<string> StopDrivers()
    {
        var warnings = new List<string>();
        foreach (var name in new[] { "WinDivert", "WinDivert14" })
        {
            try
            {
                string status = Service(name);
                if (status is "absent" or "stopped") continue;
                var image = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + name, "ImagePath", null) as string;
                if (!OwnDriver(image))
                {
                    warnings.Add($"{name}: путь к драйверу этой установки не подтверждён.");
                    continue;
                }
                if (Service("zapret") != "absent" || Running("winws") || Running("winws2"))
                {
                    warnings.Add($"{name}: есть активная стратегия.");
                    continue;
                }
                using var stop = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"sc.exe"))
                {
                    UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "stop", name }
                }) ?? throw new IOException("Не удалось запустить sc.exe.");
                await stop.WaitForExitAsync();
                for (int i=0; i<20 && Service(name)=="pending"; i++) await Task.Delay(200);
                if (Service(name) is not ("absent" or "stopped"))
                    warnings.Add($"{name}: не удалось остановить драйвер. Возможно, он занят другим приложением.");
            }
            catch (Exception ex) { warnings.Add($"{name}: {ex.Message}"); }
        }
        return string.Join(" ",warnings);
    }

    internal void Open(string target)
    {
        if (UserLists.Contains(target))
        {
            if (!File.Exists(PathOf("lists/" + target)))
                Write("lists/" + target, target.StartsWith("ipset") ? NoIP + "\r\n" : "domain.example.abc\r\n");
            Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), $"\"{PathOf("lists/" + target)}\"");
            return;
        }
        if (target == "results") Directory.CreateDirectory(PathOf("utils/test results"));
        string path = target switch
        {
            "folder" => root, "results" => PathOf("utils/test results"),
            "releases" => "https://github.com/Flowseal/zapret-discord-youtube/releases",
            "dbip" => "https://db-ip.com/db/download/ip-to-country-lite",
            "repo" => "https://github.com/Mengrell/Zapret-UI",
            "xray-releases" => $"https://github.com/{XrayRelease.Repo}/releases",
            "ui-releases" => $"https://github.com/{AppUpdates.Repo}/releases",
            "backups" => PathOf(".zapret-backups"),
            _ => throw new InvalidDataException()
        };
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
