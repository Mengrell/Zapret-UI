namespace Zapret;

internal sealed partial class VpnController
{
    internal string DemoUser=Guid.NewGuid().ToString();
    internal void UseTestSubscriptions()=>SubscriptionTransport=()=>new DemoSubscription(DemoUser);

    sealed class DemoSubscription(string user) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            var url=req.RequestUri!;
            if (url.Host=="demo.example" && url.AbsolutePath=="/favicon.ico")
            {
                const string svg="<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect width='32' height='32' rx='8' fill='#65e8c1'/><path d='M6 22 13 8l5 8 3-5 5 11Z' fill='#103033'/></svg>";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(svg) });
            }
            if (url.Host!="demo.example" || url.Port!=2096 || url.AbsolutePath is not ("/first" or "/api/sub/second"))
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            bool first=url.AbsolutePath=="/first";
            var title=first?"Домашняя сеть":"Рабочая сеть";
            var host=first?"paris":"moscow";
            string data=$"vless://{user}@{host}.example:443?security=tls#"+(first?"Paris":"Россия · Москва");
            var result=new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content=new StringContent(data) };
            result.Headers.TryAddWithoutValidation("profile-title","base64:"+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(title)));
            return Task.FromResult(result);
        }
    }
}

internal sealed partial class VpnController
{
    internal async Task StartTrayFixture(string lab)
    {
        int port=XrayProcess.FreePort();
        var config=new { log=new { loglevel="none" },inbounds=new[]{VpnXray.Local(port,"local")},outbounds=new[]{new { protocol="blackhole" }} };
        var core=await XrayProcess.Start(Path.Combine(lab,"xray.exe"),config,false,CancellationToken.None);
        try { await core.Ready(port,CancellationToken.None); }
        catch { core.Dispose(); throw; }
        sessions.Add("fixture",new Session(core,null,"","",port,0));
    }
}
