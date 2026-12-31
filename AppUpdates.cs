using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed record AppRelease(string Version, long AssetId, long Size, string Digest, bool Private);

internal static class AppUpdates
{
    internal const string Repo = "Mengrell/Zapret-UI";
    const string Releases = "repos/" + Repo + "/releases/";
#if NET6_0
    internal const string AssetName = "ZapretUI-Win7.exe";
#else
    internal const string AssetName = "ZapretUI.exe";
#endif
    internal const string LegacyName = "Zapret-UI.exe";
    const int MaxSize = 200 * 1024 * 1024;
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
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

    internal static AppRelease? Parse(byte[] json, string local, bool viaCli, string? localDigest = null)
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
            if (preferred || selected == null) selected = new(version.ToString(3), id, size, digest, viaCli);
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
        bool viaCli = false;
        try
        {
            await Fetch("latest", false, buffer, 2_000_000, null, timeout.Token);
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            // Для закрытого репозитория GitHub может вернуть 404 даже при наличии релиза.
            // В этом случае повторяем запрос через GitHub CLI с уже выполненным входом.
            viaCli = true;
            buffer.SetLength(0);
            await Fetch("latest", true, buffer, 2_000_000, null, timeout.Token);
        }
        return await Task.Run(() => Parse(buffer.ToArray(), local ?? Current, viaCli));
    }

    static async Task Fetch(string endpoint, bool viaCli, Stream output, long limit, Action<int>? progress, CancellationToken ct, string? cache = null, string? digest = null)
    {
        string accept = endpoint == "latest" ? "application/vnd.github+json" : "application/octet-stream";
        if (!viaCli && cache != null && digest != null)
        {
            await ReleaseTransfer.Copy(Http,"https://api.github.com/" + Releases + endpoint,
                cache,digest,limit,output,progress,ct);
            return;
        }
        async Task Copy(Stream input)
        {
            var bytes = new byte[81920];
            long total = 0;
            int sent = -1;
            int count;
            while ((count = await input.ReadAsync(bytes,ct)) > 0)
            {
                total += count;
                if (total > limit) throw new InvalidDataException("GitHub вернул файл больше ожидаемого.");
                await output.WriteAsync(bytes.AsMemory(0,count),ct);
                int percent = (int)(100 * total / limit);
                if (sent != percent) progress?.Invoke(sent = percent);
            }
        }
        if (!viaCli)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/" + Releases + endpoint);
            request.Headers.UserAgent.ParseAdd("Zapret-UI/" + Current);
            request.Headers.Accept.ParseAdd(accept);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != "https") throw new InvalidDataException("Требуется HTTPS.");
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            await Copy(stream);
            return;
        }

        string cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"GitHub CLI","gh.exe");
        const string noAccess = "Релиз Zapret UI недоступен. Для закрытого репозитория нужен доступ и вход через GitHub CLI (gh auth login).";
        if (!File.Exists(cli)) throw new InvalidOperationException(noAccess);
        var info = new ProcessStartInfo(cli)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "api", "--hostname", "github.com", Releases + endpoint, "-H", "Accept: " + accept }
        };
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        info.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        using var process = Process.Start(info) ?? throw new InvalidOperationException(noAccess);
        try
        {
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null,ct);
            await Copy(process.StandardOutput.BaseStream);
            await process.WaitForExitAsync(ct);
            await errors;
            if (process.ExitCode != 0) throw new InvalidOperationException(noAccess);
        }
        finally { if (!process.HasExited) process.Kill(); }
    }

    internal static async Task Download(AppRelease release, string stage, Action<int>? progress, string cache)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            await Fetch("assets/" + release.AssetId, release.Private, output, release.Size, progress, timeout.Token, cache, release.Digest);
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
