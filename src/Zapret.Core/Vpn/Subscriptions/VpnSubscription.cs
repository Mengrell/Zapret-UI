using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Zapret;

// Из конфигураций провайдера берём только подключения. Системные параметры и правила остаются локальными.
internal static class VpnSubscription
{
    const int Limit=1024*1024;
    static readonly Regex YamlStart=new(@"(?m)^[ \t]*['""]?proxies['""]?[ \t]*:",RegexOptions.CultureInvariant);
    static readonly Regex Boundary=new(@"(?i)(?<![\s,;])[\s,;]+(?=(?:vless|vmess|trojan|ss|socks5?|hy2|hysteria2|wg|wireguard|amneziawg|awg|tuic|mtproto|tg)\\?://)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(300));
    internal static string Content(string raw,VpnSource? source=null)
    {
        var links=new StringBuilder();
        void Add(string line)
        {
            if (links.Length+line.Length+Environment.NewLine.Length>Limit) throw new InvalidDataException("Слишком большой список серверов.");
            links.AppendLine(line);
        }
        void Expand(string value,int depth)
        {
            if (depth>5) throw new InvalidDataException("Слишком много вложенных форматов подписки.");
            string text=value.Trim().TrimStart('\uFEFF','\u200B').Trim().ReplaceLineEndings("\n");
            int offset=0;
            while (offset<text.Length && text[offset]=='#')
            {
                int end=text.IndexOf('\n',offset);
                if (end<0) end=text.Length;
                var meta=text[offset..end].TrimStart('#',' ').Split(':',2);
                if (meta.Length==2) source?.Metadata(meta[0],meta[1]);
                offset=end;
                while (offset<text.Length && char.IsWhiteSpace(text[offset])) offset++;
            }
            if (offset==text.Length) return;
            text=text[offset..];
            if (text.StartsWith('<')) throw new InvalidDataException("Сервер вернул веб-страницу. Нужна ссылка для импорта в VPN-клиент.");
            if (!text.StartsWith('{') && !text.StartsWith('[') && !text.StartsWith('"'))
            {
                if (YamlStart.IsMatch(text)) text=VpnYaml.ToJson(text);
                else if (!text.Contains("://"))
                {
                    if (text.StartsWith("base64:",StringComparison.OrdinalIgnoreCase)) text=text[7..];
                    // Сервис может кодировать отдельно каждую запись без символов заполнения.
                    if (text.Contains('\n'))
                    {
                        var rows=text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                        if (rows.Length>10000) throw new InvalidDataException("Слишком много строк подписки.");
                        if (rows.Length>1 && rows.All(EncodedLink))
                        {
                            foreach(var row in rows) Expand(VpnImport.Decode(row),depth+1);
                            return;
                        }
                    }
                    string decoded;
                    try { decoded=VpnImport.Decode(text); }
                    catch(Exception ex) when (ex is FormatException or DecoderFallbackException)
                    {
                        if (text.Contains('\n'))
                        {
                            foreach(var chunk in text.Split('\n',StringSplitOptions.RemoveEmptyEntries))
                                try { Expand(VpnImport.Decode(chunk),depth+1); }
                                catch(Exception e) when (e is FormatException or DecoderFallbackException) { Add("invalid://"); }
                            return;
                        }
                        throw new InvalidDataException("Формат подписки не распознан. Ожидается список ссылок, Base64, JSON или YAML.");
                    }
                    Expand(decoded,depth+1);
                    return;
                }
                else
                {
                    foreach (var rawLine in text.Split('\n'))
                    {
                        string line=rawLine.Trim();
                        if (line=="" || line.StartsWith('#')) continue;
                        if (!line.Contains("://") && line.Length>20)
                        {
                            try { Expand(VpnImport.Decode(line),depth+1); continue; }
                            catch(Exception e) when (e is FormatException or DecoderFallbackException) {}
                        }
                        foreach(var entry in Boundary.Split(line)) Add(entry.Trim());
                    }
                    return;
                }
            }
            JsonDocument doc;
            try { doc=JsonDocument.Parse(text,new JsonDocumentOptions { MaxDepth=32,AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip }); }
            catch(JsonException)
            {
                if (text.Contains('\n') && text.Split('\n').All(s=>s.Trim().StartsWith('{') && s.Trim().EndsWith('}')))
                {
                    foreach (var part in text.Split('\n')) Expand(part,depth+1);
                    return;
                }
                throw new InvalidDataException("Подписка содержит некорректный JSON.");
            }
            using (doc)
            {
                var root=doc.RootElement;
                source?.Title(Value(root,"profile-title",Value(root,"profileTitle",Value(root,"title"))));
                source?.Metadata("subscription-userinfo",Value(root,"subscription-userinfo"));
                foreach (var entry in Extract(root))
                {
                    if (!entry.Contains("://") || entry.Contains('\n'))
                    {
                        try { Expand(entry,depth+1); }
                        catch(InvalidDataException) { Add("invalid://"); }
                    }
                    else Add(entry);
                }
            }
        }
        try { Expand(raw,0); }
        catch(RegexMatchTimeoutException) { throw new InvalidDataException("Слишком сложная структура списка серверов."); }
        if (links.Length==0) throw new InvalidDataException("В ответе нет поддерживаемых подключений.");
        return links.ToString();
    }

    static bool EncodedLink(string row)
    {
        try
        {
            string value=VpnImport.Decode(row).Trim();
            int colon=value.IndexOf("://",StringComparison.Ordinal);
            return colon is >0 and <20 && !value.Contains('\n');
        }
        catch(Exception ex) when (ex is FormatException or DecoderFallbackException) { return false; }
    }

    static JsonElement Field(JsonElement obj,string name)=>obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(name,out var field)?field:default;
    static string Value(JsonElement obj,string name,string fallback="")
    {
        var field=Field(obj,name);
        return field.ValueKind switch { JsonValueKind.String=>field.GetString()??fallback,JsonValueKind.Number=>field.GetRawText(),
            JsonValueKind.True=>"true",JsonValueKind.False=>"false",_=>fallback };
    }
    static bool Yes(JsonElement obj,string name)=>Value(obj,name).ToLowerInvariant() is "true" or "1";
    static IEnumerable<JsonElement> Entries(JsonElement item)
    {
        if (item.ValueKind==JsonValueKind.Array)
            foreach(var element in item.EnumerateArray()) yield return element;
        else yield return item;
    }
    static IEnumerable<string> Extract(JsonElement obj,string label="")
    {
        if (obj.ValueKind==JsonValueKind.Array)
        {
            foreach(var entry in obj.EnumerateArray()) foreach(var link in Extract(entry,label)) yield return link;
            yield break;
        }
        if (obj.ValueKind==JsonValueKind.String)
        {
            string line=obj.GetString()!.Trim();
            if (line!="" && label!="" && !line.Contains('#') && !line.Contains('\n') && line.Contains("://"))
                line+="#"+Uri.EscapeDataString(label);
            if (line!="") yield return line;
            yield break;
        }
        if (obj.ValueKind!=JsonValueKind.Object) { yield return "invalid://";yield break; }
        label=Value(obj,"remarks",Value(obj,"remark",Value(obj,"name",Value(obj,"tag",label))));
        string protocol=Value(obj,"protocol",Value(obj,"type")).ToLowerInvariant();
        if (protocol is "direct" or "freedom" or "blackhole" or "block" or "dns" or "urltest" or "selector" or "loopback") yield break;
        if (protocol is "vless" or "vmess" or "trojan" or "shadowsocks" or "ss" or "socks5" or "socks" or "hysteria2" or "hy2" or "hysteria")
        {
            foreach(var line in Nodes(obj,protocol,label)) yield return line;
            yield break;
        }
        if (VpnImport.UnsupportedProtocol(protocol)!=null)
        {
            yield return protocol+"://";
            yield break;
        }
        bool found=false;
        foreach(var field in new[]{"links","vless","outbounds","servers","configs","data","response","proxies","link","url","subscription","content"})
        {
            var child=Field(obj,field);
            if (child.ValueKind==JsonValueKind.Undefined) continue;
            found=true;
            foreach(var link in Extract(child,field=="outbounds"?"":label))
            {
                if (field=="outbounds" && label!="" && link.Contains("://"))
                {
                    var tag=link.Contains('#')?Uri.UnescapeDataString(link.Split('#',2)[1]):"";
                    var name=tag is "" or "proxy" or "out" || tag==label?label:label+" · "+tag;
                    yield return link.Split('#')[0]+"#"+Uri.EscapeDataString(name);
                }
                else yield return link;
            }
        }
        if (!found) yield return "invalid://";
    }

    static IEnumerable<string> Nodes(JsonElement obj,string protocol,string label)
    {
        var settings=Field(obj,"settings");
        var stream=Field(obj,"streamSettings");
        var tls=Field(obj,"tls");
        var reality=Field(tls,"reality");
        var clash=Field(obj,"reality-opts");
        var transport=Field(obj,"transport");
        var nodes=Field(settings,"vnext");
        if (nodes.ValueKind==JsonValueKind.Undefined) nodes=Field(settings,"servers");
        if (nodes.ValueKind==JsonValueKind.Undefined) nodes=settings.ValueKind==JsonValueKind.Object?settings:obj;
        foreach(var node in Entries(nodes))
        {
            var users=Field(node,"users");
            foreach(var user in Entries(users.ValueKind==JsonValueKind.Undefined?node:users))
            {
                string host=Value(node,"address",Value(node,"server"));
                string port=Value(node,"port",Value(node,"server_port"));
                string id=Value(user,"id",Value(user,"uuid"));
                if (host.Contains(':') && !host.StartsWith('[')) host="["+host+"]";
                if (host=="" || host.IndexOfAny(['#','@','?','/','\\'])>=0 || !ushort.TryParse(port,out _))
                { yield return "invalid://"; continue; }
                bool isReality=Yes(reality,"enabled") || clash.ValueKind==JsonValueKind.Object;
                bool secure=Yes(tls,"enabled") || Yes(obj,"tls") || protocol is "trojan" or "hy2" or "hysteria2" or "hysteria";
                string security=Value(stream,"security",isReality?"reality":secure?"tls":"none");
                var auth=Field(stream,security+"Settings");
                var type=Value(stream,"network",Value(transport,"type",Value(obj,"network","tcp")));
                var tx=Field(stream,type+"Settings");
                var ws=Field(obj,"ws-opts");
                string path=Value(tx,"path",Value(transport,"path",Value(ws,"path")));
                string target=Value(tx,"host",Value(Field(tx,"headers"),"Host",Value(Field(transport,"headers"),"Host",Value(Field(ws,"headers"),"Host"))));
                string service=Value(tx,"serviceName",Value(transport,"service_name",Value(Field(obj,"grpc-opts"),"grpc-service-name")));
                var options=new Dictionary<string,string> {
                    ["type"]=type,["security"]=security,
                    ["sni"]=Value(auth,"serverName",Value(tls,"server_name",Value(obj,"servername",Value(obj,"sni")))),
                    ["fp"]=Value(auth,"fingerprint",Value(Field(tls,"utls"),"fingerprint",Value(obj,"client-fingerprint"))),
                    ["path"]=path,["host"]=target,["serviceName"]=service,["mode"]=Value(tx,"mode")
                };
                if (Yes(tls,"insecure") || Yes(auth,"allowInsecure") || Yes(obj,"skip-cert-verify") || Yes(obj,"insecure") ||
                    Value(obj,"plugin")!="" || Value(obj,"obfs")!="" || Field(stream,"finalmask").ValueKind==JsonValueKind.Object)
                { yield return "unsupported://";continue; }
                var alpn=Field(auth,"alpn");
                if (alpn.ValueKind==JsonValueKind.Undefined) alpn=Field(tls,"alpn");
                if (alpn.ValueKind==JsonValueKind.Undefined) alpn=Field(obj,"alpn");
                if (alpn.ValueKind==JsonValueKind.Array) options["alpn"]=string.Join(",",alpn.EnumerateArray().Where(a=>a.ValueKind==JsonValueKind.String).Select(a=>a.GetString()));
                var scheme=protocol;
                if (protocol=="vless")
                {
                    options["encryption"]=Value(user,"encryption","none");
                    options["flow"]=Value(user,"flow");
                    options["pbk"]=Value(auth,"password",Value(auth,"publicKey",Value(reality,"public_key",Value(clash,"public-key"))));
                    options["sid"]=Value(auth,"shortId",Value(reality,"short_id",Value(clash,"short-id")));
                    options["spx"]=Value(auth,"spiderX");
                }
                else if (protocol is "shadowsocks" or "ss" or "socks" or "socks5")
                {
                    bool ss=protocol is "ss" or "shadowsocks";
                    scheme=ss?"ss":"socks";
                    if (security!="none" || type is not ("tcp" or "raw")) { yield return "unsupported://"; continue; }
                    id=(ss?Value(user,"method",Value(user,"cipher")):Value(user,"user",Value(user,"username")))+":"+Value(user,"password",Value(user,"pass"));
                    options.Clear();
                }
                else if (protocol is "trojan" or "hysteria2" or "hy2" or "hysteria")
                {
                    if (protocol!="trojan") { scheme="hy2";options.Remove("type"); }
                    id=Value(user,"password",Value(Field(stream,"hysteriaSettings"),"auth"));
                }
                var query=string.Join("&",options.Where(x=>x.Value!="").Select(x=>x.Key+"="+Uri.EscapeDataString(x.Value)));
                yield return $"{scheme}://{Uri.EscapeDataString(id)}@{host}:{port}"+(query==""?"":"?"+query)+"#"+Uri.EscapeDataString(label);
            }
        }
    }
}
