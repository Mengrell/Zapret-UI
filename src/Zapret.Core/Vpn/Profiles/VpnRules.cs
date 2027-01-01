using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Zapret;

internal sealed record VpnRule(string id, string kind, string target, bool subs, string protocol,
    string ports, string route, string primary, string backup, bool enabled)
{
    internal static string Domain(string input)
    {
        input=input.Trim();
        if (!input.Contains("://")) input="https://"+input;
        if (input.Length>4096 || !Uri.TryCreate(input, UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo!="" || uri.HostNameType!=UriHostNameType.Dns)
            throw new InvalidDataException("Укажите домен или адрес сайта.");
        try
        {
            var host=new IdnMapping { UseStd3AsciiRules=true }.GetAscii(uri.Host.TrimEnd('.')).ToLowerInvariant();
            if (host.Length>253 || host.Length==0) throw new ArgumentException();
            return host;
        }
        catch (ArgumentException) { throw new InvalidDataException("Недопустимое доменное имя."); }
    }

    internal static int Port(string input) =>
        int.TryParse(input,NumberStyles.None,CultureInfo.InvariantCulture,out var p) && p is >=1 and <=65535
            ? p : throw new InvalidDataException("Порт должен быть от 1 до 65535.");

    internal static (int start,int end)[] Ranges(string input)
    {
        if (input.Length>512) throw new InvalidDataException("Слишком длинный список портов.");
        if (input=="") return [(1,65535)];
        var ranges=new List<(int start,int end)>();
        foreach (var part in input.Split(','))
        {
            var pair=part.Split('-',StringSplitOptions.TrimEntries);
            var low=Port(pair[0]);
            var high=Port(pair[^1]);
            if (pair.Length>2 || high<low || ranges.Any(x=>x.start<=high && low<=x.end))
                throw new InvalidDataException("Проверьте порядок и пересечения диапазонов портов.");
            ranges.Add((low,high));
        }
        return ranges.OrderBy(x=>x.start).ToArray();
    }

    internal VpnRule Normalize(VpnSettings settings)
    {
        if (kind is not ("site" or "app" or "port") || protocol is not ("both" or "tcp" or "udp") ||
            route is not ("vpn" or "direct" or "zapret") || (kind=="port" && ports.Trim()==""))
            throw new InvalidDataException("Укажите тип правила, протокол и направление. Для правила по порту нужен номер.");
        var value=kind switch
        {
            "site"=>Domain(target),
            "app" when Path.IsPathFullyQualified(target) && target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                && !target.StartsWith(@"\\")=>Path.GetFullPath(target),
            "app"=>throw new InvalidDataException("Выберите локальный EXE-файл."),
            _=>""
        };
        var intervals=Ranges(ports.Trim());
        var normalized=ports.Trim()=="" ? "" : string.Join(",",intervals.Select(x=>x.start==x.end?x.start.ToString():$"{x.start}-{x.end}"));
        if (route=="vpn")
        {
            if (new[]{primary,backup}.Any(k=>k!="" && settings.Servers.All(s=>s.Id!=k)))
                throw new InvalidDataException("Сервер отсутствует. Назначьте другой.");
            if (backup!="" && (primary=="" || primary==backup))
                throw new InvalidDataException("Для резерва выберите два разных сервера.");
        }
        foreach (var old in settings.Rules.Where(x=>enabled && x.enabled && x.id!=id && x.kind==kind &&
                     x.target.Equals(value,StringComparison.OrdinalIgnoreCase) && (x.protocol==protocol || x.protocol=="both" || protocol=="both")))
        {
            if (kind=="site" && old.subs!=subs || (old.ports=="")!=(normalized=="")) continue;
            if (Ranges(old.ports).Any(a=>intervals.Any(b=>a.start<=b.end && b.start<=a.end)))
                throw new InvalidDataException("Правила пересекаются. Измените протокол или порты.");
        }
        return this with { id=id==""?Guid.NewGuid().ToString("N"):id,target=value,ports=normalized,
            subs=kind=="site" && subs,primary=route=="vpn"?primary:"",backup=route=="vpn"?backup:"" };
    }

    internal static IEnumerable<VpnRule> Ordered(VpnSettings settings) =>
        settings.Mode=="selected" ? Individual(settings) : Enumerable.Empty<VpnRule>();

    static IEnumerable<VpnRule> Individual(VpnSettings settings) =>
        settings.Rules.Where(x=>x.enabled).OrderBy(x=>x.kind=="site"?0:x.kind=="app"?1:2)
            .ThenByDescending(x=>x.kind=="site"?x.target.Length:0).ThenBy(x=>x.ports=="").ThenBy(x=>x.subs);

    internal static (string route,string reason) ResolveSelected(VpnSettings settings,string site,string app,string protocol,int port)
    {
        string host=site==""?"":Domain(site);
        foreach (var rule in Individual(settings))
        {
            if (rule.protocol!="both" && rule.protocol!=protocol || !Ranges(rule.ports).Any(r=>port>=r.start && port<=r.end)) continue;
            if (rule.kind=="app" && !rule.target.Equals(app,StringComparison.OrdinalIgnoreCase)) continue;
            if (rule.kind=="site" && host!=rule.target && !(rule.subs && host.EndsWith("."+rule.target,StringComparison.Ordinal))) continue;
            return (rule.route,rule.kind=="port"?rule.ports:rule.target);
        }
        return ("ordinary","нет совпадений");
    }

    internal static void CheckLocal(int? http,int? socks)
    {
        if (http!=null && http==socks) throw new InvalidDataException("Для HTTP и SOCKS нужны разные порты.");
        foreach (int port in new[]{http,socks}.OfType<int>())
        {
            Port(port.ToString());
            var listener=new TcpListener(IPAddress.Loopback,port) { ExclusiveAddressUse=true };
            try { listener.Start(); }
            catch (SocketException) { throw new InvalidDataException($"Порт {port} занят или недоступен. Выберите другой или оставьте поле пустым."); }
            finally { listener.Stop(); }
        }
    }
}
