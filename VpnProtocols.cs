using System.Text;
using System.Text.Json;

namespace Zapret;

internal sealed partial class VpnImport
{
    internal static string Decode(string encoded)
    {
        var data=string.Concat(encoded.Where(c=>!char.IsWhiteSpace(c))).Replace('-','+').Replace('_','/');
        return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(data.PadRight((data.Length+3)/4*4,'=')));
    }

    // Для диагностики берём название из списка, чтобы не показать случайно переданный ключ.
    internal static string? UnsupportedProtocol(string scheme)=>scheme switch
    {
        "wg" or "wireguard"=>"WireGuard", "amneziawg" or "awg"=>"AmneziaWG",
        "tuic"=>"TUIC", "tg" or "mtproto"=>"MTProto", "ssr"=>"ShadowsocksR", _=>null
    };

    static VpnServer Connection(string line,int index)
    {
        line=line.TrimStart('\uFEFF','\u200B').Replace(@"\://","://").Replace("&amp;","&");
        if (line.Length>8192) throw new InvalidDataException("Слишком длинная запись.");
        if (line.StartsWith("vless://",StringComparison.OrdinalIgnoreCase)) return ParseServer(line,index);
        var scheme=line.Split(':',2)[0].ToLowerInvariant();
        if (UnsupportedProtocol(scheme) is {} name) throw new InvalidDataException($"Протокол {name} пока не поддерживается.");
        if (scheme=="invalid") throw new InvalidDataException("Проверьте адрес, порт и формат записи.");
        if (scheme=="unsupported") throw new InvalidDataException("Запись требует неподдерживаемой настройки транспорта или отключения проверки TLS.");
        if (scheme is not ("vmess" or "trojan" or "ss" or "socks" or "socks5" or "hy2" or "hysteria2") ||
            !line.StartsWith(scheme+"://",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Неизвестный тип подключения.");
        string body=line[(scheme.Length+3)..];
        if (scheme=="vmess" && !body.Contains('@')) return Vmess(Decode(body.Split('#')[0]),index);
        if (scheme=="ss" && !body.Split('#')[0].Contains('@'))
        {
            var pieces=body.Split('#',2);
            line="ss://"+Decode(pieces[0])+(pieces.Length==2?"#"+pieces[1]:"");
        }
        var uri=new Uri(line,UriKind.Absolute);
        if (uri.Port<1 || uri.Host=="" || uri.AbsolutePath is not ("" or "/"))
            throw new InvalidDataException("Неверный адрес или порт сервера.");
        string auth=Uri.UnescapeDataString(uri.UserInfo);
        var server=new VpnServer {
            User=auth, Host=uri.IdnHost.ToLowerInvariant(),Port=uri.Port,
            Name=Label(Uri.UnescapeDataString(uri.Fragment.TrimStart('#')),"Сервер "+index),
            Protocol=scheme switch {"socks5"=>"socks","hy2" or "hysteria2"=>"hysteria","ss"=>"shadowsocks",_=>scheme}
        };
        if (server.Protocol is "shadowsocks" or "socks")
        {
            if (uri.Query!="") throw new InvalidDataException("Дополнительные расширения SOCKS или Shadowsocks не поддерживаются.");
            if (!auth.Contains(':') && auth!="") auth=Decode(auth);
            var pair=auth.Split(':',2);
            if (auth!="" && pair.Length!=2 || auth.Any(char.IsControl)) throw new InvalidDataException("Некорректные данные авторизации.");
            server.User=pair.ElementAtOrDefault(1)??"";
            if (server.Protocol=="shadowsocks")
            {
                if (server.User=="" || pair[0] is not ("aes-128-gcm" or "aes-256-gcm" or "chacha20-ietf-poly1305" or "chacha20-poly1305" or "2022-blake3-aes-128-gcm" or "2022-blake3-aes-256-gcm" or "2022-blake3-chacha20-poly1305"))
                    throw new InvalidDataException("Проверьте метод и пароль Shadowsocks.");
                server.Options["method"]=pair[0];
            }
            else server.Options["login"]=pair[0];
            return server;
        }
        if (auth=="" || auth.Any(char.IsControl)) throw new InvalidDataException("Отсутствуют данные авторизации.");
        if (scheme=="vmess" && !Guid.TryParse(auth,out _)) throw new InvalidDataException("Неверный идентификатор VMess.");
        foreach (var item in uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
        {
            var p=item.Split('=',2);
            if (p.Length!=2) throw new InvalidDataException("Неверный параметр.");
            var value=Uri.UnescapeDataString(p[1]);
            if (value=="" || p[0] is "insecure" or "allowInsecure" && value is "false" or "0") continue;
            var key=p[0] switch {"peer"=>"sni","fingerprint"=>"fp",_=>p[0]};
            if (key is not ("sni" or "fp" or "security" or "alpn" or "type" or "serviceName" or "host" or "path" or "mode")
                || value.Any(char.IsControl) || !server.Options.TryAdd(key,value))
                throw new InvalidDataException("Неподдерживаемые параметры подключения.");
        }
        var options=server.Options;
        options.TryAdd("security",scheme=="vmess"?"none":"tls");
        if (options["security"] is not ("none" or "tls") || scheme!="vmess" && options["security"]!="tls" ||
            options.GetValueOrDefault("type","tcp") is not ("tcp" or "raw" or "ws" or "grpc" or "httpupgrade" or "xhttp"))
            throw new InvalidDataException("Неподдерживаемый тип соединения или настройка TLS.");
        if (server.Protocol=="hysteria") options["type"]="hysteria";
        return server;
    }

    static VpnServer Vmess(string body,int index)
    {
        using var doc=JsonDocument.Parse(body);
        string Field(string key)=>doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty(key,out var item)?item.ToString():"";
        if (!Guid.TryParse(Field("id"),out _) || Field("aid") is not ("" or "0") || Field("type") is not ("" or "none") ||
            Field("scy") is not ("" or "auto" or "aes-128-gcm" or "chacha20-poly1305") ||
            Field("tls") is not ("" or "none" or "tls") || Field("allowInsecure") is not ("" or "0" or "false" or "False"))
            throw new InvalidDataException("Неподдерживаемая конфигурация VMess.");
        string host=Field("add");
        if (host.Contains(':') && !host.StartsWith('[')) host="["+host+"]";
        if (host.IndexOfAny(['#','@','?','/','\\'])>=0 || !ushort.TryParse(Field("port"),out var port))
            throw new InvalidDataException("Неверный адрес VMess.");
        var query=new Dictionary<string,string> { ["type"]=Field("net"),["security"]=Field("tls"),["sni"]=Field("sni"),
            ["fp"]=Field("fp"),["host"]=Field("host"),["alpn"]=Field("alpn"),[Field("net")=="grpc"?"serviceName":"path"]=Field("path") };
        var line=$"vmess://{Field("id")}@{host}:{port}?"+string.Join("&",query.Select(x=>x.Key+"="+Uri.EscapeDataString(x.Value)))+"#"+Uri.EscapeDataString(Field("ps"));
        var result=Connection(line,index);
        if (Field("scy")!="") result.Options["cipher"]=Field("scy");
        return result;
    }
}
