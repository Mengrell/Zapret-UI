using System.Text.Json;

namespace Zapret;

internal static class ProfileCommands
{
    internal static async Task<(string Message, string Output)> Execute(
        ZapretProfile project, string cmd, JsonElement data, Action<string> onProgress)
    {
        string Get(string key) => data.GetProperty(key).GetString() ?? "";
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
            case "autoApp":
                if (data.GetProperty("enabled").GetBoolean()) File.Delete(project.PathOf(ZapretProfile.DisableAppChecks));
                else project.Write(ZapretProfile.DisableAppChecks, "disabled");
                break;
            case "auto":
                if (data.GetProperty("enabled").GetBoolean()) project.Write(ZapretProfile.Automatic, "ENABLED\r\n");
                else File.Delete(project.PathOf(ZapretProfile.Automatic));
                break;
            case "game": project.SetGame(Get("mode"), Get("tcp"), Get("udp")); break;
            case "youtube": project.SetYoutube(Get("mode")); break;
            case "ip": project.SetIp(Get("mode")); break;
            case "fake": project.SetFake(Get("type"), Get("file")); break;
            case "hosts": message = await project.Hosts(); break;
            case "ips": await project.UpdateIps(); message = "Список IPSet обновлён. Выбран режим «По списку»."; break;
            case "switchStrategy": await project.SwitchStrategy(Get("previous"), Get("strategy")); break;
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
                    false, false, onProgress);
                break;
            case "diagnostics":
                output = await project.RunTool(false, "", [], data.GetProperty("conflicts").GetBoolean(),
                    data.GetProperty("cache").GetBoolean(), _ => {});
                break;
            default: throw new InvalidOperationException("Неизвестная команда.");
        }
        return (message, output);
    }
}
