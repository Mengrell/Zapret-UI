using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class ZapretProfile
{
    internal const string Game = "utils/game_filter.enabled", Youtube = "utils/youtube_ws.enabled",
        Automatic = "utils/check_updates.enabled", IPSet = "lists/ipset-all.txt", Backup = IPSet + ".backup";
    internal static readonly string[] UserLists = ["list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt"];
    const string NoIP = "203.0.113.113/32";
    internal string[] Modes => YoutubeModes(Read("service.bat"));
    static string[] YoutubeModes(string script) => Regex.Matches(script, @"(?im)^call :youtube_ws_mode ([a-z0-9-]+)")
        .Select(m => m.Groups[1].Value.ToLowerInvariant()).Distinct().ToArray();
    string[] Fakes => Directory.GetFiles(PathOf("bin"), "*.bin")
        .Select(f => Path.GetFileName(f)).Where(f => !f.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase))
        .OrderBy(f => f).ToArray();
    // Обе активные подмены сравниваем за один проход по каталогу bin.
    internal (string Discord, string Games) ActiveFilters(string[] files)
    {
        byte[]? Active(string type)
        {
            string path = PathOf($"bin/ACTIVE_{type}_UDP.bin");
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        byte[]? discord = Active("DISCORD"), games = Active("GAME");
        string discordName = "", gameName = "";
        foreach (var name in files)
        {
            if (discord == null && games == null) break;
            string path = PathOf("bin/" + name);
            long length = new FileInfo(path).Length;
            if (discord?.Length != length && games?.Length != length) continue;
            var bytes = File.ReadAllBytes(path);
            if (discord != null && bytes.AsSpan().SequenceEqual(discord))
            {
                discordName = name;
                discord = null;
            }
            if (games != null && bytes.AsSpan().SequenceEqual(games))
            {
                gameName = name;
                games = null;
            }
        }
        return (discordName, gameName);
    }

    internal static string IpMode(string data) => string.IsNullOrWhiteSpace(data) ? "any" : data.Contains(NoIP) ? "none" : "loaded";
    internal static string Ports(string input)
    {
        string value = input.Replace(" ", "");
        if (value.Length <= 1024 && value.Split(',').All(part =>
        {
            if (!Regex.IsMatch(part, @"\A[1-9][0-9]{0,4}(-[1-9][0-9]{0,4})?\z")) return false;
            var pair = part.Split('-');
            return int.Parse(pair[0]) <= int.Parse(pair[^1]) && int.Parse(pair[^1]) <= 65535;
        })) return value;
        throw new InvalidDataException("Укажите порты от 1 до 65535 или диапазоны через запятую, например 443,1024-1934.");
    }
    internal (string mode, string tcp, string udp) GameSettings()
    {
        string mode = "disabled", tcp = "1024-65535", udp = tcp;
        foreach (var line in Read(Game).ToLowerInvariant().Split('\n'))
        {
            var item = line.Trim().Split('=', 2);
            if (item.Length == 1 && item[0] is "udp" or "tcp" or "all") mode = item[0];
            if (item.Length != 2) continue;
            try
            {
                if (item[0] == "mode" && item[1] is "disabled" or "udp" or "tcp" or "all") mode = item[1];
                if (item[0] == "tcp") tcp = Ports(item[1]);
                if (item[0] == "udp") udp = Ports(item[1]);
            }
            catch (InvalidDataException) { } // Оставляем те же значения по умолчанию, что и в service.bat.
        }
        return (mode, tcp, udp);
    }

    internal void SetGame(string mode, string tcp, string udp)
    {
        if (mode is not ("disabled" or "all" or "tcp" or "udp")) throw new InvalidDataException("Неизвестный режим.");
        Write(Game, $"mode={mode}\r\ntcp={Ports(tcp)}\r\nudp={Ports(udp)}\r\n");
    }
    internal void SetYoutube(string mode)
    {
        if (!Modes.Contains(mode)) throw new InvalidDataException("Неизвестный режим YouTube WS.");
        Write(Youtube, $"mode={mode}\r\n");
    }
    internal void SetIp(string mode)
    {
        var list = Read(IPSet);
        if (mode == IpMode(list)) return;
        if (mode == "loaded")
        {
            var saved = Read(Backup);
            if (IpMode(saved) != "loaded") throw new InvalidDataException("Нет сохранённого списка. Обновите IPSet в разделе «Обновления».");
            Write(IPSet, saved);
            return;
        }
        if (mode is not ("any" or "none")) throw new InvalidDataException("Неизвестный режим IPSet.");
        if (IpMode(list) == "loaded") Write(Backup, list);
        Write(IPSet, mode == "any" ? "" : NoIP + "\r\n");
    }
    internal void SetFake(string type, string file)
    {
        if (type is not ("DISCORD" or "GAME") || !Fakes.Contains(file)) throw new InvalidDataException("Выберите файл из папки bin.");
        WriteBytes($"bin/ACTIVE_{type}_UDP.bin", File.ReadAllBytes(PathOf("bin/" + file)));
    }

}
