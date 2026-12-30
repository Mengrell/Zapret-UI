using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zapret;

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
    string script=p.Adapter("install",strategy);
    Assert(script.Contains($"set \"selectedFile={strategy}.bat\"") && !script.Contains("set /p \"choice=Select option"),"one-shot adapter");
}
Reject(()=>p.Adapter("install","../outside"),"unknown strategy");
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
var ok=Archive("utils/test2.txt");
p.Apply(Package(ok),ok);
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
var sample = "=== ZAPRET TEST REPORT ===\nZapret     : 2.0.0\nStarted    : 2026-01-01 12:00:00 +03:00\nTest type  : standard\nIPSet      : none\nTargets    : 2 per config\n";
for (int i=0;i<names.Length;i++)
    sample+=$"Config: {names[i]}.bat (Type: standard)\n  A : HTTP:OK | Ping: {20-i} ms\n  B : HTTP:OK | Ping: {26-i} ms\n";
sample+="=== ANALYTICS ===\n";
for (int i=0;i<names.Length;i++)
    sample+=$"{names[i]}.bat   : HTTP OK:  2, ERR:  {(i==7?1:0)}, UNSUP:  1, Ping OK:  2, Fail:   0\n";
sample+="Best strategy: general.bat\n";
var ranked=Project.Rank(sample,names);
Assert(ranked.Length==5 && ranked[0].name==names[6] && ranked[0].ping==17,"top five with no failures");
Assert(Project.Rank(sample.Replace(" ms"," missing"),names).Length==0,"missing pings");
for (int i=0;i<105;i++) profile.Write($"{Project.Results}/test_results_{new DateTime(2026,1,1).AddSeconds(i):yyyy-MM-dd_HH-mm-ss}.txt",sample);
profile.Write(Project.Results+"/test_results_2025-01-01_11-00-00.txt","user note");
profile.TrimReports();
Assert(profile.ReportFiles().Count()==100 && File.Exists(profile.PathOf(Project.Results+"/test_results_2025-01-01_11-00-00.txt")),"retain 100 and skip unrelated files");
Assert(profile.ReportSummary().top.Length==5,"report summary");
profile.Write(Project.Results+"/test_results_2026-02-01_11-00-00.txt",sample.Replace("Test type  : standard","Test type  : dpi"));
Assert(profile.ReportSummary().top.Length==5,"skip DPI report");
if (args.Length==1)
{
    var migrated = new Project(Path.Combine(fixture,"migrated"));
    migrated.Prepare(args[0]);
    Console.WriteLine(JsonSerializer.Serialize(migrated.ReportSummary()));
    Assert(migrated.ReportSummary().top.Length==5, "migrate real report");
}
Console.WriteLine($"Passed {assertions} checks in {fixture}");
