namespace Zapret;

internal sealed partial class MainWindow
{
    readonly NotifyIcon tray=new();
    readonly ContextMenuStrip trayMenu=new();
    RegisteredWaitHandle? restoreWait;
    bool exiting;

    internal void ListenForRestore(EventWaitHandle signal)
    {
        restoreWait=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
            if (!IsDisposed && IsHandleCreated)
                try { BeginInvoke(new Action(RestoreWindow)); } catch(InvalidOperationException) {}
        },null,Timeout.Infinite,false);
    }

    void RestoreWindow()
    {
        if (exiting || IsDisposed || completeUpdate!=null) return;
        Show();
        if (WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
        Activate();
        BringToFront();
        PublishNetwork();
    }

    void ConfigureTray()
    {
        tray.Icon=Icon??SystemIcons.Application;
        tray.Text="Zapret UI";
        tray.ContextMenuStrip=trayMenu;
        tray.DoubleClick+=(_,_)=>RestoreWindow();
        trayMenu.Opening+=(_,e)=>{
            e.Cancel=false;
            trayMenu.Items.Clear();
            trayMenu.Items.Add("Открыть Zapret UI",null,(_,_)=>RestoreWindow());
            trayMenu.Items.Add(new ToolStripSeparator());
            if (vpn.Connected) trayMenu.Items.Add("Отключить VPN",null,async (_,_)=>await TrayStop("",false)).Enabled=!busy;
            foreach (var key in vpn.BrowserKeys)
                trayMenu.Items.Add("Отключить прокси · "+Path.GetFileNameWithoutExtension(key),null,async (_,_)=>await TrayStop(key,false)).Enabled=!busy;
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Выход",null,async (_,_)=>await TrayStop("",true)).Enabled=!busy;
        };
        vpn.Changed+=PublishNetwork;
        if (VpnStore.Supported) System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged+=AddressChanged;
        FormClosed+=(_,_)=>{
            exiting=true;
            if (VpnStore.Supported) System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged-=AddressChanged;
            restoreWait?.Unregister(null);
            tray.Visible=false;
            tray.Dispose();
            trayMenu.Dispose();
            vpn.Dispose();
        };
    }

    void AddressChanged(object? sender,EventArgs args)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(()=>{ if (vpn.Connected && !busy) PublishNetwork(); })); }
        catch (InvalidOperationException) {}
    }

    void PublishNetwork()
    {
        if (IsDisposed || exiting) return;
        if (!Visible && !vpn.Active && tray.Visible)
        {
            Show();
            Activate();
        }
        tray.Visible=project.IsDesktop && vpn.Active;
        tray.Text=vpn.Connected && !vpn.RouteReady()?"Zapret UI · Проверьте маршрут VPN":vpn.Connected?(vpn.BrowserKeys.Length>0?"Zapret UI · VPN и прокси":"Zapret UI · VPN"):"Zapret UI · Прокси";
        if (!web.IsDisposed && web.CoreWebView2!=null)
            web.CoreWebView2.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(new { network=vpn.Live() }));
    }

    async Task TrayStop(string key,bool all)
    {
        if (busy) return;
        if ((vpn.HasWindow(key) || all && vpn.BrowserKeys.Any(vpn.HasWindow)) &&
            MessageBox.Show("Запросить закрытие отдельных окон браузера Zapret UI и отключить прокси?","Zapret UI",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
        busy=true;
        try
        {
            if (all) foreach (var browser in vpn.BrowserKeys) await vpn.Stop(browser);
            if (all) await vpn.Stop(key);
            else await vpn.Disconnect(key);
            if (all || !vpn.Active && !Visible)
            {
                exiting=true;
                busy=false;
                Close();
            }
        }
        catch (Exception ex) { MessageBox.Show(ex is InvalidDataException?ex.Message:"Не удалось завершить подключение.","Zapret UI"); }
        finally { busy=false; PublishNetwork(); }
    }

    internal static bool ToTray(bool active,bool busy,bool exiting,CloseReason reason)=>
        active && !busy && !exiting && reason==CloseReason.UserClosing;
}
