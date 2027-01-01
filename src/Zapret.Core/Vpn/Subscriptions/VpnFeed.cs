using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Zapret;

internal sealed partial class VpnImport
{
    internal static string[] SplitInput(string input)
    {
        if (input.Length>Limit) throw new InvalidDataException("Превышен лимит в 1 МБ.");
        if (!input.Contains('\n')) return [input];
        var rows=input.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if (rows.Length<2 || !rows.All(x=>x.StartsWith("https://",StringComparison.OrdinalIgnoreCase) ||
            x.StartsWith("happ://add/",StringComparison.OrdinalIgnoreCase) ||
            x.StartsWith('[') && x.Contains("](https://",StringComparison.OrdinalIgnoreCase) && x.EndsWith(')'))) return [input];
        if (rows.Length>10) throw new InvalidDataException("Вставьте до 10 ссылок за один раз.");
        return rows;
    }

    static Uri? SubscriptionUri(string input)
    {
        if (input.Contains('\n')) return null;
        if (input.StartsWith(@"https\://",StringComparison.OrdinalIgnoreCase)) input=input.Remove(5,1);
        if (input.StartsWith("happ://add/",StringComparison.OrdinalIgnoreCase))
        {
            input=input[11..];
            if (input.StartsWith("https%3A",StringComparison.OrdinalIgnoreCase)) input=Uri.UnescapeDataString(input);
        }
        if (input.StartsWith("happ://",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для этого формата Happ нужна открытая HTTPS-ссылка на подписку или экспорт VLESS.");
        if (Regex.IsMatch(input,@"^[\p{L}\d.-]+\.[\p{L}\d-]+(:\d+)?/")) input="https://"+input;
        if (!input.StartsWith("https://",StringComparison.OrdinalIgnoreCase)) return null;
        if (input.Length>8192) throw new InvalidDataException("Слишком длинная ссылка на подписку.");
        input=input.Replace("&amp;","&");
        if (!Uri.TryCreate(input,UriKind.Absolute,out var uri) || uri.UserInfo.Length!=0 || uri.IsLoopback ||
            uri.Scheme!="https" || uri.Port<1 || input.Any(char.IsControl) || input.Contains('\\'))
            throw new InvalidDataException("Проверьте HTTPS-ссылку на подписку.");
        // Путь, порт и строка запроса принадлежат сервису. Не угадываем другие адреса по токену.
        return new Uri(uri.GetLeftPart(UriPartial.Query));
    }

    internal static bool SameSite(Uri site,Uri target)=>target.IsAbsoluteUri && target.Scheme==Uri.UriSchemeHttps &&
        target.UserInfo=="" && target.IdnHost==site.IdnHost && target.Port==site.Port;

    internal static HttpMessageHandler Transport()=>new HttpClientHandler {
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All
    };

    static async Task<HttpResponseMessage> Fetch(HttpClient client,Uri site,CancellationToken cancel)
    {
        var next=site;
        for (int i=0;i<5;i++)
        {
            var response=await client.GetAsync(next,cancel);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            using (response)
            {
                if (response.Headers.Location is not {} location || !Uri.TryCreate(next,location,out var to) || !SameSite(site,to))
                    throw new InvalidDataException("Подписка перенаправляет на другой сервер. Используйте конечную HTTPS-ссылку.");
                next=to;
            }
        }
        throw new InvalidDataException("Слишком много перенаправлений подписки.");
    }

    internal static async Task<VpnImport> Read(string input,VpnSource? known,string agent="",HttpMessageHandler? transport=null)
    {
        input=input.Trim().Trim('\uFEFF','\u200B').Trim();
        int marker=input.IndexOf("](",StringComparison.Ordinal);
        if (marker>0 && input.StartsWith('[') && input.EndsWith(')') && !input.Contains('\n'))
            input=input[(marker+2)..^1].Trim();
        var uri=SubscriptionUri(input);
        if (uri==null) return Parse(input);
        using var client=new HttpClient(transport??Transport()) { MaxResponseContentBufferSize=Limit };
        using var deadline=new CancellationTokenSource(20000);
        agent=agent.Trim();
        client.DefaultRequestHeaders.Add("X-Device-OS","Windows");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/plain, application/json, application/yaml, */*;q=0.5");
        if (agent.Length>128 || agent.Any(c=>c<' ' || c>'~') ||
            !client.DefaultRequestHeaders.UserAgent.TryParseAdd(agent==""?"ZapretUI/1.1.0":agent))
            throw new InvalidDataException("Некорректное имя клиента подписки.");
        try
        {
            using var response=await Fetch(client,uri,deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                bool deviceHeader=response.Headers.Any(h=>h.Key.Contains("hwid",StringComparison.OrdinalIgnoreCase));
                string reason=(int)response.StatusCode switch {
                    403 or 404 when deviceHeader=>"В ответе сервиса есть отметка HWID. Проверьте регистрацию устройства и лимит устройств в панели.",
                    401 or 403=>"Доступ запрещён. Проверьте срок действия и ограничения на клиента или устройство.",
                    404=>"Сервис не выдал подписку. Проверьте путь, порт и ограничения устройств в панели.",
                    429=>"Слишком много запросов. Повторите позже.",
                    _=>"Не удалось получить подписку. Повторите позже."
                };
                throw new InvalidDataException($"HTTP {(int)response.StatusCode} · {reason}");
            }
            var src=new VpnSource { Url=uri.AbsoluteUri,Agent=agent,Updated=DateTimeOffset.UtcNow };
            if (known!=null)
            {
                src.Id=known.Id;
                src.FallbackNumber=known.FallbackNumber;
                src.Icon=known.Icon;
                if (known.Renamed) { src.Name=known.Name; src.Renamed=true; }
            }
            foreach (var header in response.Headers) src.Metadata(header.Key,header.Value.FirstOrDefault());
            var body=await response.Content.ReadAsStringAsync();
            var parsed=Parse(body,src);
            if (src.Name=="" && known!=null) src.Name=known.Name;
            return parsed;
        }
        catch(OperationCanceledException) { throw new InvalidDataException("Сервис не ответил за 20 секунд. Прежняя подписка сохранена."); }
        catch(HttpRequestException e) when (e.InnerException is System.Security.Authentication.AuthenticationException)
        { throw new InvalidDataException("Не удалось установить защищённое соединение с сервисом подписки."); }
        catch(Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Не удалось прочитать ответ сервиса. Проверьте сеть и размер подписки (до 1 МБ)."); }
    }
}
