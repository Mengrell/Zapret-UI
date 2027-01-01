using System.Text.Json;

namespace Zapret;

internal sealed partial class MainWindow
{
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

    async Task ExecuteVpn(int id, string operation, JsonElement data, Action<object> Send)
    {
        try
        {
            if (operation == "pick" && VpnStore.Supported)
            {
                using var picker = new OpenFileDialog { Filter = "Приложения Windows|*.exe", CheckFileExists = true, RestoreDirectory = true };
                Send(new { id, result = new { path = picker.ShowDialog(this)==DialogResult.OK ? picker.FileName : "" } });
            }
            else Send(new { id, result = await vpn.Execute(data,text=>Send(new { id, progress=text })) });
        }
        catch (InvalidDataException ex) { Send(new { id, error = ex.Message }); }
        catch { Send(new { id, error = "Не удалось выполнить действие VPN. Проверьте настройки и повторите попытку." }); }
        finally { if (operation is "connect" or "disconnect" or "autoproxy") PublishNetwork(); }
    }

    void CheckVpnConflicts(string cmd)
    {
        if (cmd=="tests" && vpn.Connected) throw new InvalidOperationException("Перед тестированием стратегий отключите VPN.");
        if (cmd=="updateApp" && vpn.Active) throw new InvalidOperationException("Перед обновлением Zapret UI отключите VPN и прокси.");
        if (cmd is "install" or "start" or "switchStrategy" && vpn.DirectConflict)
            throw new InvalidOperationException("У VPN есть прямые исключения. Отключите VPN перед запуском Zapret.");
    }
}
