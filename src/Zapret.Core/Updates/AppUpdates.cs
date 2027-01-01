using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed record AppRelease(string Version, long AssetId, long Size, string Digest);

internal static class AppUpdates
{
    internal const string Repo = "Mengrell/Zapret-UI";
#if NET6_0
    internal const string AssetName = "ZapretUI-Win7.exe";
#else
    internal const string AssetName = "ZapretUI.exe";
#endif
    internal const string LegacyName = "Zapret-UI.exe";
    const int MaxSize = 200 * 1024 * 1024;
    internal static string Current => typeof(AppUpdates).Assembly.GetName().Version!.ToString(3);

    static readonly Lazy<string> RunningDigest = new(() => FileDigest(Environment.ProcessPath!));

    internal static string FileDigest(string path)
    {
        using var file = File.OpenRead(path);
        return Digest(file);
    }

    static string Digest(Stream stream)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    internal static AppRelease? Parse(byte[] json, string local, string? localDigest = null)
    {
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement;
        if (data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean()) return null;
        string tag = data.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"\Av?[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(tag.TrimStart('v'), out var version))
            throw new InvalidDataException("У релиза Zapret UI нестандартная версия. Проверьте релизы на GitHub.");
        var installed = Version.Parse(local);
        if (version < installed) return null;

        // Если релиз содержит EXE под старым и новым именами, их содержимое должно совпадать.
        AppRelease? selected = null;
        if (!data.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("В релизе отсутствуют файлы Zapret UI.");
        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var name)) continue;
            bool preferred = name.GetString() == AssetName;
            if (!preferred && (AssetName != "ZapretUI.exe" || name.GetString() != LegacyName)) continue;
            if (!asset.TryGetProperty("state", out var state) || state.GetString() != "uploaded" ||
                !asset.TryGetProperty("digest", out var hash) || hash.ValueKind != JsonValueKind.String ||
                !Regex.IsMatch(hash.GetString()!, @"\Asha256:[a-fA-F0-9]{64}\z") ||
                !asset.TryGetProperty("size", out var bytes) || !bytes.TryGetInt64(out long size) || size is <= 0 or > MaxSize ||
                !asset.TryGetProperty("id", out var key) || !key.TryGetInt64(out long id) || id <= 0)
                throw new InvalidDataException($"Для {name} не удалось проверить размер или SHA-256. Установка отменена.");
            string digest = hash.GetString()![7..].ToUpperInvariant();
            if (selected != null && (digest != selected.Digest || selected.Size != size))
                throw new InvalidDataException("Две сборки Zapret UI в релизе различаются. Проверьте релиз.");
            if (preferred || selected == null) selected = new(version.ToString(3), id, size, digest);
        }
        if (selected == null) throw new InvalidDataException($"В релизе {tag} отсутствует {AssetName}.");
        if (version == installed && selected.Digest.Equals(localDigest ?? RunningDigest.Value,
            StringComparison.OrdinalIgnoreCase)) return null;
        return selected;
    }

    internal static async Task<AppRelease?> Check(string? local = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var buffer = new MemoryStream();
        await ReleaseSource.FetchApp("latest", buffer, 2_000_000, null, timeout.Token);
        return await Task.Run(() => Parse(buffer.ToArray(), local ?? Current));
    }

    internal static void CheckResponse(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var headers = response.Headers;
        bool limited = response.StatusCode == HttpStatusCode.TooManyRequests ||
            response.StatusCode == HttpStatusCode.Forbidden &&
            (headers.RetryAfter != null || headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0"));
        if (limited)
            throw new InvalidOperationException("GitHub временно ограничил число запросов. Повторите проверку позже.");
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("GitHub отклонил запрос обновления Zapret UI (HTTP 403). Повторите проверку позже.");
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("Стабильный релиз Zapret UI недоступен (HTTP 404). Проверьте раздел «Релизы на GitHub».");
        response.EnsureSuccessStatusCode();
    }

    internal static async Task Download(AppRelease release, string stage, Action<int>? progress, string cache)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            await ReleaseSource.FetchApp("assets/" + release.AssetId, output, release.Size, progress, timeout.Token, cache, release.Digest);
            output.Flush(true);
        }
        // Размер, хеш и версию временного файла проверяет AppRestart.Replace до замены.
    }

    internal static void ValidateBytes(FileStream file, AppRelease release)
    {
        file.Position = 0;
        if (file.Length != release.Size ||
            !Digest(file).Equals(release.Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Размер или SHA-256 файла Zapret UI не совпадает. Установка отменена.");
    }

    internal static void Validate(FileStream file, AppRelease release)
    {
        ValidateBytes(file,release);
        var metadata = FileVersionInfo.GetVersionInfo(file.Name);
        string version = $"{metadata.FileMajorPart}.{metadata.FileMinorPart}.{metadata.FileBuildPart}";
        if (metadata.ProductName != "Zapret UI" || version != release.Version)
            throw new InvalidDataException($"Ожидался Zapret UI {release.Version}, получен {metadata.ProductName} {version}. Установка отменена.");
    }
}
