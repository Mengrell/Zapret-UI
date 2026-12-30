using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class Project
{
    internal const int HistoryLimit = 25;
    internal const string Results = "utils/test results";
    internal record Score(string name, double ping, int targets, int ok, int unsupported);
    internal record ReportData(int count, string date, Score[] top, string reason);
    internal IEnumerable<FileInfo> ReportFiles()
    {
        var folder = new DirectoryInfo(PathOf(Results));
        if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) yield break;
        foreach (var f in folder.EnumerateFiles("test_results_*.txt").OrderByDescending(f=>f.Name, StringComparer.Ordinal))
        {
            if (f.Attributes.HasFlag(FileAttributes.ReparsePoint) || f.Length is 0 or > 16_000_000 ||
                !Regex.IsMatch(f.Name, @"^test_results_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d\.txt$")) continue;
            bool valid;
            try { valid = File.ReadLines(f.FullName).FirstOrDefault() == "=== ZAPRET TEST REPORT ==="; }
            catch (IOException) { continue; }
            if (valid) yield return f;
        }
    }
    internal void TrimReports()
    {
        foreach (var stale in ReportFiles().Skip(HistoryLimit))
        {
            try { stale.Delete(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    internal ReportData ReportSummary()
    {
        var reports = ReportFiles().ToArray();
        foreach (var file in reports.Take(HistoryLimit))
        {
            string report = File.ReadAllText(file.FullName).ReplaceLineEndings("\n");
            if (!Regex.IsMatch(report, @"(?m)^Test type *: standard *$") || !report.Contains("=== ANALYTICS ===") ||
                !report.Contains("Best strategy:")) continue;
            string Header(string key) => Regex.Match(report, "(?m)^" + key + @" *: (.+)$").Groups[1].Value.Trim();
            string date = Header("Started").Split(" +")[0];
            if (Header("Zapret") != Version || Header("IPSet") != IpMode(Read(IPSet)))
                return new(reports.Length, date, [], "Версия или режим IPSet изменились. Повторите стандартный тест.");
            var best = Rank(report, Strategies, Read("utils/targets.txt"), Read("utils/test zapret.ps1"));
            return new(reports.Length, date, best, best.Length == 0 ? "В отчёте нет стратегий с ответами от всех целей и без ошибок в доступных проверках." : "");
        }
        return new(reports.Length, "", [], "Проведите стандартный тест, чтобы выбрать стратегию по пингу.");
    }
    internal static Score[] Rank(string report, string[] strategies, string targets, string script = "")
    {
        var scores = new List<Score>();
        var sections = report.ReplaceLineEndings("\n").Split("=== ANALYTICS ===");
        if (sections.Length != 2 || !int.TryParse(Regex.Match(sections[0],
            @"(?m)^Targets *: (\d+) per config").Groups[1].Value, out int total) || total < 1) return [];

        // Для целей с префиксом PING: скрипт Flowseal не выполняет проверки HTTP и TLS.
        var expected = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        foreach (Match target in Regex.Matches(targets, @"(?m)^[ \t]*(\w+)[ \t]*=[ \t]*""(.+)""[ \t]*\r?$"))
            expected[target.Groups[1].Value] = target.Groups[2].Value.StartsWith("PING:",StringComparison.OrdinalIgnoreCase);
        if (expected.Count == 0)
        {
            // Если файл целей пуст или отсутствует, берём стандартные цели из скрипта. В их именах бывают пробелы.
            foreach (Match target in Regex.Matches(script, @"(?m)^ +Add-OrSet \$rawTargets +""([^""]+)"" +""([^""]+)"""))
                expected[target.Groups[1].Value] = target.Groups[2].Value.StartsWith("PING:",StringComparison.OrdinalIgnoreCase);
        }
        if (expected.Count != total) return [];
        int required = expected.Values.Count(pingOnly => !pingOnly) * 3;
        foreach (var block in Regex.Split(sections[0], @"(?m)^Config: ").Skip(1))
        {
            var match = Regex.Match(block, @"^(.+)\.bat \(Type: standard\)\n");
            string name = match.Groups[1].Value;
            if (!match.Success || !strategies.Contains(name)) continue;
            var analytics = Regex.Matches(sections[1], @"(?m)^" + Regex.Escape(name) +
                @"\.bat +: HTTP OK: +(\d+), ERR: +0, UNSUP: +(\d+), Ping OK: +(\d+), Fail: +0 *$");
            if (analytics.Count != 1 || !int.TryParse(analytics[0].Groups[1].Value, out int ok) ||
                !int.TryParse(analytics[0].Groups[2].Value, out int unsupported) || unsupported > required || ok != required - unsupported ||
                !int.TryParse(analytics[0].Groups[3].Value, out int answered) || answered != total) continue;

            // Каждую цель вычёркиваем один раз, чтобы повторный ответ не скрыл пропуск другой цели.
            var remaining = new Dictionary<string,bool>(expected, StringComparer.OrdinalIgnoreCase);
            int passed = 0;
            long sum = 0;
            bool valid = true;
            foreach (string line in block.Split('\n').Skip(1))
            {
                if (string.IsNullOrWhiteSpace(line) || line.Trim().All(c => c is '-' or '=')) continue;
                var row = Regex.Match(line, @"^ +(?<name>[\w.]+(?: [\w.]+)*) +: +" +
                    @"(?:HTTP:(?<http>OK|UNSUP) +TLS1\.2:(?<tls12>OK|UNSUP) +TLS1\.3:(?<tls13>OK|UNSUP) +)?" +
                    @"\| Ping: +(?<ping>\d{1,6}) ms *$");
                if (!row.Success || !remaining.Remove(row.Groups["name"].Value, out bool pingOnly) ||
                    row.Groups["http"].Success == pingOnly)
                {
                    valid = false;
                    break;
                }
                if (!pingOnly)
                {
                    // UNSUP не является ошибкой, но хотя бы одна проверка адреса должна пройти.
                    int successes = (row.Groups["http"].Value == "OK" ? 1 : 0) +
                                    (row.Groups["tls12"].Value == "OK" ? 1 : 0) +
                                    (row.Groups["tls13"].Value == "OK" ? 1 : 0);
                    if (successes == 0) { valid = false; break; }
                    passed += successes;
                }
                sum += int.Parse(row.Groups["ping"].Value);
            }
            if (valid && remaining.Count == 0 && passed == ok)
                scores.Add(new(name, (double)sum / total, total, ok, unsupported));
        }
        // Сравниваем по пингу только стратегии с максимальным охватом проверок.
        if (scores.Count == 0) return [];
        int fewestSkipped = scores.Min(s => s.unsupported);
        return scores.Where(s => s.unsupported == fewestSkipped).DistinctBy(s => s.name).OrderBy(s => s.ping).ThenBy(s => s.name).Take(5)
            .Select(s => s with { ping = Math.Round(s.ping, 2) }).ToArray();
    }
}
