using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zapret;

if (args is ["--vpn-other-client",var httpPort])
{
    int port=VpnRule.Port(httpPort);
    using var client=new HttpClient(new HttpClientHandler {
        Proxy=new System.Net.WebProxy($"http://127.0.0.1:{port}"), UseProxy=true,AllowAutoRedirect=false
    }) { Timeout=TimeSpan.FromSeconds(4) };
    var response=await client.GetStringAsync("http://other.example/");
    if (response!="Singapore") throw new Exception("Expected default server in second process");
    Console.WriteLine("Second process / same domain: "+response);
    return;
}

if (args is ["--chrome-lab", var chromeCore])
{
    var labCore=Path.GetFullPath(chromeCore);
    using var file=File.OpenRead(labCore);
    if(Convert.ToHexString(SHA256.HashData(file))!=VpnXray.Digest)throw new Exception("Unexpected Xray build");
    await ChromeProxyLab.Run(labCore);
    return;
}
if (args is ["--xray-release-lab"]) { await VpnLab.Release(); return; }
if (args is ["--extension-lab"]) { await VpnLab.Extension(); return; }
if (args is ["--vpn-lab", var pathToXray]) { await VpnLab.Run(Path.GetFullPath(pathToXray)); return; }

if (args is ["--idle-fixture"])
{
    File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"fixture.pid"),Environment.ProcessId.ToString());
    await Task.Delay(TimeSpan.FromSeconds(60));
    return;
}

if (args is ["--report", var directory])
{
    Console.WriteLine(JsonSerializer.Serialize(new Project(directory).ReportSummary()));
    return;
}

