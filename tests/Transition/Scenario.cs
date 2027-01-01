// Сценарий Transition.ps1 включает этот файл только во временные сборки обеих версий приложения.
using System.Text.Json;
using System.Security.Cryptography;
using static Zapret.ReleaseSource;
namespace Zapret;

internal static partial class Program
{
    static partial void SelectTestProfile(ref ZapretProfile project)
    {
        project = new ZapretProfile(Path.Combine(AppContext.BaseDirectory, "sandbox-profile"));
        project.Prepare();
        if (File.Exists(Path.Combine(AppContext.BaseDirectory,"check-auto")))
            File.Delete(project.PathOf(ZapretProfile.DisableAppChecks));
        else project.Write(ZapretProfile.DisableAppChecks,"disabled");
        File.Delete(project.PathOf(ZapretProfile.Automatic));
    }
}

internal sealed partial class MainWindow
{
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
                await Expect($"!appChecking && modal.open && appVersionAvailable==='{TargetVersion}'");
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

}
