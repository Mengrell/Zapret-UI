using System.Text.Json;
using System.Security.Cryptography;
namespace Zapret;

internal static class ReleaseSource
{
    internal static string TargetVersion => File.ReadAllText(Local("version.txt")).Trim();
    internal static string Local(string name) => Path.Combine(AppContext.BaseDirectory,name);
    internal static string HashOf(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    internal static void Log(string message) => File.AppendAllText(Local("transition.log"), message+"\n");
    internal static async Task<byte[]> DownloadFlow(string url, int limit, IProgress<int>? progress = null, string? cache = null, string? digest = null)
    {
        using var data = new MemoryStream(FlowLocal(url));
        return await ReleaseTransfer.ReadLimited(data, limit, progress, CancellationToken.None);
    }

    internal static int checks;
    internal static async Task FetchApp(string endpoint, Stream output, long limit, Action<int>? progress, CancellationToken ct, string? cache = null, string? digest = null)
    {
        Log("Fetch "+endpoint);
        string build=File.ReadAllText(Local("asset.txt")).Trim();
        string file=Local(build+".exe");
        var size=new FileInfo(file).Length;
        string assetHash="sha256:"+HashOf(file);
        if(endpoint=="latest")
        {
            checks++;
            await output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new {
                tag_name="v"+TargetVersion,draft=false,prerelease=false,
                assets=new[] { new {name="Zapret-UI.exe",id=11,state="uploaded",digest=assetHash,size},
                               new {name="ZapretUI.exe",id=12,state="uploaded",digest=assetHash,size} }
            }));
            return;
        }
        bool original=System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion!.Contains("+legacy");
        if (!original && checks != (AppUpdates.Current=="1.0.0" ? 1 : 2))
            throw new Exception("Repeated metadata check on confirmation");
        if(endpoint!=(original?"assets/11":"assets/12")) throw new Exception("Unexpected asset");
        using var source=File.OpenRead(file);
        var buffer=new byte[512*1024];
        int n;
        while((n=await source.ReadAsync(buffer))>0)
        {
            await output.WriteAsync(buffer.AsMemory(0,n));
            progress?.Invoke((int)(source.Position*100/size));
        }
    }

    internal static byte[] FlowLocal(string url)
    {
        string file=Local("flow.zip");
        return url.EndsWith("/latest") ? JsonSerializer.SerializeToUtf8Bytes(new {
            draft=false,prerelease=false,tag_name="2.1.0",
            assets=new[]{new {name="zapret-discord-youtube-2.1.0.zip",
                browser_download_url="https://github.com/Flowseal/zapret-discord-youtube/releases/download/2.1.0/zapret-discord-youtube-2.1.0.zip",
                digest="sha256:"+HashOf(file),size=new FileInfo(file).Length}}
        }) : File.ReadAllBytes(file);
    }
}