var root = Directory.GetCurrentDirectory();
var fixture = Path.Combine(root, "build", "tests-" + Guid.NewGuid().ToString("N"));
var p = new Project(fixture);
int assertions = 0;
void Assert(bool value, string test)
{
    if (!value) throw new Exception(test);
    assertions++;
}
void Reject(Action action, string test)
{
    try { action(); }
    catch (InvalidDataException) { assertions++; return; }
    throw new Exception(test);
}
foreach (var dir in new[]{"lists","bin","lua","utils"}) Directory.CreateDirectory(p.PathOf(dir));
p.Prepare();
// Только локальные фикстуры. Никаких запросов к провайдерам и изменения сетевых настроек.
if (VpnStore.Supported)
{
    var stable=XrayFiles.Baseline.Release;
    JsonElement Info(bool prerelease=false,string? url=null,string? digest=null,string? tag=null)=>JsonSerializer.SerializeToElement(new{
        tag_name=tag??"v"+stable.Tag,draft=false,prerelease,
        assets=new[]{new {name=XrayRelease.Asset,browser_download_url=url??stable.Url,size=stable.Size,digest=digest??"sha256:"+stable.Digest}}
    });
    Assert(XrayRelease.Parse(Info())==stable,"GitHub Xray release");
    Reject(()=>XrayRelease.Parse(Info(prerelease:true)),"Xray prerelease");
    Reject(()=>XrayRelease.Parse(Info(url:"https://example.com/other.zip")),"Xray unexpected download URL");
    Reject(()=>XrayRelease.Parse(Info(digest:"")),"Xray missing digest");
    Reject(()=>XrayRelease.Parse(Info(tag:"v../../invalid")),"Xray invalid tag");
    var user=Guid.NewGuid().ToString();
    var link=$"vless://{user}@loop.example:443?security=tls&type=ws&path=%2Fa#Paris";
    var flagged=link.Replace("#Paris","&support-x25519mlkem768=true#Paris");
    Assert(VpnImport.Parse(flagged).Servers[0].Identity==VpnImport.Parse(link).Servers[0].Identity,"VLESS capability marker");
    Assert(VpnImport.Parse(flagged.Replace("vless:",@"vless\:")).Servers.Count==1,"escaped VLESS scheme");
    Assert(VpnImport.Parse(Convert.ToBase64String(Encoding.UTF8.GetBytes(flagged))).Servers.Count==1,"Base64 metadata");
    Reject(()=>VpnImport.Parse(flagged.Replace("=true","=invalid")),"invalid capability");
    Reject(()=>VpnImport.Parse(flagged.Replace("#Paris","&unknown=yes#Paris")),"unrecognized option still blocked");
    var token=Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
    string url="https://test.example/"+token;
    var handler=new SubscriptionFixture(request=>{
        Assert(request.RequestUri!.PathAndQuery=="/"+token,"exact subscription path");
        Assert(request.Headers.UserAgent.ToString()=="ZapretUI/1.1.0","standard agent");
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(link) };
    });
    var subscription=await VpnImport.Read(url,null,"",handler);
    var rich=await VpnImport.Read("[link]("+url+")",null,"",new SubscriptionFixture(req=>new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(flagged) }));
    Assert(rich.Source?.Url==url,"pasted Markdown subscription");
    Assert(subscription.Source?.Url==url && subscription.Servers.Count==1,"raw VLESS from token URL");
    Assert(!JsonSerializer.Serialize(subscription.Preview()).Contains(token),"private token masked");
    var paris=link.Replace("#Paris","#🇫🇷%20Paris");
    var sg=link.Replace("loop.example","other.example").Replace("#Paris","#SG%20Singapore");
    var subscriptionJson=JsonSerializer.Serialize(new {response=new {links=new[]{paris,sg}}});
    var multi=await VpnImport.Read("https://xn--d1acufc.example/api/sub/"+token,null,"",new SubscriptionFixture(req=>{
        Assert(req.RequestUri!.AbsolutePath=="/api/sub/"+token,"IDN multi-country subscription path");
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(subscriptionJson) };
    }));
    Assert(multi.Servers.Select(x=>ServerCountries.ByLabel(x.Name)).SequenceEqual(["FR","SG"]),"JSON subscription countries");
    Assert(ServerCountries.ByAddress(System.Net.IPAddress.Parse("1.0.0.1"))=="AU","offline IP country");
    var jsonXray=JsonSerializer.Serialize(new[]{new {remarks="🇯🇵 Tokyo",outbounds=new[]{new {protocol="vless",settings=new {vnext=new[]{new {address="jp.example",port=443,users=new[]{new {id=user}}}}},streamSettings=new {network="tcp",security="tls"}}}}});
    Assert(VpnImport.Parse(jsonXray).Servers.Single().Name.Contains("Tokyo"),"Xray JSON");
    var panel=new VpnSource {Url=url};
    Assert(VpnImport.Parse("#profile-title: Office\n"+jsonXray,panel).Servers.Count==1 && panel.DisplayName=="Office","Xray JSON with inline metadata");
    var unavailableTypes=VpnImport.Parse(link+"\ntuic://"+token+"@node.example:443\nwg://"+token+"\nawg://"+token+"\ntg://proxy?secret="+token);
    Assert(unavailableTypes.Servers.Count==1 && unavailableTypes.Errors.Count==4 &&
        new[]{"TUIC","WireGuard","AmneziaWG","MTProto"}.All(proto=>unavailableTypes.Errors.Any(x=>x.Contains(proto))) &&
        !JsonSerializer.Serialize(unavailableTypes.Preview()).Contains(token),"panel protocol diagnostics");
    var mixedOutbounds=VpnImport.Parse(JsonSerializer.Serialize(new{configs=new object[]{new {type="wireguard"},link}}));
    Assert(mixedOutbounds.Errors.Single().Contains("WireGuard") && mixedOutbounds.Servers.Count==1,"unsupported JSON protocol");
    try
    {
        await VpnImport.Read(url,null,"",new SubscriptionFixture(req=>{
            var reply=new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            reply.Headers.TryAddWithoutValidation("X-HWID-Limit",token);
            return reply;
        }));
        throw new Exception("device restriction accepted");
    }
    catch (InvalidDataException ex) { Assert(ex.Message.Contains("HWID") && !ex.Message.Contains(token),"panel device restriction hint"); }
    Assert(VpnImport.Parse(Convert.ToBase64String(Encoding.UTF8.GetBytes("# header\n"+paris+"\n"+sg))).Servers.Count==2,"multi-country Base64");
    Reject(()=>VpnImport.Parse("<html>login</html>"),"HTML response");
    int calls=0;
    var redirect=new SubscriptionFixture(request=>{
        Assert(request.Headers.UserAgent.ToString()=="Example/1.0","agent preserved");
        if (++calls==1)
        {
            Assert(request.RequestUri!.Query=="?x=A%2Fb&y=c","encoded query");
            var result=new HttpResponseMessage(System.Net.HttpStatusCode.Found);
            result.Headers.Location=new Uri("/list",UriKind.Relative);
            return result;
        }
        Assert(request.RequestUri!.AbsolutePath=="/list","relative redirect");
        var response=new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(Convert.ToBase64String(Encoding.UTF8.GetBytes(link))) };
        response.Headers.TryAddWithoutValidation("Subscription-Userinfo","upload=3; download=4; total=100");
        return response;
    });
    var refreshed=await VpnImport.Read(url+"?x=A%2Fb&amp;y=c#name",null,"Example/1.0",redirect);
    Assert(refreshed.Source is { Used:7,Total:100,Agent:"Example/1.0" } && calls==2,"metadata and redirects");
    foreach (var statusCode in new[]{404,302,307})
    {
        var failure=new SubscriptionFixture(request=>{
            var response=new HttpResponseMessage((System.Net.HttpStatusCode)statusCode);
            if (statusCode!=404) response.Headers.Location=new Uri(statusCode==302?"https://else.example/":"http://test.example/");
            return response;
        });
        try { await VpnImport.Read(url,null,"",failure); throw new Exception("Invalid response accepted"); }
        catch(InvalidDataException ex) { Assert(!ex.Message.Contains(token) && (statusCode!=404 || ex.Message.Contains("404")),"safe subscription error"); }
    }
    foreach (var route in new[]{"api/sub/","sub/","other/service/",""})
    {
        var requestPath="/"+route+token+"?opt=1";
        var exact=await VpnImport.Read(@"https\://test.example:2096"+requestPath,null,"",new SubscriptionFixture(req=>{
            Assert(req.RequestUri!.Port==2096 && req.RequestUri.PathAndQuery==requestPath,"subscription path unchanged");
            var ok=new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(link) };
            ok.Headers.TryAddWithoutValidation("profile-title","base64:"+Convert.ToBase64String(Encoding.UTF8.GetBytes("Моя сеть")));
            return ok;
        }));
        Assert(exact.Source!.DisplayName=="Моя сеть" && exact.Source.Url.EndsWith(requestPath),"title and exact URL");
    }
    var bare=await VpnImport.Read("test.example:2096/"+token,null,"",new SubscriptionFixture(req=>new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(link)}));
    Assert(bare.Source!.DisplayName=="test.example:2096","private domain label");
    var keep=await VpnImport.Read("https://test.example/api/sub/"+token,null,"",new SubscriptionFixture(req=>
        new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(Convert.ToBase64String(Encoding.UTF8.GetBytes("#profile-title: Home\n"+link))) }));
    Assert(keep.Source!.DisplayName=="Home" && keep.Source.Url.Contains("/api/sub/"),"keep working API path and inline title");
    keep.Source.Rename("Работа");
    var renamed=await VpnImport.Read(keep.Source.Url,keep.Source,"",new SubscriptionFixture(req=>
        new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(link)}));
    Assert(renamed.Source!.DisplayName=="Работа" && renamed.Source.Id==keep.Source.Id,"user name survives refresh");
    var legacy=new VpnSource { Name="Подписка 1", Url=url };
    Assert(legacy.DisplayName=="test.example","old name fallback");
    int denied=0;
    try
    {
        await VpnImport.Read(keep.Source.Url,null,"",new SubscriptionFixture(req=>{denied++;return new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden);}));
        throw new Exception("forbidden accepted");
    }
    catch (InvalidDataException) {Assert(denied==1,"no retry on 403");}
    var both=new VpnSettings();
    both.Merge(keep,"");both.Merge(bare,"");
    Assert(both.Sources.Count==2 && both.Servers.Count==2,"two subscriptions on same host");
    {
        var vm=Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {add="node.example",id=user,port="443",ps="JP",net="ws",tls="tls"})));
        var pass=Guid.NewGuid().ToString("N");
        string[] links=[$"vless://{user}@node.example:443?security=tls&type=httpupgrade#France",
            $"vmess://{vm}",$"trojan://{pass}@node.example:443?sni=node.example#Paris",
            $"ss://aes-128-gcm:{pass}@node.example:443#Netherlands",
            $"socks5://lab:{pass}@node.example:1080#SG",$"hy2://{pass}@node.example:443?sni=node.example#London"];
        var mixBatch=VpnImport.Parse(string.Join("\n",links));
        Assert(mixBatch.Servers.Select(x=>x.Protocol).SequenceEqual(["vless","vmess","trojan","shadowsocks","socks","hysteria"]),"mixed protocols");
        Assert(!JsonSerializer.Serialize(mixBatch.Preview()).Contains(pass),"mixed credential redaction");
        var embedded=JsonSerializer.Serialize(new {data=Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n",links)))});
        Assert(VpnImport.Parse(embedded).Servers.Count==6,"JSON wrapping base64");
        var pairSource=new VpnSource {Url=url};
        var pair=VpnImport.Parse(link+"\n"+link.Replace("Paris","Lyon")+"\n"+link,pairSource);
        Assert(pair.Servers.Count==2 && pair.Duplicates==1,"same host different labels");
        var snapshot=new VpnSettings();
        snapshot.Merge(pair,pair.Servers[1].Id);
        pair.Servers[1].Favorite=true;
        var reversed=VpnImport.Parse(link.Replace("Paris","Lyon")+"\n"+link,pairSource);
        snapshot.Match(reversed);
        Assert(reversed.Servers[0].Favorite && reversed.Servers[0].Id==snapshot.Selected,"stable aliases");
        var multiple=VpnImport.Parse(string.Join(" ",links)+"\n"+new string('x',7));
        Assert(multiple.Servers.Count==6 && multiple.Errors.Count==1,"same line plus invalid entry");
        var yaml=$"proxies:\n - name: Paris\n   type: vless\n   server: fr.example\n   port: 443\n   tls: true\n   uuid: {user}\n - {{name: London, type: trojan, server: uk.example, port: 443, password: {pass}}}";
        var clash=VpnImport.Parse(yaml);
        Assert(clash.Servers.Count==2 && clash.Servers[0].Name=="Paris" && clash.Servers[0].Options["security"]=="tls","Clash YAML");
        Reject(()=>VpnImport.Parse("proxies: &q [*q]"),"reject alias");
        var posted=new VpnSource {Url=url};
        var metadata="#profile-title: Trial\n#profile-update-interval: 6\n#subscription-userinfo: upload=1; download=4; total=100\n"+encodedList();
        string encodedList()=>Convert.ToBase64String(Encoding.UTF8.GetBytes(link+"\n"+sg));
        Assert(VpnImport.Parse(metadata,posted).Servers.Count==2 && posted is {Name:"Trial",Used:5,Total:100},"inline metadata + base64");
        Assert(VpnImport.Parse(string.Join("\n",links.Select(x=>Convert.ToBase64String(Encoding.UTF8.GetBytes(x))))).Servers.Count==6,"base64 individual records");
        var plain=new[]{links[0],links[2]}.Select(x=>x+new string('a',(3-Encoding.UTF8.GetByteCount(x)%3)%3));
        Assert(VpnImport.Parse(string.Join("\n",plain.Select(x=>Convert.ToBase64String(Encoding.UTF8.GetBytes(x))))).Servers.Count==2,"unpadded separate lines");
        Assert(VpnImport.Parse(string.Join("\n",Enumerable.Repeat("# comment",5000))+"\n"+link).Servers.Count==1,"long comment preamble");
        var titled=new VpnSource {Url=url};
        titled.Title("Сеть / Европа");
        Assert(titled.DisplayName=="Сеть / Европа","punctuation in profile title");
        var queryTitle=new VpnSource {Url="https://test.example/sub?profile="+token};
        queryTitle.Title("Title "+token);
        Assert(!queryTitle.DisplayName.Contains(token),"hidden query string");
        var masked=VpnImport.Parse(links[2].Replace("Paris",pass));
        Assert(!JsonSerializer.Serialize(masked.Preview()).Contains(pass),"avoid echoing credential as label");
        var bulk=VpnImport.Parse(string.Join("\n",Enumerable.Range(1,600).Select(i=>link.Replace("Paris","Paris-"+i))));
        Assert(bulk.Servers.Count==600,"large subscription");
    }
    {
        foreach (var endpoint in new[]{"https://tenant.sub.example:2096/nested/sub/"+token,"https://192.0.2.1/sub/"+token})
        {
            foreach (var address in new[]{endpoint,"happ://add/"+endpoint,"happ://add/"+Uri.EscapeDataString(endpoint)})
            {
                var demo=await VpnImport.Read(address,null,"",new SubscriptionFixture(req=>{
                    Assert(req.RequestUri!.AbsoluteUri==endpoint && !req.Headers.Accept.Any(x=>x.MediaType=="text/html"),"panel request URL");
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK) {Content=new StringContent(link)};
                }));
                Assert(demo.Servers.Count==1 && demo.Source!.Url==endpoint,"Happ wrapper and IP URL");
            }
        }
        var remna=JsonSerializer.Serialize(new[]{new {remarks="🇫🇷 Paris",outbounds=new object[]{
            new {protocol="vless",tag="proxy",settings=new {address="paris.example",port=443,id=user},
                streamSettings=new { network="raw",security="tls",tlsSettings=new {serverName="paris.example"}}},
            new {protocol="freedom",tag="direct"},new {protocol="blackhole",tag="block"}
        }}});
        Assert(VpnImport.Parse(remna).Servers.Single().Name=="🇫🇷 Paris","flat JSON outbound and routing helpers");
        string sing=JsonSerializer.Serialize(new {outbounds=new object[]{
            new {type="selector",tag="all",outbounds=new[]{"one"}},
            new {type="vless",tag="one",server="eu.example",server_port=443,uuid=user,tls=new {enabled=true,server_name="eu.example"}},
            new {type="direct",tag="direct"}
        }});
        Assert(VpnImport.Parse(sing).Servers.Single().Options["security"]=="tls","sing-box list");
        var nested=new Uri("https://source.example:2096/api/sub/"+token+"?private=1");
        var visits=new List<Uri>();
        var icon=await VpnFavicon.Fetch(nested,new SubscriptionFixture(req=>{
            visits.Add(req.RequestUri!);
            Assert(req.Headers.Referrer==null && req.RequestUri!.Host=="source.example" && req.RequestUri.Port==2096 &&
                !req.RequestUri.AbsoluteUri.Contains(token) && req.RequestUri.Query=="","icon privacy");
            return req.RequestUri!.AbsolutePath switch {
                "/"=>new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
                    Content=new StringContent("<link rel='icon' href='https://third.example/icon.ico'><link href='/assets/t.svg' rel='shortcut icon'>")},
                "/assets/t.svg"=>new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("<svg xmlns='http://www.w3.org/2000/svg'><path d='M1 1'/></svg>")},
                _=>new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            };
        }));
        Assert(icon?.StartsWith("data:image/svg+xml;base64,")==true && visits.Count==3,"custom same-site favicon");
        var badIcon=await VpnFavicon.Fetch(nested,new SubscriptionFixture(_=>new HttpResponseMessage(System.Net.HttpStatusCode.OK){
            Content=new StringContent("<svg><script>alert()</script></svg>")}));
        Assert(badIcon==null,"ignore active SVG");
        var subFolder=Path.Combine(fixture,"schedule");
        var scheduled=new VpnStore(subFolder);
        var dueSource=JsonSerializer.Deserialize<VpnSource>(JsonSerializer.Serialize(new{Url=url,Updated=DateTimeOffset.UtcNow,Name="Home",Interval=24,Suggested=6}))!;
        Assert(!JsonSerializer.Serialize(dueSource.Public()).Contains("interval",StringComparison.OrdinalIgnoreCase),"old interval ignored");
        var initial=VpnImport.Parse(link,dueSource);
        var stateForTest=new VpnSettings();
        stateForTest.Merge(initial,initial.Servers[0].Id);
        stateForTest.Servers[0].Favorite=true;
        var activeId=stateForTest.Selected;
        scheduled.Save(stateForTest);
        var responseBody=link+"\n"+sg;
        int downloads=0;
        var updater=new VpnController(subFolder) {
            SubscriptionTransport=()=>new SubscriptionFixture(req=>{
                if (req.RequestUri!.AbsoluteUri!=url) return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
                downloads++;
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(responseBody)};
            })
        };
        int published=0;
        await updater.RefreshAtStartup(()=>true,()=>true,()=>published++);
        Assert(downloads==1 && published==1 && scheduled.Load().Servers.Count==2,"startup refreshes recent subscription");
        Assert(scheduled.Load().Servers.Single(x=>x.Id==activeId).Favorite,"startup keeps favorite");
        await updater.RefreshAtStartup(()=>true,()=>true,()=>published++);
        Assert(downloads==1 && published==1,"only once per app start");
        responseBody=sg;
        var restart=new VpnController(subFolder){SubscriptionTransport=updater.SubscriptionTransport};
        await restart.RefreshAtStartup(()=>true,()=>true,()=>published++);
        Assert(downloads==2 && scheduled.Load().Servers.Count==2,"protect partial startup update");
        async Task<JsonElement> Run(object action)=>JsonSerializer.SerializeToElement(await restart.Execute(JsonSerializer.SerializeToElement(action)));
        await Run(new {op="refresh",key=dueSource.Id});
        try { await Run(new {op="save",key=""});throw new Exception("unconfirmed loss"); }
        catch(InvalidDataException) {Assert(scheduled.Load().Selected==activeId && scheduled.Load().Servers.Count==2,"manual refresh needs loss confirmation");}
        await Run(new {op="discard"});

        // Ссылка панели осталась той же, а в ответе другой пользователь и тот же узел.
        responseBody=link.Replace(user,Guid.NewGuid().ToString());
        var add=await Run(new {op="preview",input=url});
        string otherId=add.GetProperty("preview").GetProperty("source").GetProperty("id").GetString()!;
        Assert(otherId!=dueSource.Id,"same URL, different credentials use a new profile");
        await Run(new {op="save",key="",name="Second"});
        var two=scheduled.Load();
        Assert(two.Sources.Count==2 && two.Servers.Count==3 && two.Selected==activeId &&
            two.Servers.Single(x=>x.Id==activeId).Favorite,"adding a profile preserves old servers and selection");
        try { await Run(new {op="preview",input=url});throw new Exception("duplicate import accepted"); }
        catch(InvalidDataException ex){Assert(ex.Message.Contains("уже добавлена"),"exact duplicate, no confusing loss prompt");}
        var secondRefresh=await Run(new {op="refresh",key=otherId});
        Assert(secondRefresh.GetProperty("preview").GetProperty("source").GetProperty("id").GetString()==otherId,"refresh targets exact source by ID");
        await Run(new {op="save",key=""});
        Assert(scheduled.Load().Servers.Count==3 && scheduled.Load().Selected==activeId,"manual refresh keeps first profile");
        var third=new VpnController(subFolder){SubscriptionTransport=updater.SubscriptionTransport};
        int countBefore=downloads;
        await third.RefreshAtStartup(()=>true,()=>true,()=>published++);
        var all=scheduled.Load();
        Assert(downloads==countBefore+2 && all.Sources.Count==2 && all.Servers.Count==3 &&
            all.Sources.Single(x=>x.Id==otherId).Name=="Second" && all.Servers.Single(x=>x.Id==activeId).Favorite,
            "each saved profile checked at next startup, no cross-profile deletion");
        var independent=new VpnSource {Url="https://test.example/another",Name="Third",Updated=DateTimeOffset.UtcNow};
        var extra=VpnImport.Parse(link,independent);
        all.Merge(extra,"");
        scheduled.Save(all);
        var offline=new VpnController(subFolder) {
            SubscriptionTransport=()=>new SubscriptionFixture(req=>req.RequestUri!.AbsoluteUri==independent.Url
                ?new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(link+"\n"+sg)}
                :new HttpResponseMessage(System.Net.HttpStatusCode.NotFound))
        };
        await offline.RefreshAtStartup(()=>true,()=>true,()=>{});
        var after=scheduled.Load();
        Assert(after.Servers.Count==5 && after.Servers.Count(x=>x.Source==independent.Id)==2 && after.Selected==activeId,
            "failure of earlier subscriptions does not stop remaining startup refresh");
    }
    {
        var path=Path.Combine(fixture,"panel-pair");
        var data=new VpnStore(path);
        string a="https://sub.example:2096/folder/"+Guid.NewGuid().ToString("N");
        string b="https://sub.example:2096/folder/"+Guid.NewGuid().ToString("N");
        var users=new[]{Guid.NewGuid(),Guid.NewGuid()};
        string sid="12ab";
        string Sample(int n)=>$"vless://{users[n]}@service.example:443?security=reality&type=tcp&fp=firefox&pbk=example&sni=service.example&sid={sid}#profile-{n}";
        HttpMessageHandler Fetch()=>new SubscriptionFixture(req=>{
            string address=req.RequestUri!.AbsoluteUri;
            if (address!=a && address!=b) return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            var contents=address==a?Sample(0)+"\ntg://proxy?server=t.example&port=443&secret="+token:Sample(1);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(Convert.ToBase64String(Encoding.UTF8.GetBytes(contents))) };
        });
        var panels=new VpnController(path){SubscriptionTransport=Fetch};
        var pair=JsonSerializer.SerializeToElement(await panels.Execute(JsonSerializer.SerializeToElement(new {op="preview",input=a+"\r\n\r\n"+b})));
        var first=pair.GetProperty("preview");
        var second=pair.GetProperty("more")[0];
        Assert(first.GetProperty("skipped").GetInt32()==1 && first.GetProperty("errors")[0].GetString()!.Contains("MTProto") &&
            second.GetProperty("skipped").GetInt32()==0 && !pair.GetRawText().Contains(token),"mixed panel reply excludes Telegram without disclosing keys");
        var labels=new[]{first,second}.Select(it=>it.GetProperty("source")).ToDictionary(x=>x.GetProperty("id").GetString()!,x=>x.GetProperty("name").GetString()!);
        Assert(labels.Values.Distinct().Count()==2 && labels.Values.All(x=>x.StartsWith("sub.example:2096")),"different fallback names");
        var chosen=second.GetProperty("servers")[0].GetProperty("id").GetString();
        await panels.Execute(JsonSerializer.SerializeToElement(new {op="save",key=chosen,names=labels}));
        var before=data.Load();
        Assert(before.Sources.Count==2 && before.Servers.Count==2 && before.Selected==chosen && before.Servers.Select(x=>x.User).Distinct().Count()==2,"save both accounts in one import");
        before.Servers[0].Favorite=true;
        before.Servers[0].Override=4443;
        data.Save(before);
        sid="ef45";
        var reopened=new VpnController(path){SubscriptionTransport=Fetch};
        await reopened.RefreshAtStartup(()=>true,()=>true,()=>{});
        var updated=data.Load();
        Assert(updated.Servers.Count==2 && updated.Servers.All(x=>x.Options["sid"]==sid && before.Servers.Any(y=>y.Id==x.Id && y.Source==x.Source && y.User==x.User)) &&
            updated.Selected==chosen && updated.Servers.Any(x=>x.Favorite && x.Override==4443),"rotating sid preserves both account IDs and applies new values");
        Assert(updated.Sources.Select(x=>x.DisplayName).SequenceEqual(labels.Values),"fallbacks survive refresh");
        var change=VpnImport.Parse(Sample(0).Replace("pbk=example","pbk=changed"),updated.Sources[0]);
        updated.Match(change);
        Assert(!updated.Servers.Any(x=>x.Id==change.Servers[0].Id),"public key change remains a real replacement");
        var weird=VpnImport.Parse(Sample(0)+"\nunknown://unsupported");
        Assert(weird.HasImportErrors,"don't ignore unknown or corrupt records");
        var split=VpnImport.SplitInput(link+"\n"+sg);
        Assert(split.Length==1 && VpnImport.Parse(split[0]).Servers.Count==2,"ordinary multi-server input preserved");
        try { await reopened.Execute(JsonSerializer.SerializeToElement(new{op="preview",input=a+"\n"+b}));throw new Exception("duplicate links accepted"); }
        catch(InvalidDataException ex){ Assert(ex.Message.Contains("уже добавлена"),"existing pair recognized"); }
    }
    var sourceA=new VpnSource { Name="A",Url="https://a.example/"+Guid.NewGuid() };
    var sourceB=new VpnSource { Name="B",Url="https://b.example/"+Guid.NewGuid() };
    var batch=VpnImport.Parse(link+"\n"+link+"\nother://invalid",sourceA);
    Assert(batch.Servers.Count==1 && batch.Errors.Count==1 && batch.Duplicates==1,"mixed VLESS");
    Assert(batch.Servers[0].Options["path"]=="/a","decoded path");
    var encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes(link+"\n"+link.Replace(":443",":8443")));
    Assert(VpnImport.Parse(encoded).Servers.Count==2,"base64 list");
    Assert(!JsonSerializer.Serialize(batch.Preview()).Contains(user),"preview redaction");
    Reject(()=>VpnImport.Parse(link.Replace("security=tls","allowInsecure=1")),"unsupported security");
    Reject(()=>VpnImport.Parse(link.Replace("type=ws","type=unknown")),"unknown network");
    Reject(()=>VpnImport.Parse(link.Replace(":443",":65536")),"bad VLESS port");
    Reject(()=>VpnImport.Parse(new string('x',1048577)),"oversize");
    Reject(()=>VpnImport.Parse("https://a.example/"+user),"not a profile list");

    var vpn=new VpnSettings();
    vpn.Merge(batch,"");
    var primary=vpn.Selected;
    vpn.Servers[0].Override=8443;
    vpn.Servers[0].Favorite=true;
    vpn.Merge(VpnImport.Parse(link,sourceB),"");
    var backup=vpn.Servers[1].Id;
    batch=VpnImport.Parse(link.Replace("Paris","France"),sourceA);
    vpn.Match(batch);
    vpn.Merge(batch,"");
    Assert(vpn.Servers.Count==2 && primary!=backup && primary==vpn.Selected,"sources stay separate");
    Assert(vpn.Servers.Single(x=>x.Id==primary) is {Favorite:true,Override:8443,Name:"France"},"refresh preferences");
    var password=Guid.NewGuid().ToString();
    var proxy=new BrowserProxy(Environment.ProcessPath!,"https","proxy.example","443","account",password,"","",[".example.com"]).Validate(vpn,false);
    vpn.LegacyProxies=[proxy with { domains=["example.com","*.example.com","EXAMPLE.COM","*.www.example.com","WWW.EXAMPLE.COM"] }];
    Assert(proxy.domains.Single()=="*.example.com","leading dot wildcard");
    Assert(proxy.Applies("test.example.com") && proxy.Applies("example.com") && !proxy.Applies("notexample.com"),"proxy domain boundaries");
    Reject(()=>(proxy with { host="other.example" }).Validate(vpn,true),"do not transfer credentials");
    Reject(()=>(proxy with { type="vless",primary=primary,backup=primary }).Validate(vpn,false),"identical proxy reserve");
    var store=new VpnStore(fixture);
    store.Save(vpn);
    var file=File.ReadAllBytes(Path.Combine(fixture,"vpn","settings.bin"));
    Assert(!Encoding.UTF8.GetString(file).Contains(user),"protected file");
    Assert(store.Load().Servers[0].User==user,"DPAPI roundtrip");
    var migrated=store.Load();
    Assert(migrated.ProxyLibrary.Count==1 && migrated.Assignments.Count==1 && migrated.LegacyProxies==null && migrated.Proxies.Single().password==password,"migrate browser proxy");
    Assert(migrated.Assignments.Single().domains.SequenceEqual(["*.example.com"]),"old exact host and wildcard coalesce");
    var autoMask=proxy.WithDomains(["https://shop.example.com/catalog?a=1","SHOP.EXAMPLE.COM.","*.shop.example.com"]);
    Assert(autoMask.domains.SequenceEqual(["*.shop.example.com"]),"URL, hostname and mask coalesce");
    Assert(autoMask.Applies("shop.example.com") && autoMask.Applies("a.b.shop.example.com") &&
        !autoMask.Applies("example.com") && !autoMask.Applies("mail.example.com") &&
        !autoMask.Applies("badshop.example.com") && !autoMask.Applies("shop.example.com.invalid"),"no implicit parent or adjacent host");
    Assert(autoMask.PacDomains().SequenceEqual(["shop.example.com","*.shop.example.com"]),"both forms supplied to installed extension");
    Assert(BrowserProxy.Matcher(autoMask.domains[0])=="domain:shop.example.com","Xray matches the same host and children");
    Reject(()=>proxy.WithDomains(["*.com"]),"single-label wildcard rejected");
    var wild=proxy.WithDomains(["*.T.me","*.t.me","пример.рф"]);
    Assert(wild.domains.Length==2 && wild.Applies("a.t.me") && wild.Applies("abc.d.t.me"),"wildcard subdomains");
    Assert(wild.Applies("t.me") && !wild.Applies("bad-t.me") && !wild.Applies("t.me.test"),"wildcard boundaries");
    Assert(wild.Applies("ПРИМЕР.РФ") && wild.password==password && wild.username=="account","credentials survive scope change");
    Reject(()=>proxy.WithDomains(["*.*.example"]),"invalid wildcard");
    Assert(!proxy.WithDomains([]).Applies("t.me"),"empty domain selection");
    var website=proxy.WithDomains(["https://www.wowhead.com/path?a=b","*.WWW.WOWHEAD.COM","wowhead.com","www.wowhead.com."]);
    Assert(website.domains.Single()=="*.wowhead.com","www URL normalization and deduplication");
    Assert(website.Applies("wowhead.com") && website.Applies("www.wowhead.com") && website.Applies("cdn.wowhead.com") &&
        !website.Applies("otherwowhead.com"),"base and sibling subdomains");
    Assert(website.PacDomains().SequenceEqual(["wowhead.com","*.wowhead.com"]) && BrowserProxy.Matcher("*.www.wowhead.com")=="domain:wowhead.com","browser and Xray www normalization");
    Assert(proxy.WithDomains(["www.shop.example.com","web.example.com","www2.example.com","blog.www.example.com","www.com"]).domains
        .SequenceEqual(["*.shop.example.com","*.web.example.com","*.www2.example.com","*.blog.www.example.com","*.www.com"]),"only leading www and never a single label");
    Assert(proxy.WithDomains(["https://WWW.ПРИМЕР.РФ/"]).domains.Single()=="*.xn--e1afmkfd.xn--p1ai","international www prefix");
    var ctl=new VpnController(fixture);
    await ctl.Execute(JsonSerializer.SerializeToElement(new { op="domains", key=proxy.path, domains=new[]{"https://t.me/path","t.me","*.t.me"} }));
    var saved=store.Load().Proxies.Single();
    Assert(saved.domains.SequenceEqual(["*.t.me"]),"controller normalizes before saving");
    Assert(saved.password==password && saved.username==proxy.username && saved.Applies("www.t.me") && saved.Applies("t.me"),"domains persist without auth reset");
    await ctl.Execute(JsonSerializer.SerializeToElement(new { op="domains", key=proxy.path, only=false, domains=Array.Empty<string>() }));
    Assert(!store.Load().Proxies.Single().Applies("other.example"),"legacy all-sites option cannot enable proxy");
    string view=JsonSerializer.Serialize(new VpnController(fixture).View());
    Assert(!view.Contains(password) && store.Load().Proxies.Single().password==password,"protected proxy credentials");
    Assert(!view.Contains(user) && !view.Contains(sourceA.Url) && !view.Contains("loop.example"),"redacted WebView");
    Assert(migrated.ProxyLibrary.Single().Id==saved.Id,"migration stable identifier");
    async Task Op(object data)=>await ctl.Execute(JsonSerializer.SerializeToElement(data));
    await Op(new {op="profile",key="",keepAuth=false,label="Work",profile=proxy with { path="",domains=[] }});
    var stored=store.Load();
    Assert(stored.ProxyLibrary.Count==2 && stored.Assignments.Count==1,"store unassigned proxy");
    string libraryId=stored.ProxyLibrary.Last().Id;
    var paths=new[]{"chrome.exe","msedge.exe"}.Select(x=>Path.Combine(fixture,x)).ToArray();
    foreach (var path in paths)
    {
        File.WriteAllBytes(path,[]);
        await Op(new {op="assign",key=path,profileId=libraryId});
    }
    await Op(new {op="domains",key=paths[0],domains=new[]{"a.example"}});
    var assigned=store.Load().Proxies.Where(p=>p.Id==libraryId).ToArray();
    Assert(assigned.Length==2 && assigned[0].Applies("a.example") && !assigned[1].Applies("a.example"),"independent domains");
    await Op(new {op="profile",key=libraryId,keepAuth=true,label="New",profile=proxy with { path="",username="",password="",domains=[] }});
    Assert(store.Load().Proxies.Count(x=>x.Label=="New" && x.password==password)==2,"shared profile keeps password");
    try { await Op(new {op="deleteProxy",key=libraryId});throw new Exception("deleted assigned profile"); }
    catch (InvalidDataException) { Assert(true,"protect assigned profile"); }
    await Op(new {op="assign",key=paths[0],profileId=saved.Id});
    Assert(store.Load().Proxies.Single(x=>x.path==paths[0]).Applies("a.example"),"reassign keeps domains");
    await Op(new {op="forget",key=paths[1]});
    Assert(store.Load().ProxyLibrary.Count==2,"unlink keeps library");
    await Op(new {op="deleteProxy",key=libraryId});
    Assert(store.Load().ProxyLibrary.Count==1,"delete unassigned");
    string Route(string domain,string exe="",int port=443,string protocol="tcp")=>VpnRule.ResolveSelected(vpn,domain,exe,protocol,port).route;
    Assert(Route("a.ru")=="ordinary","blank selected mode");
    vpn.Mode="foreign";
    string app=@"C:\Test\test.exe";
    var program=new VpnRule("","app",app,false,"both","","vpn",primary,backup,true).Normalize(vpn);
    vpn.Rules.Add(program);
    Assert(!VpnRule.Ordered(vpn).Any() && Route("test.ru",app)=="vpn","preview individual rules independently");
    var foreignConfig=JsonSerializer.Serialize(VpnXray.Configuration(vpn,[],new HashSet<string>(),false));
    Assert(foreignConfig.Contains("geoip:ru") && foreignConfig.Contains("geosite:category-ru") && foreignConfig.Contains("IPOnDemand") && !foreignConfig.Contains("ruleTag"),"foreign ignores individual rules");
    vpn.Mode="selected";
    Assert(VpnRule.Ordered(vpn).Single()==program,"individual rules restored");
    var site=new VpnRule("","site","https://Site.example/a?b=c",true,"both","","direct","","",true).Normalize(vpn);
    vpn.Rules.Add(site);
    Assert(Route("cdn.site.example",app)=="direct" && site.target=="site.example","site before app");
    var custom=(site with { id="",protocol="tcp",ports="443, 8000-8090",route="zapret" }).Normalize(vpn);
    vpn.Rules.Add(custom);
    Assert(Route("site.example",app)=="zapret" && Route("site.example",app,8001)=="zapret","port specificity");
    Assert(Route("site.example",app,443,"udp")=="direct","TCP only");
    Reject(()=>(custom with { id="",ports="8090-9000" }).Normalize(vpn),"conflicting ranges");
    Assert((custom with { id="",protocol="udp" }).Normalize(vpn).ports=="443,8000-8090","other protocol");
    Reject(()=>(program with { backup=primary }).Normalize(vpn),"same backup");
    Reject(()=>VpnRule.Port("0"),"zero port");
    Reject(()=>VpnRule.Port("65536"),"oversize port");
    Assert(VpnRule.Ranges("1,65535").Length==2,"edge ports");
    Reject(()=>VpnRule.Ranges("80,80"),"duplicate port");
    Reject(()=>VpnRule.Ranges("90-80"),"reversed range");
    Reject(()=>VpnRule.Ranges("80-90,90-100"),"overlap");
    using var busyPort=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
    busyPort.Start();
    Reject(()=>VpnRule.CheckLocal(((System.Net.IPEndPoint)busyPort.LocalEndpoint).Port,null),"occupied port");
    Reject(()=>VpnXray.Configuration(vpn,[],new HashSet<string>(),true),"unverified direct route");
    Reject(()=>VpnXray.Configuration(vpn,[],new HashSet<string>{primary,backup},false),"no fallback");
    try { await Op(new {op="zones",zones="com"});throw new Exception("accepted manual zone override"); }
    catch (InvalidDataException) { Assert(true,"foreign mode has fixed routing"); }
    var legacyMode=JsonSerializer.Deserialize<VpnSettings>("{\"Mode\":\"all\"}")!;
    Assert(legacyMode.Mode=="selected" && VpnRule.ResolveSelected(legacyMode,"test.example","","tcp",443).route=="ordinary","legacy mode uses explicit rules");
    try { await Op(new {op="mode",key="all"});throw new Exception("accepted obsolete mode"); }
    catch (InvalidDataException) { Assert(true,"reject obsolete mode"); }
    batch=VpnImport.Parse(link.Replace(":443",":9999"),sourceA);
    vpn.Match(batch); vpn.Merge(batch,"");
    Assert(vpn.Selected==primary && vpn.Servers.All(x=>x.Id!=primary),"do not silently replace missing selection");
}

