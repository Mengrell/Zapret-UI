using Microsoft.Web.WebView2.Core;
namespace Zapret;
internal static partial class Program
{
    static partial void SelectTestProfile(ref Project project)
    {
        project = new Project(Path.Combine(AppContext.BaseDirectory, "preview-profile"));
    }
}
internal sealed partial class MainWindow
{
    partial void ConfigurePreview()
    {
        ShowInTaskbar = false;
        Opacity = 0;
        string log = Path.Combine(AppContext.BaseDirectory,"preview.txt");
        File.WriteAllText(log, "Starting\n");
        Shown += async (_, _) =>
        {
            try
            {
                for(int n=0; n<100 && web.CoreWebView2==null; n++) await Task.Delay(100);
                var browser = web.CoreWebView2!;
                for(int n=0; n<80; n++)
                {
                    await Task.Delay(100);
                    if(await browser.ExecuteScriptAsync("!!document.querySelector('#strategy, .hero, .notice')")=="true") break;
                }
                const string demo = """
                    state.status='absent';state.process=false;state.driver='absent';state.installed='';
                    state.game='disabled';state.ip='none';state.reports={count:1,date:'2026-12-15 12:00',reason:'',
                      top:['general (ALT7)','general (ALT14)','general (ALT)','general (ALT3)','general (ALT2)'].map((name,i)=>({name,ping:20+i*1.25,targets:16,ok:23}))};
                    selected=state.reports.top[0].name;render();
                    """;
                foreach (var (name, command) in new[]{
                    ("home",demo), ("pick","action('pick-1');document.getElementById('strategy').value"),
                    ("tests","action('tests');document.getElementById('all').click()"),
                    ("diagnostics","modal.close();action('diagnostics')"),
                    ("settings","modal.close();go('tune')"),("game","action('game')"),
                    ("updates","modal.close();go('download')"), ("tools","go('tool')"),
                    ("installed","go('home');state.status='running';state.installed='general (ALT)';render()"),
                    ("offer","state.status='stopped';state.process=false;nextVersion='2.1.0';offer()"),
                    ("decline","modal.querySelector('.actions button').click();modal.open")
                })
                {
                    File.AppendAllText(log, name+" "+await browser.ExecuteScriptAsync(command)+"\n");
                    await Task.Delay(300);
                    File.AppendAllText(log, await browser.ExecuteScriptAsync("document.body.innerText.slice(0,450)")+"\n");
                    using var file = File.Create(Path.Combine(AppContext.BaseDirectory,name+".png"));
                    await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
                }
            }
            catch(Exception e) { File.AppendAllText(log, e.ToString()); }
            Close();
        };
    }
}
