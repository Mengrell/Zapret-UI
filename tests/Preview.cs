using Microsoft.Web.WebView2.Core;
namespace Zapret;
internal static partial class Program
{
    static partial void SelectTestProfile(ref ZapretProfile project)
    {
        project = new ZapretProfile(Path.Combine(AppContext.BaseDirectory, "preview-profile"));
        project.Prepare();
        project.Write(ZapretProfile.DisableAppChecks,"disabled");
        File.Delete(project.PathOf(ZapretProfile.Automatic));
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
            g.Clear(Color.Transparent);
            if (Region == null) throw new Exception("Window region missing");
            g.SetClip(Region,System.Drawing.Drawing2D.CombineMode.Replace);
            using var background = new SolidBrush(BackColor);
            g.FillRectangle(background,ClientRectangle);
            using var paint = new PaintEventArgs(g,ClientRectangle);
            OnPaint(paint);
            g.DrawImageUnscaled(page,web.Location);
        }
        foreach (var button in new[]{minimize,close})
            button.DrawToBitmap(frame,button.Bounds);
        // У края WebView2 может появиться полоса прокрутки.
        // Поэтому сверяем цвет зоны захвата с фоном панели с учётом затемнения под диалогом.
        bool dimmed = await browser.ExecuteScriptAsync("modal.open")=="true";
        bool Matches(Color sample, Color panel)
        {
            bool Channel(int value, int background, int shade) =>
                Math.Abs(value-(dimmed ? (background*74+shade*181)/255d : background))<=1;
            return Channel(sample.R,panel.R,4) && Channel(sample.G,panel.G,7) && Channel(sample.B,panel.B,12);
        }
        if (dialogOpen!=dimmed || frame.GetPixel(0,0).A != 0 || frame.GetPixel(Width-1,Height-1).A != 0 ||
            frame.GetPixel(Width/2,0).ToArgb() != BarColor.ToArgb() ||
            !Matches(frame.GetPixel(0,Height/2),BarColor) ||
            !Matches(frame.GetPixel(Width-1,Height/2),BackColor))
            throw new Exception("Outer edge or clip mismatch at "+name);
        frame.Save(Path.Combine(AppContext.BaseDirectory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
    }

    void CheckCorners()
    {
        int w=ClientSize.Width, h=ClientSize.Height, r=Px(16);
        if (Region==null || Region.IsVisible(Px(3),Px(3)) || Region.IsVisible(w-Px(3),h-Px(3)) ||
            FrameHit(new Point(r,1))!=13 || FrameHit(new Point(w-r,1))!=14 ||
            FrameHit(new Point(r,h-2))!=16 || FrameHit(new Point(w-r,h-2))!=17 ||
            FrameHit(new Point(1,h/2))!=10 || FrameHit(new Point(w-2,h/2))!=11 ||
            FrameHit(new Point(w/2,1))!=12 || FrameHit(new Point(w/2,h-2))!=15)
            throw new Exception($"Rounded corner or sizing grip mismatch at {w}x{h}");
    }

    void CheckFrame()
    {
        if (FormBorderStyle != FormBorderStyle.None || MaximizeBox || !MinimizeBox ||
            FrameHit(new Point(Width/2, TitleHeight/2)) != HtCaption ||
            FrameHit(new Point(minimize.Left+1,minimize.Top+1)) != 1 ||
            FrameHit(new Point(close.Left+1,close.Top+1)) != 1 ||
            FrameHit(new Point(1,1)) != 0 || web.Top != TitleHeight)
            throw new Exception("Invalid title bar layout");
        CheckCorners();
        Message dbl = Message.Create(Handle,0xA3,(IntPtr)HtCaption,IntPtr.Zero);
        WndProc(ref dbl);
        Message maximize = Message.Create(Handle,0x112,(IntPtr)0xF030,IntPtr.Zero);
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
                        var fake = new AppRelease(AppUpdates.Current,1,new FileInfo(exe).Length,digest);
                        await AppRestart.StageAndRestart(fake, new Progress<string>(), path => {
                            File.Copy(exe,path);
                            return Task.CompletedTask;
                        });
                    }
                    Close();
                    return;
                }
                async Task Expect(string expression, string description)
                {
                    for(int i=0;i<50;i++)
                    {
                        if(await browser.ExecuteScriptAsync("Boolean("+expression+")")=="true") return;
                        await Task.Delay(80);
                    }
                    throw new Exception(description+" failed. "+await browser.ExecuteScriptAsync("document.body.innerText.slice(-650)"));
                }
                if(Environment.GetCommandLineArgs() is [_, "--strategy-check", var number] && int.TryParse(number,out int pid))
                {
                    await Expect($"state.external.some(p=>p.pid==={pid} && p.canStop) && document.querySelector('.external')","External process");
                    await browser.ExecuteScriptAsync("action('tests')");
                    await Expect("!waiting&&!$('toast').hidden&&$('toast').textContent.includes('PID')","Block scan");
                    var select=$"action('stopExternal-'+state.external.findIndex(p=>p.pid==={pid}))";
                    await browser.ExecuteScriptAsync(select);
                    await Expect($"modal.open && modal.innerText.includes('PID {pid}')","Confirmation");
                    await browser.ExecuteScriptAsync("modal.close()");
                    if (!StrategiesInSession.Find().Any(t=>t.pid==pid)) throw new Exception("Cancellation failed");
                    await browser.ExecuteScriptAsync(select);
                    await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                    await Expect($"!waiting&&!modal.open&&!state.external.some(p=>p.pid==={pid})","Stop process");
                    await browser.ExecuteScriptAsync("action('tests')");
                    await Expect("!waiting && (document.getElementById('all') || state.status!=='absent' || state.external.length)","Retry scan");
                    File.AppendAllText(log,"Strategy checks passed\n");
                    Close(); return;
                }
                await Expect("!waiting && state && !modal.open","Startup");
                await Expect("!state.autoApp && !appChecking && appInfo.includes('не выполнялась')","Startup checks disabled");
                await browser.ExecuteScriptAsync("go('tune');$('toast').hidden=true");
                await Expect("!document.querySelector('.notice') && $('toast').hidden && document.querySelector('[data-do=open-folder]').title==='Локальная папка' && document.querySelector('[data-do=open-folder]').textContent.trim()==='Локальная папка'","Settings");
                await Expect("!document.querySelector('[data-do=auto]')","No duplicate check in settings");
                await Expect("!$('refresh')","No status refresh in settings");
                await browser.ExecuteScriptAsync("document.querySelector('[data-do=go-tool]').click()");
                await Expect("page==='tool' && !$('refresh') && document.querySelector('[data-do=ips]') && document.querySelector('[data-do=hosts]') && $('content').innerText.includes('Сетевые списки')","Network lists in tools");
                await browser.ExecuteScriptAsync("document.querySelector('#foot [data-do=go-download]').click()");
                await Expect("page==='download' && !$('refresh') && !document.querySelector('[data-do=ips],[data-do=hosts]') && !document.querySelector('#nav [data-do=go-download]')","Footer opens updates");
                await Expect("document.querySelectorAll('[data-do=auto]').length===1 && document.querySelectorAll('[data-do=autoApp]').length===1","Separate update switches");
                foreach (bool enabled in new[] {true,false})
                {
                    await browser.ExecuteScriptAsync("document.querySelector('[data-do=auto]').click()");
                    string value = enabled ? "true" : "false";
                    await Expect($"!waiting && state.auto==={value} && !state.autoApp && document.querySelector('[data-do=auto]').getAttribute('aria-checked')==='{value}'","Flowseal auto checks");
                    if (project.Auto != enabled) throw new Exception("Auto setting not saved");
                }
                File.AppendAllText(log,"Update switches passed\n");
                await browser.ExecuteScriptAsync("go('tune');$('toast').hidden=true");
                var list="lists/"+ZapretProfile.UserLists[0];
                project.Write(list, "test-"+Guid.NewGuid().ToString("N"));
                await Expect("!$('toast').hidden && $('toast').textContent===applyNotice","List write");
                await browser.ExecuteScriptAsync("$('toast').hidden=true");
                project.Write(list,project.Read(list));
                await Task.Delay(700);
                await Expect("$('toast').hidden","Identical list");
                await browser.ExecuteScriptAsync("perform('game',{mode:state.game,tcp:state.tcp,udp:state.udp})");
                await Expect("!waiting && $('toast').hidden","Same settings");
                await browser.ExecuteScriptAsync("perform('game',{mode:state.game==='tcp'?'all':'tcp',tcp:state.tcp,udp:state.udp})");
                await Expect("!waiting && !$('toast').hidden && $('toast').textContent===applyNotice","Changed settings");
                await browser.ExecuteScriptAsync("go('home');$('toast').hidden=true;state.external=[]");
                await Expect("!$('refresh') && !$('title').textContent && !document.querySelector('.summary button')","No manual refresh");
                await browser.ExecuteScriptAsync("state.version='test';refreshOnReturn()");
                await Expect("state.version!=='test' && !refreshing && !waiting && !modal.open","Refresh on activation");

