using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Zapret;

internal sealed record XrayRelease(string Tag,string Digest,long Size)
{
    internal const string Repo="XTLS/Xray-core";
    internal const string Asset="Xray-windows-64.zip";
    internal string Url=>$"https://github.com/{Repo}/releases/download/v{Tag}/{Asset}";
    internal bool Safe()=>Tag!=null && System.Text.RegularExpressions.Regex.IsMatch(Tag,@"\A[0-9]{2,4}\.[0-9]{1,2}\.[0-9]{1,2}\z")
        && Version.TryParse(Tag,out _) && Digest?.Length==64 && Digest.All(Uri.IsHexDigit) && Size is >0 and <= 67108864;

    internal static XrayRelease Parse(JsonElement data)
    {
        try
        {
            if (data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean())
                throw new InvalidDataException("Требуется стабильный релиз Xray-core.");
            string tag=data.GetProperty("tag_name").GetString()??"";
            var asset=data.GetProperty("assets").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==Asset);
            string hash=asset.GetProperty("digest").GetString()??"";
            var info=new XrayRelease(tag.TrimStart('v'),hash.StartsWith("sha256:",StringComparison.Ordinal)?hash[7..].ToUpperInvariant():"",asset.GetProperty("size").GetInt64());
            if (info.Safe() && tag=="v"+info.Tag && asset.GetProperty("browser_download_url").GetString()==info.Url)
                return info;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException) {}
        throw new InvalidDataException("GitHub не вернул проверяемый архив Xray-core для Windows x64.");
    }

    internal static async Task<XrayRelease> Latest()
    {
        using var http=new HttpClient { Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=2_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Zapret-UI/"+AppUpdates.Current);
        using var json=JsonDocument.Parse(await http.GetByteArrayAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
        return Parse(json.RootElement);
    }
}

internal static class XrayFiles
{
    internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Zapret UI","Xray");
    internal static string Exe=>Path.Combine(Root,Current(Root).Release.Tag,"xray.exe");
    internal static string InstalledVersion
    {
        get
        {
            var version=Current(Root).Release.Tag;
            return File.Exists(Path.Combine(Root,version,"xray.exe")) ? version : "";
        }
    }
    internal sealed record Package(XrayRelease Release,Dictionary<string,string> Hashes);
    internal static readonly Package Baseline=new(new(VpnXray.Version,"541F954E95784443E84A0FE5FD09D636D139E155273B095CD810ADC008BCD4B3",17187063),new() {
        ["xray.exe"]=VpnXray.Digest,
        ["wintun.dll"]="E5DA8447DC2C320EDC0FC52FA01885C103DE8C118481F683643CACC3220DAFCE",
        ["geoip.dat"]="F8A878C3A74A6331F1887F4FA96CD0743BA1E94452453683A1CB1DF9BD8545A3",
        ["geosite.dat"]="E7008B1FBBDA6005716429556C9331AFA119D282AF093B4BC906C8666CA6AE46",
        ["LICENSE"]="1F256ECAD192880510E84AD60474EAB7589218784B9A50BC7CEEE34C2B91F1D5",
        ["LICENSE-Wintun"]="183ADAC21E7D96C508C8FD34D394B7B6708BC81564AD1BAD61AB66143A008CD2"
    });

    static bool Link(string path)=>File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    // Файл выбора ядра хранится вместе с ядром в Program Files, отдельно от профилей пользователя.
    internal static Package Current(string root)
    {
        string path=Path.Combine(root,"current.json");
        if (!File.Exists(path)) return Baseline;
        try
        {
            if (Link(root) || Link(path) || new FileInfo(path).Length>8192) return Baseline;
            var p=JsonSerializer.Deserialize<Package>(File.ReadAllBytes(path));
            if (p?.Release?.Safe()==true && Version.Parse(p.Release.Tag)>Version.Parse(VpnXray.Version) &&
                p.Hashes!=null && Baseline.Hashes.Keys.All(k=>p.Hashes.TryGetValue(k,out var hash) && hash?.Length==64 && hash.All(Uri.IsHexDigit))) return p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {}
        return Baseline;
    }

    static string Hash(string path)
    {
        using var file=File.OpenRead(path);
        using var hash=SHA256.Create();
        return Convert.ToHexString(hash.ComputeHash(file));
    }
    internal static bool Valid(string dir,Package? package=null)
    {
        if (!Directory.Exists(dir) || Link(dir)) return false;
        foreach (var name in Baseline.Hashes.Keys)
        {
            string path=Path.Combine(dir,name);
            if (!File.Exists(path) || Link(path) || Hash(path)!=(package??Baseline).Hashes[name]) return false;
        }
        return true;
    }

    internal static async Task<XrayRelease?> Check()
    {
        if (!VpnStore.Supported) throw new PlatformNotSupportedException();
        var latest=await XrayRelease.Latest();
        var current=Current(Root);
        var comparison=Version.Parse(latest.Tag).CompareTo(Version.Parse(current.Release.Tag));
        if (comparison>0) return latest;
        return comparison==0 && latest==current.Release && !await Task.Run(()=>Valid(Path.Combine(Root,current.Release.Tag),current)) ? latest : null;
    }

    // До смены версии проверяем совместимость нового ядра с TUN и обеими геобазами.
    static async Task ValidateCore(string dir,CancellationToken ct)
    {
        var server=new VpnServer { Host="127.0.0.1",Port=443,User=Guid.NewGuid().ToString() };
        var settings=new VpnSettings { Servers=[server], Selected=server.Id, Mode="foreign" };
        var config=VpnXray.Configuration(settings,[VpnXray.Tun("auto"),VpnXray.Local(10808,"check")],new HashSet<string>(),false,server.Id);
        using var check=await XrayProcess.Start(Path.Combine(dir,"xray.exe"),config,true,ct);
    }

    internal static async Task Install(Stream zip,string root,XrayRelease release,CancellationToken ct)
    {
        if (!release.Safe() || zip.Length!=release.Size) throw new InvalidDataException("Размер архива Xray не совпадает.");
        var previous=Current(root);
        if (Version.Parse(release.Tag)<=Version.Parse(previous.Release.Tag) && release!=previous.Release)
            throw new InvalidDataException("Установка более старого или изменённого релиза Xray-core отменена.");
        zip.Position=0;
        using var sha=SHA256.Create();
        if (Convert.ToHexString(sha.ComputeHash(zip))!=release.Digest) throw new InvalidDataException("Контрольная сумма Xray не совпадает. Запуск отменён.");
        zip.Position=0;
        using var archive=new ZipArchive(zip,ZipArchiveMode.Read,true);
        PrepareRoot(root);
        string dir=Path.Combine(root,release.Tag);
        string stage=dir+"-"+Guid.NewGuid().ToString("N");
        string manifest=stage+".json";
        Directory.CreateDirectory(stage);
        try
        {
            var hashes=new Dictionary<string,string>();
            foreach (string name in Baseline.Hashes.Keys)
            {
                ct.ThrowIfCancellationRequested();
                var entry=archive.GetEntry(name)??throw new InvalidDataException("Неполный архив Xray.");
                if (entry.Length is <=0 or >134217728) throw new InvalidDataException("Недопустимый размер файла Xray.");
                string path=Path.Combine(stage,name);
                entry.ExtractToFile(path);
                hashes[name]=Hash(path);
                if (release==previous.Release && hashes[name]!=previous.Hashes[name]) throw new InvalidDataException("Компоненты Xray повреждены.");
            }
            await ValidateCore(stage,ct);
            ct.ThrowIfCancellationRequested();
            var package=new Package(release,hashes);
            File.WriteAllBytes(manifest,JsonSerializer.SerializeToUtf8Bytes(package));
            if (Directory.Exists(dir) && !Valid(dir,package))
                Directory.Move(dir,dir+".damaged-"+Guid.NewGuid().ToString("N"));
            if (!Directory.Exists(dir)) Directory.Move(stage,dir);
            // До атомарной замены указателя текущая рабочая версия остаётся активной.
            File.Move(manifest,Path.Combine(root,"current.json"),true);
        }
        finally
        {
            ReleaseTransfer.Remove(manifest);
            if (Directory.Exists(stage))
            {
                foreach (string name in Baseline.Hashes.Keys) File.Delete(Path.Combine(stage,name));
                Directory.Delete(stage);
            }
        }
    }

    static void PrepareRoot(string root)
    {
        Directory.CreateDirectory(root);
        if (Link(root) || Link(Path.GetDirectoryName(root)!)) throw new IOException("Недопустимая папка Xray-core.");
    }

    internal static async Task Download(string root,XrayRelease release,Action<int> percent,Action<string> stage,CancellationToken ct)
    {
        if (!VpnStore.Supported || !release.Safe()) throw new InvalidDataException("Установка Xray-core недоступна.");
        using var client=new HttpClient {Timeout=TimeSpan.FromSeconds(90)};
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));
        try
        {
            PrepareRoot(root);
            string cache=Path.Combine(root,"downloads");
            using var zip=new MemoryStream();
            await ReleaseTransfer.Copy(client,release.Url,cache,release.Digest,release.Size,zip,percent,deadline.Token);
            stage("Проверяем ядро и геобазы…");
            await Task.Run(()=>Install(zip,root,release,deadline.Token),deadline.Token);
            ReleaseTransfer.Remove(Path.Combine(cache,release.Digest+".part"));
        }
        catch(HttpRequestException) { throw new InvalidDataException("Не удалось загрузить Xray с GitHub. Проверьте сеть и повторите попытку."); }
        catch(UnauthorizedAccessException) { throw new InvalidDataException("Для установки Xray запустите Zapret UI от имени администратора."); }
    }

    internal static async Task<string> Ensure(Action<string> progress,CancellationToken ct)
    {
        if (!VpnStore.Supported) throw new PlatformNotSupportedException();
        progress("Проверяем файлы Xray…");
        var package=Current(Root);
        string dir=Path.Combine(Root,package.Release.Tag);
        if (!await Task.Run(()=>Valid(dir,package),ct))
            await Download(Root,package.Release,n=>progress($"Загрузка Xray · {n}%"),progress,ct);
        return Path.Combine(dir,"xray.exe");
    }
}

