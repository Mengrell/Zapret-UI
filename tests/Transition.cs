// Сценарий Transition.ps1 включает этот файл только во временные сборки обеих версий приложения.
using System.Text.Json;
using System.Security.Cryptography;
namespace Zapret;

internal static partial class Program
{
    static partial void SelectTestProfile(ref Project project)
    {
        project = new Project(Path.Combine(AppContext.BaseDirectory, "sandbox-profile"));
        project.Prepare();
        if (File.Exists(Path.Combine(AppContext.BaseDirectory,"check-auto")))
            File.Delete(project.PathOf(Project.DisableAppChecks));
        else project.Write(Project.DisableAppChecks,"disabled");
        File.Delete(project.PathOf(Project.Automatic));
    }
}

internal sealed partial class MainWindow
{
    static string Local(string name) => Path.Combine(AppContext.BaseDirectory,name);
    static string HashOf(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    static void Log(string message) => File.AppendAllText(Local("transition.log"), message+"\n");
    partial void ConfigurePreview()
    {
        ShowInTaskbar=false;
        Opacity=0;
        Shown+=async (_,_)=>{
            try
            {
                for(int n=0;n<150 && web.CoreWebView2==null;n++) await Task.Delay(100);
                async Task<string> Js(string js) => await web.CoreWebView2!.ExecuteScriptAsync(js);
                async Task Expect(string expression)
                {
                    for(int i=0;i<120;i++) {
                        if(await Js("Boolean("+expression+")")=="true") return;
                        await Task.Delay(100);
                    }
                    throw new Exception(expression+" failed "+await Js("document.body.innerText.slice(-450)"));
                }
                await Expect("typeof state!=='undefined' && state && !waiting && !appChecking && !checking");
                var here=HashOf(Environment.ProcessPath!);
                bool legacy=AppUpdates.Current=="1.0.0";
                bool replaced=here==HashOf(Local("B.exe"));
                bool flowFirst=File.Exists(Local("flow-first"));
                Log("Ready "+AppUpdates.Current+" "+here[..10]);
                if (!legacy && !replaced && here!=HashOf(Local("A.exe"))) throw new Exception("Incorrect binary");
                async Task Flow()
                {
                    await Js("if(page!=='download')document.querySelector('[data-do=go-download]').click()");
                    await Expect("!modal.open && document.querySelector('#offers [data-do=offer]')");
                    await Js("document.querySelector('#offers [data-do=offer]').click()");
                    await Expect("modal.open && modal.innerText.includes('Обновить Zapret?')");
                    await Js("modal.querySelector('form').requestSubmit()");
                    await Expect("!waiting && !nextVersion && state.version==='2.1.0'");
                    Log("Flowseal installed");
                }
                if(replaced)
                {
                    if(!flowFirst)
                    {
                        await Expect("nextVersion==='2.1.0' && page==='home' && !modal.open && !document.querySelector('#offers') && document.querySelector('#foot .has-update')");
                        await Flow();
                    }
                    await Js("go('download');document.querySelector('[data-do=checkApp]').click()");
                    await Expect("!appChecking && !appVersionAvailable && !modal.open && appInfo.includes('последняя')");
                    if (checks!=2) throw new Exception($"Expected one startup check and one manual check, got {checks}");
                    if(project.Version!="2.1.0") throw new Exception("Missing Flowseal update");
                    Log("PASS");
                    Close(); return;
                }
                if(!legacy)
                {
                    await Js("go('download');document.querySelector('[data-do=checkApp]').click()");
                    await Expect("!appChecking && !appVersionAvailable && !modal.open && appInfo.includes('последняя')");
                    if (checks!=1) throw new Exception("Unexpected check with autostart off");
                    File.WriteAllText(Local("asset.txt"),"B");
                    File.WriteAllText(Local("check-auto"),"yes");
                    await Js("document.querySelector('[data-do=check]').click()");
                    await Expect("!checking && modal.open && nextVersion==='2.1.0'");
                    await Js("modal.close();go('home')");
                }
                await Js("go('download');document.querySelector('[data-do=checkApp]').click()");
                await Expect("!appChecking && modal.open && appVersionAvailable==='1.0.4'");
                if(!legacy)
                {
                    await Js("modal.close();go('home')");
                    await Expect("!document.querySelector('#offers') && document.querySelector('#foot .has-update')");
                    await Js("document.querySelector('#foot [data-do=go-download]').click()");
                    await Expect("document.querySelectorAll('#offers .release').length===2");
                    if(flowFirst) await Flow();
                    await Js("document.querySelector('#offers [data-do=offerApp]').click()");
                    await Expect("modal.open && modal.innerText.includes('Новая сборка')");
                }
                Log(legacy?"Confirm legacy upgrade":"Confirm same-version replacement");
                await Js("modal.querySelector('button[type=submit]').click()");
                for(int n=0;n<150;n++){
                    await Task.Delay(350);
                    if(IsDisposed || Disposing) return;
                    if(await Js("waiting")=="false"){
                        if (legacy && await Js("$('toast').textContent.includes('получен Zapret UI 1.0.0')")=="true")
                            Log("LEGACY ROLLBACK");
                        else Log("FAIL submit "+await Js("[$('toast').textContent,modal.innerText,waiting]"));
                        Close();return;
                    }
                }
                Log("FAIL restart timed out");
                Close();
            }
            catch(Exception e) { Log("FAIL "+e); Close(); }
        };
    }

    static int checks;
    internal static async Task FetchLocal(string endpoint, Stream output, Action<int>? progress)
    {
        Log("Fetch "+endpoint);
        string build=File.ReadAllText(Local("asset.txt")).Trim();
        string file=Local(build+".exe");
        var size=new FileInfo(file).Length;
        string digest="sha256:"+HashOf(file);
        if(endpoint=="latest")
        {
            checks++;
            await output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new {
                tag_name="v1.0.4",draft=false,prerelease=false,
                assets=new[] { new {name="Zapret-UI.exe",id=11,state="uploaded",digest,size},
                               new {name="ZapretUI.exe",id=12,state="uploaded",digest,size} }
            }));
            return;
        }
        bool original=System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion!.Contains("+legacy");
        if (!original && checks != (AppUpdates.Current=="1.0.0" ? 1 : 2))
            throw new Exception("Repeated metadata check on confirmation");
        if(endpoint!=(original?"assets/11":"assets/12")) throw new Exception("Unexpected asset");
        using var source=File.OpenRead(file);
        var buffer=new byte[512*1024];
        int n;
        while((n=await source.ReadAsync(buffer))>0)
        {
            await output.WriteAsync(buffer.AsMemory(0,n));
            progress?.Invoke((int)(source.Position*100/size));
        }
    }

    internal static byte[] FlowLocal(string url)
    {
        string file=Local("flow.zip");
        return url.EndsWith("/latest") ? JsonSerializer.SerializeToUtf8Bytes(new {
            draft=false,prerelease=false,tag_name="2.1.0",
            assets=new[]{new {name="zapret-discord-youtube-2.1.0.zip",
                browser_download_url="https://github.com/Flowseal/zapret-discord-youtube/releases/download/2.1.0/zapret-discord-youtube-2.1.0.zip",
                digest="sha256:"+HashOf(file),size=new FileInfo(file).Length}}
        }) : File.ReadAllBytes(file);
    }
}
