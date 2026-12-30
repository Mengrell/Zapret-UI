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
        ApplicationConfiguration.Initialize();
        var project = new Project(Project.DataDir);
        SelectTestProfile(ref project);
        string instance = project.PathOf("") == Path.Combine(Project.DataDir, "") ? "Zapret.UI" : "Zapret.UI.Preview";
        using var mutex = new Mutex(true, @"Local\" + instance, out bool first);
        if (!first) { MessageBox.Show("Окно Zapret уже открыто.", "Zapret"); return; }
        try
        {
            project.Prepare(AppContext.BaseDirectory);
            if (args is ["--prepare"]) return;
            Application.Run(new MainWindow(project));
        }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            MessageBox.Show(ex.Message, "Zapret");
        }
    }
}

internal sealed partial class MainWindow : Form
{
    readonly Project project;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(14, 17, 22) };
    bool busy;
    Release? available;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int length);
    internal MainWindow(Project project)
    {
        this.project = project;
        Text = "Zapret UI";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = web.DefaultBackgroundColor;
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        ClientSize = new Size(Math.Min(1120 * DeviceDpi / 96, area.Width - 40), Math.Min(748 * DeviceDpi / 96, area.Height - 72));
        MinimumSize = new Size(Math.Min(area.Width, 820 * DeviceDpi / 96), Math.Min(area.Height, 570 * DeviceDpi / 96));
        Controls.Add(web);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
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
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretDesktop", "WebView2");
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
            core.NavigateToString(Resource("index.html").Replace("/*STYLE*/", Resource("style.css")).Replace("/*SCRIPT*/", Resource("app.js")));
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось запустить интерфейс. Проверьте Microsoft Edge WebView2 Runtime.\n" + ex.Message, Text);
            Close();
        }
    }

    async void MessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (args.Source != "about:blank") return;
        int id = 0;
        bool locked = false;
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
            if (cmd == "open") { project.Open(Get("target")); Send(new { id }); return; }
            if (cmd == "check")
            {
                available = await project.Check();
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
                case "remove": case "start": case "stop":
                    await project.Run(cmd); break;
                case "tests":
                    output = await project.RunTool(true, Get("kind"), data.GetProperty("selected").Deserialize<string[]>() ?? [],
                        false, false, progress => Send(new { id, progress }));
                    break;
                case "diagnostics":
                    output = await project.RunTool(false, "", [], data.GetProperty("conflicts").GetBoolean(),
                        data.GetProperty("cache").GetBoolean(), _ => {});
                    break;
                case "update":
                    var release = available;
                    if (release == null || release.Version != Get("version") || release != await project.Check())
                        throw new InvalidOperationException("Данные релиза изменились. Повторите проверку.");
                    await Task.Run(() => project.Update(release));
                    available = null;
                    message = "Zapret обновлён. Если служба установлена, переустановите её с выбранной стратегией.";
                    break;
                default: throw new InvalidOperationException("Неизвестная команда.");
            }
            var state = await Task.Run(project.Snapshot);
            Send(new { id, state, message, output });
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
        finally { if (locked) busy = false; }
    }
}
