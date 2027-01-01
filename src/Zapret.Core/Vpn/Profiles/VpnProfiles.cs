using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zapret;

internal sealed class VpnServer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Source { get; set; } = "manual";
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public int? Override { get; set; }
    public bool Favorite { get; set; }
    public string Country { get; set; } = "";
    public string Protocol { get; set; }="vless";
    public string User { get; set; } = "";
    public Dictionary<string,string> Options { get; set; } = new();

    string ConnectionKey(bool rotatingSid) => JsonSerializer.Serialize(new { Protocol, Host, Port, User,
        Params=Options.Where(p=>!rotatingSid || p.Key!="sid").OrderBy(p=>p.Key,StringComparer.Ordinal) });
    internal string Identity=>ConnectionKey(false);
    // 3x-ui может отдавать разные shortId для одного и того же подключения REALITY.
    internal string FeedIdentity=>ConnectionKey(Protocol=="vless" && Options.GetValueOrDefault("security")=="reality");
    internal string Alias=>System.Text.RegularExpressions.Regex.IsMatch(Name,@"^Сервер \d+$")?"":Name;
    internal object Public()
    {
        var label=ServerCountries.ByLabel(Name);
        return new { id=Id,source=Source,name=Name,protocol=Protocol,port=Port,custom=Override,favorite=Favorite,
            country=label!=""?label:Country,estimated=label=="" && Country!="" };
    }
}

internal sealed class VpnSource
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Renamed { get; set; }
    public int FallbackNumber { get; set; }

    internal void Distinguish(IEnumerable<VpnSource> others)
    {
        if (Renamed || !Uri.TryCreate(Url,UriKind.Absolute,out _) || Name!="" && !System.Text.RegularExpressions.Regex.IsMatch(Name,@"^Подписка \d+$")) return;
        var used=others.Where(x=>x.Id!=Id).Select(x=>x.DisplayName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while(used.Contains(DisplayName)) FallbackNumber=FallbackNumber<2?2:FallbackNumber+1;
    }
    internal string DisplayName
    {
        get
        {
            if (Renamed || Name!="" && !System.Text.RegularExpressions.Regex.IsMatch(Name,@"^Подписка \d+$")) return Name;
            if (!Uri.TryCreate(Url,UriKind.Absolute,out var uri)) return "Подписка";
            string host=uri.IdnHost;
            if (uri.HostNameType==UriHostNameType.Dns)
                try { host=new IdnMapping().GetUnicode(host); } catch(ArgumentException) {}
            return host+(uri.IsDefaultPort?"":":"+uri.Port)+(FallbackNumber>=2?" ("+FallbackNumber+")":"");
        }
    }

    internal void Title(string? raw)
    {
        if (Renamed || Name!="" || string.IsNullOrWhiteSpace(raw) || raw.Length>1024) return;
        try
        {
            string value=raw.Trim().Trim('"');
            if (value.StartsWith("base64:",StringComparison.OrdinalIgnoreCase))
            {
                value=value[7..].Trim().Replace('-','+').Replace('_','/');
                value=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(value.PadRight((value.Length+3)/4*4,'=')));
            }
            else if (value.Any(c=>c>=128) && value.All(c=>c<256))
            {
                try { value=new UTF8Encoding(false,true).GetString(Encoding.Latin1.GetBytes(value)); }
                catch(DecoderFallbackException) {}
            }
            value=Uri.UnescapeDataString(value).Trim();
            if (value.Length is 0 or >100 || value.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format) ||
                value.Contains("://") || value.StartsWith('/') || value.Contains('\\') || value.Contains('?') ||
                Guid.TryParse(value,out _)) return;
            if (Uri.TryCreate(Url,UriKind.Absolute,out var address))
            {
                var key=Uri.UnescapeDataString(address.Segments.Last().Trim('/'));
                if (key.Length>=6 && value.Contains(key,StringComparison.Ordinal)) return;
                foreach(var field in address.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
                {
                    var secret=Uri.UnescapeDataString(field.Split('=',2).Last());
                    if (secret.Length>=6 && value.Contains(secret,StringComparison.Ordinal)) return;
                }
            }
            Name=value;
        }
        catch(Exception ex) when (ex is FormatException or DecoderFallbackException) {}
    }
    internal void Rename(string text)
    {
        string clean=text.Trim();
        if (clean.Length is 0 or >100 || clean.Any(char.IsControl) || clean.Contains("://"))
            throw new InvalidDataException("Введите название подписки длиной до 100 символов.");
        if (clean==DisplayName) return;
        Name=clean;
        Renamed=true;
    }
    public string Agent { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset Updated { get; set; }
    public long? Used { get; set; }
    public long? Total { get; set; }
    public long? Expires { get; set; }
    public string Icon { get; set; }="";

    internal void Metadata(string name,string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        switch (name.Trim().ToLowerInvariant())
        {
            case "profile-title": Title(raw); break;
            case "subscription-userinfo":
                var fields=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
                foreach (var field in raw.Split(';'))
                {
                    var pair=field.Split('=',2,StringSplitOptions.TrimEntries);
                    if (pair.Length==2 && long.TryParse(pair[1],out var value) && value>=0) fields[pair[0]]=value;
                }
                if (fields.TryGetValue("upload",out long up) && fields.TryGetValue("download",out long down) && up<=long.MaxValue-down) Used??=up+down;
                if (fields.TryGetValue("total",out long total)) Total??=total;
                if (fields.TryGetValue("expire",out long expires) && expires is >0 and <=253402300799) Expires??=expires;
                break;
        }
    }

    internal object Public()=>new { id=Id,name=DisplayName,updated=Updated,used=Used,total=Total,expires=Expires,
        icon=Icon };
}

