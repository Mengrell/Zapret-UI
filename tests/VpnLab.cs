using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zapret;

internal static class VpnLab
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool FreeConsole();
    internal static async Task Extension()
    {
        var exe=VpnController.Browsers().First(x=>Path.GetFileName(x)=="msedge.exe");
        var root=Path.GetFullPath("build");
        var temp=Path.Combine(root,"ext-lab-"+Guid.NewGuid().ToString("N"));
        var pair=ProxyBridge.Prepare(temp,exe);
        var dir=ProxyBridge.Folder(temp,exe);
        using var proxy=new TcpListener(IPAddress.Loopback,0);
        using var origin=new TcpListener(IPAddress.Loopback,0);
        proxy.Start();
        origin.Start();
        int port=((IPEndPoint)origin.LocalEndpoint).Port;
        var seen=new System.Collections.Concurrent.ConcurrentDictionary<string,bool>();
        using var timeout=new CancellationTokenSource(20000);
        var ct=timeout.Token;
        async Task Reply(TcpClient client,bool viaProxy)
        {
            using var connection=client;
            try
            {
                var stream=client.GetStream();
                using var reader=new StreamReader(stream);
                var request=await reader.ReadLineAsync(ct);
                if (request==null) return;
                while (await reader.ReadLineAsync(ct) is {Length:>0}) {}
                var target=request.Split(' ')[1];
                var url=target.StartsWith("http://")?new Uri(target).PathAndQuery:target;
                string page="";
                if (url=="/") page="<script>setInterval(()=>{for(let host of ['a','b','c','sub.a','sub.d','d'])fetch('http://'+host+'.example:"+port+"/check-'+host,{mode:'no-cors',cache:'no-store'}).catch(()=>{})},350)</script>";
                if (url.StartsWith("/check-")) seen[url]=viaProxy;
                var data=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nConnection: close\r\nContent-Length: "+page.Length+"\r\n\r\n"+page);
                await stream.WriteAsync(data,ct);
            }
            catch(Exception e) when (e is IOException or OperationCanceledException) {}
        }
        async Task Serve(TcpListener server,bool viaProxy)
        {
            try { while(!ct.IsCancellationRequested) _=Reply(await server.AcceptTcpClientAsync(ct),viaProxy); }
            catch(OperationCanceledException) {}
        }
        _=Serve(proxy,true); _=Serve(origin,false);
        var profile=new BrowserProxy(exe,"http","test.example","80","fixture","private","","",["a.example","*.d.example"]);
        using var bridge=new ProxyBridge(pair,((IPEndPoint)proxy.LocalEndpoint).Port,profile,()=>Console.WriteLine("Bridge status changed"));
        var info=new ProcessStartInfo(exe) {UseShellExecute=false,CreateNoWindow=true,ArgumentList={
            "--user-data-dir="+Path.Combine(temp,"profile"),"--load-extension="+dir,"--disable-extensions-except="+dir,
            "--headless=new","--no-first-run","--disable-sync","--disable-background-networking","--disable-component-update",
            "--disable-background-mode","--no-default-browser-check","--host-resolver-rules=MAP *.example 127.0.0.1, MAP * ~NOTFOUND, EXCLUDE 127.0.0.1",
            $"http://127.0.0.1:{port}/"
        }};
        using var proc=Process.Start(info)!;
        try
        {
            async Task Expect(bool a,bool b)
            {
                for(int i=0;i<60;i++)
                {
                    if (bridge.Status=="applied" && seen.TryGetValue("/check-a",out var first) && first==a &&
                        seen.TryGetValue("/check-b",out var second) && second==b &&
                        seen.TryGetValue("/check-c",out var third) && !third &&
                        seen.TryGetValue("/check-sub.a",out var child) && child==a &&
                        seen.TryGetValue("/check-sub.d",out var mask) && mask==a &&
                        seen.TryGetValue("/check-d",out var parent) && parent==a) return;
                    await Task.Delay(150,ct);
                }
                throw new Exception($"Extension {bridge.Status}, requests {string.Join(',',seen)}");
            }
            await Expect(true,false);
            Console.WriteLine("Edge: A proxied, B direct, C direct");
            bridge.Update(profile with { domains=["b.example"] });
            seen.Clear();
            await Expect(false,true);
            Console.WriteLine("Edge: live update A direct, B proxied, C direct");
            bridge.Update(profile with { domains=[] });
            seen.Clear();
            await Expect(false,false);
            Console.WriteLine("Edge: empty list direct; automatic host + subdomains and unlisted hosts passed");
        }
        finally
        {
            timeout.Cancel();
            if (!proc.HasExited) proc.Kill(true);
            await proc.WaitForExitAsync();
            if (Path.GetDirectoryName(Path.GetFullPath(temp))==root && Path.GetFileName(temp).StartsWith("ext-lab-") &&
                !File.GetAttributes(temp).HasFlag(FileAttributes.ReparsePoint))
                try { Directory.Delete(temp,true); } catch(IOException) {}
        }
    }

    internal static async Task Release()
    {
        var release=await XrayRelease.Latest();
        Console.WriteLine("Official Xray-core "+release.Tag);
        string root=Path.Combine(AppContext.BaseDirectory,"xray-update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await XrayFiles.Download(root,release,_=>{},Console.WriteLine,CancellationToken.None);
            var active=XrayFiles.Current(root);
            if (release!=active.Release || !XrayFiles.Valid(Path.Combine(root,release.Tag),active)) throw new Exception("Release installation");
            Console.WriteLine("Verified download and activation in isolated storage");
        }
        finally
        {
            if (Directory.Exists(root) && Directory.GetParent(root)!.FullName==Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)
                && !File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(root,true);
        }
    }

    internal static async Task Run(string path)
    {
        using (var file=File.OpenRead(path))
            if (Convert.ToHexString(SHA256.HashData(file))!=VpnXray.Digest) throw new Exception("Unexpected Xray build");
        FreeConsole();
        var temp=Path.Combine(Path.GetDirectoryName(path)!,"fixture-"+Guid.NewGuid().ToString("N"));
        using (var zip=File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!,"core.zip"))) await XrayFiles.Install(zip,temp,XrayFiles.Baseline.Release,CancellationToken.None);
        string installRoot=temp;
        temp=Path.Combine(installRoot,VpnXray.Version);
        if (!XrayFiles.Valid(temp)) throw new Exception("Verification failed");
        Console.WriteLine("Package verified");
        var used=new HashSet<int>();
        int Port()
        {
            while (true)
            {
                using var socket=new TcpListener(IPAddress.Loopback,0);
                socket.Start();
                int value=((IPEndPoint)socket.LocalEndpoint).Port;
                if (used.Add(value)) return value;
            }
        }
        int a=Port(), b=Port(), http=Port();
        using var originA=new TcpListener(IPAddress.Loopback,0);
        using var originB=new TcpListener(IPAddress.Loopback,0);
        originA.Start(); originB.Start();
        using var deadline=new CancellationTokenSource(50000);
        var ct=deadline.Token;
        var visits=new System.Collections.Concurrent.ConcurrentQueue<string>();
        async Task Serve(TcpListener origin,string name)
        {
            while (!ct.IsCancellationRequested)
            {
                using var client=await origin.AcceptTcpClientAsync(ct);
                using var stream=client.GetStream();
                var input=new byte[4096];
                int bytes=await stream.ReadAsync(input,ct);
                if (bytes==0) continue;
                if (Encoding.ASCII.GetString(input,0,bytes).Contains("/browser-check"))
                {
                    visits.Enqueue(name);
                    await Task.Delay(1500,ct);
                }
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {name.Length}\r\nConnection: close\r\n\r\n{name}"),ct);
            }
        }
        var tasks=new[]{Serve(originA,"Paris"),Serve(originB,"Singapore")};
        var user=Guid.NewGuid().ToString();
        var s=new VpnSettings { Mode="selected" };
        foreach (var port in new[]{a,b})
        {
            var batch=VpnImport.Parse($"vless://{user}@127.0.0.1:{port}?type=tcp&security=none#Test",new VpnSource());
            s.Merge(batch,"");
        }
        string paris=s.Servers[0].Id,singapore=s.Servers[1].Id;
        s.Selected=singapore;
        s.Rules.Add(new VpnRule("app","app",Environment.ProcessPath!,false,"both","","vpn",paris,singapore,true));
        s.Rules.Add(new VpnRule("a","site","a.example",true,"tcp","80","vpn",paris,singapore,true));
        s.Rules.Add(new VpnRule("b","site","b.example",false,"both","","vpn",singapore,"",true));
        s.Rules.Add(new VpnRule("fallback","port","",false,"tcp","80","vpn",singapore,"",true));
        const string listen="127.0.0.1";
        object Receiver(string tag,int port)=>new { tag,listen,port,protocol="vless",settings=new { clients=new[]{new { id=user }},decryption="none" } };
        object Origin(string tag,TcpListener origin)=>new { tag,protocol="freedom",settings=new { redirect=origin.LocalEndpoint.ToString(),
            firewall=new object[]{new { action="allow",network="tcp",ip=new[]{listen},port=((IPEndPoint)origin.LocalEndpoint).Port }, new { action="block" }} } };
        object peer=new { log=new { loglevel="none" },inbounds=new[]{Receiver("one",a),Receiver("two",b)},
            outbounds=new[]{Origin("A",originA),Origin("B",originB)},
            routing=new { rules=new[]{new { inboundTag=new[]{"one"},outboundTag="A" },new { inboundTag=new[]{"two"},outboundTag="B" }} } };
        var running=new List<Process>();
        async Task Start(object config,int port)
        {
            var start=new ProcessStartInfo(path,"run -config stdin:") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardInputEncoding=new UTF8Encoding(false),WorkingDirectory=Path.GetDirectoryName(path)!
            };
            var proc=Process.Start(start)!;
            running.Add(proc);
            await proc.StandardInput.WriteAsync(JsonSerializer.Serialize(config));
            proc.StandardInput.Close();
            while (!proc.HasExited)
            {
                using var tcp=new TcpClient();
                try { await tcp.ConnectAsync(IPAddress.Loopback,port,ct); return; }
                catch (SocketException) { await Task.Delay(50,ct); }
            }
            throw new Exception("Xray lab start failed: "+await proc.StandardOutput.ReadToEndAsync()+await proc.StandardError.ReadToEndAsync());
        }
        try
        {
            // Обе ветки завершаются на локальных HTTP-серверах. Системные маршруты не меняются.
            s.Mode="foreign";
            int foreignPort=Port();
            var plan=JsonSerializer.SerializeToElement(VpnXray.Configuration(s,[VpnXray.Local(foreignPort,"proxy")],new HashSet<string>(),false));
            var isolated=new {
                log=new {loglevel="none"},inbounds=plan.GetProperty("inbounds"),routing=plan.GetProperty("routing"),
                outbounds=new[]{Origin("ordinary",originA),Origin(singapore,originB)},
                dns=new { hosts=new Dictionary<string,string> { ["site.example"]="77.88.8.8",["vk.com"]="8.8.8.8",["test.ru.com"]="8.8.8.8",["test.ru.example"]="8.8.8.8",["domain:ru"]="8.8.8.8",["domain:xn--p1ai"]="8.8.8.8",["domain:su"]="8.8.8.8" } }
            };
            using (var localCore=await XrayProcess.Start(path,isolated,false,ct))
            {
                await localCore.Ready(foreignPort,ct);
                using var client=new HttpClient(new HttpClientHandler {Proxy=new WebProxy($"http://127.0.0.1:{foreignPort}"),UseProxy=true});
                foreach (var host in new[]{"test.ru","domain.xn--p1ai","test.su","vk.com","77.88.8.8","site.example","192.168.1.2","test.ru.com","test.ru.example","8.8.8.8"})
                {
                    bool direct=host is not ("test.ru.example" or "8.8.8.8");
                    var response=await client.GetStringAsync("http://"+host+"/",ct);
                    if (response!=(direct?"Paris":"Singapore")) throw new Exception("Wrong geographic route for "+host);
                }
                Console.WriteLine("GeoSite, zones, GeoIP, private ranges and foreign fallback passed");
                await localCore.Stop();
            }
            s.Mode="selected";
            await Start(peer,a);
            int local=Port();
            var config=VpnXray.Configuration(s,[new { listen,port=local,protocol="http" }],new HashSet<string>(),false);
            using (var check=await XrayProcess.Start(path,config,true,ct)) { }
            using (var engine=await XrayProcess.Start(path,config,false,ct))
            {
                await engine.Ready(local,ct);
                using var agent=new HttpClient(new HttpClientHandler { Proxy=new WebProxy($"http://127.0.0.1:{local}"),UseProxy=true });
                if (await agent.GetStringAsync("http://a.example/",ct)!="Paris") throw new Exception("Runtime route");
                if (!await engine.Stop()) throw new Exception("Stop 1");
                Console.WriteLine("Xray graceful exit: OK");
            }
            {
                        var vm=Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {add="node.example",id=user,port="443",ps="JP",net="ws",tls="tls"})));
        var pass=Guid.NewGuid().ToString("N");
        string[] links=[$"vless://{user}@node.example:443?security=tls&type=httpupgrade#France",
            $"vmess://{vm}",$"trojan://{pass}@node.example:443?sni=node.example#Paris",
            $"ss://aes-128-gcm:{pass}@node.example:443#Netherlands",
            $"socks5://lab:{pass}@node.example:1080#SG",$"hy2://{pass}@node.example:443?sni=node.example#London"];
                foreach (var link in links)
                {
                    var item=VpnImport.Parse(link).Servers.Single();
                    var sample=new VpnSettings {Servers=[item],Selected=item.Id,Mode="foreign"};
                    var conf=VpnXray.Configuration(sample,[VpnXray.Local(Port(),"check")],new HashSet<string>(),false);
                    using var tested=await XrayProcess.Start(path,conf,true,ct);
                    Console.WriteLine("Xray -test: "+item.Protocol);
                }
            }
            var tun=VpnXray.Configuration(s,[VpnXray.Tun("auto"),VpnXray.Local(Port(),"check")],new HashSet<string>(),false,paris);
            using (var validation=await XrayProcess.Start(path,tun,true,ct)) { }
            var browser=new BrowserProxy("","vless","", "", "", "",paris,singapore,["a.example","b.example"]);
            int clientPort=Port();
            foreach (string type in new[]{"http","https","socks5","vless"})
            {
                var definition=VpnXray.Browser(s,browser with { type=type,host="127.0.0.1",port="7890" },clientPort,Port(),"Ethernet",new HashSet<string>());
                try { using var validation=await XrayProcess.Start(path,definition,true,ct); }
                catch { Console.WriteLine("invalid "+type); throw; }
            }
            Console.WriteLine("TUN -test / HTTP / HTTPS / SOCKS5 / VLESS config OK");
            foreach (var protocol in new[]{"http","socks"})
            {
                int upstream=Port();
                string password=Guid.NewGuid().ToString("N");
                var auth=new { auth="password",accounts=new[]{new { user="lab",pass=password }} };
                var peerProxy=new { log=new { loglevel="none" },inbounds=new[]{new { listen,port=upstream,protocol,settings=auth }},outbounds=new[]{Origin("A",originA)} };
                using var forward=await XrayProcess.Start(path,peerProxy,false,ct);
                await forward.Ready(upstream,ct);
                var own=browser with { type=protocol=="http"?"http":"socks5",host=listen,port=upstream.ToString(),username="lab",password=password,domains=["*.lab.example"] };
                var outbound=VpnXray.Browser(s,own,clientPort,Port(),null,new HashSet<string>());
                using var localProxy=await XrayProcess.Start(path,outbound,false,ct);
                await localProxy.Ready(clientPort,ct);
                using var agent=new HttpClient(new HttpClientHandler { Proxy=new WebProxy($"http://127.0.0.1:{clientPort}"),UseProxy=true }) { Timeout=TimeSpan.FromSeconds(5) };
                if (await agent.GetStringAsync("http://test.lab.example/",ct)!="Paris") throw new Exception("Wrong upstream");
                Console.WriteLine(protocol+" with login + wildcard: OK");
                if (!await localProxy.Stop() || !await forward.Stop()) throw new Exception("Unexpected shutdown");
            }
            using (var proxy=await XrayProcess.Start(path,VpnXray.Browser(s,browser,clientPort,Port(),null,new HashSet<string>()),false,ct))
            {
                await proxy.Ready(clientPort,ct);
                using var client=new HttpClient(new HttpClientHandler { Proxy=new WebProxy($"http://127.0.0.1:{clientPort}"),UseProxy=true });
                if (await client.GetStringAsync("http://b.example/",ct)!="Singapore") throw new Exception("Browser domain route");
                if (Environment.GetEnvironmentVariable("ZAPRET_LAB_BROWSER")=="1")
                {
                    foreach (var exe in VpnController.Browsers().Where(x=>Path.GetFileName(x) is "msedge.exe" or "chrome.exe"))
                    {
                        var folder=Path.Combine(Path.GetDirectoryName(path)!,"lab-"+Guid.NewGuid().ToString("N"));
                        var profile=BrowserWindow.Profile(exe,folder);
                        var options=BrowserWindow.Arguments(BrowserWindow.Name(exe),profile,clientPort)
                            .Replace("about:blank","--headless=new --disable-background-networking --disable-component-update --disable-sync --dump-dom http://a.example/browser-check");
                        BrowserWindow.Launch(exe,options);
                        Process? found=null;
                        for (int i=0;i<35 && (visits.IsEmpty || found==null);i++)
                        {
                            await Task.Delay(180,ct);
                            found??=BrowserWindow.Find(exe,profile);
                        }
                        if (!visits.TryDequeue(out var name) || name!="Paris") throw new Exception("Test page not reached");
                        if (found==null) throw new Exception("Cannot identify dedicated browser ");
                        await found.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(10),ct);
                        found.Dispose();
                        if (Path.GetDirectoryName(Path.GetFullPath(folder))==Path.GetDirectoryName(path) &&
                            Path.GetFileName(folder).StartsWith("lab-") && !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
                        {
                            try { Directory.Delete(folder,true); } catch (IOException) { }
                        }
                        Console.WriteLine(Path.GetFileName(exe)+" / local HTTP -> VLESS -> "+name+" / isolated profile exited");
                    }
                }
                if (!await proxy.Stop()) throw new Exception("No graceful exit");
            }
            // Имитируем новую версию с тем же известным архивом, проверяем переключение и отклонение повреждённой следующей версии.
            var future=XrayFiles.Baseline.Release with { Tag="99.1.1" };
            using (var zip=File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!,"core.zip")))
            {
                await XrayFiles.Install(zip,installRoot,future,ct);
                var installed=XrayFiles.Current(installRoot);
                if (installed.Release!=future || !XrayFiles.Valid(Path.Combine(installRoot,future.Tag),installed)) throw new Exception("New version lost");
                try { await XrayFiles.Install(zip,installRoot,future with {Tag="99.1.2",Digest=new string('0',64)},ct);throw new Exception("Bad hash accepted"); }
                catch (InvalidDataException) {}
                if (XrayFiles.Current(installRoot).Release!=future || !XrayFiles.Valid(temp)) throw new Exception("Previous release lost");
                Console.WriteLine("Update, persistence and rejected incorrect hash passed");
            }
            var futureDir=Path.Combine(installRoot,future.Tag);
            foreach (var name in Directory.GetFiles(futureDir)) File.Delete(name);
            Directory.Delete(futureDir);
            foreach (var name in Directory.GetFiles(temp)) File.Delete(name);
            Directory.Delete(temp);
            File.Delete(Path.Combine(installRoot,"current.json"));
            Directory.Delete(installRoot);
            foreach (bool failed in new[]{false,true})
            {
                var offline=failed?new HashSet<string>{paris}:new HashSet<string>();
                await Start(VpnXray.Configuration(s,[new { listen,port=http,protocol="http" }],offline,false),http);
                using var client=new HttpClient(new HttpClientHandler { Proxy=new WebProxy($"http://127.0.0.1:{http}"), UseProxy=true,AllowAutoRedirect=false });
                var results=await Task.WhenAll(client.GetStringAsync("http://a.example/",ct),client.GetStringAsync("http://b.example/",ct),client.GetStringAsync("http://other.example/",ct));
                if (results[0]!=(failed?"Singapore":"Paris") || results[1]!="Singapore" || results[2]!=results[0]) throw new Exception("Wrong server");
                Console.WriteLine("VLESS loopback (domain A, domain B, by process): "+string.Join(" / ",results));
                // Второй клиент запущен через dotnet.exe. У него нет правила для пути Tests.exe.
                using var another=Process.Start(new ProcessStartInfo("dotnet") {
                    ArgumentList={ typeof(VpnLab).Assembly.Location, "--vpn-other-client", http.ToString() },
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
                })!;
                await another.WaitForExitAsync(ct);
                var second=await another.StandardOutput.ReadToEndAsync(ct);
                Console.Write(second);
                if (another.ExitCode!=0 || !second.Contains("Singapore")) throw new Exception("Separate process rule failed");
                http=Port();
            }
        }
        catch(Exception ex) { Console.WriteLine(ex.ToString()); throw; }
        finally
        {
            deadline.Cancel();
            foreach (var proc in running)
            {
                if (!proc.HasExited) { proc.Kill(); await proc.WaitForExitAsync(); }
                proc.Dispose();
            }
            try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
        }
    }
}
