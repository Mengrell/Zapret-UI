using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zapret;

internal sealed class ProxyBridge : IDisposable
{
    internal sealed record Pair(int Port,string Key);
    readonly HttpListener listener=new();
    readonly CancellationTokenSource stop=new();
    readonly Pair pair;
    readonly int http;
    readonly Action changed;
    BrowserProxy profile;
    WebSocket? active;
    Func<Task>? refresh;
    internal string Status { get; private set; }="waiting";

    internal static string Folder(string folder,string browser)=>Path.Combine(folder,"ProxyExtensions",Path.GetFileName(BrowserWindow.Profile(browser,folder)));
    internal static Pair Prepare(string folder,string browser)
    {
        if (BrowserWindow.Name(browser)=="firefox.exe")
            throw new InvalidDataException("Для Firefox доступен запуск в отдельном окне. Расширение рассчитано на браузеры Chromium.");
        var directory=Directory.CreateDirectory(Folder(folder,browser));
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        var config=Path.Combine(directory.FullName,"pair.json");
        var pair=File.Exists(config)?JsonSerializer.Deserialize<Pair>(File.ReadAllText(config)):
            new Pair(XrayProcess.FreePort(),Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        if (pair==null || pair.Port<1024 || pair.Port>65535 || Convert.FromBase64String(pair.Key).Length!=32) throw new InvalidDataException("Повреждены данные расширения.");
        var manifest=new {
            manifest_version=3, name="Zapret UI · "+Path.GetFileNameWithoutExtension(browser),version="1.1.0",
            description="Прокси для выбранных доменов через локальный Zapret UI",
            permissions=new[]{"proxy","alarms"},
            background=new { service_worker="worker.js" },
            action=new { default_title="Zapret UI · повторить подключение" }
        };
        Write("manifest.json",JsonSerializer.Serialize(manifest));
        Write("pair.json",JsonSerializer.Serialize(pair));
        Write("worker.js","const pair="+JsonSerializer.Serialize(pair)+";\n"+Encoding.UTF8.GetString(ZapretProfile.ResourceBytes("ProxyWorker.js")));
        return pair;

        void Write(string file,string content)
        {
            string target=Path.Combine(directory.FullName,file);
            if (File.Exists(target) && File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            if (File.Exists(target) && File.ReadAllText(target)==content) return;
            var tmp=target+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp,content);
            File.Move(tmp,target,true);
        }
    }

    internal ProxyBridge(Pair pair,int http,BrowserProxy profile,Action changed)
    {
        this.pair=pair;
        this.http=http;
        this.profile=profile;
        this.changed=changed;
        listener.Prefixes.Add($"http://127.0.0.1:{pair.Port}/zapret-ui/");
        try { listener.Start(); }
        catch(HttpListenerException) { listener.Close(); throw new InvalidDataException("Порт связи с расширением занят. Повторите запуск."); }
        _=Listen();
    }

    internal void Update(BrowserProxy p)
    {
        profile=p;
        Status="waiting";
        if (refresh!=null) _=refresh();
    }

    async Task Listen()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var ctx=await listener.GetContextAsync();
                var origin=ctx.Request.Headers["Origin"]??"";
                if (!ctx.Request.IsWebSocketRequest || !origin.StartsWith("chrome-extension://",StringComparison.Ordinal)
                    || ctx.Request.RemoteEndPoint==null || !IPAddress.IsLoopback(ctx.Request.RemoteEndPoint.Address))
                {
                    ctx.Response.StatusCode=403;
                    ctx.Response.Close();
                    continue;
                }
                _=Exchange(ctx);
            }
        }
        catch(Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            if (!stop.IsCancellationRequested) { Status="error"; changed(); }
        }
    }

    async Task Exchange(HttpListenerContext ctx)
    {
        WebSocket? socket=null;
        try
        {
            socket=(await ctx.AcceptWebSocketAsync(null)).WebSocket;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var buffer=new byte[512];
            async Task<string> Receive()
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(35));
                var part=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),timeout.Token);
                if (!part.EndOfMessage || part.MessageType!=WebSocketMessageType.Text) return "";
                return Encoding.UTF8.GetString(buffer,0,part.Count);
            }
            var writes=new SemaphoreSlim(1);
            async Task Send(string text)
            {
                await writes.WaitAsync(timeout.Token);
                try { await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)),WebSocketMessageType.Text,true,timeout.Token); }
                finally { writes.Release(); }
            }
            using var mac=new HMACSHA256(Convert.FromBase64String(pair.Key));
            byte[] Sign(string value)=>mac.ComputeHash(Encoding.UTF8.GetBytes(value));
            string challenge=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            await Send(challenge);
            var reply=(await Receive()).Split('|');
            if (reply.Length!=2 || reply[0].Length!=44 || !CryptographicOperations.FixedTimeEquals(
                Sign("client|"+challenge+"|"+reply[0]),Convert.FromBase64String(reply[1]))) return;
            // Обновляем правила по текущему соединению, без временного сброса прокси в браузере.
            async Task SendSettings()
            {
                try
                {
                    var p=profile;
                    var body=JsonSerializer.Serialize(new { port=http,domains=p.PacDomains() });
                    await Send(Convert.ToBase64String(Sign("server|"+reply[0]+"|"+body))+"|"+body);
                }
                catch(Exception ex) when (ex is IOException or OperationCanceledException or WebSocketException or InvalidOperationException)
                {
                    if (active==socket) socket.Abort();
                }
            }
            var previous=active;
            active=socket;
            refresh=SendSettings;
            previous?.Abort();
            await SendSettings();
            while (!stop.IsCancellationRequested && active==socket)
            {
                var msg=await Receive();
                if (msg=="ping") { await Send("pong"); continue; }
                if (msg is not ("applied" or "conflict" or "error")) break;
                Status=msg;
                changed();
            }
        }
        catch(Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or FormatException or InvalidOperationException or HttpListenerException) {}
        finally
        {
            if (socket!=null && active==socket)
            {
                active=null;
                refresh=null;
                Status="waiting";
                if (!stop.IsCancellationRequested) changed();
            }
            socket?.Dispose();
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        active?.Abort();
        listener.Close();
        stop.Dispose();
    }
}
