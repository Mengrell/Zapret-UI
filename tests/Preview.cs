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
    async Task CaptureWindow(CoreWebView2 browser, string name)
    {
        using var content = new MemoryStream();
        await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,content);
        content.Position = 0;
        using var page = new Bitmap(content);
        using var frame = new Bitmap(ClientSize.Width, ClientSize.Height);
        using (var g = Graphics.FromImage(frame))
        {
            g.Clear(BackColor);
            using var paint = new PaintEventArgs(g,ClientRectangle);
            OnPaint(paint);
            g.DrawImageUnscaled(page,web.Location);
        }
        foreach (var button in new[]{minimize,close})
            button.DrawToBitmap(frame,button.Bounds);
        frame.Save(Path.Combine(AppContext.BaseDirectory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
    }

    void CheckFrame()
    {
        if (FormBorderStyle != FormBorderStyle.None || MaximizeBox || !MinimizeBox ||
            FrameHit(new Point(Width/2, TitleHeight/2)) != HtCaption ||
            FrameHit(new Point(minimize.Left+1,minimize.Top+1)) != 1 ||
            FrameHit(new Point(close.Left+1,close.Top+1)) != 1 ||
            FrameHit(new Point(1,1)) != 13 || web.Top != TitleHeight)
            throw new Exception("Invalid title bar layout");
        Message dbl = Message.Create(Handle,0xA3,HtCaption,0);
        WndProc(ref dbl);
        Message maximize = Message.Create(Handle,0x112,0xF030,0);
        WndProc(ref maximize);
        if (WindowState != FormWindowState.Normal) throw new Exception("Unexpected maximize");
        minimize.PerformClick();
        if (WindowState != FormWindowState.Minimized) throw new Exception("Minimize failed");
        WindowState = FormWindowState.Normal;
        if (WindowState != FormWindowState.Normal) throw new Exception("Restore failed");
    }

    partial void ConfigurePreview()
    {
        ShowInTaskbar = false;
        Opacity = 0;
        bool child = completeUpdate != null;
        bool rehearse = child || Environment.GetCommandLineArgs().Contains("--rehearse");
        string log = Path.Combine(AppContext.BaseDirectory,rehearse ? "rehearsal.log" : "preview.txt");
        if (!child) File.WriteAllText(log, "Starting\n");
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
                if (rehearse)
                {
                    if (child)
                    {
                        for (int n=0; n<150 && completeUpdate!=null; n++) await Task.Delay(150);
                        if (completeUpdate == null) File.AppendAllText(log, "Ready after restart\n");
                        else throw new Exception("No restart handshake");
                    }
                    else
                    {
                        var exe = Environment.ProcessPath!;
                        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)));
                        var fake = new AppRelease(AppUpdates.Current,1,new FileInfo(exe).Length,digest,false);
                        await AppRestart.StageAndRestart(fake, new Progress<string>(), path => {
                            File.Copy(exe,path);
                            return Task.CompletedTask;
                        });
                    }
                    Close();
                    return;
                }
                const string demo = """
                    state.status='absent';state.process=false;state.hasLeftovers=false;state.driver='absent';state.installed='';
                    state.game='disabled';state.ip='none';state.reports={count:1,date:'2026-12-15 12:00',reason:'',
                      top:['general (ALT7)','general (ALT14)','general (ALT)','general (ALT3)','general (ALT2)'].map((name,i)=>({name,ping:20+i*1.25,targets:16,ok:23}))};
                    selected=state.reports.top[0].name;render();
                    """;
                foreach (var (name, command) in new[]{
                    ("home",demo),
                    ("strategy", "document.getElementById('strategy').showPicker();document.getElementById('strategy').matches(':open')"),
                    ("pick","action('pick-1');document.getElementById('strategy').value"),
                    ("tests","action('tests');document.getElementById('all').click()"),
                    ("diagnostics","modal.close();action('diagnostics')"),
                    ("settings","modal.close();go('tune')"),("game","action('game')"),
                    ("game-options","document.getElementById('mode').showPicker();document.getElementById('mode').matches(':open')"),
                    ("updates","modal.close();go('download')"),
                    ("app-offer","appVersionAvailable='1.0.1';offerApp()"),
                    ("app-decline","modal.querySelector('.actions button').click();appVersionAvailable='';modal.open"),
                    ("tools","go('tool')"),
                    ("installed","go('home');state.status='running';state.process=true;state.driver='running';state.installed=selected;render();document.querySelector('[data-do=stop]').textContent"),
                    ("stopped","state.status='stopped';state.process=false;state.driver='stopped';render();document.querySelector('[data-do=start]').textContent"),
                    ("offer","state.process=false;nextVersion='2.1.0';offer()"),
                    ("decline","modal.querySelector('.actions button').click();modal.open"),
                    ("narrow","document.getElementById('strategy').showPicker()")
                })
                {
                    if (name == "narrow") ClientSize = new Size(820 * DeviceDpi / 96, 570 * DeviceDpi / 96);
                    File.AppendAllText(log, name+" "+await browser.ExecuteScriptAsync(command)+"\n");
                    await Task.Delay(300);
                    File.AppendAllText(log, await browser.ExecuteScriptAsync("document.body.innerText.slice(0,450)")+"\n");
                    await CaptureWindow(browser,name);
                }
                CheckFrame();
                File.AppendAllText(log, "Frame checks passed\n");
                FormClosed += (_,_) => File.AppendAllText(log, "Close passed\n");
                close.PerformClick();
            }
            catch(Exception e) { File.AppendAllText(log, e.ToString()); Close(); }
        };
    }
}
