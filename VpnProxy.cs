namespace Zapret;

internal sealed record ProxyAssignment(string path,string profileId,string[] domains,bool automatic=false);

internal sealed record BrowserProxy(string path,string type,string host,string port,string username,string password,
    string primary,string backup,string[] domains)
{
    public string Id { get; init; }=Guid.NewGuid().ToString("N");
    public string Label { get; init; }="";
    public bool Automatic { get; init; }
    internal object Public()=>new { id=Id,label=Label,automatic=Automatic,path,type,host,port,hasAuth=username!="",primary,backup,domains };

    static string Pattern(string input)
    {
        var name=input.Trim();
        if (name.StartsWith("*.",StringComparison.Ordinal)) name=name[2..];
        else if (name.StartsWith('.')) name=name[1..];
        var host=VpnRule.Domain(name);
        while (host.StartsWith("www.",StringComparison.Ordinal) && host.IndexOf('.',4)>=0)
            host=host[4..];
        if (host.Contains('.')) return "*."+host;
        if (input.TrimStart().StartsWith("*.",StringComparison.Ordinal))
            throw new InvalidDataException("Для маски укажите полное доменное имя.");
        return host;
    }

    internal static string[] Patterns(IEnumerable<string> names)=>names.Select(Pattern).Distinct().ToArray();
    internal BrowserProxy WithDomains(string[] names)=>this with { domains=Patterns(names) };

    // Для уже установленных расширений выдаём две записи из одной маски, без переустановки.
    internal string[] PacDomains()=>Patterns(domains).SelectMany(x=>x.StartsWith("*.",StringComparison.Ordinal)
        ? new[]{x[2..],x} : new[]{x}).ToArray();

    internal static string Matcher(string value)
    {
        var pattern=Pattern(value);
        return pattern.StartsWith("*.",StringComparison.Ordinal)?"domain:"+pattern[2..]:"full:"+pattern;
    }

    internal static string BrowserPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
            !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            throw new InvalidDataException("Выберите локальный EXE-файл браузера.");
        BrowserWindow.Name(path);
        return Path.GetFullPath(path);
    }

    internal BrowserProxy Validate(VpnSettings settings, bool keepAuth)
    {
        if (Label.Length>60 || Label.Any(char.IsControl) || Label.Contains("://"))
            throw new InvalidDataException("Проверьте название прокси. Допустимо до 60 символов.");
        var proxy=WithDomains(domains) with { Label=Label.Trim(),Automatic=false };
        if (type=="vless")
        {
            if (primary=="" || primary==backup ||
                new[]{primary,backup}.Any(key=>key!="" && settings.Servers.All(x=>x.Id!=key)))
                throw new InvalidDataException("Выберите основной сервер. Резервный должен отличаться от основного.");
            return proxy with { host="",port="",username="",password="" };
        }
        if (type is not ("http" or "https" or "socks5") || Uri.CheckHostName(host)==UriHostNameType.Unknown)
            throw new InvalidDataException("Укажите тип прокси и имя узла или IP без протокола и порта.");
        VpnRule.Port(port);
        if (keepAuth)
        {
            var old=settings.ProxyLibrary.Find(p=>p.Id==Id);
            if (old==null || old.host!=host || old.port!=port || old.type!=type)
                throw new InvalidDataException("Адрес изменился. Введите данные авторизации заново.");
            proxy=proxy with { username=old.username,password=old.password };
        }
        if (proxy.username.Any(char.IsControl) || proxy.password.Any(char.IsControl) ||
            proxy.username.Length>255 || proxy.password.Length>255 || proxy.username=="" && proxy.password!="")
            throw new InvalidDataException("Проверьте данные авторизации.");
        return proxy with { primary="",backup="" };
    }

    internal bool Applies(string site)
    {
        var name=VpnRule.Domain(site);
        return Patterns(domains).Any(zone=>zone.StartsWith("*.",StringComparison.Ordinal)
            ? name==zone[2..] || name.EndsWith(zone[1..],StringComparison.Ordinal)
            : name==zone);
    }
}
