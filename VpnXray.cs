namespace Zapret;

internal static class VpnXray
{
    internal const string Version="26.12.31";
    internal const string Digest="C23874C287C218C3371BB115A9E95D30FA722725899B7E1E11B3FCF3006B9A40";

    static object Outbound(VpnServer server,string? adapter=null)
    {
        string Opt(string key,string fallback="")=>server.Options.GetValueOrDefault(key,fallback);
        var type=Opt("type","tcp");
        var security=Opt("security","none");
        var stream=new Dictionary<string,object> { ["network"]=type,["security"]=security };
        if (adapter!=null) stream["sockopt"]=new { @interface=adapter };
        if (type=="xhttp") stream["xhttpSettings"]=new { path=Opt("path","/"),host=Opt("host"),mode=Opt("mode","auto") };
        if (type=="hysteria") stream["hysteriaSettings"]=new {version=2,auth=server.User};
        if (type=="httpupgrade") stream["httpupgradeSettings"]=new { path=Opt("path","/"),host=Opt("host") };
        if (type=="ws") stream["wsSettings"]=new { path=Opt("path","/"),host=Opt("host") };
        if (type=="grpc") stream["grpcSettings"]=new { serviceName=Opt("serviceName"),multiMode=Opt("mode")=="multi" };
        if (security=="tls") stream["tlsSettings"]=new { serverName=Opt("sni",server.Host),fingerprint=Opt("fp"),alpn=Opt("alpn").Split(',',StringSplitOptions.RemoveEmptyEntries) };
        if (security=="reality") stream["realitySettings"]=new { serverName=Opt("sni"),fingerprint=Opt("fp","chrome"),publicKey=Opt("pbk"),shortId=Opt("sid"),spiderX=Opt("spx","/") };
        var settings=new Dictionary<string,object> { ["address"]=server.Host,["port"]=server.Override??server.Port };
        switch (server.Protocol)
        {
            case "vless":
                settings["id"]=server.User;settings["encryption"]="none";settings["flow"]=Opt("flow");break;
            case "vmess":
                settings["id"]=server.User;settings["security"]=Opt("cipher","auto");break;
            case "trojan": settings["password"]=server.User;break;
            case "shadowsocks":
                settings["method"]=Opt("method");settings["password"]=server.User;break;
            case "socks":
                settings["user"]=Opt("login");settings["pass"]=server.User;break;
            case "hysteria": settings["version"]=2;break;
            default: throw new InvalidDataException("Неподдерживаемый тип сервера.");
        }
        return new { tag=server.Id,protocol=server.Protocol,settings,streamSettings=stream };
    }

    internal const string Adapter="ZapretUI-TUN";
    internal static object Local(int port,string tag,string protocol="http")=>new { listen="127.0.0.1",port,protocol,tag };
    internal static object Tun(string adapter)=>new {
        tag="tun",protocol="tun",settings=new {
            name=Adapter,mtu=1500,gateway=new[]{"198.18.35.1/30","fd8a:7394:65b1::1/126"},
            dns=new[]{"1.1.1.1","2606:4700:4700::1111"},
            autoSystemRoutingTable=new[]{"0.0.0.0/1","128.0.0.0/1","::/1","8000::/1"},
            autoOutboundsInterface=adapter
        },
        sniffing=new { enabled=true,destOverride=new[]{"http","tls","quic"},routeOnly=true }
    };

