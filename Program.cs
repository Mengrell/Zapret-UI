using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Zapret;

internal static partial class Program
{
    static partial void SelectTestProfile(ref Project project);
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--stop-strategy",var number,var key] && int.TryParse(number,out int pid))
        {
            try { StrategiesInSession.Stop(pid,key); }
            catch { Environment.ExitCode = 1; }
            return;
        }
        ApplicationConfiguration.Initialize();
        var project = new Project(Project.DataDir);
        SelectTestProfile(ref project);
        // Старый обновлятор запускает EXE без ShellExecute и ждёт сигнала готовности.
        // При перезапуске после обновления сохраняем права родительского процесса.
        if (project.IsDesktop && args.Length == 0)
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            if (!new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                try
                {
                    using var elevated = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                    {
                        UseShellExecute = true, Verb = "runas", WorkingDirectory = AppContext.BaseDirectory
                    });
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Zapret UI"); }
                return;
            }
        }
        string instance = project.IsDesktop ? "Zapret.UI" : "Zapret.UI.Preview";
        using var mutex = new Mutex(false, @"Local\" + instance);
        using var signal = AppRestart.OpenSignal(args);
        bool ownsMutex = false;
        bool Acquire(int wait)
        {
            try { ownsMutex = mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { ownsMutex = true; }
            return ownsMutex;
        }
        void Ready()
        {
            // Сначала сообщаем о готовности окна. Только после этого прежний процесс освободит мьютекс.
            signal!.Set();
            if (!Acquire(15000)) throw new IOException("Не удалось завершить перезапуск Zapret UI.");
            AppRestart.SaveBackup(args[1],project.LocalDir);
        }
        using var restore=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local" + instance + ".Restore");
        if (signal == null && !Acquire(0)) { restore.Set(); return; }
        try
        {
            project.Prepare(AppContext.BaseDirectory);
            if (args is ["--prepare"]) return;
            using var window=new MainWindow(project, signal == null ? null : Ready);
            window.ListenForRestore(restore);
            Application.Run(window);
        }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            if (signal == null) MessageBox.Show(ex.Message, "Zapret");
        }
        finally { if (ownsMutex) mutex.ReleaseMutex(); }
    }
}

