using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed record Release(string Version, string Url, string Digest, long Size);

internal sealed partial class Project
{
    const string Repo = "Flowseal/zapret-discord-youtube";
    const string Raw = "https://raw.githubusercontent.com/" + Repo + "/refs/heads/main/.service/";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    static async Task<byte[]> Download(string url, int limit, IProgress<int>? progress = null, string? cache = null, string? digest = null)
    {
        if (cache != null && digest != null)
        {
            using var timeoutCache = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            using var output = new MemoryStream(limit);
            await ReleaseTransfer.Copy(Http,url,cache,digest,limit,output,n => progress?.Report(n),timeoutCache.Token);
            return output.ToArray();
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Zapret-Desktop/1.0");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != "https") throw new InvalidDataException("Требуется HTTPS.");
        using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await ReadLimited(input,limit,progress,timeout.Token);
    }

    internal static async Task<byte[]> ReadLimited(Stream input,int limit,IProgress<int>? progress,CancellationToken ct)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[32768];
        int n, last=-1;
        while ((n = await input.ReadAsync(buffer,ct)) > 0)
        {
            if (output.Length+n>limit) throw new InvalidDataException("Размер файла превышает ожидаемый.");
            output.Write(buffer,0,n);
            int value=(int)(output.Length*100/limit);
            if(value!=last) progress?.Report(last=value);
        }
        return output.ToArray();
    }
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
    internal async Task<Release?> Check() => ParseRelease(Version, await Download($"https://api.github.com/repos/{Repo}/releases/latest", 2_000_000));
    internal async Task Update(Release release, IProgress<int> progress, IProgress<string> stage)
    {
        RequireStopped();
        string cache = Path.Combine(LocalDir,"updates","flow");
        byte[] zip = await Download(release.Url, (int)release.Size,progress,cache,release.Digest);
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

    static bool IsNetwork(string row)
    {
#if NET6_0
        string[] fields = row.Split('/');
        if (fields.Length != 2 || !IPAddress.TryParse(fields[0], out var address) ||
            !byte.TryParse(fields[1],out var bits)) return false;
        var bytes = address.GetAddressBytes();
        if (bits > bytes.Length * 8) return false;
        for (int i = bits; i < bytes.Length * 8; i++)
            if ((bytes[i / 8] & (128 >> (i % 8))) != 0) return false;
        return true;
#else
        return IPNetwork.TryParse(row, out _);
#endif
    }

    internal static void ValidateIps(string list)
    {
        var rows = list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rows.Length == 0 || !rows.All(row => IsNetwork(row) || IPAddress.TryParse(row, out _)))
            throw new InvalidDataException("Получен некорректный список IPSet. Текущий список сохранён.");
    }
    internal async Task UpdateIps()
    {
        string list = Encoding.UTF8.GetString(await Download(Raw + "ipset-service.txt", 12_000_000));
        ValidateIps(list);
        if (IpMode(Read(IPSet)) == "loaded") Write(Backup, Read(IPSet));
        Write(IPSet, list);
    }

    internal async Task<string> Hosts()
    {
        string text = Encoding.UTF8.GetString(await Download(Raw + "hosts", 512_000));
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rows.Length == 0 || !rows.All(row => IPAddress.TryParse(row.Split(' ')[0], out _)))
            throw new InvalidDataException("Не удалось проверить загруженные записи hosts.");
        string hosts = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
        var existing = File.ReadAllLines(hosts).Select(l => l.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rows.All(existing.Contains)) return "Все записи hosts уже есть в системе.";
        string path = Path.Combine(Path.GetTempPath(), $"zapret_hosts_{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, text);
        Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), $"\"{path}\"");
        Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{hosts}\"");
        return "Проверьте записи в Блокноте и вручную перенесите нужные в системный hosts.";
    }
}