                foreach (var (ui,flow,count) in new[]{("","",0),("1.0.6","",1),("","2.1.0",1),("","",0),("1.0.6","2.1.0",2)})
                {
                    await browser.ExecuteScriptAsync($"go('home');appVersionAvailable='{ui}';nextVersion='{flow}';refreshOffers()");
                    await Expect("!document.querySelector('#offers,.release,[data-do=offer],[data-do=offerApp]') && !modal.open","No offers on overview");
                    await browser.ExecuteScriptAsync("document.querySelector('#foot [data-do=go-download]').click()");
                    await Expect($"document.querySelectorAll('[data-do=offerApp],[data-do=offer]').length==={count}","One install button per component");
                    await Expect($"document.querySelectorAll('#offers .release').length==={count}","Offer count");
                    await Expect($"document.querySelectorAll('#foot .has-update').length==={(count==0 ? 0 : 1)}","Sidebar update indicator");
                    if (count>0)
                    {
                        await Expect("getComputedStyle(document.querySelector('#foot .has-update svg')).color==='rgb(100, 237, 196)'","Highlighted update icon");
                        if (ui!="") await Expect("document.querySelector('#foot .has-update').title.includes('Zapret UI')","UI tooltip");
                        if (flow!="") await Expect("document.querySelector('#foot .has-update').title.includes('Flowseal')","Flowseal tooltip");
                    }
                }
                File.AppendAllText(log,"Navigation, refresh, network lists and update indicator passed\n");
                await browser.ExecuteScriptAsync("document.querySelector('#offers [data-do=offerApp]').click()");
                await Expect("modal.open && modal.innerText.includes('Zapret UI')","Offer confirmation");
                await browser.ExecuteScriptAsync("modal.close();appInfo=appOfferLabel()+' доступна для установки';checkInfo='Доступна версия '+nextVersion;refreshOffers()");
                await Expect("!modal.open && document.querySelectorAll('#offers button').length===2","Offer cancellation");
                await Task.Delay(220);
                await CaptureWindow(browser,"offers");
                await browser.ExecuteScriptAsync("go('home')");
                await Expect("!$('offers') && document.querySelector('#foot .has-update')","Overview after postponement");
                await browser.ExecuteScriptAsync("go('download')");
                await Expect("document.querySelectorAll('#offers button').length===2","Offers restored after navigation");
                File.AppendAllText(log,"Updates page and overview separation passed\n");
                await browser.ExecuteScriptAsync("perform('updateApp',{version:'missing'})");
                await Expect("!waiting && $('toast').className==='bad'","Missing release");
                if (!Visible || Application.OpenForms.OfType<UpdateSplash>().Any()) throw new Exception("Splash after error");
                await browser.ExecuteScriptAsync("$('toast').hidden=true");
                foreach(var app in new[]{true,false})
                {
                    var splash=StartSplash(app);
                    if (Visible || !splash.Visible) throw new Exception("Main window is still visible");
                    splash.UpdatePercent(63);
                    splash.Refresh();
                    if (splash.Percent!=63) throw new Exception("Download progress");
                    using var frame=new Bitmap(splash.Width,splash.Height);
                    splash.DrawToBitmap(frame,splash.ClientRectangle);
                    frame.Save(Path.Combine(AppContext.BaseDirectory,app?"splash.png":"flow-splash.png"),System.Drawing.Imaging.ImageFormat.Png);
                    FinishSplash(splash);
                    if(!Visible || !splash.IsDisposed) throw new Exception("Failed to restore main window");
                }
                await browser.ExecuteScriptAsync("modal.close();appVersionAvailable=nextVersion='';go('home')");
                File.AppendAllText(log,"Notification, card and splash checks passed\n");
                const string demo = """
                    state.status='absent';state.process=false;state.external=[];state.hasLeftovers=false;state.driver='absent';state.installed='';
                    state.game='disabled';state.ip='none';state.reports={count:1,date:'2026-12-15 12:00',reason:'',
                      top:['general (ALT7)','general (ALT14)','general (ALT)','general (ALT3)','general (ALT2)'].map((name,i)=>({name,ping:20+i*1.25,targets:16,ok:36}))};
                    selected=state.reports.top[0].name;render();
                    """;
                const string limited = """
                    state.reports.top.forEach(r=>{r.ok=23;r.unsupported=13});render();
                    !document.querySelector('.ratings,.quick,.status') &&
                    document.querySelectorAll('#content > *').length===1 &&
                    document.querySelector('.launch [data-do=tests]') &&
                    document.querySelector('.hero [data-do=install]').textContent==='Подключить' &&
                    document.querySelectorAll('#strategy optgroup:first-child option').length===5 &&
                    document.querySelector('#strategy optgroup').label.includes('доступным проверкам')
                    """;
                if (await browser.ExecuteScriptAsync(demo+limited) != "true")
                    throw new Exception("Missing results for supported checks");
                await Expect("document.querySelector('.hero .tag').textContent==='Ядро v'+state.version && !document.querySelector('#foot .version')","Version and sidebar");
                const string footerOrder = """
                    (() => {
                        const [line,repo,updates,dir] = document.querySelectorAll('#foot > *');
                        return line?.tagName==='HR' && repo?.dataset.do==='open-repo' && dir?.dataset.do==='open-folder'
                            && line.getBoundingClientRect().bottom < repo.getBoundingClientRect().top
                            && updates?.dataset.do==='go-download' && repo.getBoundingClientRect().bottom < updates.getBoundingClientRect().top
                            && updates.getBoundingClientRect().bottom < dir.getBoundingClientRect().top
                            && dir.getBoundingClientRect().bottom <= innerHeight;
                    })()
                    """;
                await Expect(footerOrder,"Sidebar order");
                File.AppendAllText(log,"Partial coverage ranking passed\n");
                await CaptureWindow(browser,"supported");
                foreach (var (name, command) in new[]{
                    ("home",demo),
                    ("strategy", "document.getElementById('strategy').showPicker();document.getElementById('strategy').matches(':open')"),
                    ("pick","$('strategy').selectedIndex=1;$('strategy').dispatchEvent(new Event('change'));selected"),
                    ("tests","action('tests').then(()=>document.getElementById('all')?.click())"),
                    ("diagnostics","modal.close();action('diagnostics')"),
                    ("settings","modal.close();go('tune')"),("game","action('game')"),
                    ("game-options","document.getElementById('mode').showPicker();document.getElementById('mode').matches(':open')"),
                    ("updates","modal.close();state.auto=state.autoApp=true;appInfo=checkInfo='Установлена последняя версия';go('download')"),
                    ("app-offer","appVersionAvailable='1.0.6';offerApp()"),
                    ("app-decline","modal.querySelector('.actions button').click();appVersionAvailable='';modal.open"),
                    ("tools","go('tool')"),
                    ("installed",demo+"go('home');state.status='running';state.process=true;state.driver='running';state.installed=selected;render();document.querySelector('[data-do=disconnect]').textContent"),
                    ("stopped","state.status='absent';state.installed='';state.process=false;state.driver='stopped';render();document.querySelector('[data-do=install]').textContent"),
                    ("offer","state.process=false;nextVersion='2.1.0';offer()"),
                    ("decline","modal.querySelector('.actions button').click();modal.open"),
                    ("narrow","refreshOffers();document.getElementById('strategy').showPicker()")
                })
                {
                    if (name == "narrow") ClientSize = new Size(820 * DeviceDpi / 96, 570 * DeviceDpi / 96);
                    File.AppendAllText(log, name+" "+await browser.ExecuteScriptAsync(command)+"\n");
                    if (name is "installed" or "stopped")
                    {
                        await Expect("progress>0 && progress<1", "Animated transition "+name);
                        await Expect(name=="installed" ? "progress===1" : "progress===0", "Animation endpoint "+name);
                        File.AppendAllText(log,"Animation passed "+name+"\n");
                    }
                    if (name is "home" or "pick")
                        await Expect("""
                            (() => {
                                const select = $('strategy'), r = select.closest('label').getBoundingClientRect();
                                return [10,r.width/2,r.width-20].every(x =>
                                    [10,r.height/2,r.height-10].every(y =>
                                        document.elementFromPoint(r.left+x,r.top+y)===select));
                            })()
                            ""","Full strategy card hit area");
                    if (name == "installed")
                    {
                        await Expect("document.querySelector('[data-do=disconnect]').textContent==='Отключиться' && !document.querySelector('#content .card')","Single disconnect control");
                        await Expect("document.querySelector('[data-do=disconnect] rect')?.getBoundingClientRect().width>9 && getComputedStyle(document.querySelector('[data-do=disconnect] rect')).fill!=='none'","Stop icon");
                        File.AppendAllText(log,"Version, sidebar and stop icon passed\n");
                    }
                    await Task.Delay(300);
                    File.AppendAllText(log, await browser.ExecuteScriptAsync("document.body.innerText.slice(0,450)")+"\n");
                    CheckCorners();
                    if (name == "narrow")
                    {
                        await Expect(footerOrder,"Narrow sidebar order");
                        File.AppendAllText(log,"Sidebar order in both layouts passed\n");
                    }
                    await CaptureWindow(browser,name);
                    if (name is "stopped" or "narrow")
                    {
                        await browser.ExecuteScriptAsync("toast('Проверка положения уведомления')");
                        await Expect("""
                            (() => {
                                const t=$('toast').getBoundingClientRect(), m=document.querySelector('main').getBoundingClientRect();
                                return t.width>0 && Math.abs(t.left+t.right-m.left-m.right)<2;
                            })()
                            ""","Toast centered in main panel");
                        await browser.ExecuteScriptAsync("$('toast').hidden=true");
                    }
                    if (name=="tools")
                        await Expect("!document.querySelector('[data-do=remove]') && !$('content').innerText.includes('Полная очистка')","No manual cleanup");
                }
                CheckFrame();
                File.AppendAllText(log, "Rounded corners, edges and sizing checks passed\nFrame checks passed\n");
                FormClosed += (_,_) => File.AppendAllText(log, "Close passed\n");
                close.PerformClick();
            }
            catch(Exception e) { File.AppendAllText(log, e.ToString()); Close(); }
        };
    }
}
