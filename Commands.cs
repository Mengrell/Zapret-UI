using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class Project
{
    // Reuse the upstream implementation and keep all of its interactive diagnostics.
    // The one-shot copy lives next to service.bat because it resolves resources via %~dp0.
    internal string Adapter(string action, string strategy)
    {
        string label = action switch
        {
            "install" => "service_install", "remove" => "service_remove",
            "diagnostics" => "service_diagnostics", _ => throw new InvalidDataException()
        };
        string script = Read("service.bat").ReplaceLineEndings("\r\n");
        int start = script.IndexOf(":: LOAD USER LISTS", StringComparison.Ordinal);
        if (start < 0 || !script.Contains("\n:" + label + "\r") && !script.Contains("\n:" + label + "\n"))
            throw new InvalidDataException("Эта версия service.bat не поддерживается. Проверьте версию интерфейса.");
        string body = script[start..];
        if (action == "install")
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
        }
        if (action != "diagnostics") body = Regex.Replace(body, @"(?im)^[ \t]*pause[ \t]*\r?$", "rem pause");
        return "@echo off\r\nsetlocal EnableDelayedExpansion\r\ncall :load_user_lists\r\ncall :game_switch_status\r\ngoto "
            + label + "\r\n:menu\r\nexit /b 0\r\n" + body;
    }

    internal async Task Run(string action, string strategy = "")
    {
        string? temp = null;
        string system = Environment.SystemDirectory;
        var info = new ProcessStartInfo { UseShellExecute = true, Verb = "runas", WorkingDirectory = root };
        try
        {
            if (action is "start" or "stop")
            {
                info.FileName = Path.Combine(system, "sc.exe");
                info.Arguments = action + " zapret";
                info.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else
            {
                if (action is not ("install" or "remove")) throw new InvalidDataException();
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
            string? expected = action switch { "install" or "start" => "running", "stop" => "stopped", "remove" => "absent", _ => null };
            if (expected == null) return;
            for (int i = 0; i < 30; i++)
            {
                await Task.Delay(400);
                if (Service("zapret") == expected && (action != "install" || Installed == strategy)) return;
            }
            throw new InvalidOperationException("Служба не перешла в ожидаемое состояние. Проверьте статус и запустите диагностику.");
        }
        finally { if (temp != null) File.Delete(temp); }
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
            "repo" => "https://github.com/Mengrell/zapret-ui",
            "ui-releases" => $"https://github.com/{AppUpdates.Repo}/releases",
            "backups" => PathOf(".zapret-backups"),
            _ => throw new InvalidDataException()
        };
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
