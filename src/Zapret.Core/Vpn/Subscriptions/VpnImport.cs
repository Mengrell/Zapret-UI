using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Zapret;

internal sealed partial class VpnImport
{
    const int Limit = 1024 * 1024;
    internal VpnSource? Source;
    internal List<VpnServer> Servers = new();
    internal List<string> Errors = new();
    internal int Duplicates;
    int telegramLinks;
    internal bool HasImportErrors=>Errors.Count>telegramLinks;
    internal object Preview() => new { servers=Servers.Select(x=>x.Public()), errors=Errors, skipped=Errors.Count, duplicates=Duplicates, source=Source?.Public() };

    static string Label(string text, string fallback)
    {
        text = new string(text.Where(c=>!char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(72).ToArray()).Trim();
        return text.Length == 0 || text.Contains("://") || text.Contains('@') || text.Contains('?') || Guid.TryParse(text,out _) ? fallback : text;
    }

    static VpnServer ParseServer(string line, int index)
    {
        // В сообщениях Markdown двоеточие в схеме иногда экранировано.
        if (line.StartsWith(@"vless\://",StringComparison.OrdinalIgnoreCase)) line=line.Remove(5,1);
        line=line.TrimStart('\uFEFF','\u200B').Replace("&amp;","&");
        if (!line.StartsWith("vless://",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Запись не относится к VLESS.");
        if (line.Length>8192 || !Uri.TryCreate(line,UriKind.Absolute,out var uri) || uri.Port is <1 or >65535 ||
            uri.AbsolutePath is not ("" or "/") || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            throw new InvalidDataException("Неверный адрес или порт VLESS.");
        string user=Uri.UnescapeDataString(uri.UserInfo);
        if (Guid.TryParse(user,out var uuid) && uuid!=Guid.Empty) user=uuid.ToString();
        else if (user.Length==0 || Encoding.UTF8.GetByteCount(user)>=30 || user.Any(char.IsControl) || user.Contains(':'))
            throw new InvalidDataException("Некорректный идентификатор пользователя VLESS.");

        var server = new VpnServer { Host=uri.IdnHost.ToLowerInvariant(), Port=uri.Port, User=user.ToString(),
            Name=Label(Uri.UnescapeDataString(uri.Fragment.TrimStart('#')).Replace(user,"",StringComparison.OrdinalIgnoreCase), "Сервер "+index) };
        var options=server.Options;
        bool capabilitySeen=false;
        foreach (var part in uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
        {
            var pair=part.Split('=',2);
            if (pair.Length!=2) throw new InvalidDataException("Неверные параметры VLESS.");
            var value=Uri.UnescapeDataString(pair[1]);
            pair[0]=pair[0].ToLowerInvariant() switch {
                "servername" or "peer"=>"sni","fingerprint"=>"fp","publickey"=>"pbk","shortid"=>"sid","spiderx"=>"spx",
                "network"=>"type","servicename"=>"serviceName","headertype"=>"headerType","allowinsecure" or "insecure"=>"allowInsecure",
                var key=>key
            };
            if (pair[0] is "type" or "security" or "flow" or "encryption" or "allowInsecure") value=value.ToLowerInvariant();
            if (pair[0]=="type" && value=="splithttp") value="xhttp";
            if (pair[0] is "remark" or "remarks" or "name" or "group" or "emoji")
            {
                if (uri.Fragment=="" && pair[0] is "name" or "remark" or "remarks") server.Name=Label(value,"Сервер "+index);
                continue;
            }
            // Метка возможностей из ссылки не меняет параметры подключения или идентичность сервера.
            if (pair[0]=="support-x25519mlkem768")
            {
                if (capabilitySeen || (!bool.TryParse(value,out _) && value is not ("1" or "0")))
                    throw new InvalidDataException("Некорректная метка возможностей VLESS.");
                capabilitySeen=true;
                continue;
            }
            if (value.Length==0) continue;
            if (pair[0] is not ("type" or "security" or "encryption" or "sni" or "pbk" or "fp" or "sid" or "spx" or "flow" or "host" or "path" or "alpn" or "serviceName" or "headerType" or "allowInsecure" or "mode"))
                throw new InvalidDataException("Есть неподдерживаемые параметры VLESS. Проверьте транспорт и расширения профиля.");
            if (value.Any(char.IsControl) || !options.TryAdd(pair[0],value))
                throw new InvalidDataException("Недопустимый или повторный параметр.");
        }
        var type=options.GetValueOrDefault("type","tcp");
        var security=options.GetValueOrDefault("security","none");
        if (type is not ("tcp" or "raw" or "ws" or "grpc" or "xhttp" or "httpupgrade") ||
            security is not ("none" or "tls" or "reality") ||
            options.GetValueOrDefault("encryption","none")!="none" ||
            options.GetValueOrDefault("headerType","none")!="none" ||
            (type=="xhttp"?options.GetValueOrDefault("mode","auto") is not ("auto" or "packet-up" or "stream-up" or "stream-one"):options.GetValueOrDefault("mode","gun") is not ("gun" or "multi")) ||
            options.GetValueOrDefault("allowInsecure","0") is not ("0" or "false") ||
            (options.TryGetValue("flow",out var flow) && (flow is not ("xtls-rprx-vision" or "xtls-rprx-vision-udp443") || type is not ("tcp" or "raw") || security=="none")))
            throw new InvalidDataException("Неподдерживаемый транспорт или режим защиты.");
        if (security=="reality" && (!options.ContainsKey("sni") || !options.ContainsKey("pbk") || type=="ws"))
            throw new InvalidDataException("Проверьте параметры REALITY.");
        return server;
    }

    internal static VpnImport Parse(string text, VpnSource? source=null)
    {
        if (text.Length>Limit) throw new InvalidDataException("Превышен лимит в 1 МБ.");
        text=VpnSubscription.Content(text,source);
        var result=new VpnImport { Source=source };
        var found=new HashSet<(string connection,string label)>();
        int line=0;
        foreach (string entry in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(entry) || entry.TrimStart().StartsWith('#')) continue;
            if (++line>10000 || result.Servers.Count>=5000) throw new InvalidDataException("Слишком большой список серверов.");
            try
            {
                var raw=entry.Trim();
                if (raw.StartsWith("tg://proxy?",StringComparison.OrdinalIgnoreCase) || raw.StartsWith("mtproto://",StringComparison.OrdinalIgnoreCase))
                {
                    // Прокси Telegram приходит вместе с VLESS и не мешает обновлению VPN-серверов.
                    result.telegramLinks++;
                    result.Errors.Add($"Строка {line}. MTProto предназначен для Telegram и пропущен при импорте VPN.");
                    continue;
                }
                var server=Connection(raw,line);
                if (server.User.Length>=6 && server.Name.Contains(server.User,StringComparison.OrdinalIgnoreCase))
                    server.Name="Сервер "+line;
                if (source!=null) server.Source=source.Id;
                if (found.Add((server.Identity,server.Alias))) result.Servers.Add(server);
                else result.Duplicates++;
            }
            catch (InvalidDataException e) { result.Errors.Add($"Строка {line}. {e.Message}"); }
            catch (Exception ex) when (ex is FormatException or ArgumentException or JsonException) { result.Errors.Add($"Строка {line}. Повреждённая запись или неверный адрес."); }
        }
        if (result.Servers.Count==0)
            throw new InvalidDataException(result.Errors.FirstOrDefault()??"В подписке нет поддерживаемых подключений.");
        return result;
    }

}
