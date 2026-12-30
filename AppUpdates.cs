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
    internal const string Repo = "Mengrell/zapret-ui";
    const string Releases = "repos/" + Repo + "/releases/";
    const string AssetName = "Zapret-UI.exe";
    const int MaxSize = 200 * 1024 * 1024;
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    internal static string Current => typeof(AppUpdates).Assembly.GetName().Version!.ToString(3);

    internal static AppRelease? Parse(byte[] json, string local, bool viaCli)
    {
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement;
        if (data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean()) return null;
        string tag = data.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"\Av?[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(tag.TrimStart('v'), out var version))
            throw new InvalidDataException("У релиза Zapret UI нестандартная версия. Проверьте релизы на GitHub.");
        if (version <= Version.Parse(local)) return null;

        foreach (var asset in data.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            if (asset.GetProperty("state").GetString() != "uploaded" || !asset.TryGetProperty("digest", out var hash)) break;
            string digest = hash.GetString() ?? "";
            long size = asset.GetProperty("size").GetInt64();
            long id = asset.GetProperty("id").GetInt64();
            if (id > 0 && size is > 0 and <= MaxSize && Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
                return new(version.ToString(3), id, size, digest[7..], viaCli);
        }
        throw new InvalidDataException($"Для Zapret UI {tag} нет готового {AssetName} с SHA-256. Проверьте релизы позже.");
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
            // The public API returns 404 for a private repo. Delegate private access to
            // an existing GitHub CLI login. No credentials enter the WebView or the EXE.
            viaCli = true;
            buffer.SetLength(0);
            await Fetch("latest", true, buffer, 2_000_000, null, timeout.Token);
        }
        return Parse(buffer.ToArray(), local ?? Current, viaCli);
    }

    static async Task Fetch(string endpoint, bool viaCli, Stream output, long limit, Action<int>? progress, CancellationToken ct)
    {
        string accept = endpoint == "latest" ? "application/vnd.github+json" : "application/octet-stream";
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

    internal static async Task Download(AppRelease release, string stage, Action<int>? progress)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            await Fetch("assets/" + release.AssetId, release.Private, output, release.Size, progress, timeout.Token);
            output.Flush(true);
        }
        // Windows version resources must be read after closing the writable handle.
        using var input = File.OpenRead(stage);
        Validate(input, release);
    }

    internal static void Validate(FileStream file, AppRelease release)
    {
        file.Position = 0;
        if (file.Length != release.Size ||
            !Convert.ToHexString(SHA256.HashData(file)).Equals(release.Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Размер или SHA-256 файла Zapret UI не совпадает. Установка отменена.");
        var metadata = FileVersionInfo.GetVersionInfo(file.Name);
        string version = $"{metadata.FileMajorPart}.{metadata.FileMinorPart}.{metadata.FileBuildPart}";
        if (metadata.ProductName != "Zapret UI" || version != release.Version)
            throw new InvalidDataException($"Ожидался Zapret UI {release.Version}, получен {metadata.ProductName} {version}. Установка отменена.");
    }
}
