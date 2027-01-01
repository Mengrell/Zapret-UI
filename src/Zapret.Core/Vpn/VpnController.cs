using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;

namespace Zapret;

internal sealed partial class VpnController(string folder)
{
    readonly VpnStore store=new(folder);
    readonly Dictionary<string,int?> latency=new();
    List<VpnImport>? pending;
    VpnSettings? current;
    VpnSettings Settings => current ??= store.Load();
    const string Unsupported="VPN недоступен на Windows 7. Требуется Windows 10 или 11.";

    internal object View()
    {
        if (!VpnStore.Supported) return new { error=Unsupported };
        try
        {
            var s=Settings;
            return new { live=Live(), subscriptionIssues, servers=s.Servers.Select(x=>x.Public()).ToArray(), sources=s.Sources.Select(x=>x.Public()).ToArray(),
                library=s.ProxyLibrary.Select(x=>x.Public()).ToArray(), proxies=s.Proxies.Select(x=>x.Public()).ToArray(),
                selected=s.Selected, auto=s.Auto, mode=s.Mode, rules=s.Rules, http=s.Http, socks=s.Socks, latency };
        }
        catch { return new { error="Не удалось открыть защищённый профиль VPN. Проверьте учётную запись Windows." }; }
    }

    async Task Measure(CancellationToken cancellation=default)
    {
        var servers=Settings.Servers;
        var times=new int?[servers.Count];
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        await Parallel.ForEachAsync(Enumerable.Range(0,servers.Count),new ParallelOptions { MaxDegreeOfParallelism=8, CancellationToken=limit.Token },async (i,_)=>{
            var server=servers[i];
            if (server.Protocol=="hysteria") return;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            timeout.CancelAfter(2500);
            using var client=new TcpClient();
            try
            {
                var timer=Stopwatch.StartNew();
                await client.ConnectAsync(server.Host,server.Override??server.Port,timeout.Token);
                times[i]=Math.Max(1,(int)timer.ElapsedMilliseconds);
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentException) { }
        });
        latency.Clear();
        for (int i=0;i<times.Length;i++) latency[servers[i].Id]=times[i];
    }

