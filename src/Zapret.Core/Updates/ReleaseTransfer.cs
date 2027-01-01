using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Zapret;

internal static class ReleaseTransfer
{
    internal static async Task<byte[]> ReadLimited(Stream input,int limit,IProgress<int>? progress,CancellationToken ct)
    {
        using var output = new MemoryStream();
        await CopyLimited(input, output, limit, n => progress?.Report(n), ct);
        return output.ToArray();
    }

    internal static async Task CopyLimited(Stream input, Stream output, long limit, Action<int>? progress, CancellationToken ct)
    {
        var bytes = new byte[32768];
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

    const int Block = 4 * 1024 * 1024;
    internal static async Task Copy(HttpClient http, string url, string directory, string digest, long size,
        Stream output, Action<int>? progress, CancellationToken ct)
    {
        if (digest.Length != 64 || !digest.All(Uri.IsHexDigit) || size <= 0)
            throw new InvalidDataException("Нет данных для проверки файла.");
        var folder = Directory.CreateDirectory(directory);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Недопустимый путь к кэшу.");
        string path = Path.Combine(folder.FullName,digest + ".part");
        foreach (var old in folder.EnumerateFiles("*.part"))
            if (old.Name.Length == 69 && old.Name[..64].All(Uri.IsHexDigit) &&
                !old.FullName.Equals(path,StringComparison.OrdinalIgnoreCase)) Remove(old.FullName);
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Недопустимая ссылка в кэше.");
        using var file = new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,
            131072,FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length > size) file.SetLength(0);
        file.Position = file.Length;
        int last = -1;
        long received = file.Length;
        object sync = new();
        void Count(int n)
        {
            lock (sync)
            {
                received += n;
                int percent = (int)(received*100/size);
                if (percent > last) progress?.Invoke(last = percent);
            }
        }

        // Первый запрос проверяет поддержку диапазонов. При обычном ответе 200 используем этот же поток.
        var source = new Uri(url);
        async Task<byte[]> Part(long start, bool first)
        {
            long end = Math.Min(size, start + Block) - 1;
            using var request = new HttpRequestMessage(HttpMethod.Get,source);
            request.Headers.UserAgent.ParseAdd("Zapret-UI/" + AppUpdates.Current);
            request.Headers.Accept.ParseAdd("application/octet-stream");
            if (start > 0 || size > Block) request.Headers.Range = new RangeHeaderValue(start,end);
            using var response = await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            response.EnsureSuccessStatusCode();
            var final = response.RequestMessage?.RequestUri;
            if (final?.Scheme != "https") throw new InvalidDataException("Требуется HTTPS.");
            if (first) source = final;
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            var range = response.Content.Headers.ContentRange;
            bool full = first && response.StatusCode == HttpStatusCode.OK;
            if (!full && (response.StatusCode != HttpStatusCode.PartialContent || range?.Unit != "bytes" ||
                range.From != start || range.To != end || range.Length != size))
                throw new InvalidDataException("Сервер вернул неверную часть файла.");
            if (first)
            {
                if (full)
                {
                    file.SetLength(0);
                    file.Position = received = 0;
                    end = size-1;
                }
                var buffer = new byte[131072];
                int n;
                while ((n = await stream.ReadAsync(buffer,ct)) != 0)
                {
                    if (file.Position+n > end+1) throw new InvalidDataException("Превышен размер файла.");
                    await file.WriteAsync(buffer.AsMemory(0,n),ct);
                    Count(n);
                }
                if (file.Position != end+1) throw new EndOfStreamException("Загрузка прервалась. Повторите обновление для продолжения.");
                return [];
            }
            byte[] data = new byte[end-start+1];
            for (int i=0; i<data.Length;)
            {
                int n = await stream.ReadAsync(data.AsMemory(i),ct);
                if (n == 0) throw new EndOfStreamException("Загрузка прервалась. Повторите обновление для продолжения.");
                Count(n);
                i += n;
            }
            return data;
        }

        if (file.Position < size)
        {
            await Part(file.Position,true);
            // Храним только непрерывную часть файла, чтобы продолжить с правильного байта после обрыва.
            while (file.Position < size)
            {
                var parts = Enumerable.Range(0,3).Select(i => file.Position + i*(long)Block)
                    .Where(offset => offset < size).Select(offset => Part(offset,false));
                foreach (var part in await Task.WhenAll(parts)) await file.WriteAsync(part,ct);
            }
        }
        Count(0);
        file.Position = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[131072];
        int read;
        while ((read = await file.ReadAsync(bytes,ct)) > 0)
        {
            hash.AppendData(bytes,0,read);
            await output.WriteAsync(bytes.AsMemory(0,read),ct);
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(digest,StringComparison.OrdinalIgnoreCase))
        {
            file.SetLength(0);
            throw new InvalidDataException("Контрольная сумма не совпадает. Повторите загрузку.");
        }
    }

    internal static void Remove(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
