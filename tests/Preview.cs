using Microsoft.Web.WebView2.Core;
namespace Zapret;
internal sealed partial class VpnController
{
    internal string DemoUser=Guid.NewGuid().ToString();
    internal void UseTestSubscriptions()=>SubscriptionTransport=()=>new DemoSubscription(DemoUser);

    sealed class DemoSubscription(string user) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            var url=req.RequestUri!;
            if (url.Host=="demo.example" && url.AbsolutePath=="/favicon.ico")
            {
                const string svg="<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect width='32' height='32' rx='8' fill='#65e8c1'/><path d='M6 22 13 8l5 8 3-5 5 11Z' fill='#103033'/></svg>";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(svg) });
            }
            if (url.Host!="demo.example" || url.Port!=2096 || url.AbsolutePath is not ("/first" or "/api/sub/second"))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            bool first=url.AbsolutePath=="/first";
            var title=first?"Домашняя сеть":"Рабочая сеть";
            var host=first?"paris":"moscow";
            string data=$"vless://{user}@{host}.example:443?security=tls#"+(first?"Paris":"Россия · Москва");
            var result=new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(data) };
            result.Headers.TryAddWithoutValidation("profile-title","base64:"+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(title)));
            return Task.FromResult(result);
        }
    }
}

internal static partial class Program
{
    static partial void SelectTestProfile(ref Project project)
    {
        project = new Project(Path.Combine(AppContext.BaseDirectory, "preview-profile"));
        project.Prepare();
        project.Write(Project.DisableAppChecks,"disabled");
        File.Delete(project.PathOf(Project.Automatic));
        File.Delete(project.XrayChecks);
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
        vpn.UseTestSubscriptions();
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
                await Expect("!state.autoXray && !xrayChecking && xrayInfo.includes('не выполнялась') && document.querySelector('[data-do=autoXray]').getAttribute('aria-checked')==='false'","Xray auto off by default");
                foreach (bool enabled in new[]{true,false})
                {
                    await browser.ExecuteScriptAsync("document.querySelector('[data-do=autoXray]').click()");
                    await Expect($"!waiting && state.autoXray==={enabled.ToString().ToLowerInvariant()} && !state.auto && !state.autoApp","Independent Xray toggle");
                    if (File.Exists(project.XrayChecks)!=enabled) throw new Exception("Xray switch not saved");
                }
                await CaptureWindow(browser,"updates-xray");
                await browser.ExecuteScriptAsync("window.originalCall=call;call=(cmd,...args)=>cmd==='checkXray'?Promise.resolve({version:'27.1.1'}):originalCall(cmd,...args);document.querySelector('[data-do=checkXray]').click()");
                await Expect("modal.open && modal.innerText.includes('Xray-core') && document.querySelector('#foot .has-update').title.includes('Xray-core')","Manual Xray offer");
                await browser.ExecuteScriptAsync("modal.close();call=originalCall;delete window.originalCall");
                await Expect("!modal.open && document.querySelector('[data-do=offerXray]')","Postponed Xray update");
                await CaptureWindow(browser,"offer-xray");
                await browser.ExecuteScriptAsync("xrayInfo='Проверка ещё не выполнялась';xrayAvailable='';refreshOffers()");
                File.AppendAllText(log,"Update switches passed\n");
                await browser.ExecuteScriptAsync("go('tune');$('toast').hidden=true");
                var list="lists/"+Project.UserLists[0];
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

                foreach (var (ui,flow,count) in new[]{("","",0),("1.0.5","",1),("","2.1.0",1),("","",0),("1.0.5","2.1.0",2)})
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
                foreach(var kind in new[]{"app","flow","xray"})
                {
                    var splash=StartSplash(kind=="app",kind=="xray");
                    if (kind=="xray" && !splash.Text.Contains("Xray-core")) throw new Exception("Xray splash title");
                    if (Visible || !splash.Visible) throw new Exception("Main window is still visible");
                    splash.UpdatePercent(63);
                    splash.Refresh();
                    if (splash.Percent!=63) throw new Exception("Download progress");
                    using var frame=new Bitmap(splash.Width,splash.Height);
                    splash.DrawToBitmap(frame,splash.ClientRectangle);
                    frame.Save(Path.Combine(AppContext.BaseDirectory,kind=="app"?"splash.png":kind+"-splash.png"),System.Drawing.Imaging.ImageFormat.Png);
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
                await browser.ExecuteScriptAsync("""
                    refreshing=true;state.status='absent';state.installed='';render();
                    window.realCall=call; window.switchCalls=[];
                    call=async (cmd,p)=>{
                      switchCalls.push([cmd,p?.previous,p?.strategy]);
                      if(cmd!=='switchStrategy')throw Error('Unexpected command');
                      return {state:{...state,installed:p.strategy}};
                    };
                    window.chooseStrategy=i=>{const el=$('strategy');el.value=i?'general (ALT14)':'general (ALT7)';el.dispatchEvent(new Event('change'))};
                    chooseStrategy(1);
                    """);
                await Expect("selected==='general (ALT14)' && !switchCalls.length","Offline selection");
                await browser.ExecuteScriptAsync("state.installed=selected;state.status='running';render();chooseStrategy(0)");
                await Expect("!waiting && selected===state.installed && selected==='general (ALT7)' && switchCalls.length===1 && switchCalls[0].join('|')==='switchStrategy|general (ALT14)|general (ALT7)'","Active strategy change");
                await browser.ExecuteScriptAsync("chooseStrategy(0)");
                await Expect("switchCalls.length===1","No duplicate switch");
                await browser.ExecuteScriptAsync("refreshing=false;call=realCall;delete window.realCall;delete window.chooseStrategy;delete window.switchCalls;"+demo);
                File.AppendAllText(log,"Strategy switch passed\n");
                await browser.ExecuteScriptAsync("go('vpn')");
                await Expect("document.querySelector('.vpn-hero .globe') && document.querySelectorAll('#nav button').length===7","VPN navigation");
                const string vpnLayout="(()=>{const box=s=>document.querySelector('.vpn-hero '+s).getBoundingClientRect();return $('title').parentElement.hidden && box('.vpn-server').bottom<=box('.globe').top && box('.globe').bottom<=box('.primary').top && box('.primary').bottom<box('.launch').top && box('.launch').bottom<=innerHeight && document.querySelectorAll('.vpn-hero .launch button').length===2})()";
                await Expect(vpnLayout,"VPN layout");
                await CaptureWindow(browser,"vpn");
                await browser.ExecuteScriptAsync("document.querySelector('[data-do=\"net:mode:foreign\"]').click()");
                await Expect("!waiting && net.mode==='foreign' && document.querySelector('.launch [aria-pressed=true]').innerText.includes('Зарубежный')","Foreign VPN");
                await browser.ExecuteScriptAsync("go('routes')");
                await Expect("!document.querySelector('[data-do^=\"net:mode:\"],[data-do=\"net:zones\"]') && $('content').innerText.includes('Только выбранные') && $('content').innerText.includes('Зарубежный')","No overrides for foreign mode");
                await browser.ExecuteScriptAsync("go('vpn')");
                await browser.ExecuteScriptAsync("document.querySelector('[data-do=\"net:mode:selected\"]').click()");
                await Expect("!waiting && net.mode==='selected'","Selective VPN");
                await browser.ExecuteScriptAsync("go('vpn');document.querySelector('[data-do=\"net:ports\"]').click()");
                await Expect("modal.open && $('v-http') && $('v-socks')","VPN ports");
                await browser.ExecuteScriptAsync("modal.close()");
                await browser.ExecuteScriptAsync("action('net:import')");
                await Expect("modal.open && $('v-import') && !$('v-agent')","VPN import");
                await browser.ExecuteScriptAsync("$('v-import').value='vless://'+'"+Guid.NewGuid()+"'+'@paris.example:443?security=tls&support-x25519mlkem768=true#Paris\\nvless://'+'"+Guid.NewGuid()+"'+'@sg.example:443?security=tls#SG%20Singapore';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && $('v-pick') && !modal.innerHTML.includes('vless:')","VPN import preview");
                await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && !modal.open && page==='servers' && net.servers.some(s=>s.name==='Paris')","VPN import saved");
                await browser.ExecuteScriptAsync("go('vpn')");
                await Expect(vpnLayout+" && document.querySelector('.vpn-server').innerText.includes('Paris')","VPN profile");
                await CaptureWindow(browser,"vpn-profile");
                await browser.ExecuteScriptAsync("window.demoLive=net.live;net.live={...net.live,connected:true,id:net.selected};render()");
                await Expect("document.querySelectorAll('.vpn-online .launch button:disabled').length===2 && document.querySelector('.vpn-online .primary').innerText.includes('Отключиться')","VPN connected layout");
                await CaptureWindow(browser,"vpn-connected");
                await browser.ExecuteScriptAsync("net.live=window.demoLive;delete window.demoLive;render();document.querySelector('.vpn-server').click()");
                await Expect("page==='servers'","Server shortcut");
                await browser.ExecuteScriptAsync("go('vpn');document.querySelector('.vpn-hero .primary').click()");
                await Expect("modal.open && modal.innerText.includes('Нет правил VPN')","Empty selective mode");
                await browser.ExecuteScriptAsync("modal.close();go('servers')");
                await Expect("$('v-country') && document.querySelectorAll('.row .v-flag').length===2 && document.querySelector('.v-flag[data-cc=FR]').title==='Франция' && getComputedStyle(document.querySelector('.v-flag[data-cc=SG]')).backgroundImage.startsWith('url')","Server countries");
                await CaptureWindow(browser,"vpn-servers");
                await browser.ExecuteScriptAsync("$('v-country').value='FR';$('v-country').dispatchEvent(new Event('change',{bubbles:true}))");
                await Expect("$('content').innerText.includes('Paris') && !$('content').innerText.includes('Singapore')","Country filter");
                await browser.ExecuteScriptAsync("netAction('net:delete:'+net.servers.at(-1).id);modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.servers.length===1","Second server removed");
                await browser.ExecuteScriptAsync("netAction('net:delete:'+net.servers.at(-1).id);modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && !modal.open && net.servers.length===0","VPN import removed");
                foreach (var (suffix,title) in new[]{("first","Домашняя сеть"),("api/sub/second","Рабочая сеть")})
                {
                    await browser.ExecuteScriptAsync("action('net:import');$('v-import').value='https://demo.example:2096/"+suffix+"';modal.querySelector('form').requestSubmit()");
                    await Expect("!waiting && $('v-sub-name')?.value==='"+title+"' && $('v-pick') && !$('v-interval') && !$('v-loss')","Subscription preview title");
                    await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                    await Expect("!waiting && !modal.open && net.sources.some(s=>s.name==='"+title+"')","Subscription added");
                }
                await Expect("net.sources.length===2 && net.servers.length===2 && document.querySelector('.row .v-place .v-flag[data-cc=RU]') && !Array.from(document.querySelectorAll('.card .row h3')).some(h=>h.innerText.includes('Россия'))&&$('v-country')&&$('content').innerText.includes('Paris')","Second subscription flag");
                await browser.ExecuteScriptAsync("action('net:source:'+net.sources[1].id)");
                await Expect("!$('content').innerText.includes('Paris')&&$('content').innerText.includes('Москва')","Filter by explicit source only");
                await browser.ExecuteScriptAsync("action('net:source:'+net.sources[1].id)");
                await Task.Delay(180);
                await Expect("document.querySelectorAll('.card:first-child img.v-favicon').length===2 && !document.querySelector('.card:first-child .v-flag,.card:first-child .row p') && document.querySelectorAll('.card:first-child .row h3')[0].innerText==='Домашняя сеть'","Title and favicon only");
                await CaptureWindow(browser,"vpn-subscriptions");
                await browser.ExecuteScriptAsync("action('net:rename:'+net.sources[1].id);$('v-sub-name').value='Мой профиль';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && !modal.open && net.sources[1].name==='Мой профиль'","Rename subscription");
                await browser.ExecuteScriptAsync("action('net:refresh:'+net.sources[1].id)");
                await Expect("!waiting && $('v-sub-name')?.value==='Мой профиль'","Custom title on refresh");
                await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.sources.length===2&&net.sources[1].name==='Мой профиль'&&!('interval' in net.sources[1])","Refresh keeps name");
                vpn.DemoUser=Guid.NewGuid().ToString();
                await browser.ExecuteScriptAsync("window.testChoice=net.selected;action('net:import');$('v-import').value='https://demo.example:2096/first';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && $('v-sub-name')?.value==='Домашняя сеть' && $('v-pick') && !$('v-interval') && !$('v-loss')","Second account at same URL");
                await browser.ExecuteScriptAsync("$('v-sub-name').value='Второй профиль'");
                await Task.Delay(180);
                await CaptureWindow(browser,"vpn-import");
                await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.servers.length===3&&net.sources.length===3&&net.selected===window.testChoice","New profile keeps original server");
                await browser.ExecuteScriptAsync("action('net:refresh:'+net.sources[0].id)");
                await Expect("!waiting&&$('v-loss')&&modal.innerText.includes('Обновление подписки')&&modal.innerText.includes('Paris')","Removal prompt on explicit refresh");
                await browser.ExecuteScriptAsync("modal.close()");
                await Expect("!waiting&&!modal.open&&net.servers.length===3&&net.selected===window.testChoice","Cancel keeps original");
                File.AppendAllText(log,"Separate import for same URL, manual refresh and cancel passed\n");
                for (int count=2;count>=0;count--)
                {
                    await browser.ExecuteScriptAsync("action('net:unsubscribe:'+net.sources.at(-1).id);modal.querySelector('form').requestSubmit()");
                    await Expect("!waiting&&!modal.open&&net.sources.length==="+count,"Remove test subscription");
                }
                File.AppendAllText(log,"Two subscriptions, title, flag, refresh and exact path passed\n");
                await browser.ExecuteScriptAsync("action('net:import');$('v-import').value='https://demo.example:2096/first\\nhttps://demo.example:2096/api/sub/second';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&$('v-sub-name-1')?.value==='Домашняя сеть'&&$('v-sub-name-2')?.value==='Рабочая сеть'&&!$('v-loss')&&$('v-pick')","Bulk preview");
                await Task.Delay(180);
                await CaptureWindow(browser,"vpn-pair");
                await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.servers.length===2&&net.sources.length===2&&!sourceFilter&&$('content').innerText.includes('Paris')&&$('content').innerText.includes('Москва')","Both profiles visible");
                await Expect("document.querySelectorAll('[data-do=\"net:import\"]').length===1 && !document.querySelector('#content [data-do=\"net:import\"]')","No extra import with subscriptions");
                await CaptureWindow(browser,"servers-header");
                for (int count=1;count>=0;count--)
                {
                    await browser.ExecuteScriptAsync("action('net:unsubscribe:'+net.sources.at(-1).id);modal.querySelector('form').requestSubmit()");
                    await Expect("!waiting&&!modal.open&&net.sources.length==="+count,"Remove test pair");
                }
                File.AppendAllText(log,"Two subscription URLs in one paste passed\n");
                await Expect("document.querySelectorAll('[data-do=\"net:import\"]').length===1 && document.querySelector('#v-head [data-do=\"net:import\"]')","Only header imports");
                await browser.ExecuteScriptAsync("document.querySelector('#v-head button').click()");
                await Expect("modal.open && $('v-import')","Header import opens");
                await browser.ExecuteScriptAsync("modal.close();go('routes')");
                await Expect("document.querySelectorAll('.rule-kinds button').length===2 && document.querySelectorAll('[data-do=\"net:rule\"]').length===1 && document.querySelector('.rule-panel .primary').getBoundingClientRect().left>document.querySelector('.rule-kinds').getBoundingClientRect().right","Shared add button on right");
                await browser.ExecuteScriptAsync("document.querySelector('.rule-panel .primary').click()");
                await Expect("modal.open && $('v-site') && !$('v-app') && !$('v-kind') && $('v-first') && $('v-backup')","Site rule form");
                await browser.ExecuteScriptAsync("$('v-site').value='https://example.com/abc';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && !modal.open && net.rules.some(r=>r.target==='example.com')","VPN rule saved");
                await CaptureWindow(browser,"vpn-routes");
                await browser.ExecuteScriptAsync("document.querySelector('[data-do=\"net:ruleKind:app\"]').click()");
                await Expect("!$('content').innerText.includes('example.com') && document.querySelector('.rule-kinds [aria-pressed=true]').innerText.includes('Приложение')","Applications filter");
                await browser.ExecuteScriptAsync("document.querySelector('.rule-panel .primary').click()");
                await Expect("modal.open && $('v-app') && !$('v-site') && !$('v-kind') && document.querySelector('[data-do=\"net:pick\"]')","Application form");
                await CaptureWindow(browser,"vpn-add-app");
                await browser.ExecuteScriptAsync("$('v-app').value='C:/Apps/Test.exe';$('v-ports').value='443';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.rules.some(r=>r.kind==='app'&&r.ports==='443') && $('content').innerText.includes('Test.exe') && !$('content').innerText.includes('example.com')","Application rule saved");
                await CaptureWindow(browser,"vpn-routes-app");
                await browser.ExecuteScriptAsync("document.querySelector('.rule-panel [data-do^=\"net:rule:\"]').click()");
                await Expect("modal.open && $('v-app').value.endsWith('Test.exe') && $('v-ports').value==='443'","Edit application");
                await browser.ExecuteScriptAsync("modal.close();document.querySelector('.rule-panel [data-do^=\"net:remove:\"]').click();modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.rules.length===1","Remove application");
                await browser.ExecuteScriptAsync("document.querySelector('[data-do=\"net:ruleKind:site\"]').click()");
                await Expect("$('content').innerText.includes('example.com')","Restore sites filter");
                await browser.ExecuteScriptAsync("netAction('net:remove:'+net.rules.at(-1).id);modal.querySelector('form').requestSubmit()");
                await Expect("!waiting && !modal.open && net.rules.length===0","VPN rule removed");
                var testBrowser=System.Text.Json.JsonSerializer.Serialize(VpnController.Browsers().FirstOrDefault()??Application.ExecutablePath);
                await browser.ExecuteScriptAsync("go('proxy');browsers=[];render();document.querySelector('#v-head button').click()");
                await Expect("modal.open && $('px-host') && !$('px-browser') && $('px-name')","Add proxy without auto detection");
                await browser.ExecuteScriptAsync("modal.close();browsers=["+testBrowser+"];render()");
                await Task.Delay(180);
                await CaptureWindow(browser,"proxy-page");
                await browser.ExecuteScriptAsync("document.querySelector('#v-head button').click()");
                await Expect("modal.open && $('px-pass') && $('px-server').hidden && !$('px-where') && $('px-type').value==='http'","Proxy profile");
                await Task.Delay(180);
                await Expect("!$('px-browser') && !$('px-assign')","Browser-independent proxy form");
                await CaptureWindow(browser,"proxy-settings");
                await browser.ExecuteScriptAsync("$('px-name').value='Рабочий';$('px-host').value='proxy.example';$('px-port').value='8080';$('px-user').value='fixture';$('px-pass').value='example';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.proxies.length===0&&net.library.length===1&&net.library[0].hasAuth&&!('password' in net.library[0])","Save proxy");
                await CaptureWindow(browser,"proxy-library");
                await browser.ExecuteScriptAsync("action('net:assign:0')");
                await Expect("modal.open && $('px-assign').value===net.library[0].id && !$('px-pass')","Assign saved proxy");
                await CaptureWindow(browser,"proxy-assign");
                await browser.ExecuteScriptAsync("modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.proxies.length===1&&net.proxies[0].id===net.library[0].id","Saved proxy assigned");
                await browser.ExecuteScriptAsync("action('net:domains:0');$('px-in').value='https://www.wowhead.com/';$('px-in-add').click();$('px-in').value='*.WWW.WOWHEAD.COM wowhead.com *.t.me';$('px-in-add').click()");
                await Expect("modal.open && !$('px-pass') && !$('px-where') && !$('px-out') && !modal.innerText.includes('Исключени') && $('px-in-list').innerText.includes('*.wowhead.com') && !$('px-in-list').innerText.includes('www.wowhead.com') && document.querySelectorAll('#px-in-list [data-remove]').length===2","Separate domain editor");
                await Task.Delay(180);
                await CaptureWindow(browser,"proxy-domains");
                await browser.ExecuteScriptAsync("document.querySelector('#px-in-list [data-remove]').click();modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.proxies[0].domains[0]==='*.t.me'&&net.proxies[0].hasAuth","Domain scope preserved auth");
                await browser.ExecuteScriptAsync("action('net:domains:0');document.querySelector('#px-in-list [data-remove]').click();modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&!net.proxies[0].domains.length&&net.proxies[0].hasAuth","Empty proxy list");
                await browser.ExecuteScriptAsync("action('net:domains:0');$('px-in').value='https://web.telegram.org/';$('px-in-add').click()");
                await Expect("$('px-in-list').innerText.trim()==='*.web.telegram.org'&&!modal.querySelector('[data-subdomains],.v-domain-help')","Automatically include subdomains");
                await browser.ExecuteScriptAsync("$('px-in').value='WEB.TELEGRAM.ORG *.web.telegram.org';$('px-in-add').click()");
                await Expect("$('px-in-list').children.length===1","One entry per domain");
                await Task.Delay(170);
                await CaptureWindow(browser,"telegram-domains");
                await browser.ExecuteScriptAsync("$('px-in').value='https://WWW.shop.example.com/items?sort=1';modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.proxies[0].domains.join()==='*.web.telegram.org,*.shop.example.com'","Save URL without clicking Add");
                await browser.ExecuteScriptAsync("window.realXray=net.live.xrayVersion;net.live.xrayVersion='26.12.31';automaticProxy(0)");
                await Expect("modal.open && !modal.innerText.includes('GeoSite')","Installed Xray in proxy confirmation");
                await browser.ExecuteScriptAsync("modal.close();net.live.xrayVersion='';automaticProxy(0)");
                await Expect("modal.open && modal.innerText.includes('GeoSite')","Proxy download notice");
                await browser.ExecuteScriptAsync("modal.close();net.live.xrayVersion=realXray;delete window.realXray;action('net:domains:0')");
                await Expect("$('px-in-list').children.length===2&&$('px-in-list').innerText.includes('*.shop.example.com')","Generic mask after reopening");
                await Task.Delay(170);
                await CaptureWindow(browser,"proxy-domain-masks");
                await browser.ExecuteScriptAsync("$('px-in-list').querySelector('[data-remove]').click()");
                await Expect("$('px-in-list').children.length===1&&!$('px-in-list').innerText.includes('telegram')","Delete one mask");
                await browser.ExecuteScriptAsync("modal.close();action('net:forget:0');modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.proxies.length===0&&net.library.length===1","Unlink browser profile");
                await browser.ExecuteScriptAsync("action('net:deleteProxy:'+net.library[0].id);modal.querySelector('form').requestSubmit()");
                await Expect("!waiting&&!modal.open&&net.library.length===0","Delete saved proxy");
                await browser.ExecuteScriptAsync("modal.close();go('home')");
                File.AppendAllText(log,"VPN navigation passed\n");
                foreach (var (name, command) in new[]{
                    ("home",demo),
                    ("strategy", "document.getElementById('strategy').showPicker();document.getElementById('strategy').matches(':open')"),
                    ("pick","$('strategy').selectedIndex=1;$('strategy').dispatchEvent(new Event('change'));selected"),
                    ("tests","action('tests').then(()=>document.getElementById('all')?.click())"),
                    ("diagnostics","modal.close();action('diagnostics')"),
                    ("settings","modal.close();go('tune')"),("game","action('game')"),
                    ("game-options","document.getElementById('mode').showPicker();document.getElementById('mode').matches(':open')"),
                    ("updates","modal.close();state.auto=state.autoApp=true;appInfo=checkInfo='Установлена последняя версия';go('download')"),
                    ("app-offer","appVersionAvailable='1.0.5';offerApp()"),
                    ("app-decline","modal.querySelector('.actions button').click();appVersionAvailable='';modal.open"),
                    ("tools","go('tool')"),
                    ("installed",demo+"go('home');state.status='running';state.process=true;state.driver='running';state.installed=selected;render();document.querySelector('[data-do=disconnect]').textContent"),
                    ("stopped","state.status='absent';state.installed='';state.process=false;state.driver='stopped';render();document.querySelector('[data-do=install]').textContent"),
                    ("offer","state.process=false;nextVersion='2.1.0';offer()"),
                    ("decline","modal.querySelector('.actions button').click();modal.open"),
                    ("narrow","refreshOffers();document.getElementById('strategy').showPicker()")
                })
                {
                    if (name == "narrow")
                    {
                        ClientSize = new Size(820 * DeviceDpi / 96, 570 * DeviceDpi / 96);
                        await browser.ExecuteScriptAsync("go('vpn')");
                        await Expect("document.querySelector('#foot button:last-child').getBoundingClientRect().bottom<=innerHeight","VPN narrow navigation");
                        await Expect(vpnLayout,"VPN narrow layout");
                        await CaptureWindow(browser,"vpn-narrow");
                        await browser.ExecuteScriptAsync("go('home')");
                    }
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
                if (!ToTray(true,false,false,CloseReason.UserClosing) || ToTray(false,false,false,CloseReason.UserClosing) ||
                    ToTray(true,true,false,CloseReason.UserClosing) || ToTray(true,false,true,CloseReason.UserClosing) ||
                    ToTray(true,false,false,CloseReason.WindowsShutDown)) throw new Exception("Tray close policy");
                await browser.ExecuteScriptAsync("modal.close();go('home');networkEvent({...net.live,connected:true,browsers:['test']})");
                await Expect("document.querySelectorAll('#nav .v-online').length===2 && document.querySelector('.hero')","Separate network indicators");
                await browser.ExecuteScriptAsync("networkEvent({...net.live,connected:false,browsers:[]})");
                var lab=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","xray-check-"+VpnXray.Version));
                bool withCore=XrayFiles.Valid(lab);
                if (withCore)
                {
                    await vpn.StartTrayFixture(lab);
                    close.PerformClick();
                    if (Visible || !vpn.Active) throw new Exception("Proxy did not stay alive");
                }
                else Hide();
                using (var wake=EventWaitHandle.OpenExisting(@"LocalZapret.UI.Preview.Restore"))
                {
                    wake.Set();
                    for (int i=0;i<30 && !Visible;i++) await Task.Delay(60);
                    if (!Visible) throw new Exception("Second launch signal");
                }
                if (withCore) { await vpn.Stop("fixture"); if (vpn.Active) throw new Exception("Proxy stop failed"); }
                File.AppendAllText(log,"Tray policy, indicators and restore passed\n");
                CheckFrame();
                File.AppendAllText(log, "Rounded corners, edges and sizing checks passed\nFrame checks passed\n");
                FormClosed += (_,_) => File.AppendAllText(log, "Close passed\n");
                close.PerformClick();
            }
            catch(Exception e) { File.AppendAllText(log, e.ToString()); exiting=true; Close(); }
        };
    }
}

internal sealed partial class VpnController
{
    internal async Task StartTrayFixture(string lab)
    {
        int port=XrayProcess.FreePort();
        var config=new { log=new { loglevel="none" },inbounds=new[]{VpnXray.Local(port,"local")},outbounds=new[]{new { protocol="blackhole" }} };
        var core=await XrayProcess.Start(Path.Combine(lab,"xray.exe"),config,false,CancellationToken.None);
        try { await core.Ready(port,CancellationToken.None); }
        catch { core.Dispose(); throw; }
        sessions.Add("fixture",new Session(core,null,"","",port,0));
    }
}