internal sealed partial class MainWindow : Form
{
    readonly Project project;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(14, 17, 22) };
    readonly VpnController vpn;
    bool busy;
    Release? available;
    AppRelease? appAvailable;
    XrayRelease? xrayAvailable;
    long checkedAppAt, checkedFlowAt, checkedXrayAt;

    // Если пользователь только что подтвердил предложение, уже есть свежие метаданные и SHA-256.
    static bool NeedsRefresh(long checkedAt) => Environment.TickCount64 - checkedAt >= 30_000;
    Action? completeUpdate;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int length);
    internal MainWindow(Project project, Action? completeUpdate)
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
    static string Resource(string name)
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Zapret.ui." + name)!);
        return reader.ReadToEnd();
    }

    async Task RefreshSubscriptionsAtStartup()
    {
        if (!project.IsDesktop || !VpnStore.Supported) return;
        bool Open()=>!exiting && !IsDisposed && !web.IsDisposed;
        try
        {
            await vpn.RefreshAtStartup(Open,()=>!busy && !dialogOpen && completeUpdate==null,
                ()=>web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { subscriptions=vpn.View() })));
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or JsonException or InvalidDataException) {}
    }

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
            // Метки в шаблоне HTML заменяем встроенными стилями и скриптом, чтобы распространять один EXE.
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
            core.NavigateToString(Resource("index.html").Replace("/*STYLE*/", Resource("style.css")+Resource("flags.css")).Replace("/*SCRIPT*/", Resource("app.js")+"\n"+Resource("vpn.js")));
        }
        catch (Exception ex)
        {
            if (completeUpdate == null) MessageBox.Show("Не удалось запустить интерфейс. Проверьте Microsoft Edge WebView2 Runtime.\n" + ex.Message, Text);
            Close();
        }
    }

    async void MessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (args.Source != "about:blank") return;
        int id = 0;
        bool locked = false;
        UpdateSplash? splash = null;
        void Send(object result)
        {
            if (!IsDisposed && !web.IsDisposed) web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(result));
        }
        try
        {
            using var doc = JsonDocument.Parse(args.WebMessageAsJson);
            var data = doc.RootElement;
            id = data.GetProperty("id").GetInt32();
            string Get(string key) => data.GetProperty(key).GetString() ?? "";
            string cmd = Get("cmd");
            if (cmd == "dialog")
            {
                SetDialogOpen(data.GetProperty("open").GetBoolean());
                return;
            }
            if (cmd == "open")
            {
                string target = Get("target");
                bool init = Project.UserLists.Contains(target) && !File.Exists(project.PathOf("lists/" + target));
                project.Open(target);
                if (init) RememberList(target);
                Send(new { id });
                return;
            }
            if (cmd == "uiReady" && completeUpdate != null)
            {
                completeUpdate();
                completeUpdate = null;
                if (project.IsDesktop) { ShowInTaskbar = true; Opacity = 1; }
                Send(new { id });
                return;
            }
            if (cmd == "checkXray")
            {
                xrayAvailable=null;
                xrayAvailable=await XrayFiles.Check();
                checkedXrayAt=Environment.TickCount64;
                Send(new { id, version=xrayAvailable?.Tag });
                return;
            }
            if (cmd == "checkApp")
            {
                appAvailable = null;
                appAvailable = await AppUpdates.Check();
                checkedAppAt = Environment.TickCount64;
                Send(new { id, version = appAvailable?.Version });
                return;
            }
            if (cmd == "check")
            {
                available = null;
                available = await project.Check();
                checkedFlowAt = Environment.TickCount64;
                Send(new { id, version = available?.Version });
                return;
            }
            if (cmd=="cancelVpn") { vpn.Cancel(); Send(new { id }); return; }
            if (busy) throw new InvalidOperationException("Дождитесь завершения предыдущего действия.");
            busy = locked = true;
            if (cmd == "vpn")
            {
                try
                {
                    if (Get("op") == "pick" && VpnStore.Supported)
                    {
                        using var picker = new OpenFileDialog { Filter = "Приложения Windows|*.exe", CheckFileExists = true, RestoreDirectory = true };
                        Send(new { id, result = new { path = picker.ShowDialog(this)==DialogResult.OK ? picker.FileName : "" } });
                    }
                    else Send(new { id, result = await vpn.Execute(data,text=>Send(new { id, progress=text })) });
                }
                catch (InvalidDataException ex) { Send(new { id, error = ex.Message }); }
                catch { Send(new { id, error = "Не удалось выполнить действие VPN. Проверьте настройки и повторите попытку." }); }
                finally { if (Get("op") is "connect" or "disconnect" or "autoproxy") PublishNetwork(); }
                return;
            }
            if (cmd=="tests" && vpn.Connected) throw new InvalidOperationException("Перед тестированием стратегий отключите VPN.");
            if (cmd=="updateApp" && vpn.Active) throw new InvalidOperationException("Перед обновлением Zapret UI отключите VPN и прокси.");
            if (cmd is "install" or "start" or "switchStrategy" && vpn.DirectConflict)
                throw new InvalidOperationException("У VPN есть прямые исключения. Отключите VPN перед запуском Zapret.");
            string message = "";
            string output = "";
            switch (cmd)
            {
                case "state": break;
                case "autoXray":
                    if (!VpnStore.Supported) throw new PlatformNotSupportedException();
                    if (data.GetProperty("enabled").GetBoolean())
                    {
                        Directory.CreateDirectory(project.LocalDir);
                        if (!File.Exists(project.XrayChecks)) File.Create(project.XrayChecks).Dispose();
                    }
                    else File.Delete(project.XrayChecks);
                    break;
                case "updateXray":
                    if (vpn.Active || vpn.Starting) throw new InvalidOperationException("Перед обновлением Xray-core отключите VPN и прокси.");
                    var core=xrayAvailable;
                    if (core==null || core.Tag!=Get("version") || (NeedsRefresh(checkedXrayAt) && core!=await XrayFiles.Check()))
                        throw new InvalidOperationException("Релиз Xray-core изменился. Повторите проверку.");
                    splash=StartSplash(false,true);
                    IProgress<int> corePercent=new Progress<int>(splash.UpdatePercent);
                    IProgress<string> coreStage=new Progress<string>(splash.SetStage);
                    await Task.Run(()=>XrayFiles.Download(XrayFiles.Root,core,corePercent.Report,coreStage.Report,CancellationToken.None));
                    xrayAvailable=null;
                    message="Установлено ядро Xray-core "+core.Tag+".";
                    break;
                case "autoApp":
                    if (data.GetProperty("enabled").GetBoolean()) File.Delete(project.PathOf(Project.DisableAppChecks));
                    else project.Write(Project.DisableAppChecks, "disabled");
                    break;
                case "updateApp":
                    splash = StartSplash(true);
                    var appRelease = appAvailable;
                    if (appRelease == null || appRelease.Version != Get("version") ||
                        (NeedsRefresh(checkedAppAt) && appRelease != await AppUpdates.Check()))
                        throw new InvalidOperationException("Релиз Zapret UI изменился. Повторите проверку.");
                    var progress = new Progress<string>(splash.SetStage);
                    IProgress<int> percent = new Progress<int>(splash.UpdatePercent);
                    await Task.Run(() => AppRestart.Install(appRelease,progress,percent.Report,available != null,project.LocalDir));
                    busy = false;
                    Close();
                    return;
                case "auto":
                    if (data.GetProperty("enabled").GetBoolean()) project.Write(Project.Automatic, "ENABLED\r\n");
                    else File.Delete(project.PathOf(Project.Automatic));
                    break;
                case "game": project.SetGame(Get("mode"), Get("tcp"), Get("udp")); break;
                case "youtube": project.SetYoutube(Get("mode")); break;
                case "ip": project.SetIp(Get("mode")); break;
                case "fake": project.SetFake(Get("type"), Get("file")); break;
                case "hosts": message = await project.Hosts(); break;
                case "ips": await project.UpdateIps(); message = "Список IPSet обновлён. Выбран режим «По списку»."; break;
                case "switchStrategy": await project.SwitchStrategy(Get("previous"),Get("strategy")); break;
                case "install": await project.Run(cmd, Get("strategy")); break;
                case "disconnect":
                    await project.Run(cmd);
                    message = await project.StopDrivers();
                    break;
                case "remove": case "start": case "stop":
                    await project.Run(cmd); break;
                case "stopExternal":
                    await StrategiesInSession.StopConfirmed(data.GetProperty("pid").GetInt32(),Get("key"));
                    message = "Внешняя стратегия остановлена.";
                    break;
                case "tests":
                    output = await project.RunTool(true, Get("kind"), data.GetProperty("selected").Deserialize<string[]>() ?? [],
                        false, false, progress => Send(new { id, progress }));
                    break;
                case "diagnostics":
                    output = await project.RunTool(false, "", [], data.GetProperty("conflicts").GetBoolean(),
                        data.GetProperty("cache").GetBoolean(), _ => {});
                    break;
                case "update":
                    splash = StartSplash(false);
                    var release = available;
                    if (release == null || release.Version != Get("version") ||
                        (NeedsRefresh(checkedFlowAt) && release != await project.Check()))
                        throw new InvalidOperationException("Данные релиза изменились. Повторите проверку.");
                    var downloaded = new Progress<int>(splash.UpdatePercent);
                    var stage = new Progress<string>(splash.SetStage);
                    await Task.Run(() => project.Update(release,downloaded,stage));
                    available = null;
                    message = "Zapret обновлён. Если служба установлена, переустановите её с выбранной стратегией.";
                    break;
                default: throw new InvalidOperationException("Неизвестная команда.");
            }
            var state = await Task.Run(project.Snapshot);
            bool resumeFlow = completeUpdate != null &&
                Environment.GetEnvironmentVariable("ZAPRET_UI_RESUME_FLOW") == Environment.GetCommandLineArgs().Last();
            Send(new { id, state, vpn = vpn.View(), message, output, resumeFlow, afterUpdate = completeUpdate != null });
            if (cmd=="state") _=RefreshSubscriptionsAtStartup();
        }
        catch (Exception ex)
        {
            var error = ex switch
            {
                System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } => "Действие отменено в окне Windows.",
                System.Net.Http.HttpRequestException => "Нет ответа от GitHub. Проверьте подключение и повторите попытку. " + ex.Message,
                OperationCanceledException => "Превышено время ожидания. Повторите попытку.",
                _ => ex.Message
            };
            Send(new { id, error });
        }
        finally
        {
            if (locked) busy = false;
            if (splash != null) FinishSplash(splash);
        }
    }
}