File.Delete(p.PathOf(Project.Automatic));
p.Write("bin/winws2.exe","placeholder");
p.Write("bin/WinDivert64.sys","placeholder");
p.Write("bin/test.bin","payload");
p.Write("lists/list-exclude-user.txt","preserve.local");
p.Write(Project.IPSet,"10.0.0.0/8\r\n");
Assert(p.Version=="2.0.0", "version");
Project.ValidateIps(p.Read(Project.Backup));
Reject(()=>Project.ValidateIps("<html>error</html>"),"invalid IPSet");
Assert(Project.ParseRelease("2.0.0d",JsonSerializer.SerializeToUtf8Bytes(new {tag_name="2.0.0c", draft=false,prerelease=false}))==null, "lettered tags");
Assert(p.Strategies.Length==24 && p.Strategies[2]=="general (ALT2)", "strategy sort");
foreach (var strategy in p.Strategies)
{
    string change=p.Adapter("switch",strategy);
    var portion=change[change.IndexOf(":: Parsing args")..change.IndexOf(":: CHECK UPDATES")];
    Assert(portion.Contains("sc config zapret binPath=") && !portion.Contains("sc delete") && change.Contains("selectedFile="+strategy+".bat"),"switch without reinstall");
    string script=p.Adapter("install",strategy);
    Assert(script.Contains($"set \"selectedFile={strategy}.bat\"") && !script.Contains("set /p \"choice=Select option"),"one-shot adapter");
}
Reject(()=>p.Adapter("install","../outside"),"unknown strategy");
Reject(()=>p.Adapter("switch","../outside"),"unknown switch strategy");
string applied="A";
await Project.ApplyStrategy("B",name=>{ applied=name;return Task.CompletedTask; },()=>throw new Exception());
Assert(applied=="B","switch success");
try
{
    await Project.ApplyStrategy("C",name=>{ applied=name;throw new IOException(); },()=>{applied="B";return Task.CompletedTask;});
    throw new Exception("switch failure ignored");
}
catch(InvalidOperationException ex) { Assert(applied=="B" && ex.InnerException is IOException,"rollback"); }
Assert(p.OwnDriver(@"\??\"+p.PathOf("bin/WinDivert64.sys")), "own WinDivert NT path");
Assert(p.OwnDriver(p.PathOf("bin/WinDivert64.sys")), "own WinDivert path");
Assert(!p.OwnDriver(null) && !p.OwnDriver("WinDivert64.sys"), "unconfirmed driver");
Assert(!p.OwnDriver(p.PathOf("other/WinDivert64.sys")), "foreign driver");
Assert(p.Adapter("remove","").Contains("goto service_remove"), "remove");
Assert(p.Adapter("diagnostics","").Contains("goto service_diagnostics"), "diagnostics");
foreach (string input in new[]{"","0","65536","4-3","01","1&2","1,,2","1,","0-45","-80","1-2-3"})
    Reject(()=>Project.Ports(input),input);
p.SetGame("all","80, 443","1024-65535");
Assert(p.GameSettings()==("all","80,443","1024-65535"), "ports");
p.SetYoutube("ws-disorder2");
Reject(()=>p.SetYoutube("bad"), "unsupported YouTube mode");
p.SetIp("none"); Assert(Project.IpMode(p.Read(Project.IPSet))=="none","none");
p.SetIp("any"); Assert(p.Read(Project.IPSet)=="","any");
p.SetIp("loaded"); Assert(p.Read(Project.IPSet)=="10.0.0.0/8\r\n","restore");
p.SetFake("GAME","test.bin");
Reject(()=>p.SetFake("OUT","test.bin"), "unsupported target");
Assert(p.Read("bin/ACTIVE_GAME_UDP.bin")=="payload","active file");
Console.WriteLine(JsonSerializer.Serialize(p.Snapshot()).Split("strategies")[0]);

static byte[] Archive(string extra)
{
    using var memory = new MemoryStream();
    using(var zip = new ZipArchive(memory,ZipArchiveMode.Create,true))
    {
        foreach(var file in new[]{"general.bat","service.bat","bin/WinDivert64.sys","bin/winws2.exe","lua/test.lua",Project.Game,Project.Youtube,Project.Automatic,Project.IPSet,"lists/list-exclude-user.txt","bin/ACTIVE_GAME_UDP.bin",extra})
        {
            using var target=zip.CreateEntry("zapret-discord-youtube-2.1.0/"+file).Open();
            target.Write(Encoding.UTF8.GetBytes(file=="service.bat"?"set \"LOCAL_VERSION=2.1.0\"":"updated"));
        }
    }
    return memory.ToArray();
}
static Release Package(byte[] zip)=>new("2.1.0","",Convert.ToHexString(SHA256.HashData(zip)),zip.Length);
var bad=Archive("../outside.bat");
Reject(()=>p.Apply(Package(bad),bad),"path validation");
var good=Archive("utils/test.txt");
Reject(()=>p.Apply(Package(good) with {Digest="00"},good),"hash validation");
Directory.CreateDirectory(p.PathOf("utils/test.txt"));
try { p.Apply(Package(good),good); throw new Exception("rollback missing"); }
catch (Exception e) when(e is IOException or UnauthorizedAccessException){}
Assert(p.Read("bin/winws2.exe")=="placeholder" && p.Version=="2.0.0" && !File.Exists(p.PathOf("lua/test.lua")),"rollback");
var chunks = new List<int>();
var streamData = new byte[100000];
using(var download=new MemoryStream(streamData))
    Assert((await Project.ReadLimited(download,streamData.Length,new InlineProgress(chunks.Add),default)).SequenceEqual(streamData)
        && chunks.SequenceEqual(new[]{32,65,98,100}),"Flowseal progress tracks bytes");
try {await Project.ReadLimited(new MemoryStream(streamData),99999,null,default);throw new Exception("Oversized input");}
catch(InvalidDataException){assertions++;}
// Имитируем ответы GitHub локально, в том числе разрыв и сервер без поддержки Range.
var payload = new byte[13*1024*1024+53];
new Random(73).NextBytes(payload);
string digest = Convert.ToHexString(SHA256.HashData(payload));
string cacheDirectory = p.PathOf("updates/test");
string part = Path.Combine(cacheDirectory,digest+".part");
var server = new MockAssets(payload);
using var http = new HttpClient(server);
var percents = new List<int>();
async Task Transfer()
{
    percents.Clear();
    using var output = new MemoryStream();
    await ReleaseTransfer.Copy(http,"https://example.test/asset",cacheDirectory,digest,payload.Length,output,percents.Add,default);
    Assert(output.ToArray().AsSpan().SequenceEqual(payload),"complete download with expected bytes");
    Assert(percents[^1]==100 && percents.SequenceEqual(percents.Distinct().Order()),"monotonic progress");
}
server.Interrupt = true;
try { await Transfer(); throw new Exception("interruption expected"); }
catch (HttpRequestException) { Assert(new FileInfo(part).Length == 4194304,"saved first block after interruption"); }
server.Interrupt = false;
server.Starts.Clear();
await Transfer();
Assert(server.Starts.Min()==4194304 && server.Starts.Count==3 && server.Peak>=2,"resume missing ranges concurrently");
server.Starts.Clear();
await Transfer();
Assert(server.Starts.IsEmpty,"no transfer for cached release");
using (var badCache = File.OpenWrite(part)) badCache.WriteByte((byte)(payload[0]^1));
try { await Transfer(); throw new Exception("invalid cache accepted"); }
catch (InvalidDataException) { Assert(new FileInfo(part).Length==0,"reject corrupted cache"); }
server.Full = true;
File.WriteAllBytes(part,payload[..200]);
await Transfer();
Assert(server.Starts.Count==1 && server.Starts.First()==200,"use full response if server ignores Range");
File.WriteAllBytes(part,payload[..500]);
server.Full = false;
server.InvalidRange = true;
try { await Transfer(); throw new Exception("wrong Content-Range accepted"); }
catch (InvalidDataException) { Assert(new FileInfo(part).Length==500,"preserve prefix on invalid range"); }
ReleaseTransfer.Remove(part);
Assert(!File.Exists(part),"cache cleanup");

var ok=Archive("utils/test2.txt");
p.Apply(Package(ok),ok);
var unchanged = p.PathOf("lua/test.lua");
var stamp = new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc);
File.SetLastWriteTimeUtc(unchanged,stamp);
p.Apply(Package(ok),ok);
Assert(File.GetLastWriteTimeUtc(unchanged)==stamp,"do not replace unchanged Flowseal files");
Assert(p.Version=="2.1.0" && p.Read("bin/winws2.exe")=="updated","update");
Assert(!p.Auto && p.GameSettings().mode=="all" && p.Read(Project.Youtube).Contains("ws-disorder2") && p.Read("bin/ACTIVE_GAME_UDP.bin")=="payload" && p.Read("lists/list-exclude-user.txt")=="preserve.local" && p.Read(Project.IPSet).StartsWith("10."),"preserve");
foreach (var (tag,draft,prerelease) in new[]{("2.0.0",false,false),("1.99.3",false,false),("2.1.0",true,false),("2.1.0",false,true)})
    Assert(Project.ParseRelease("2.0.0",JsonSerializer.SerializeToUtf8Bytes(new {tag_name=tag,draft,prerelease}))==null,"skip");

var profile = new Project(Path.Combine(fixture,"profile"));
profile.Prepare();
Assert(profile.Auto && profile.Version=="2.0.0","fresh offline deployment");
profile.SetGame("tcp","443","123");
profile.Prepare();
Assert(profile.GameSettings().tcp=="443","profile preserved");
var id = Guid.NewGuid().ToString("N");
var scriptText = profile.TestAdapter("standard",["general","general (ALT2)"],id);
File.WriteAllText(Path.Combine(fixture,"adapter.ps1"),scriptText);
Assert(scriptText.Contains("service-ui-"+id+".bat") && scriptText.Contains("$testType = 'standard'") && !scriptText.Contains("WindowStyle Minimized"),"test adapter");
Assert(profile.TestAdapter("dpi", ["general"],id).Contains("$testType = 'dpi'"),"DPI");
Reject(()=>profile.TestAdapter("other", ["general"],id),"bad mode");
Reject(()=>profile.TestAdapter("standard",["../foo"],id),"unsafe selection");
string diag = profile.DiagnosticAdapter(false,false);
Assert(diag.Contains("set \"CHOICE=N\"") && !diag.Contains("set /p \"CHOICE=Do you want"),"diagnostics prompts");
var names = profile.Strategies.Take(8).ToArray();
string targets = "A = \"https://example.test\"\r\nB = \"PING:127.0.0.1\"\r\n";
profile.Write("utils/targets.txt",targets);
var sample = "=== ZAPRET TEST REPORT ===\nZapret     : 2.0.0\nStarted    : 2026-01-01 12:00:00 +03:00\nTest type  : standard\nIPSet      : none\nTargets    : 2 per config\n";
for (int i=0;i<names.Length;i++)
    sample+=$"Config: {names[i]}.bat (Type: standard)\n  A : HTTP:OK    TLS1.2:OK    TLS1.3:OK   | Ping: {20-i} ms\n  B :             | Ping: {26-i} ms\n";
sample+="=== ANALYTICS ===\n";
for (int i=0;i<names.Length;i++)
    sample+=$"{names[i]}.bat   : HTTP OK:  3, ERR:  {(i==7?1:0)}, UNSUP:  0, Ping OK:  2, Fail:   0\n";
sample+="Best strategy: general.bat\n";
var ranked=Project.Rank(sample,names,targets);
Assert(ranked.Length==5 && ranked[0].name==names[6] && ranked[0].ping==17,"top five with no failures");
var limited = sample.Replace("TLS1.3:OK","TLS1.3:UNSUP").Replace("HTTP OK:  3","HTTP OK:  2").Replace("UNSUP:  0","UNSUP:  1");
var available = Project.Rank(limited,names,targets);
Assert(available.Length==5 && available[0].name==names[6] && available[0].ping==17 && available[0].unsupported==1 && available[0].ok==2,"rank supported checks by ping");
var tlsOnly = limited.Replace("HTTP:OK","HTTP:UNSUP").Replace("HTTP OK:  2","HTTP OK:  1").Replace("UNSUP:  1","UNSUP:  2");
Assert(Project.Rank(tlsOnly,names,targets).Length==5,"one successful web check per target");
var mixed = limited.Replace($"{names[0]}.bat (Type: standard)\n  A : HTTP:OK    TLS1.2:OK    TLS1.3:UNSUP",
                            $"{names[0]}.bat (Type: standard)\n  A : HTTP:OK    TLS1.2:OK    TLS1.3:OK")
                   .Replace($"{names[0]}.bat   : HTTP OK:  2, ERR:  0, UNSUP:  1",$"{names[0]}.bat   : HTTP OK:  3, ERR:  0, UNSUP:  0");
Assert(Project.Rank(mixed,names,targets) is [{unsupported:0}],"prefer complete checks over partial results");
foreach (var invalid in new[] {
    tlsOnly.Replace("TLS1.2:OK","TLS1.2:UNSUP").Replace("HTTP OK:  1","HTTP OK:  0").Replace("UNSUP:  2","UNSUP:  3"),
    limited.Replace("TLS1.2:OK","TLS1.2:ERROR"),limited.Replace("HTTP:OK","HTTP:ERROR"),
    limited.Replace("Ping: ","Ping: ERROR "),limited.Replace("Fail:   0","Fail:   1"),
    limited.Replace("HTTP OK:  2","HTTP OK:  1").Replace("UNSUP:  1","UNSUP:  2")
}) Assert(Project.Rank(invalid,names,targets).Length==0,"reject failed or inconsistent checks with UNSUP");
Assert(Project.Rank(sample.Replace(" ms"," missing"),names,targets).Length==0,"missing pings");
foreach (string invalid in new[] {
    sample.Replace("B :","A :"),sample.Replace("B :","C :"),sample.Replace("TLS1.2:OK","TLS1.2:UNSUP"),
    sample.Replace("TLS1.3:OK","TLS1.3:SSL"),sample.Replace("HTTP:OK","HTTP:ERROR"),
    sample.Replace("TLS1.2:OK",""),sample.Replace("UNSUP:  0","UNSUP:  1"),
    sample.Replace("Ping: ","Ping: Timeout "),sample.Replace("Ping: ","Ping: ERROR "),
    System.Text.RegularExpressions.Regex.Replace(sample,@"(?m)^  B .*$","")
}) Assert(Project.Rank(invalid,names,targets).Length==0,"reject incomplete or unsuccessful targets");
string defaults = "    Add-OrSet $rawTargets \"First Target\" \"https://example.test\"\n    Add-OrSet $rawTargets \"DNS 1.1.1.1\" \"PING:1.1.1.1\"";
Assert(Project.Rank(sample.Replace("  A :","  First Target :").Replace("  B :","  DNS 1.1.1.1 :"),names,"",defaults).Length==5,"script defaults");
Assert(Project.Rank(sample,names[..2],targets).Length==2,"no padding");
Assert(Project.Rank(sample,[],targets).Length==0,"no available strategies");
Assert(Project.Rank(sample,names,targets+"C = \"PING:127.0.0.2\"").Length==0,"target count changed");
for (int i=0;i<30;i++) profile.Write($"{Project.Results}/test_results_{new DateTime(2026,1,1).AddSeconds(i):yyyy-MM-dd_HH-mm-ss}.txt",sample);
profile.Write(Project.Results+"/test_results_2025-01-01_11-00-00.txt","user note");
var newest = profile.ReportFiles().Take(25).Select(f => f.Name).ToArray();
profile.Prepare();
Assert(newest.Length == 25 && profile.ReportFiles().Select(f => f.Name).SequenceEqual(newest), "keep newest 25 on startup");
Assert(profile.Read(Project.Results+"/test_results_2025-01-01_11-00-00.txt") == "user note", "skip unrelated files");
Assert(profile.ReportSummary().top.Length==5,"report summary");
profile.Write(Project.Results+"/test_results_2026-02-01_11-00-00.txt",sample.Replace("Test type  : standard","Test type  : dpi"));
profile.TrimReports();
Assert(profile.ReportFiles().Count()==25 && !File.Exists(profile.PathOf(Project.Results+"/"+newest[^1])), "drop oldest after test 26");
Assert(profile.ReportSummary().top.Length==5,"skip DPI report");
// Обновление проверяем на копиях файлов в отдельном профиле. Запущенный EXE не заменяем.
byte[] Metadata(string tag="v1.0.1", string name="Zapret-UI.exe", bool draft=false, bool prerelease=false,
    string? hash=null, long size=2000) => JsonSerializer.SerializeToUtf8Bytes(
    new { tag_name=tag, draft, prerelease, assets=new[]{ new { name, id=451, state="uploaded", size, digest=hash??"sha256:"+new string('a',64) } } });
foreach (var (code,remaining,expected) in new[]{(403,"0","ограничил"),(403,"4","403"),(404,"0","404"),(429,"1","ограничил")})
{
    using var response = new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)code);
    response.Headers.Add("X-RateLimit-Remaining",remaining);
    try { AppUpdates.CheckResponse(response); throw new Exception("Missing HTTP error"); }
    catch (InvalidOperationException ex) { Assert(ex.Message.Contains(expected) && !ex.Message.Contains("CLI"),"public release HTTP "+code); }
}
var next = AppUpdates.Parse(Metadata(),"1.0.0");
Assert(next is {Version:"1.0.1",AssetId:451},"new UI release");
Assert(AppUpdates.Parse(Metadata("v1.10.0"),"1.9.9")?.Version=="1.10.0","numeric version comparison");
foreach (var data in new[]{Metadata("v0.9.9"),Metadata(draft:true),Metadata(prerelease:true)})
    Assert(AppUpdates.Parse(data,"1.0.0")==null,"no UI downgrade, equal release, drafts or prereleases");
