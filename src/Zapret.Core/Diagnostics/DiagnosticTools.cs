using static Zapret.WindowsServices;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    internal string DiagnosticAdapter(bool removeConflicts, bool clearCache)
    {
        var script = Adapter("diagnostics", "");
        int start = script.IndexOf("\n:service_diagnostics\r", StringComparison.Ordinal);
        int end = script.IndexOf("\n:game_switch_status\r", StringComparison.Ordinal);
        if (start < 0 || end < start) throw new InvalidDataException("Неизвестная версия диагностики.");
        string body = script[start..end];
        var prompts = new Regex(@"(?im)^[ \t]*set /p ""CHOICE=([^\r\n]*)");
        if (prompts.Matches(body).Count != 2 || !body.Contains("remove these conflicting services") || !body.Contains("clear the Discord cache"))
            throw new InvalidDataException("Вопросы диагностики изменились. Проверьте версию интерфейса.");
        body = prompts.Replace(body, m => "set \"CHOICE=" +
            ((m.Value.Contains("remove these conflicting services") ? removeConflicts : clearCache) ? "Y" : "N") + "\"");
        body = Regex.Replace(body, @"(?im)^[ \t]*pause[ \t]*\r?$", "rem pause");
        return script[..start] + body + script[end..];
    }

    internal string TestAdapter(string kind, string[] selected, string token)
    {
        if (kind is not ("standard" or "dpi") || !Guid.TryParseExact(token, "N", out _))
            throw new InvalidDataException("Проверьте параметры теста.");
        var valid = Strategies;
        if (selected.Length == 0 || selected.Length > valid.Length ||
            selected.Any(s => !valid.Contains(s) || !Regex.IsMatch(s, @"\Ageneral[A-Za-z0-9_(). -]*\z")))
            throw new InvalidDataException("Выберите стратегии для тестирования.");
        string scripts = string.Join(",",selected.Distinct().Select(s => "'" + s + ".bat'"));
        var source = Read("utils/test zapret.ps1").ReplaceLineEndings("\n");
        int begin = source.IndexOf("$testType = Read-TestType\n", StringComparison.Ordinal);
        int end = begin < 0 ? -1 : source.IndexOf("if ($testType -eq 'dpi')", begin, StringComparison.Ordinal);
        if (begin < 0 || end <= begin || !source.Contains("function Wait-AnyKey {") ||
            !source.Contains("$proc = Start-Process -FilePath \"cmd.exe\"") || !source.Contains("$configNum++"))
            throw new InvalidDataException("Формат тестового скрипта изменился. Проверьте версию интерфейса.");
        string selection = "$testType = '" + kind + "'\n$chosen = @(" + scripts + ")\n" +
            "$batFiles = @($batFiles | Where-Object { $chosen -contains $_.Name })\n\n";
        source = source[..begin] + selection + source[end..];
        source = source.Replace("param([string]$message = \"Press any key to close...\")",
            "param([string]$message = '')\n    return");
        if (!source.Contains("param([string]$message = '')\n    return"))
            throw new InvalidDataException("Неподдерживаемая версия тестов.");
        // Меняем только ввод ответов, показ окон и вывод прогресса. Измерения и отчёты оставляем скрипту Flowseal.
        source = source.Replace("-WindowStyle Minimized", "-WindowStyle Hidden")
            .Replace("$configNum++", "$configNum++\n    [IO.File]::WriteAllText((Join-Path $rootDir 'service-ui-" + token +
                ".log'), \"[$configNum/$($batFiles.Count)] $($file.BaseName)\")");
        string launcher = """
                $uiBat = Join-Path $rootDir 'service-ui-TOKEN.bat'
                $launch = [IO.File]::ReadAllText($file.FullName)
                if ($launch -notmatch '(?im)^start "[^"]+" /min ') { throw "Unsupported launcher" }
                $launch = $launch -replace '(?im)^(start "[^"]+" )/min ', '$1/b '
                [IO.File]::WriteAllText($uiBat, $launch, [Text.UTF8Encoding]::new($false))
                $proc = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList "/d /c service-ui-TOKEN.bat" -WorkingDirectory $rootDir -PassThru -WindowStyle Hidden
            """.Replace("TOKEN", token);
        source = Regex.Replace(source, @"(?m)^ +\$proc = Start-Process -FilePath ""cmd.exe"".*$", _ => launcher);
        if (!source.Contains("$uiBat = Join-Path")) throw new InvalidDataException("Не удалось подготовить тесты.");
        return source.ReplaceLineEndings("\r\n");
    }

    internal async Task<string> RunTool(bool tests, string kind, string[] selected, bool conflicts, bool cache, Action<string> progress)
    {
        if (root.IndexOfAny(['!', '%']) >= 0) throw new InvalidDataException("Путь к профилю содержит ! или %.");
        if (tests && StrategiesInSession.Blocker(StrategiesInSession.Find()) is { } warning)
            throw new InvalidOperationException(warning);
        if (tests && Service("zapret") != "absent")
            throw new InvalidOperationException("Штатный тест требует удалить службу Zapret. Остановки службы недостаточно.");
        if (tests && (Running("winws2") || Running("winws")))
            throw new InvalidOperationException("Перед тестом закройте стратегии Zapret в других сеансах.");
        var token = Guid.NewGuid().ToString("N");
        var stem = "service-ui-" + token;
        var log = PathOf(stem + ".log");
        var batch = PathOf(stem + ".bat");
        string script = tests ? PathOf("utils/" + stem + ".ps1") : batch;
        var before = ReportFiles().Select(f => f.Name).ToHashSet();
        var info = new ProcessStartInfo {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = root, WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            if (tests)
            {
                File.WriteAllText(script, TestAdapter(kind, selected, token), new UTF8Encoding(true));
                info.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                info.Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{script}\"";
            }
            else
            {
                File.WriteAllText(batch, DiagnosticAdapter(conflicts, cache), new UTF8Encoding(false));
                info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                info.Arguments = $"/d /s /c \"\"{batch}\" > \"{log}\" 2>&1\"";
            }
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Команда не запущена.");
            var done = process.WaitForExitAsync();
            string last = "";
            while (!done.IsCompleted)
            {
                await Task.WhenAny(done, Task.Delay(400));
                if (!tests || !File.Exists(log)) continue;
                try
                {
                    string current = File.ReadAllText(log);
                    if (current != last && current.Length > 0) progress(last = current);
                }
                catch (IOException) { }
            }
            await done;
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Код завершения {process.ExitCode}. Проверьте PowerShell, curl и доступ к папке профиля.");
            if (tests)
            {
                var report = ReportFiles().FirstOrDefault(f => !before.Contains(f.Name));
                if (report == null) throw new InvalidOperationException("Тест не записал отчёт. Проверьте запуск стратегий и доступ к curl.");
                TrimReports();
                return File.ReadAllText(report.FullName);
            }
            return File.Exists(log) ? File.ReadAllText(log).Trim() : "Диагностика не вернула данных.";
        }
        finally
        {
            foreach (var file in new[] {script, batch, log}.Distinct()) File.Delete(file);
        }
    }
}