internal sealed class VpnSettings
{
    public List<VpnServer> Servers { get; set; } = new();
    public List<VpnSource> Sources { get; set; } = new();
    public string Selected { get; set; } = "";
    // Старые профили с полным туннелем переводим на явные правила VPN.
    string mode = "selected";
    public string Mode { get => mode; set => mode = value=="foreign" ? "foreign" : "selected"; }
    public List<BrowserProxy> ProxyLibrary { get; set; } = new();
    public List<ProxyAssignment> Assignments { get; set; } = new();

    // Старые профили хранили пароль в каждой записи браузера. Теперь он хранится только у прокси.
    [System.Text.Json.Serialization.JsonPropertyName("Proxies")]
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<BrowserProxy>? LegacyProxies { get; set; }
    internal IEnumerable<BrowserProxy> Proxies=>Assignments.Select(a=>
        ProxyLibrary.Single(p=>p.Id==a.profileId) with { path=a.path,domains=a.domains,Automatic=a.automatic });

    internal void MigrateProxies()
    {
        foreach (var old in LegacyProxies??[])
        {
            if (Assignments.Any(a=>a.path.Equals(old.path,StringComparison.OrdinalIgnoreCase))) continue;
            // Идентификатор не должен меняться между чтением профиля и первой записью.
            var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(old.path.ToUpperInvariant())))[..32];
            var saved=old with { Id=id,path="",domains=[],Automatic=false };
            ProxyLibrary.Add(saved);
            Assignments.Add(new(old.path,saved.Id,old.domains,old.Automatic));
        }
        LegacyProxies=null;
        // Прежние пары «домен + маска» объединяются при чтении без изменения привязок.
        for(int i=0;i<Assignments.Count;i++)
        {
            var assignment=Assignments[i];
            Assignments[i]=assignment with { domains=BrowserProxy.Patterns(assignment.domains) };
        }
    }
    public List<VpnRule> Rules { get; set; } = new();
    public int? Http { get; set; }
    public int? Socks { get; set; }
    public bool Auto { get; set; }

    internal void Match(VpnImport batch)
    {
        // Одинаковый адрес может встречаться под разными названиями. Сначала сопоставляем точные пары.
        var prior=Servers.Where(x=>x.Source==(batch.Source?.Id??"manual")).ToArray();
        var existing=prior.ToLookup(x=>x.Identity);
        var matched=new HashSet<string>();
        void Remember(VpnServer server,VpnServer old)
        {
            matched.Add(old.Id);
            server.Id=old.Id;
            server.Favorite=old.Favorite;
            server.Override=old.Override;
            server.Country=old.Country;
        }
        foreach (var group in batch.Servers.GroupBy(x=>x.Identity))
        {
            var old=existing[group.Key].ToDictionary(x=>x.Alias);
            var fresh=new List<VpnServer>();
            foreach (var server in group)
                if (old.Remove(server.Alias,out var match)) Remember(server,match);
                else fresh.Add(server);
            if (old.Count==1 && fresh.Count==1) Remember(fresh.Single(),old.Values.Single());
        }
        if (batch.Source==null || matched.Count==prior.Length) return;
        // Сопоставляем лишь однозначные пары внутри одной подписки. Параметры берём из нового ответа.
        var left=prior.Where(x=>!matched.Contains(x.Id)).ToLookup(x=>(x.FeedIdentity,x.Alias));
        foreach (var group in batch.Servers.Where(x=>!matched.Contains(x.Id)).GroupBy(x=>(x.FeedIdentity,x.Alias)))
        {
            var candidates=left[group.Key];
            if (group.Count()==1 && candidates.Count()==1) Remember(group.Single(),candidates.Single());
        }
    }

    internal void Merge(VpnImport batch, string selected)
    {
        if (batch.Source is {} source)
        {
            int index=Sources.FindIndex(x=>x.Id==source.Id);
            if (index<0) Sources.Add(source); else Sources[index]=source;
            Servers.RemoveAll(x=>x.Source==source.Id);
        }
        var seen=Servers.Select(x=>x.Id).ToHashSet();
        Servers.AddRange(batch.Servers.Where(x=>seen.Add(x.Id)));
        if (selected!="" && Servers.Any(s=>s.Id==selected)) Selected=selected;
        if (Selected=="") Selected=Servers[0].Id;
        if (Servers.Count>5000) throw new InvalidDataException("Лимит профиля — 5000 серверов.");
    }
}

internal sealed class VpnStore(string folder)
{
    internal static bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10) && Environment.Is64BitOperatingSystem;
    readonly string file=Path.Combine(folder,"vpn","settings.bin");

    internal VpnSettings Load()
    {
        if (!Supported) throw new PlatformNotSupportedException();
        if (!File.Exists(file)) return new();
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
        try
        {
            var settings=JsonSerializer.Deserialize<VpnSettings>(plain)??throw new InvalidDataException();
            settings.MigrateProxies();
            var assigned=new List<VpnSource>();
            foreach (var source in settings.Sources)
            {
                source.Distinguish(assigned);
                assigned.Add(source);
            }
            return settings;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    internal void Save(VpnSettings settings)
    {
        if (!Supported) throw new PlatformNotSupportedException();
        var dir=Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if ((dir.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException();
        var tmp=file+"."+Guid.NewGuid().ToString("N");
        var plain=JsonSerializer.SerializeToUtf8Bytes(settings);
        try
        {
            File.WriteAllBytes(tmp,ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));
            File.Move(tmp,file,true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
