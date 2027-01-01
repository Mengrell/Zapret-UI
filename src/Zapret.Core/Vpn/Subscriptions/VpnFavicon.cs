using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal static class VpnFavicon
{
    const int MaxBytes=128*1024;
    static readonly TimeSpan Budget=TimeSpan.FromMilliseconds(100);
    static readonly Regex Link=new(@"<link\b[^>]{1,2048}>",RegexOptions.IgnoreCase,Budget);
    static readonly Regex Attribute=new(@"\s(rel|href)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",RegexOptions.IgnoreCase,Budget);

    static Uri? FromHead(string html,Uri root)
    {
        foreach(Match element in Link.Matches(html))
        {
            string rel="",href="";
            foreach(Match pair in Attribute.Matches(element.Value))
            {
                string value=WebUtility.HtmlDecode(pair.Groups[2].Value+pair.Groups[3].Value+pair.Groups[4].Value);
                if (pair.Groups[1].Value.Equals("rel",StringComparison.OrdinalIgnoreCase)) rel=value;
                else href=value;
            }
            if (!rel.ToLowerInvariant().Split(' ').Any(x=>x is "icon" or "apple-touch-icon")) continue;
            if (href!="" && Uri.TryCreate(root,href,out var url) && VpnImport.SameSite(root,url)) return url;
        }
        return null;
    }

    static string? Image(byte[] data)
    {
        if (data.Length<12 || data.Length>MaxBytes) return null;
        string mime;
        if (data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})) mime="png";
        else if (data[0]==0 && data[1]==0 && data[2]==1 && data[3]==0) mime="x-icon";
        else if (data[0]==255 && data[1]==216 && data[2]==255) mime="jpeg";
        else if (Encoding.ASCII.GetString(data,0,3)=="GIF") mime="gif";
        else if (Encoding.ASCII.GetString(data,0,4)=="RIFF" && Encoding.ASCII.GetString(data,8,4)=="WEBP") mime="webp";
        else
        {
            string svg=Encoding.UTF8.GetString(data);
            if (!Regex.IsMatch(svg,@"^\s*(<\?xml[^>]*>\s*)?<svg\b",RegexOptions.IgnoreCase,Budget) ||
                Regex.IsMatch(svg,@"<!|<script|<foreignObject|\bon\w+\s*=|href\s*=|url\s*\(|@import",RegexOptions.IgnoreCase,Budget)) return null;
            mime="svg+xml";
        }
        return "data:image/"+mime+";base64,"+Convert.ToBase64String(data);
    }

    internal static async Task<string?> Fetch(Uri address,HttpMessageHandler? transport=null)
    {
        // Отдельный клиент без cookies, Referer и пути подписки. Чужие домены и редиректы не открываем.
        var root=new Uri(address.GetLeftPart(UriPartial.Authority)+"/");
        using var limit=new CancellationTokenSource(3000);
        using var client=new HttpClient(transport??VpnImport.Transport()) { MaxResponseContentBufferSize=MaxBytes };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretUI/1.1.0");
        async Task<byte[]> Get(Uri url,bool head=false)
        {
            try
            {
                using var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,limit.Token);
                if (!response.IsSuccessStatusCode || !head && response.Content.Headers.ContentLength>MaxBytes) return [];
                using var input=await response.Content.ReadAsStreamAsync(limit.Token);
                var buffer=new byte[MaxBytes+1];
                int n=0,r;
                while (n<buffer.Length && (r=await input.ReadAsync(buffer.AsMemory(n),limit.Token))!=0) n+=r;
                if (n>MaxBytes && !head) return [];
                return buffer[..n];
            }
            catch(Exception e) when (e is IOException or HttpRequestException or OperationCanceledException) { return []; }
        }
        try
        {
            var url=new Uri(root,"favicon.ico");
            var icon=Image(await Get(url));
            if (icon!=null || limit.IsCancellationRequested) return icon;
            var custom=FromHead(Encoding.UTF8.GetString(await Get(root,true)),root);
            if (custom!=null && custom!=url && Image(await Get(custom)) is {} result) return result;
            return Image(await Get(new Uri(root,"favicon.png")));
        }
        catch (Exception e) when (e is FormatException or RegexMatchTimeoutException or InvalidOperationException) { return null; }
    }
}