foreach (var data in new[]{Metadata(name:"other.exe"),Metadata("latest"),Metadata(hash:"sha256:wrong"),Metadata(size:0),Metadata(size:300_000_000)})
    Reject(()=>AppUpdates.Parse(data,"1.0.0"),"reject invalid release");
var same = Metadata("v1.0.0", "ZapretUI.exe");
Assert(AppUpdates.Parse(same,"1.0.0",new string('A',64))==null,"same release and bytes");
Assert(AppUpdates.Parse(same,"1.0.0",new string('b',64))?.Version=="1.0.0","replacement build");
Assert(AppUpdates.Parse(same,"1.0.1",new string('b',64))==null,"no downgrade on digest difference");
byte[] Dual(string digest, bool reverse=false) {
    var assets = new[] {new {name="ZapretUI.exe",id=2,state="uploaded",size=5000,digest="sha256:"+digest},
        new {name="Zapret-UI.exe",id=3,state="uploaded",size=5000,digest="sha256:"+new string('b',64)}};
    if(reverse) Array.Reverse(assets);
    return JsonSerializer.SerializeToUtf8Bytes(new {tag_name="v1.0.1", draft=false, prerelease=false, assets});
}
foreach(bool reverse in new[]{true,false})
    Assert(AppUpdates.Parse(Dual(new string('b',64),reverse),"1.0.0")?.AssetId==2,"prefer current asset");
