using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Zapret;

internal sealed partial class VpnController : IDisposable
{
    internal sealed record Session(XrayProcess Core,Process? Browser,string Adapter,string Server,int Port,int Socks,ProxyBridge? Bridge=null);
    readonly Dictionary<string,Session> sessions=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> failures=new(StringComparer.OrdinalIgnoreCase);
    internal bool Connected=>sessions.ContainsKey("");
    internal bool Active=>sessions.Count>0;
    internal bool DirectConflict=>Connected && (Settings.Mode=="foreign" || Settings.Rules.Any(r=>r.enabled && r.route=="direct"));
    internal string[] BrowserKeys=>sessions.Keys.Where(x=>x!="").ToArray();
    internal event Action? Changed;
    CancellationTokenSource? connecting;
    internal void Cancel()=>connecting?.Cancel();
    internal bool Starting=>connecting!=null;
    readonly HashSet<string> stopping=new(StringComparer.OrdinalIgnoreCase);
    internal bool RouteReady()
    {
        try
        {
            return GetBestInterface(0x08080808,out uint index)==0 &&
                NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==VpnXray.Adapter &&
                    n.OperationalStatus==OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4) &&
                    n.GetIPProperties().GetIPv4Properties().Index==index);
        }
        catch (NetworkInformationException) { return false; }
    }
    internal object Live()=>new {
        extensions=sessions.Where(x=>x.Value.Bridge!=null).ToDictionary(x=>x.Key,x=>x.Value.Bridge!.Status),
        connected=Connected, routeLost=Connected && !RouteReady(), browsers=BrowserKeys, errors=failures, xrayVersion=XrayFiles.InstalledVersion,
        id=sessions.GetValueOrDefault("")?.Server, http=sessions.GetValueOrDefault("")?.Port,
        socks=sessions.GetValueOrDefault("")?.Socks,
        activeServers=sessions.ToDictionary(x=>x.Key,x=>x.Value.Server)
    };

    [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint address,out uint index);
    static string DefaultInterface()
    {
        if (GetBestInterface(0x01010101,out uint index)==0)
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                if (adapter.OperationalStatus==OperationalStatus.Up && adapter.Name!=VpnXray.Adapter &&
                    adapter.Supports(NetworkInterfaceComponent.IPv4) && adapter.GetIPProperties().GetIPv4Properties().Index==index)
                    return adapter.Name;
        throw new InvalidDataException("Нет доступного IPv4-подключения. Проверьте сеть.");
    }

    static bool TunUp()=>NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==VpnXray.Adapter && n.OperationalStatus==OperationalStatus.Up);
    static async Task Verify(int port,CancellationToken ct)
    {
        using var client=new HttpClient(new HttpClientHandler {
            UseProxy=true,Proxy=new WebProxy($"http://127.0.0.1:{port}"),AllowAutoRedirect=false
        }) { Timeout=TimeSpan.FromSeconds(10) };
        try
        {
            using var response=await client.GetAsync("https://www.cloudflare.com/cdn-cgi/trace",HttpCompletionOption.ResponseHeadersRead,ct);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException();
        }
        catch (Exception e) when ((e is HttpRequestException or OperationCanceledException) && !ct.IsCancellationRequested)
        {
            throw new InvalidDataException("Проверка HTTPS через сервер не прошла. Проверьте профиль и доступ к www.cloudflare.com.");
        }
    }

    internal static async Task<HashSet<string>> Unavailable(VpnSettings s,IEnumerable<string> ids,CancellationToken ct)
    {
        var result=new HashSet<string>();
        foreach (var id in ids.Where(x=>x!="").Distinct())
        {
            var server=s.Servers.Find(x=>x.Id==id);
            if (server==null) { result.Add(id); continue; }
            if (server.Protocol=="hysteria") continue; // Hysteria2 использует QUIC, проверка TCP не показательна.
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(3000);
            using var tcp=new TcpClient();
            try { await tcp.ConnectAsync(server.Host,server.Override??server.Port,timeout.Token); }
            catch(Exception e) when (e is SocketException or OperationCanceledException)
            { ct.ThrowIfCancellationRequested(); result.Add(id); }
        }
        return result;
    }

    internal async Task Connect(string key,Action<string> progress,bool extension=false)
    {
        if (!VpnStore.Supported || Starting || sessions.ContainsKey(key)) throw new InvalidDataException("Подключение уже выполняется или недоступно.");
        var context=SynchronizationContext.Current??throw new InvalidOperationException();
        var s=store.Load();
        var profile=key==""?null:s.Proxies.SingleOrDefault(p=>p.path==key)??throw new InvalidDataException("Настройте браузер.");
        if (profile==null)
        {
            if (s.Mode=="selected" && !s.Rules.Any(x=>x.enabled && x.route=="vpn"))
                throw new InvalidDataException("В режиме «Только выбранные» добавьте правило VPN или выберите другой режим.");
            if (NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.Name==VpnXray.Adapter))
                throw new InvalidDataException("Адаптер ZapretUI-TUN уже существует. Проверьте другое подключение.");
            VpnRule.CheckLocal(s.Http,s.Socks);
        }
        else
        {
            BrowserWindow.Name(profile.path);
            if (!extension && profile.domains.Length==0) throw new InvalidDataException("Сначала добавьте сайты в разделе «Домены».");
        }

        using var cancel=new CancellationTokenSource();
        connecting=cancel;
        var ct=cancel.Token;
        XrayProcess? engine=null;
        Process? browser=null;
        ProxyBridge? bridge=null;
        failures.Remove(key);
        try
        {
            string adapter=Connected?sessions[""].Adapter:DefaultInterface();
            progress("Проверяем серверы…");
            string selected=profile?.primary??s.Selected;
            if (profile==null && s.Auto)
            {
                await Measure(ct);
                selected=s.Selected=s.Servers.Where(x=>latency.GetValueOrDefault(x.Id)!=null)
                    .OrderBy(x=>latency[x.Id]).FirstOrDefault()?.Id??throw new InvalidDataException("Нет доступных серверов для автовыбора.");
            }
            var vpnRules=VpnRule.Ordered(s).Where(x=>x.route=="vpn").ToArray();
            if (profile==null && s.Mode=="selected")
            {
                var first=vpnRules[0];
                if (first.primary!="") selected=first.primary;
            }
            var needed=vpnRules.Where(x=>x.backup!="" && (profile==null || profile.type=="vless" && x.kind=="site" && profile.Applies(x.target))).Select(x=>x.primary);
            var offline=await Unavailable(s,needed.Append(selected),ct);
            if (offline.Contains(selected))
            {
                string? alternate=profile?.backup??(s.Mode=="selected"?vpnRules[0].backup:"");
                if (string.IsNullOrEmpty(alternate)) throw new InvalidDataException("Сервер не отвечает. Проверьте адрес и порт или выберите другой сервер.");
                selected=alternate;
            }
            int http=profile==null?s.Http??XrayProcess.FreePort(s.Socks??0):XrayProcess.FreePort();
            int socks=profile==null?s.Socks??XrayProcess.FreePort(http):0;
            int check=XrayProcess.FreePort(http,socks);
            bool zapret=WindowsServices.Service("zapret") is not ("absent" or "stopped") || WindowsServices.Running("winws2") || WindowsServices.Running("winws");
            object config=profile==null?
                VpnXray.Configuration(s,[VpnXray.Tun(adapter),VpnXray.Local(http,"http"),VpnXray.Local(socks,"socks","socks"),VpnXray.Local(check,"check")],offline,zapret,selected):
                VpnXray.Browser(s,profile,http,check,adapter,offline,extension);
            var exe=await XrayFiles.Ensure(progress,ct);
            progress("Проверка конфигурации Xray…");
            using (var validation=await XrayProcess.Start(exe,config,true,ct)) { }
            progress(profile==null?"Запускаем VPN…":"Запускаем локальный прокси…");
            engine=await XrayProcess.Start(exe,config,false,ct);
            await engine.Ready(check,ct);
            await engine.Ready(http,ct);
            if (profile==null)
            {
                for (int i=0;i<30 && !RouteReady();i++) await Task.Delay(150,ct);
                if (!RouteReady()) throw new InvalidDataException("Windows не направила трафик в виртуальный адаптер. Проверьте конфликты с другими VPN.");
            }
            if (profile==null)
            {
                progress("Проверяем HTTPS через сервер…");
                await Verify(check,ct);
            }
            else if (extension)
            {
                var pair=ProxyBridge.Prepare(folder,key);
                bridge=new ProxyBridge(pair,http,profile,()=>Changed?.Invoke());
            }
            else
            {
                progress("Открываем отдельное окно браузера…");
                browser=await BrowserWindow.Open(profile.path,folder,http,ct);
            }
            if (!engine.Alive || browser?.HasExited==true) throw new InvalidDataException("Процесс подключения завершился при запуске.");
            var session=new Session(engine,browser,adapter,selected,http,socks,bridge);
            // События процесса обрабатываем в потоке окна.
            void End(bool unexpected)=>context.Post(async _=>{
                if (!sessions.TryGetValue(key,out var existing) || existing!=session || stopping.Contains(key)) return;
                if (unexpected) failures[key]="Xray завершился. Проверьте сеть и повторите подключение.";
                try { await Stop(key,false); }
                catch { failures[key]="Подключение прервано. Проверьте состояние сети."; }
                Changed?.Invoke();
            },null);
            engine.Ended+=()=>End(true);
            if (browser!=null)
            {
                browser.Exited+=(_,_)=>End(false);
                browser.EnableRaisingEvents=true;
            }
            sessions.Add(key,session);
            if (!engine.Alive) End(true);
            engine=null;
            bridge=null;
            browser=null;
        }
        catch(Exception ex)
        {
            var msg=ex switch {
                InvalidDataException=>ex.Message,
                OperationCanceledException when ct.IsCancellationRequested=>"Подключение отменено.",
                OperationCanceledException=>"Время ожидания истекло.",
                COMException=>"Не удалось открыть отдельное окно браузера через Проводник.",
                _=>"Не удалось запустить подключение. Проверьте сеть, профиль и права администратора."
            };
            if (!ct.IsCancellationRequested) failures[key]=msg;
            throw new InvalidDataException(msg);
        }
        finally
        {
            connecting=null;
            bridge?.Dispose();
            browser?.Dispose();
            if (engine!=null) await engine.Stop();
        }
    }

    internal async Task Stop(string key,bool requestClose=true)
    {
        if (!sessions.TryGetValue(key,out var session) || !stopping.Add(key)) return;
        try { await StopSession(key,session,requestClose); }
        finally { stopping.Remove(key); }
    }

    async Task StopSession(string key,Session session,bool requestClose)
    {
        if (session.Browser is {} browser && !browser.HasExited && requestClose)
        {
            browser.CloseMainWindow();
            try { await browser.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)); }
            catch(TimeoutException) { throw new InvalidDataException("Закройте отдельные окна этого браузера для отключения прокси."); }
        }
        if (!sessions.Remove(key)) return;
        session.Bridge?.Dispose();
        session.Browser?.Dispose();
        bool normal=await session.Core.Stop();
        if (key=="")
        {
            for (int i=0;i<20 && TunUp();i++) await Task.Delay(150);
            if (TunUp() || !normal) failures[key]="Проверьте сетевой адаптер. Штатное отключение VPN не подтверждено.";
        }
    }

    public void Dispose()
    {
        Cancel();
        foreach (var session in sessions.Values)
        {
            session.Browser?.Dispose();
            session.Bridge?.Dispose();
            session.Core.Dispose();
        }
        sessions.Clear();
    }
}
