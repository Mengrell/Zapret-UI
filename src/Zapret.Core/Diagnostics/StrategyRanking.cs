using System.Text.RegularExpressions;

namespace Zapret;

internal record Score(string name, double ping, int targets, int ok, int unsupported);

internal static class StrategyRanking
{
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
        // Индексируем сводку один раз. Несколько успешных строк для одной стратегии неоднозначны.
        var available = strategies.ToHashSet(StringComparer.Ordinal);
        var summary = Regex.Matches(sections[1], @"(?m)^(.+)\.bat +: HTTP OK: +(\d+), ERR: +0, UNSUP: +(\d+), Ping OK: +(\d+), Fail: +0 *$")
            .ToLookup(m => m.Groups[1].Value, StringComparer.Ordinal);
        foreach (var block in Regex.Split(sections[0], @"(?m)^Config: ").Skip(1))
        {
            var match = Regex.Match(block, @"^(.+)\.bat \(Type: standard\)\n");
            string name = match.Groups[1].Value;
            if (!match.Success || !available.Contains(name)) continue;
            var analytics = summary[name];
            if (analytics.Count() != 1) continue;
            var values = analytics.First().Groups;
            if (!int.TryParse(values[2].Value, out int ok) ||
                !int.TryParse(values[3].Value, out int unsupported) || unsupported > required || ok != required - unsupported ||
                !int.TryParse(values[4].Value, out int answered) || answered != total) continue;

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
