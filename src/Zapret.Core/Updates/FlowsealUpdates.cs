using static Zapret.WindowsServices;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed record Release(string Version, string Url, string Digest, long Size);

internal sealed partial class ZapretProfile
{
    const string Repo = "Flowseal/zapret-discord-youtube";
    internal static Release? ParseRelease(string local, byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement;
        if (data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean()) return null;
        string tag = data.GetProperty("tag_name").GetString() ?? "";
        static (Version Number, int Patch) Number(string version)
        {
            var match = Regex.Match(version, @"\A[vV]?(\d+\.\d+\.\d+(?:\.\d+)?)([a-zA-Z]?)\z");
            if (!match.Success || !System.Version.TryParse(match.Groups[1].Value, out var parsed))
                throw new InvalidDataException("Не удалось сравнить версии. Проверьте релизы на GitHub.");
            // В стабильных версиях Flowseal встречаются буквенные суффиксы, например 1.9.9d.
            return (parsed, match.Groups[2].Value.ToLowerInvariant().FirstOrDefault());
        }
        if (Number(tag).CompareTo(Number(local)) <= 0) return null;
        string name = $"zapret-discord-youtube-{tag}.zip";
        foreach (var asset in data.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            string url = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
            if (asset.GetProperty("browser_download_url").GetString() != url || !asset.TryGetProperty("digest", out var field)) break;
            string digest = field.GetString() ?? "";
            long size = asset.GetProperty("size").GetInt64();
            if (size is > 0 and <= 64_000_000 && Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
                return new(tag, url, digest[7..], size);
        }
        throw new InvalidDataException($"Доступна версия {tag}, но не найден официальный ZIP с SHA-256. Откройте релизы на GitHub.");
    }
    internal async Task<Release?> Check() => ParseRelease(Version, await ReleaseSource.DownloadFlow($"https://api.github.com/repos/{Repo}/releases/latest", 2_000_000));
    internal async Task Update(Release release, IProgress<int> progress, IProgress<string> stage)
    {
        RequireStopped();
        string cache = Path.Combine(LocalDir,"updates","flow");
        byte[] zip = await ReleaseSource.DownloadFlow(release.Url, (int)release.Size,progress,cache,release.Digest);
        stage.Report("Проверяем и устанавливаем файлы…");
        RequireStopped();
        Apply(release, zip);
        ReleaseTransfer.Remove(Path.Combine(cache,release.Digest+".part"));
    }
    internal void Apply(Release release, byte[] bytes, bool fresh = false)
    {
        if (bytes.LongLength != release.Size || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Контрольная сумма архива не совпадает. Файлы не изменены.");
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        string prefix = $"zapret-discord-youtube-{release.Version}/";
        var entries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long remaining = 128_000_000;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/')) continue;
            if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("Неизвестная структура архива.");
            string file = entry.FullName[prefix.Length..];
            if (!Regex.IsMatch(file, @"\A(?:[a-zA-Z0-9_(). -]+\.bat|(?:bin|lua|lists|utils)/[a-zA-Z0-9_(). -]+)\z") ||
                file.EndsWith('.') || file.EndsWith(' ') || file.Contains("..") || (remaining -= entry.Length) < 0 || entries.Count > 1024)
                throw new InvalidDataException("Недопустимый файл в архиве релиза.");
            using var input = entry.Open();
            var buffer = new byte[entry.Length];
            for (int read = 0; read < buffer.Length;)
            {
                int n = input.Read(buffer, read, buffer.Length - read);
                if (n == 0) throw new InvalidDataException("Запись в архиве обрывается.");
                read += n;
            }
            entries.Add(file, buffer);
        }
        if (!entries.TryGetValue("service.bat", out var bat) || !entries.ContainsKey("general.bat") || !entries.ContainsKey("bin/winws2.exe")
            || !entries.ContainsKey("bin/WinDivert64.sys") || !entries.Keys.Any(f => f.StartsWith("lua/"))
            || VersionOf(Encoding.UTF8.GetString(bat)).TrimStart('v','V') != release.Version.TrimStart('v','V'))
            throw new InvalidDataException("Архив неполный или версия service.bat не совпадает с релизом.");

        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Game, Youtube, IPSet, Backup, "bin/ACTIVE_GAME_UDP.bin", "bin/ACTIVE_DISCORD_UDP.bin", "utils/targets.txt"
        };
        foreach (var name in UserLists) keep.Add("lists/" + name);
        if (!fresh) entries.Remove(Automatic); // Отсутствие файла означает, что пользователь отключил автопроверку.
        foreach (var file in keep) if (File.Exists(PathOf(file))) entries.Remove(file);
        foreach (string folder in new[] { "bin", "lua", "utils", "lists", ".zapret-backups" })
        {
            var dir = new DirectoryInfo(PathOf(folder));
            if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Обновление через ссылки на папки не поддерживается.");
        }

        string backup = PathOf($".zapret-backups/{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        var replaced = new Stack<string>();
        try
        {
            foreach (var file in entries.Keys.ToArray())
            {
                var source = PathOf(file);
                if (!File.Exists(source)) continue;
                if (new FileInfo(source).Length == entries[file].Length &&
                    File.ReadAllBytes(source).AsSpan().SequenceEqual(entries[file]))
                {
                    entries.Remove(file);
                    continue;
                }
                var copy = Path.Combine(backup, file);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(source, copy);
            }
            // Версию читаем из service.bat, поэтому обновляем его последним.
            foreach (var (file, content) in entries.OrderBy(pair => pair.Key == "service.bat"))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(file))!);
                WriteBytes(file, content);
                replaced.Push(file);
            }
        }
        catch
        {
            bool failed = false;
            foreach (string file in replaced)
            {
                try
                {
                    string old = Path.Combine(backup, file);
                    if (File.Exists(old)) WriteBytes(file, File.ReadAllBytes(old));
                    else File.Delete(PathOf(file));
                }
                catch { failed = true; }
            }
            if (failed) throw new IOException("Не удалось полностью вернуть файлы. Резервная копия в " + backup);
            throw;
        }
    }

}
