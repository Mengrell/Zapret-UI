using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class ZapretProfile(string root)
{
    internal string PathOf(string relative) => Path.Combine(root, relative);
    internal string Read(string file) => File.Exists(PathOf(file)) ? File.ReadAllText(PathOf(file)) : "";
    internal static string VersionOf(string script) =>
        Regex.Match(script, @"(?im)^set ""?LOCAL_VERSION=([^""\r\n]+)").Groups[1].Value.Trim();
    internal string Version => VersionOf(Read("service.bat"));
    internal const string DisableAppChecks = ".ui-checks-disabled";
    internal string XrayChecks => Path.Combine(LocalDir, ".xray-checks-enabled");
    internal bool Auto => File.Exists(PathOf(Automatic));
    internal string[] Strategies => Directory.GetFiles(root, "*.bat")
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Where(n => !n.StartsWith("service", StringComparison.OrdinalIgnoreCase))
        .OrderBy(n => n == "general" ? "" : Regex.Replace(n, @"\d+", m => m.Value.PadLeft(8, '0')), StringComparer.OrdinalIgnoreCase).ToArray();
    internal string ListDigest(string list)
    {
        string path = PathOf("lists/" + list);
        return File.Exists(path) ? AppUpdates.FileDigest(path) : "";
    }

    internal void Write(string file, string data) => WriteBytes(file, Encoding.UTF8.GetBytes(data));
    void WriteBytes(string file, byte[] bytes)
    {
        string target = PathOf(file), tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(tmp, bytes); File.Move(tmp, target, true); }
        finally { File.Delete(tmp); }
    }

}
