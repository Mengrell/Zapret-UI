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
    Console.WriteLine(JsonSerializer.Serialize(new ZapretProfile(directory).ReportSummary()));
    return;
}

var root = Directory.GetCurrentDirectory();
var fixture = Path.Combine(root, "build", "tests-" + Guid.NewGuid().ToString("N"));
var p = new ZapretProfile(fixture);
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
await VpnTests.Run(fixture, Assert, Reject);
File.Delete(p.PathOf(ZapretProfile.Automatic));
p.Write("bin/winws2.exe","placeholder");
p.Write("bin/WinDivert64.sys","placeholder");
p.Write("bin/test.bin","payload");
p.Write("lists/list-exclude-user.txt","preserve.local");
p.Write(ZapretProfile.IPSet,"10.0.0.0/8\r\n");
Assert(p.Version=="2.0.0", "version");
ZapretProfile.ValidateIps(p.Read(ZapretProfile.Backup));
Reject(()=>ZapretProfile.ValidateIps("<html>error</html>"),"invalid IPSet");
Assert(ZapretProfile.ParseRelease("2.0.0d",JsonSerializer.SerializeToUtf8Bytes(new {tag_name="2.0.0c", draft=false,prerelease=false}))==null, "lettered tags");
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
await ZapretProfile.ApplyStrategy("B",name=>{ applied=name;return Task.CompletedTask; },()=>throw new Exception());
Assert(applied=="B","switch success");
try
{
    await ZapretProfile.ApplyStrategy("C",name=>{ applied=name;throw new IOException(); },()=>{applied="B";return Task.CompletedTask;});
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
    Reject(()=>ZapretProfile.Ports(input),input);
p.SetGame("all","80, 443","1024-65535");
Assert(p.GameSettings()==("all","80,443","1024-65535"), "ports");
p.SetYoutube("ws-disorder2");
Reject(()=>p.SetYoutube("bad"), "unsupported YouTube mode");
p.SetIp("none"); Assert(ZapretProfile.IpMode(p.Read(ZapretProfile.IPSet))=="none","none");
p.SetIp("any"); Assert(p.Read(ZapretProfile.IPSet)=="","any");
p.SetIp("loaded"); Assert(p.Read(ZapretProfile.IPSet)=="10.0.0.0/8\r\n","restore");
p.SetFake("GAME","test.bin");
Reject(()=>p.SetFake("OUT","test.bin"), "unsupported target");
Assert(p.Read("bin/ACTIVE_GAME_UDP.bin")=="payload","active file");
var snapshot = JsonSerializer.SerializeToElement(p.Snapshot());
Assert(snapshot.GetProperty("games").GetString()=="test.bin" && snapshot.GetProperty("ip").GetString()=="loaded", "snapshot filters");
Assert(snapshot.GetProperty("version").GetString()==p.Version && snapshot.GetProperty("appVersion").GetString()==AppUpdates.Current, "snapshot versions");
Assert(snapshot.GetProperty("strategies").GetArrayLength()==24 && snapshot.GetProperty("reportLimit").GetInt32()==25, "snapshot contract");
var filters=new ZapretProfile(Path.Combine(fixture,"filters"));
Directory.CreateDirectory(filters.PathOf("bin"));
filters.Write("bin/first.bin","same");
filters.Write("bin/second.bin","same");
filters.Write("bin/third.bin","else");
string[] choices=["first.bin","second.bin","third.bin"];
Assert(filters.ActiveFilters(choices)==("",""), "no active filters");
filters.SetFake("DISCORD","second.bin");
filters.SetFake("GAME","third.bin");
Assert(filters.ActiveFilters(choices)==("first.bin","third.bin"), "distinct payloads of equal size and first matching file");
filters.SetFake("GAME","second.bin");
Assert(filters.ActiveFilters(choices)==("first.bin","first.bin"), "shared payload for both filters");
filters.Write("bin/ACTIVE_GAME_UDP.bin","gone");
Assert(filters.ActiveFilters(choices)==("first.bin",""), "unknown active filter");

static byte[] Archive(string extra)
{
    using var memory = new MemoryStream();
    using(var zip = new ZipArchive(memory,ZipArchiveMode.Create,true))
    {
        foreach(var file in new[]{"general.bat","service.bat","bin/WinDivert64.sys","bin/winws2.exe","lua/test.lua",ZapretProfile.Game,ZapretProfile.Youtube,ZapretProfile.Automatic,ZapretProfile.IPSet,"lists/list-exclude-user.txt","bin/ACTIVE_GAME_UDP.bin",extra})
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
    Assert((await ReleaseTransfer.ReadLimited(download,streamData.Length,new InlineProgress(chunks.Add),default)).SequenceEqual(streamData)
        && chunks.SequenceEqual(new[]{32,65,98,100}),"Flowseal progress tracks bytes");
try {await ReleaseTransfer.ReadLimited(new MemoryStream(streamData),99999,null,default);throw new Exception("Oversized input");}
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
Assert(!p.Auto && p.GameSettings().mode=="all" && p.Read(ZapretProfile.Youtube).Contains("ws-disorder2") && p.Read("bin/ACTIVE_GAME_UDP.bin")=="payload" && p.Read("lists/list-exclude-user.txt")=="preserve.local" && p.Read(ZapretProfile.IPSet).StartsWith("10."),"preserve");
foreach (var (tag,draft,prerelease) in new[]{("2.0.0",false,false),("1.99.3",false,false),("2.1.0",true,false),("2.1.0",false,true)})
    Assert(ZapretProfile.ParseRelease("2.0.0",JsonSerializer.SerializeToUtf8Bytes(new {tag_name=tag,draft,prerelease}))==null,"skip");

var profile = new ZapretProfile(Path.Combine(fixture,"profile"));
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
var ranked=StrategyRanking.Rank(sample,names,targets);
Assert(ranked.Length==5 && ranked[0].name==names[6] && ranked[0].ping==17,"top five with no failures");
var duplicate=sample+$"{names[6]}.bat   : HTTP OK:  3, ERR:  0, UNSUP:  0, Ping OK:  2, Fail:   0\n";
Assert(StrategyRanking.Rank(duplicate,names,targets).All(s=>s.name!=names[6]), "skip ambiguous analytics");
Assert(StrategyRanking.Rank(sample.ReplaceLineEndings("\r\n"),names,targets).SequenceEqual(ranked),"CRLF report");
var limited = sample.Replace("TLS1.3:OK","TLS1.3:UNSUP").Replace("HTTP OK:  3","HTTP OK:  2").Replace("UNSUP:  0","UNSUP:  1");
var available = StrategyRanking.Rank(limited,names,targets);
Assert(available.Length==5 && available[0].name==names[6] && available[0].ping==17 && available[0].unsupported==1 && available[0].ok==2,"rank supported checks by ping");
var tlsOnly = limited.Replace("HTTP:OK","HTTP:UNSUP").Replace("HTTP OK:  2","HTTP OK:  1").Replace("UNSUP:  1","UNSUP:  2");
Assert(StrategyRanking.Rank(tlsOnly,names,targets).Length==5,"one successful web check per target");
var mixed = limited.Replace($"{names[0]}.bat (Type: standard)\n  A : HTTP:OK    TLS1.2:OK    TLS1.3:UNSUP",
                            $"{names[0]}.bat (Type: standard)\n  A : HTTP:OK    TLS1.2:OK    TLS1.3:OK")
                   .Replace($"{names[0]}.bat   : HTTP OK:  2, ERR:  0, UNSUP:  1",$"{names[0]}.bat   : HTTP OK:  3, ERR:  0, UNSUP:  0");
Assert(StrategyRanking.Rank(mixed,names,targets) is [{unsupported:0}],"prefer complete checks over partial results");
foreach (var invalid in new[] {
    tlsOnly.Replace("TLS1.2:OK","TLS1.2:UNSUP").Replace("HTTP OK:  1","HTTP OK:  0").Replace("UNSUP:  2","UNSUP:  3"),
    limited.Replace("TLS1.2:OK","TLS1.2:ERROR"),limited.Replace("HTTP:OK","HTTP:ERROR"),
    limited.Replace("Ping: ","Ping: ERROR "),limited.Replace("Fail:   0","Fail:   1"),
    limited.Replace("HTTP OK:  2","HTTP OK:  1").Replace("UNSUP:  1","UNSUP:  2")
}) Assert(StrategyRanking.Rank(invalid,names,targets).Length==0,"reject failed or inconsistent checks with UNSUP");
Assert(StrategyRanking.Rank(sample.Replace(" ms"," missing"),names,targets).Length==0,"missing pings");
foreach (string invalid in new[] {
    sample.Replace("B :","A :"),sample.Replace("B :","C :"),sample.Replace("TLS1.2:OK","TLS1.2:UNSUP"),
    sample.Replace("TLS1.3:OK","TLS1.3:SSL"),sample.Replace("HTTP:OK","HTTP:ERROR"),
    sample.Replace("TLS1.2:OK",""),sample.Replace("UNSUP:  0","UNSUP:  1"),
    sample.Replace("Ping: ","Ping: Timeout "),sample.Replace("Ping: ","Ping: ERROR "),
    System.Text.RegularExpressions.Regex.Replace(sample,@"(?m)^  B .*$","")
}) Assert(StrategyRanking.Rank(invalid,names,targets).Length==0,"reject incomplete or unsuccessful targets");
string defaults = "    Add-OrSet $rawTargets \"First Target\" \"https://example.test\"\n    Add-OrSet $rawTargets \"DNS 1.1.1.1\" \"PING:1.1.1.1\"";
Assert(StrategyRanking.Rank(sample.Replace("  A :","  First Target :").Replace("  B :","  DNS 1.1.1.1 :"),names,"",defaults).Length==5,"script defaults");
Assert(StrategyRanking.Rank(sample,names[..2],targets).Length==2,"no padding");
Assert(StrategyRanking.Rank(sample,[],targets).Length==0,"no available strategies");
Assert(StrategyRanking.Rank(sample,names,targets+"C = \"PING:127.0.0.2\"").Length==0,"target count changed");
for (int i=0;i<30;i++) profile.Write($"{ZapretProfile.Results}/test_results_{new DateTime(2026,1,1).AddSeconds(i):yyyy-MM-dd_HH-mm-ss}.txt",sample);
profile.Write(ZapretProfile.Results+"/test_results_2025-01-01_11-00-00.txt","user note");
var newest = profile.ReportFiles().Take(25).Select(f => f.Name).ToArray();
profile.Prepare();
Assert(newest.Length == 25 && profile.ReportFiles().Select(f => f.Name).SequenceEqual(newest), "keep newest 25 on startup");
Assert(profile.Read(ZapretProfile.Results+"/test_results_2025-01-01_11-00-00.txt") == "user note", "skip unrelated files");
Assert(profile.ReportSummary().top.Length==5,"report summary");
profile.Write(ZapretProfile.Results+"/test_results_2026-02-01_11-00-00.txt",sample.Replace("Test type  : standard","Test type  : dpi"));
profile.TrimReports();
Assert(profile.ReportFiles().Count()==25 && !File.Exists(profile.PathOf(ZapretProfile.Results+"/"+newest[^1])), "drop oldest after test 26");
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
    var migrated = new ZapretProfile(Path.Combine(fixture,"migrated"));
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
    foreach (string file in new[]{"Tests.dll","Zapret.Core.dll","Tests.deps.json","Tests.runtimeconfig.json"})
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
