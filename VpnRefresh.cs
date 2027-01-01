namespace Zapret;

internal sealed partial class VpnController
{
    readonly Dictionary<string,string> subscriptionIssues=new();
    bool startupChecked;
    internal Func<HttpMessageHandler>? SubscriptionTransport { get; set; }

    async Task<VpnImport> Download(string input,VpnSource? previous=null)
    {
        var before=Settings;
        // Импорт создаёт отдельный источник. Только обновление по ID получает прежнюю подписку.
        var batch=await VpnImport.Read(input,previous,previous?.Agent??"",SubscriptionTransport?.Invoke());
        if (batch.Source is {} source)
        {
            source.Distinguish(before.Sources);
            if (previous==null)
            {
                var entries=batch.Servers.Select(x=>(x.FeedIdentity,x.Alias)).ToHashSet();
                foreach(var existing in before.Sources.Where(x=>x.Url==source.Url))
                {
                    var saved=before.Servers.Where(x=>x.Source==existing.Id).ToArray();
                    if (saved.Length==batch.Servers.Count && entries.SetEquals(saved.Select(x=>(x.FeedIdentity,x.Alias))))
                        throw new InvalidDataException("Эта подписка с теми же серверами уже добавлена. Для обновления нажмите ↻ рядом с её названием.");
                }
            }
            var uri=new Uri(source.Url);
            var icon=await VpnFavicon.Fetch(uri,SubscriptionTransport?.Invoke());
            if (icon==null && !uri.IsDefaultPort && uri.HostNameType==UriHostNameType.Dns)
                icon=await VpnFavicon.Fetch(new UriBuilder(Uri.UriSchemeHttps,uri.IdnHost).Uri,SubscriptionTransport?.Invoke());
            if (icon!=null) source.Icon=icon;
        }
        before.Match(batch);
        return batch;
    }

    static async Task MergeServers(VpnSettings settings,VpnImport batch,string choice)
    {
        settings.Merge(batch,choice);
        await ServerCountries.Resolve(batch.Servers);
    }

    void ClearIssue(string id)=>subscriptionIssues.Remove(id);

    internal async Task RefreshAtStartup(Func<bool> open,Func<bool> idle,Action publish)
    {
        if (!VpnStore.Supported || startupChecked) return;
        startupChecked=true;
        var sources=Settings.Sources.ToArray();
        async Task<bool> WaitForUi()
        {
            while (open() && (!idle() || Starting || pending!=null)) await Task.Delay(250);
            return open();
        }

        foreach (var original in sources)
        {
            if (!await WaitForUi()) return;
            bool IsCurrent()=>Settings.Sources.Any(x=>x.Id==original.Id && x.Updated==original.Updated);
            if (!IsCurrent()) continue;
            try
            {
                var batch=await Download(original.Url,original);
                var ids=batch.Servers.Select(x=>x.Id).ToHashSet();
                if (batch.Source?.Id!=original.Id || batch.HasImportErrors ||
                    Settings.Servers.Any(x=>x.Source==original.Id && !ids.Contains(x.Id)))
                    throw new InvalidDataException("Ответ изменился или неполный. Прежние серверы сохранены. Обновите подписку вручную, чтобы проверить изменения.");

                await ServerCountries.Resolve(batch.Servers);
                if (!await WaitForUi()) return;
                // За время загрузки пользователь мог изменить избранное, переименовать или удалить подписку.
                if (!IsCurrent()) continue;
                var next=store.Load();
                var source=next.Sources.Single(x=>x.Id==original.Id);
                if (source.Renamed) { batch.Source.Name=source.Name; batch.Source.Renamed=true; }
                batch.Source.Distinguish(next.Sources);
                next.Match(batch);
                next.Merge(batch,"");
                store.Save(next);
                current=next;
                ClearIssue(original.Id);
            }
            catch(Exception ex)
            {
                if (!await WaitForUi()) return;
                if (!IsCurrent()) continue;
                subscriptionIssues[original.Id]=ex is InvalidDataException?ex.Message:"Не удалось обновить подписку. Прежние данные сохранены.";
            }
            publish();
        }
    }
}