    internal static string[] Browsers()
    {
        string[] names=[@"Google\Chrome\Application\chrome.exe",@"Microsoft\Edge\Application\msedge.exe",
            @"Mozilla Firefox\firefox.exe",@"Yandex\YandexBrowser\Application\browser.exe",
            @"Opera\opera.exe",@"Opera GX\opera.exe",@"BraveSoftware\Brave-Browser\Application\brave.exe"];
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] roots=[Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),local,Path.Combine(local,"Programs")];
        return roots.SelectMany(root=>names.Select(name=>Path.Combine(root,name))).Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal bool HasWindow(string key)=>sessions.TryGetValue(key,out var session) && session.Browser!=null;

    internal async Task Disconnect(string key)
    {
        await Stop(key);
        if (key!="") SetAutomatic(key,false);
    }

    void SetAutomatic(string key,bool enabled)
    {
        var copy=store.Load();
        int idx=copy.Assignments.FindIndex(p=>p.path==key);
        if (idx<0 || copy.Assignments[idx].automatic==enabled) return;
        copy.Assignments[idx]=copy.Assignments[idx] with { automatic=enabled };
        store.Save(copy);
        current=copy;
    }

    internal async Task RestoreAutomatic()
    {
        if (!VpnStore.Supported || !File.Exists(XrayFiles.Exe)) return;
        try
        {
            foreach (var item in Settings.Proxies.Where(p=>p.Automatic))
            {
                try { await Connect(item.path,_=>{},true); }
                catch { failures[item.path]="Прокси не запустился. Проверьте сеть и повторите подключение."; }
            }
        }
        catch { }
    }


    internal async Task<object> Execute(JsonElement data,Action<string>? progress=null)
    {
        if (!VpnStore.Supported) throw new InvalidDataException(Unsupported);
        string Get(string key)=>data.TryGetProperty(key,out var item) ? item.GetString()??"" : "";
        int? Port(string key)=>Get(key)==""?null:VpnRule.Port(Get(key));
        string op=Get("op"),id=Get("key");
        if (op=="folder")
        {
            var path=Settings.Proxies.Single(p=>p.path==id).path;
            ProxyBridge.Prepare(folder,path);
            Process.Start(new ProcessStartInfo(ProxyBridge.Folder(folder,path)) { UseShellExecute=true });
            return new {};
        }
        if (op is "connect" or "disconnect" or "autoproxy")
        {
            if (op=="disconnect") await Disconnect(id);
            else
            {
                await Connect(id,progress??(_=>{}),op=="autoproxy");
                if (id!="") SetAutomatic(id,op=="autoproxy");
            }
            return new { vpn=View() };
        }
        if (op=="browsers") return new { browsers=Browsers() };
        if (op=="discard") { pending=null; return new {}; }
        if (op is "preview" or "refresh")
        {
            pending=null;
            var previous=op=="refresh"?Settings.Sources.Single(x=>x.Id==id):null;
            var batches=new List<VpnImport>();
            var problems=new List<string>();
            var urls=new HashSet<string>();
            var rows=previous!=null?new[]{previous.Url}:VpnImport.SplitInput(Get("input"));
            for(int i=0;i<rows.Length;i++)
            {
                try
                {
                    var batch=await Download(rows[i],previous);
                    if (batch.Source is {} src && rows.Length>1)
                    {
                        if (!urls.Add(src.Url)) throw new InvalidDataException("Ссылка уже есть в этом списке.");
                        src.Distinguish(Settings.Sources.Concat(batches.Select(x=>x.Source!)));
                    }
                    if (batches.Sum(x=>x.Servers.Count)+batch.Servers.Count>5000)
                        throw new InvalidDataException("В списке больше 5000 серверов.");
                    batches.Add(batch);
                }
                catch(InvalidDataException ex) when (rows.Length>1)
                {
                    problems.Add($"Ссылка {i+1}. {ex.Message}");
                }
            }
            if (batches.Count==0) throw new InvalidDataException(string.Join(" ",problems));
            pending=batches;
            return new { preview=batches[0].Preview(), more=batches.Skip(1).Select(x=>x.Preview()).ToArray(),problems };
        }
        if (op=="probe")
        {
            var (route,reason)=VpnRule.ResolveSelected(Settings,Get("site"),Get("app"),Get("protocol"),VpnRule.Port(Get("port")));
            return new { route, reason };
        }
        if (op=="measure")
        {
            try { await Measure(); }
            catch (OperationCanceledException) { throw new InvalidDataException("Проверка заняла более 30 секунд. Повторите позже."); }
            return new { vpn=View() };
        }

        if (Connected && op is "mode" or "toggle" or "remove" or "rule" or "select" or "ports" or "auto")
            throw new InvalidDataException("Сначала отключите VPN, чтобы изменить активные правила.");
        if (Active && (op is "delete" or "unsubscribe" || op=="save" && pending?.FirstOrDefault()?.Source is {} existing && Settings.Sources.Any(x=>x.Id==existing.Id)))
            throw new InvalidDataException("Сначала отключите VPN и прокси, чтобы заменить список серверов.");
        if (op is "forget" or "assign" && sessions.ContainsKey(id) ||
            op=="domains" && sessions.TryGetValue(id,out var running) && running.Bridge==null)
            throw new InvalidDataException("Сначала отключите прокси для этого браузера.");
        // Изменяем копию. При ошибке проверки или записи сохраняется последнее рабочее состояние.
        var s=store.Load();
        VpnServer Server()=>s.Servers.Find(x=>x.Id==id)??throw new InvalidDataException("Сервер не найден.");
        switch(op)
        {
            case "domains":
            {
                int index=s.Assignments.FindIndex(a=>a.path.Equals(id,StringComparison.OrdinalIgnoreCase));
                if (index<0) throw new InvalidDataException("Сначала выберите прокси для браузера.");
                var names=data.GetProperty("domains").Deserialize<string[]>()??[];
                s.Assignments[index]=s.Assignments[index] with { domains=BrowserProxy.Patterns(names) };
                break;
            }
            case "profile":
            {
                int index=s.ProxyLibrary.FindIndex(p=>p.Id==id);
                if (id!="" && index<0) throw new InvalidDataException("Прокси не найден.");
                if (s.Assignments.Any(a=>a.profileId==id && sessions.ContainsKey(a.path)))
                    throw new InvalidDataException("Перед изменением отключите этот прокси во всех браузерах.");
                var profile=data.GetProperty("profile").Deserialize<BrowserProxy>()! with {
                    Id=index<0?Guid.NewGuid().ToString("N"):id,Label=Get("label"),path="",domains=[]
                };
                profile=profile.Validate(s,data.GetProperty("keepAuth").GetBoolean());
                if (index<0) s.ProxyLibrary.Add(profile);
                else s.ProxyLibrary[index]=profile;
                break;
            }
            case "assign":
            {
                string path=BrowserProxy.BrowserPath(id),profileId=Get("profileId");
                if (!s.ProxyLibrary.Any(p=>p.Id==profileId)) throw new InvalidDataException("Выберите сохранённый прокси.");
                int index=s.Assignments.FindIndex(a=>a.path.Equals(path,StringComparison.OrdinalIgnoreCase));
                if (index<0) s.Assignments.Add(new(path,profileId,[]));
                else s.Assignments[index]=s.Assignments[index] with { profileId=profileId,automatic=false };
                break;
            }
            case "forget":
                s.Assignments.RemoveAll(a=>a.path.Equals(id,StringComparison.OrdinalIgnoreCase));
                break;
            case "deleteProxy":
                if (s.Assignments.Any(a=>a.profileId==id)) throw new InvalidDataException("Сначала отвяжите прокси от браузеров.");
                s.ProxyLibrary.RemoveAll(p=>p.Id==id);
                break;
            case "locations":
                await ServerCountries.Resolve(s.Servers);
                break;
            case "rename":
                var savedSource=s.Sources.Single(x=>x.Id==id);
                savedSource.Rename(Get("name"));
                break;
            case "save":
                var imports=pending??throw new InvalidDataException("Повторите импорт.");
                foreach (var batchToSave in imports)
                {
                    if (batchToSave.Source is {} source)
                    {
                        var name=Get("name");
                        if (data.TryGetProperty("names",out var labels) && labels.TryGetProperty(source.Id,out var label))
                            name=label.GetString()??"";
                        if (name!="") source.Rename(name);
                        var kept=batchToSave.Servers.Select(x=>x.Id).ToHashSet();
                        if (s.Servers.Any(x=>x.Source==source.Id && !kept.Contains(x.Id)) &&
                            (!data.TryGetProperty("confirmLoss",out var confirm) || !confirm.GetBoolean()))
                            throw new InvalidDataException("Подтвердите удаление отсутствующих записей.");
                    }
                    await MergeServers(s,batchToSave,id);
                }
                break;
            case "select": s.Selected=Server().Id; s.Auto=false; break;
            case "auto": s.Auto=!s.Auto; break;
            case "star": Server().Favorite=!Server().Favorite; break;
            case "delete":
                s.Servers.Remove(Server());
                if (s.Servers.All(x=>x.Id!=s.Selected) && s.Servers.Count==0) s.Selected="";
                break;
            case "unsubscribe":
                s.Sources.RemoveAll(x=>x.Id==id);
                s.Servers.RemoveAll(x=>x.Source==id && id!="manual");
                if (s.Servers.Count==0) s.Selected="";
                break;
            case "ports":
                s.Http=Port("http"); s.Socks=Port("socks");
                VpnRule.CheckLocal(s.Http,s.Socks);
                if (id!="") Server().Override=Port("remote");
                break;
            case "mode" when id is "selected" or "foreign": s.Mode=id; break;
            case "remove": s.Rules.RemoveAll(r=>r.id==id); break;
            case "toggle": case "rule":
                var rule=op=="rule"?data.GetProperty("rule").Deserialize<VpnRule>()!:s.Rules.Single(x=>x.id==id);
                if (op=="toggle") rule=rule with { enabled=!rule.enabled };
                if (rule.id!="" && s.Rules.All(r=>r.id!=rule.id)) throw new InvalidDataException("Правило не найдено.");
                rule=rule.Normalize(s);
                s.Rules.RemoveAll(x=>x.id==rule.id);
                s.Rules.Add(rule);
                break;
            default: throw new InvalidDataException("Неизвестное действие VPN.");
        }
        store.Save(s);
        current=s;
        if (op=="domains" && sessions.TryGetValue(id,out var open)) open.Bridge?.Update(s.Proxies.Single(x=>x.path==id));
        if (op=="ports") latency.Remove(id);
        if (op=="unsubscribe") ClearIssue(id);
        if (op=="save")
        {
            foreach (var saved in pending!) if (saved.Source is {} imported) ClearIssue(imported.Id);
            pending=null;
        }
        return new { vpn=View() };
    }
}
