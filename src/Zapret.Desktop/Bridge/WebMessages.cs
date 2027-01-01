using Microsoft.Web.WebView2.Core;
using System.Text.Json;

namespace Zapret;

internal sealed partial class MainWindow
{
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
                bool init = ZapretProfile.UserLists.Contains(target) && !File.Exists(project.PathOf("lists/" + target));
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
            if (cmd is "checkApp" or "check" or "checkXray")
            {
                Send(new { id, version = await CheckRelease(cmd) });
                return;
            }
            if (cmd == "cancelVpn") { vpn.Cancel(); Send(new { id }); return; }
            if (busy) throw new InvalidOperationException("Дождитесь завершения предыдущего действия.");
            busy = locked = true;
            if (cmd == "vpn")
            {
                await ExecuteVpn(id, Get("op"), data, Send);
                return;
            }
            CheckVpnConflicts(cmd);
            string message, output = "";
            if (cmd == "updateApp")
            {
                splash = StartSplash(true);
                await UpdateApplication(Get("version"), splash);
                busy = false;
                Close();
                return;
            }
            if (cmd == "updateXray")
            {
                var release = await ConfirmXray(Get("version"));
                splash = StartSplash(false, true);
                await UpdateXray(release, splash);
                message = $"Установлено ядро Xray-core {release.Tag}.";
            }
            else if (cmd == "update")
            {
                splash = StartSplash(false);
                await UpdateFlowseal(Get("version"), splash);
                message = "Zapret обновлён. Если служба установлена, переустановите её с выбранной стратегией.";
            }
            else
            {
                (message, output) = await ProfileCommands.Execute(project, cmd, data, progress => Send(new { id, progress }));
            }
            var state = await Task.Run(project.Snapshot);
            bool resumeFlow = completeUpdate != null &&
                Environment.GetEnvironmentVariable("ZAPRET_UI_RESUME_FLOW") == Environment.GetCommandLineArgs().Last();
            Send(new { id, state, vpn = vpn.View(), message, output, resumeFlow, afterUpdate = completeUpdate != null });
            if (cmd == "state") _ = RefreshSubscriptionsAtStartup();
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
