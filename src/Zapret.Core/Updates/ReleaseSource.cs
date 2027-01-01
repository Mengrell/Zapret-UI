namespace Zapret;

internal static class ReleaseSource
{
    const string Releases = "repos/" + AppUpdates.Repo + "/releases/";
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static async Task FetchApp(string endpoint, Stream output, long limit, Action<int>? progress, CancellationToken ct, string? cache = null, string? digest = null)
    {
        string accept = endpoint == "latest" ? "application/vnd.github+json" : "application/octet-stream";
        if (cache != null && digest != null)
        {
            await ReleaseTransfer.Copy(Http,"https://api.github.com/" + Releases + endpoint,
                cache,digest,limit,output,progress,ct);
            return;
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/" + Releases + endpoint);
        request.Headers.UserAgent.ParseAdd("Zapret-UI/" + AppUpdates.Current);
        request.Headers.Accept.ParseAdd(accept);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        AppUpdates.CheckResponse(response);
        if (response.RequestMessage?.RequestUri?.Scheme != "https") throw new InvalidDataException("Требуется HTTPS.");
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        await ReleaseTransfer.CopyLimited(stream, output, limit, progress, ct);
    }

    internal static async Task<byte[]> DownloadFlow(string url, int limit, IProgress<int>? progress = null, string? cache = null, string? digest = null)
    {
        if (cache != null && digest != null)
        {
            using var timeoutCache = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            using var output = new MemoryStream(limit);
            await ReleaseTransfer.Copy(Http,url,cache,digest,limit,output,n => progress?.Report(n),timeoutCache.Token);
            return output.Length == limit ? output.GetBuffer() : output.ToArray();
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Zapret-Desktop/1.0");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != "https") throw new InvalidDataException("Требуется HTTPS.");
        using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await ReleaseTransfer.ReadLimited(input,limit,progress,timeout.Token);
    }
}
