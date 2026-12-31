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
        if (signal == null && !Acquire(0)) { MessageBox.Show("Окно Zapret уже открыто.", "Zapret"); return; }
        try
        {
            project.Prepare(AppContext.BaseDirectory);
            if (args is ["--prepare"]) return;
            Application.Run(new MainWindow(project, signal == null ? null : Ready));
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
    bool busy;
    Release? available;
    AppRelease? appAvailable;
    long checkedAppAt, checkedFlowAt;

    // Если пользователь только что подтвердил предложение, уже есть свежие метаданные и SHA-256.
    static bool NeedsRefresh(long checkedAt) => Environment.TickCount64 - checkedAt >= 30_000;
    Action? completeUpdate;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int length);
    internal MainWindow(Project project, Action? completeUpdate)
    {
        this.project = project;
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
        ConfigurePreview();
        FormClosing += (_, e) =>
        {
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
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase) && e.Uri != "about:blank";
            core.WebMessageReceived += MessageReceived;
            WatchLists();
            // Метки в шаблоне HTML заменяем встроенными стилями и скриптом, чтобы распространять один EXE.
            Activated += (_, _) =>
            {
                if (!busy && !web.IsDisposed && !IsDisposed)
                    core.PostWebMessageAsJson("{\"activated\":true}");
            };
            core.NavigateToString(Resource("index.html").Replace("/*STYLE*/", Resource("style.css")).Replace("/*SCRIPT*/", Resource("app.js")));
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
            if (busy) throw new InvalidOperationException("Дождитесь завершения предыдущего действия.");
            busy = locked = true;
            string message = "";
            string output = "";
            switch (cmd)
            {
                case "state": break;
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
            Send(new { id, state, message, output, resumeFlow, afterUpdate = completeUpdate != null });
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