Reject(()=>AppUpdates.Parse(Dual(new string('c',64)),"1.0.0"),"different transition binaries");
Reject(()=>AppUpdates.Parse(Metadata("v1.0.0",hash:""),"1.0.0"),"missing equal build digest");
string exe=p.PathOf("Fake UI.exe"), staged=exe+".download", prior=exe+".previous";
var executableBytes=File.ReadAllBytes(typeof(AppUpdates).Assembly.Location);
var candidate=new AppRelease(AppUpdates.Current,451,executableBytes.Length,Convert.ToHexString(SHA256.HashData(executableBytes)));
File.WriteAllText(exe,"old version");
File.WriteAllBytes(staged,executableBytes);
using(var file=File.OpenRead(staged))
{
    AppUpdates.Validate(file,candidate);
    Reject(()=>AppUpdates.Validate(file,candidate with {Digest=new string('a',64)}),"reject wrong SHA-256");
    Reject(()=>AppUpdates.Validate(file,candidate with {Size=candidate.Size+1}),"reject truncated file");
    Reject(()=>AppUpdates.Validate(file,candidate with {Version="10.0.0"}),"reject version mismatch");
}
try
{
    await AppRestart.Replace(exe,staged,prior,candidate,()=>throw new IOException("test launch error"));
    throw new Exception("rollback missing");
}
catch(IOException) { Assert(File.ReadAllText(exe)=="old version" && !File.Exists(prior),"restore EXE on failed launch"); }
await AppRestart.Replace(exe,staged,prior,candidate,()=>Task.CompletedTask);
Assert(File.ReadAllText(prior)=="old version" && File.ReadAllBytes(exe).SequenceEqual(executableBytes),"replace and keep backup");
if (args is ["--verify-release"])
{
    var remote = await AppUpdates.Check("0.0.0") ?? throw new Exception("No stable release");
    string verify=p.PathOf("release.download");
    try
    {
        await AppUpdates.Download(remote,verify,null,p.PathOf("updates/ui"));
        using (var downloaded = File.OpenRead(verify)) AppUpdates.Validate(downloaded,remote);
        Assert(File.Exists(verify),"real release verified");
        Console.WriteLine($"Verified GitHub UI {remote.Version}, {remote.Size} bytes.");
    }
    finally {File.Delete(verify);}
}
else if (args.Length==1 && Directory.Exists(args[0]))
{
    var migrated = new Project(Path.Combine(fixture,"migrated"));
    migrated.Prepare(args[0]);
    Console.WriteLine(JsonSerializer.Serialize(migrated.ReportSummary()));
    var summary = migrated.ReportSummary();
    Assert(summary.top.Length<=5 && summary.top.All(s => migrated.Strategies.Contains(s.name)) &&
        summary.top.SequenceEqual(summary.top.OrderBy(s=>s.ping)), "imported ranking is sorted and available");
}
if (args is ["--strategy-fixture"])
{
    // Вместо сетевого ядра запускаем копию тестовой программы в режиме ожидания.
    string bin = p.PathOf("bin");
    foreach (string file in new[]{"Tests.dll","Tests.deps.json","Tests.runtimeconfig.json"})
        File.Copy(Path.Combine(AppContext.BaseDirectory,file),Path.Combine(bin,file));
    File.Copy(Path.Combine(AppContext.BaseDirectory,"Tests.exe"),p.PathOf("bin/winws2.exe"),true);
    p.Write("fixture.bat","@\"%~dp0bin\\winws2.exe\" --idle-fixture\r\n");
    string pidFile = p.PathOf("bin/fixture.pid");
    using var launch = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
        Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c fixture.bat") {
        WorkingDirectory=fixture, UseShellExecute=false, CreateNoWindow=true })!;
    for(int i=0;i<60 && !File.Exists(pidFile);i++) await Task.Delay(100);
    int pid = int.Parse(File.ReadAllText(pidFile));
    var active = StrategiesInSession.Find().Single(t=>t.pid==pid);
    Assert(active.canStop && active.name=="winws2.exe","external BAT process");
    Assert(StrategiesInSession.Blocker([active])!.Contains($"PID {pid}"),"blocker names process");
    try { StrategiesInSession.Stop(pid,"0000000000000000-winws2.exe"); throw new Exception("Stale key accepted"); }
    catch(InvalidOperationException) {Assert(!launch.HasExited,"stale identity rejected");}
    try { await profile.RunTool(true,"standard",[],false,false,_=>{}); throw new Exception("test not blocked"); }
    catch(InvalidOperationException ex) { Assert(ex.Message.Contains("PID"),"second check before launch"); }
    using var preview = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
        Path.Combine(root,"build","preview","Zapret.exe"),"--strategy-check "+pid) {
        UseShellExecute=false,CreateNoWindow=true })!;
    await preview.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));
    Assert(File.ReadAllText(Path.Combine(root,"build","preview","preview.txt")).Contains("Strategy checks passed"),"UI external process");
    await launch.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
    Assert(StrategiesInSession.Find().All(r=>r.pid!=pid),"only selected PID stopped");
}
Console.WriteLine($"Passed {assertions} checks in {fixture}");
sealed class MockAssets(byte[] payload) : HttpMessageHandler
{
    internal readonly System.Collections.Concurrent.ConcurrentQueue<long> Starts = new();
    internal bool Full, Interrupt, InvalidRange;
    internal int Peak;
    int running;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
    {
        var range = request.Headers.Range?.Ranges.Single();
        long from = range?.From ?? 0;
        long to = range?.To ?? payload.Length-1;
        Starts.Enqueue(from);
        int concurrent = Interlocked.Increment(ref running);
        lock (Starts) Peak = Math.Max(Peak,concurrent);
        await Task.Delay(20,cancel);
        Interlocked.Decrement(ref running);
        if (Interrupt && from > 0) throw new HttpRequestException("test interruption");
        if (Full) return new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
            RequestMessage=request, Content=new ByteArrayContent(payload)
        };
        var body = new ByteArrayContent(payload,(int)from,(int)(to-from+1));
        body.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(InvalidRange?0:from,to,payload.Length);
        return new HttpResponseMessage(System.Net.HttpStatusCode.PartialContent) {RequestMessage=request,Content=body};
    }
}
sealed class InlineProgress(Action<int> callback) : IProgress<int>
{
    public void Report(int value) => callback(value);
}

sealed class SubscriptionFixture(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
        =>Task.FromResult(respond(request));
}
