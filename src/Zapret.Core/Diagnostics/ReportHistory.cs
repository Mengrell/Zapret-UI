using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    internal const int HistoryLimit = 25;
    internal const string Results = "utils/test results";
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
    internal ReportData ReportSummary() => ReportSummary(Version, IpMode(Read(IPSet)), Strategies);

    ReportData ReportSummary(string version, string ipMode, string[] strategies)
    {
        var reports = ReportFiles().ToArray();
        foreach (var file in reports.Take(HistoryLimit))
        {
            string report = File.ReadAllText(file.FullName).ReplaceLineEndings("\n");
            if (!Regex.IsMatch(report, @"(?m)^Test type *: standard *$") || !report.Contains("=== ANALYTICS ===") ||
                !report.Contains("Best strategy:")) continue;
            string Header(string key) => Regex.Match(report, "(?m)^" + key + @" *: (.+)$").Groups[1].Value.Trim();
            string date = Header("Started").Split(" +")[0];
            if (Header("Zapret") != version || Header("IPSet") != ipMode)
                return new(reports.Length, date, [], "Версия или режим IPSet изменились. Повторите стандартный тест.");
            var best = StrategyRanking.Rank(report, strategies, Read("utils/targets.txt"), Read("utils/test zapret.ps1"));
            return new(reports.Length, date, best, best.Length == 0 ? "В отчёте нет стратегий с ответами от всех целей и без ошибок в доступных проверках." : "");
        }
        return new(reports.Length, "", [], "Проведите стандартный тест, чтобы выбрать стратегию по пингу.");
    }
}
