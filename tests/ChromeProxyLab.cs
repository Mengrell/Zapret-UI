using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Zapret;

internal static class ChromeProxyLab
{
    // Два локальных опыта с PAC из расширения. Измеряем путь до начала TLS, без доверия тестовым сертификатам.
    internal static async Task Run(string core)
    {
        var chrome=VpnController.Browsers().FirstOrDefault(f=>Path.GetFileName(f)=="chrome.exe");
        if (chrome==null) { Console.WriteLine("Chrome not installed");return; }
        using var limit=new CancellationTokenSource(35000);
        var ct=limit.Token;
        foreach(bool subdomains in new[]{false,true})
        {
            using var upstream=new TcpListener(IPAddress.Loopback,0);
            using var page=new TcpListener(IPAddress.Loopback,0);
            using var main=new TcpListener(IPAddress.Loopback,0);
            using var media=new TcpListener(IPAddress.Loopback,0);
            using var other=new TcpListener(IPAddress.Loopback,0);
            foreach(var listener in new[]{upstream,page,main,media,other}) listener.Start();
            int Port(TcpListener listener)=>((IPEndPoint)listener.LocalEndpoint).Port;
            int local=XrayProcess.FreePort();
            var profile=new BrowserProxy(chrome,"http","127.0.0.1",Port(upstream).ToString(),"fixture",Guid.NewGuid().ToString("N"),"","",
                []).WithDomains(["https://www.web.example/path"]);
            var config=VpnXray.Browser(new VpnSettings(),profile,local,XrayProcess.FreePort(local),null,new HashSet<string>(),true);
            using var engine=await XrayProcess.Start(core,config,false,ct);
            await engine.Ready(local,ct);
            var worker=Encoding.UTF8.GetString(ZapretProfile.ResourceBytes("ProxyWorker.js"));
            var script=worker[worker.IndexOf("function pac(",StringComparison.Ordinal)..worker.IndexOf("function badge(",StringComparison.Ordinal)];
            using var js=Process.Start(new ProcessStartInfo("node") { UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true })!;
            // Сравниваем старое точное правило с текущей автоматической маской.
            var domains=subdomains?profile.PacDomains():new[]{"web.example"};
            await js.StandardInput.WriteLineAsync(script+"\nconsole.log(pac("+JsonSerializer.Serialize(new{port=local,domains})+"));");
            js.StandardInput.Close();
            var pac=await js.StandardOutput.ReadToEndAsync(ct);
            await js.WaitForExitAsync(ct);
            if(js.ExitCode!=0 || !pac.Contains("FindProxyForURL")) throw new Exception("PAC generation failed");
            var expected="Basic "+Convert.ToBase64String(Encoding.UTF8.GetBytes("fixture:"+profile.password));
            var observed=new System.Collections.Concurrent.ConcurrentDictionary<int,bool>();
            var faults=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var done=CancellationTokenSource.CreateLinkedTokenSource(ct);
            var stop=done.Token;
            async Task Handle(TcpClient socket,TcpListener listener)
            {
                using var connection=socket;
                try
                {
                    var stream=socket.GetStream();
                    int port=Port(listener);
                    if (listener==page || listener==upstream)
                    {
                        using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
                        var request=await reader.ReadLineAsync(stop);
                        if(request==null)return;
                        bool auth=false;
                        while(await reader.ReadLineAsync(stop) is {Length:>0} header)
                            if(header.Equals("Proxy-Authorization: "+expected,StringComparison.Ordinal))auth=true;
                        if(listener==page)
                        {
                            var route=request.Split(' ')[1];
                            bool isPac=route=="/proxy.pac";
                            string mime=isPac?"application/x-ns-proxy-autoconfig":"text/html";
                            var body=isPac?pac:route=="/"?
                                $"<script>fetch('https://web.example:{Port(main)}/');new WebSocket('wss://media.web.example:{Port(media)}/stream');fetch('https://unrelated.example:{Port(other)}/');</script>":"";
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nConnection: close\r\nContent-Length: {body.Length}\r\n\r\n{body}"),stop);
                            return;
                        }
                        if(!request.StartsWith("CONNECT ") || !auth)throw new Exception("Expected authenticated HTTP CONNECT");
                        port=int.Parse(request.Split(' ')[1].Split(':').Last());
                        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection established\r\n\r\n"),stop);
                    }
                    var first=new byte[1];
                    if(await stream.ReadAsync(first,stop)==1 && first[0]==22) observed[port]=listener==upstream;
                }
                catch(Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) {}
                catch(Exception e) { faults.TrySetException(e); }
            }
            async Task Serve(TcpListener listener)
            {
                try { while(!stop.IsCancellationRequested) _=Handle(await listener.AcceptTcpClientAsync(stop),listener); }
                catch(OperationCanceledException) {}
            }
            var loops=new[]{upstream,page,main,media,other}.Select(Serve).ToArray();
            var root=Path.GetFullPath("build");
            var folder=Path.Combine(root,"chrome-lab-"+Guid.NewGuid().ToString("N"));
            var options=new ProcessStartInfo(chrome) { UseShellExecute=false,CreateNoWindow=true,ArgumentList={
                "--user-data-dir="+folder,"--headless=new","--no-first-run","--disable-sync","--disable-background-networking",
                "--disable-component-update","--disable-background-mode","--no-default-browser-check",
                "--host-resolver-rules=MAP *.example 127.0.0.1, MAP * ~NOTFOUND, EXCLUDE 127.0.0.1",
                $"--proxy-pac-url=http://127.0.0.1:{Port(page)}/proxy.pac",$"http://127.0.0.1:{Port(page)}/"
            }};
            using var browser=Process.Start(options)!;
            try
            {
                for(int i=0;i<110&&observed.Count<3;i++)
                {
                    if(faults.Task.IsFaulted)await faults.Task;
                    await Task.Delay(100,ct);
                }
                if (!observed.TryGetValue(Port(main),out var first) || !first ||
                    !observed.TryGetValue(Port(media),out var child) || child!=subdomains ||
                    !observed.TryGetValue(Port(other),out var unrelated) || unrelated)
                    throw new Exception("Wrong routes. Received "+string.Join(",",observed));
                Console.WriteLine($"Chrome PAC / authenticated HTTP CONNECT: HTTPS=proxy, WSS={(child?"proxy":"direct")}, unrelated=direct");
            }
            finally
            {
                done.Cancel();
                if(!browser.HasExited)browser.Kill(true);
                await browser.WaitForExitAsync();
                await Task.WhenAll(loops);
                await engine.Stop();
                if(Directory.Exists(folder)&&Path.GetDirectoryName(Path.GetFullPath(folder))==root&&Path.GetFileName(folder).StartsWith("chrome-lab-")&&
                    !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
                    try{Directory.Delete(folder,true);}catch(IOException){}
            }
        }
    }
}
