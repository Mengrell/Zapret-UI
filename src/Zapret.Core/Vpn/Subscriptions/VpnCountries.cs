using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal static class ServerCountries
{
    static readonly Lazy<byte[]> index=new(()=>{
        using var resource=typeof(ServerCountries).Assembly.GetManifestResourceStream("countries.br")!;
        using var decompressor=new BrotliStream(resource,CompressionMode.Decompress);
        using var output=new MemoryStream();
        decompressor.CopyTo(output);
        return output.ToArray();
    });

    internal static string ByAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address=address.MapToIPv4();
        var key=address.GetAddressBytes();
        byte[] data=index.Value;
        int n4=BitConverter.ToInt32(data);
        int start=key.Length==4?4:4+6*n4, length=key.Length+2;
        int left=0,right=key.Length==4?n4:(data.Length-start)/length;
        while (left<right)
        {
            int mid=(left+right)/2;
            if (data.AsSpan(start+mid*length,key.Length).SequenceCompareTo(key)<=0) left=mid+1;
            else right=mid;
        }
        var code=left==0?"ZZ":Encoding.ASCII.GetString(data,start+(left-1)*length+key.Length,2);
        return code=="ZZ"?"":code;
    }

    static readonly Lazy<Dictionary<string,string>> names=new(()=>{
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            ["Россия"]="RU",["Москва"]="RU",["Moscow"]="RU",["Russia"]="RU",
            ["Paris"]="FR",["Париж"]="FR",["Frankfurt"]="DE",["Франкфурт"]="DE",["Berlin"]="DE",["Берлин"]="DE",
            ["Amsterdam"]="NL",["Амстердам"]="NL",["London"]="GB",["Лондон"]="GB",["Tokyo"]="JP",["Токио"]="JP",
            ["Helsinki"]="FI",["Хельсинки"]="FI",["Stockholm"]="SE",["Стокгольм"]="SE",["Warsaw"]="PL",["Варшава"]="PL",
            ["USA"]="US",["США"]="US",["Сингапур"]="SG",["Singapore"]="SG"
        };
        foreach (var culture in System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures))
        {
            try
            {
                var region=new System.Globalization.RegionInfo(culture.Name);
                var code=region.TwoLetterISORegionName;
                if (code.Length!=2) continue;
                map.TryAdd(region.EnglishName,code);
                map.TryAdd(region.DisplayName,code);
                map.TryAdd(region.NativeName,code);
            }
            catch(ArgumentException) {}
        }
        return map;
    });

    internal static string ByLabel(string label)
    {
        var flag=Regex.Match(label,@"(?:\uD83C[\uDDE6-\uDDFF]){2}");
        if (flag.Success) return string.Concat((char)('A'+flag.Value[1]-0xDDE6),(char)('A'+flag.Value[3]-0xDDE6));
        var match=Regex.Match(label,@"^(?:\[|\()?(?<cc>[A-Z]{2})(?=[\]\)\s|·_-]|$)");
        if (match.Success)
        {
            var code=match.Groups["cc"].Value;
            if (code=="UK") return "GB";
            if (code is not ("IP" or "ID" or "GB" or "EU" or "UN"))
                try { return new System.Globalization.RegionInfo(code).TwoLetterISORegionName; } catch(ArgumentException) {}
            if (code=="GB") return code;
        }
        var words=Regex.Split(label.Trim(),@"[^\p{L}]+").Where(x=>x!="").ToArray();
        for (int n=Math.Min(4,words.Length);n>0;n--)
            for (int i=0;i+n<=words.Length;i++)
                if (names.Value.TryGetValue(string.Join(" ",words,i,n),out var found)) return found;
        return "";
    }

    internal static async Task Resolve(IEnumerable<VpnServer> servers)
    {
        var missing=servers.Where(x=>ByLabel(x.Name)=="" && x.Country=="").GroupBy(x=>x.Host);
        using var limit=new CancellationTokenSource(4500);
        try
        {
            await Parallel.ForEachAsync(missing,new ParallelOptions { MaxDegreeOfParallelism=8,CancellationToken=limit.Token },async (group,ct)=>{
                var host=group.Key;
                try
                {
                    if (host.EndsWith(".example") || host.EndsWith(".invalid") || host=="localhost") return;
                    IPAddress[] ips=IPAddress.TryParse(host,out var ip)?[ip]:await Dns.GetHostAddressesAsync(host).WaitAsync(ct);
                    var codes=ips.Select(ByAddress).Where(x=>x!="").Distinct().ToArray();
                    if (codes.Length==1) foreach (var server in group) server.Country=codes[0];
                }
                catch (Exception ex) when (ex is System.Net.Sockets.SocketException or ArgumentException or OperationCanceledException) {}
            });
        }
        catch(OperationCanceledException) { }
    }
}
