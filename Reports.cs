using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class Project
{
    internal const int HistoryLimit = 100;
    internal const string Results = "utils/test results";
    internal record Score(string name, double ping, int targets, int ok);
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
            var best = Rank(report, Strategies);
            return new(reports.Length, date, best, best.Length == 0 ? "Нет стратегий без ошибок. Повторите стандартный тест." : "");
        }
        return new(reports.Length, "", [], "Проведите стандартный тест, чтобы выбрать стратегию по пингу.");
    }
    internal static Score[] Rank(string report, string[] strategies)
    {
        var scores = new List<Score>();
        var sections = report.ReplaceLineEndings("\n").Split("=== ANALYTICS ===");
        if (sections.Length != 2) return [];
        if (!int.TryParse(Regex.Match(sections[0], @"(?m)^Targets *: (\d+) per config").Groups[1].Value, out int total) || total == 0) return [];
        foreach (var block in Regex.Split(sections[0], @"(?m)^Config: ").Skip(1))
        {
            var match = Regex.Match(block, @"^(.+)\.bat \(Type: standard\)\n");
            string name = match.Groups[1].Value;
            if (!match.Success || !strategies.Contains(name)) continue;
            var analytics = Regex.Match(sections[1], @"(?m)^" + Regex.Escape(name) +
                @"\.bat +: HTTP OK: +(\d+), ERR: +0, UNSUP: +\d+, Ping OK: +(\d+), Fail: +0 *$");
            if (!analytics.Success || !int.TryParse(analytics.Groups[1].Value, out int ok) || ok <= 0 ||
                !int.TryParse(analytics.Groups[2].Value, out int answered) || answered != total) continue;
            var pings = Regex.Matches(block, @"(?m)\| Ping: +(\d{1,6}) ms *$").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
            if (pings.Length == total && !block.Contains(":ERROR") && !block.Contains(":FAIL"))
                scores.Add(new(name, Math.Round(pings.Average(), 2), total, ok));
        }
        return scores.OrderBy(s => s.ping).ThenByDescending(s => s.ok).ThenBy(s => s.name).Take(5).ToArray();
    }
}
