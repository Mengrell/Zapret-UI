using System.Diagnostics;
using System.Net;
using System.Text;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    const string Raw = "https://raw.githubusercontent.com/" + Repo + "/refs/heads/main/.service/";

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
        string list = Encoding.UTF8.GetString(await ReleaseSource.DownloadFlow(Raw + "ipset-service.txt", 12_000_000));
        ValidateIps(list);
        var previous = Read(IPSet);
        if (IpMode(previous) == "loaded") Write(Backup, previous);
        Write(IPSet, list);
    }

    internal async Task<string> Hosts()
    {
        string text = Encoding.UTF8.GetString(await ReleaseSource.DownloadFlow(Raw + "hosts", 512_000));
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