    internal static object Browser(VpnSettings s,BrowserProxy p,int port,int check,string? adapter,ISet<string> offline,bool filteredByExtension=false)
    {
        const string ordinary="ordinary";
        var rules=new List<object>();
        var outputs=new List<object> { new { tag=ordinary,protocol="freedom" } };
        var emitted=new HashSet<string>();
        string Server(string primary,string backup)
        {
            VpnServer? Find(string key)=>s.Servers.Find(x=>x.Id==key&&!offline.Contains(key));
            var host=Find(primary)??Find(backup)??throw new InvalidDataException("Сервер прокси недоступен. Проверьте назначение.");
            if (emitted.Add(host.Id)) outputs.Add(Outbound(host,adapter));
            return host.Id;
        }
        string target="upstream";
        if (p.type=="vless") target=Server(p.primary,p.backup);
        else
        {
            var stream=new Dictionary<string,object> { ["network"]="tcp",["security"]=p.type=="https"?"tls":"none" };
            if (adapter!=null) stream["sockopt"]=new { @interface=adapter };
            if (p.type=="https") stream["tlsSettings"]=new { serverName=p.host,alpn=new[]{"http/1.1"} };
            outputs.Add(new { tag=target,protocol=p.type=="socks5"?"socks":"http",
                settings=new { address=p.host,port=VpnRule.Port(p.port),user=p.username,pass=p.password },streamSettings=stream });
        }
        rules.Add(new { inboundTag=new[]{"check"},outboundTag=target });
        if (p.type=="vless")
        {
            foreach (var r in VpnRule.Ordered(s).Where(x=>x.kind=="site"&&x.route=="vpn"&&x.primary!=""&&x.protocol!="udp"))
            {
                if (!filteredByExtension && !p.Applies(r.target)) continue;
                var rule=new Dictionary<string,object> { ["domain"]=new[]{(r.subs?"domain:":"full:")+r.target},["outboundTag"]=Server(r.primary,r.backup) };
                if (r.ports!="") rule["port"]=r.ports;
                rules.Add(rule);
            }
        }
        // В обычном профиле список применяется расширением до отправки запроса в локальный Xray.
        if (!filteredByExtension && p.domains.Length>0) rules.Add(new { domain=p.domains.Select(BrowserProxy.Matcher),outboundTag=target });
        rules.Add(new { network="tcp,udp",outboundTag=filteredByExtension?target:ordinary });
        return new { log=new { loglevel="none" },inbounds=new[]{Local(port,"browser"),Local(check,"check")},outbounds=outputs,routing=new { domainStrategy="AsIs",rules } };
    }

    // Данные профилей сериализуем как значения, без вставки пользовательского JSON.
    internal static object Configuration(VpnSettings settings,object[] inbounds,ISet<string> unavailable,bool zapret,string? checkServer=null)
    {
        var rules=new List<object>();
        var outputs=new List<object>();
        var used=new HashSet<string>();
        string Server(string primary,string backup)
        {
            var key=primary==""?settings.Selected:primary;
            VpnServer? Find(string id)=>settings.Servers.Find(x=>x.Id==id && !unavailable.Contains(id));
            var server=Find(key)??Find(backup)??throw new InvalidDataException("Нет доступного сервера для правила.");
            if (used.Add(server.Id)) outputs.Add(Outbound(server));
            return server.Id;
        }
        if (zapret && (settings.Mode=="foreign" || settings.Rules.Any(r=>r.enabled && r.route=="direct")))
            throw new InvalidDataException("При активном Zapret прямой маршрут без WinDivert не подтверждён.");
        const string ordinary="ordinary";
        outputs.Add(new { tag=ordinary,protocol="freedom" });
        if (checkServer!=null)
            rules.Add(new { inboundTag=new[]{"check"},outboundTag=Server(checkServer,"") });
        bool foreign=settings.Mode=="foreign";
        // Сначала распознанный домен, затем страна IP, в том числе для соединений без имени.
        if (foreign)
            rules.Add(new { domain=new[]{"domain:ru","domain:xn--p1ai","domain:su","geosite:tld-ru","geosite:category-ru","geosite:located-in-ru","geosite:available-only-in-ru"},outboundTag=ordinary });
        if (checkServer!=null || foreign)
            rules.Add(new { ip=new[]{"127.0.0.0/8","10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","169.254.0.0/16","::1/128","fc00::/7","fe80::/10"},outboundTag=ordinary });
        foreach (var r in VpnRule.Ordered(settings))
        {
            var rule=new Dictionary<string,object> { ["outboundTag"]=r.route=="vpn"?Server(r.primary,r.backup):ordinary,["ruleTag"]=r.id };
            if (r.kind=="site") rule["domain"]=new[]{(r.subs?"domain:":"full:")+r.target};
            if (r.kind=="app") rule["process"]=new[]{r.target.Replace('\\','/')};
            if (r.protocol!="both") rule["network"]=r.protocol;
            if (r.ports!="") rule["port"]=r.ports;
            rules.Add(rule);
        }
        if (foreign) rules.Add(new { ip=new[]{"geoip:ru"},outboundTag=ordinary });
        rules.Add(new { network="tcp,udp",outboundTag=foreign?Server("",""):ordinary });
        return new { log=new { loglevel="none" },inbounds,outbounds=outputs,routing=new { domainStrategy=foreign?"IPOnDemand":"AsIs",rules } };
    }
}
