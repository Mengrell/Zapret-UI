using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Runtime.InteropServices;

namespace Zapret;

internal sealed partial class MainWindow : Form
{
    readonly ZapretProfile project;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(14, 17, 22) };
    readonly VpnController vpn;
    bool busy;
    Action? completeUpdate;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int length);
    internal MainWindow(ZapretProfile project, Action? completeUpdate)
    {
        this.project = project;
        vpn = new VpnController(project.LocalDir);
        this.completeUpdate = completeUpdate;
        if (completeUpdate != null) { Opacity = 0; ShowInTaskbar = false; }
        Text = "Zapret UI";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = web.DefaultBackgroundColor;
        SetUpFrame();
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        ClientSize = new Size(Math.Min(1120 * DeviceDpi / 96, area.Width - 40), Math.Min(Px(748)+TitleHeight+Grip, area.Height - Px(24)));
        MinimumSize = new Size(Math.Min(area.Width, 820 * DeviceDpi / 96), Math.Min(area.Height, 570 * DeviceDpi / 96));
        Controls.Add(web);
        int dark = 1;
        if (OperatingSystem.IsWindowsVersionAtLeast(10)) DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        Shown += Init;
        ConfigureTray();
        ConfigurePreview();
        FormClosing += (_, e) =>
        {
            if (ToTray(vpn.Active,busy,exiting,e.CloseReason))
            {
                e.Cancel=true;
                PublishNetwork();
                Hide();
                return;
            }
            if (!busy || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            MessageBox.Show("Дождитесь окончания операции. После тестов программа восстановит режим IPSet.", Text);
        };
    }
    partial void ConfigurePreview();

    async void Init(object? sender, EventArgs args)
    {
        try
        {
            string data = Path.Combine(project.LocalDir, "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            await web.EnsureCoreWebView2Async(env);
            var core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            if (VpnStore.Supported)
            {
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
            }
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase) && e.Uri != "about:blank";
            core.WebMessageReceived += MessageReceived;
            WatchLists();
            Activated += (_, _) =>
            {
                if (!busy && vpn.Active) PublishNetwork();
                if (!busy && !web.IsDisposed && !IsDisposed)
                    core.PostWebMessageAsJson("{\"activated\":true}");
            };
            if (project.IsDesktop && completeUpdate==null && VpnStore.Supported)
            {
                busy=true;
                try { await vpn.RestoreAutomatic(); }
                finally { busy=false; }
                PublishNetwork();
            }
            core.NavigateToString(WebAssets.Render());
        }
        catch (Exception ex)
        {
            if (completeUpdate == null) MessageBox.Show("Не удалось запустить интерфейс. Проверьте Microsoft Edge WebView2 Runtime.\n" + ex.Message, Text);
            Close();
        }
    }

}