// Отдельное задание Windows завершит только дочернее ядро при аварийном выходе интерфейса.
internal sealed class XrayProcess : IDisposable
{
    [DllImport("kernel32.dll")] static extern IntPtr CreateJobObject(IntPtr attributes,string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job,int type,IntPtr data,uint size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool AttachConsole(uint id);
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    delegate bool ControlHandler(uint type);
    static readonly ControlHandler Ignore=type=>type==0;
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(ControlHandler handler,bool add);
    [DllImport("kernel32.dll")] static extern bool GenerateConsoleCtrlEvent(uint type,uint group);
    static readonly object signalLock=new();
    readonly Process process;
    IntPtr job;
    bool started,disposed;
    internal bool Alive=>started && !disposed && !process.HasExited;
    internal event Action? Ended;
    XrayProcess(string exe,bool test)
    {
        var start=new ProcessStartInfo(exe,"run "+(test?"-test ":"")+"-config stdin:") {
            UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden, RedirectStandardInput=true,
            StandardInputEncoding=new UTF8Encoding(false), RedirectStandardError=true,RedirectStandardOutput=true,
            WorkingDirectory=Path.GetDirectoryName(exe)!
        };
        foreach (var key in start.Environment.Keys.Where(k=>k.StartsWith("XRAY_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("xray.",StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        process=new Process { StartInfo=start,EnableRaisingEvents=true };
        process.Exited+=(_,_)=>Ended?.Invoke();
    }

    internal static async Task<XrayProcess> Start(string exe,object config,bool test,CancellationToken ct)
    {
        var instance=new XrayProcess(exe,test);
        try
        {
            var p=instance.process;
            instance.job=CreateJobObject(IntPtr.Zero,null);
            // JOBOBJECT_EXTENDED_LIMIT_INFORMATION для x64, флаг KILL_ON_JOB_CLOSE.
            var data=Marshal.AllocHGlobal(144);
            try
            {
                Marshal.Copy(new byte[144],0,data,144);
                Marshal.WriteInt32(data,16,0x2000);
                if (instance.job==IntPtr.Zero || !SetInformationJobObject(instance.job,9,data,144)) throw new IOException();
            }
            finally { Marshal.FreeHGlobal(data); }
            ct.ThrowIfCancellationRequested();
            instance.started=p.Start();
            if (!instance.started || !AssignProcessToJobObject(instance.job,p.Handle)) throw new IOException();
            // Даже сообщения проверки могут содержать конфигурацию. Не передаём их в UI или файлы.
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await JsonSerializer.SerializeAsync(p.StandardInput.BaseStream,config,cancellationToken:ct);
            p.StandardInput.Close();
            if (test)
            {
                await p.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(12),ct);
                if (p.ExitCode!=0) throw new InvalidDataException("Xray отклонил конфигурацию. Проверьте транспорт и параметры сервера.");
            }
            return instance;
        }
        catch { instance.Dispose(); throw; }
    }

    internal static int FreePort(params int[] exclude)
    {
        for (int i=0;i<20;i++)
        {
            var listener=new TcpListener(IPAddress.Loopback,0);
            try
            {
                listener.Start();
                int port=((IPEndPoint)listener.LocalEndpoint).Port;
                if (!exclude.Contains(port)) return port;
            }
            finally { listener.Stop(); }
        }
        throw new InvalidDataException("Нет свободного локального порта.");
    }

    internal async Task Ready(int port,CancellationToken ct)
    {
        var timer=Stopwatch.StartNew();
        while (Alive && timer.Elapsed<TimeSpan.FromSeconds(12))
        {
            using var socket=new TcpClient();
            try { await socket.ConnectAsync(IPAddress.Loopback,port,ct); if (Alive) return; }
            catch(SocketException) { await Task.Delay(100,ct); }
        }
        throw new InvalidDataException("Xray не запустился. Проверьте порт, доступ к сети и права администратора.");
    }

    internal async Task<bool> Stop()
    {
        Ended=null;
        if (Alive)
        {
            lock(signalLock)
            {
                if (AttachConsole((uint)process.Id))
                {
                    try
                    {
                        if (SetConsoleCtrlHandler(Ignore,true) && GenerateConsoleCtrlEvent(0,0)) process.WaitForExit(200);
                    }
                    finally { FreeConsole(); }
                }
            }
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)); }
            catch(TimeoutException) { }
        }
        bool clean=!Alive;
        Dispose();
        return clean;
    }
    public void Dispose()
    {
        if (disposed) return;
        Ended=null;
        if (Alive) try { process.Kill(); process.WaitForExit(1500); } catch (InvalidOperationException) {}
        disposed=true;
        if (job!=IntPtr.Zero) CloseHandle(job);
        process.Dispose();
    }
}
