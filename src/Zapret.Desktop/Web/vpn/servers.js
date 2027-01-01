let sourceFilter='',countryFilter='';
const countries=new Intl.DisplayNames(['ru'],{type:'region'});
function countryOf(x){
  if(!x.country)return '';
  return countries.of(x.country)||x.country;
}
function flag(x){
  if(!/^[A-Z]{2}$/.test(x.country||''))return '';
  const label=esc(countryOf(x)+(x.estimated?' · по IP':''));
  return '<span class="v-flag" data-cc="'+x.country+'" role="img" title="'+label+'" aria-label="'+label+'"></span>';
}
function serverText(x){
  if(!x.country)return x.name;
  let name=x.name.replace(/[\u{1F1E6}-\u{1F1FF}]{2}/gu,'').trim();
  const region=countryOf(x);
  if(name.toLowerCase().startsWith(region.toLowerCase()) && !/[\p{L}]/u.test(name[region.length]||''))
    name=name.slice(region.length).replace(/^[\s·|:–—-]+/,'');
  return name||x.country;
}
function iconForSubscription(s){
  if(!s.icon||!/^data:image\/(png|jpeg|gif|webp|x-icon|svg\+xml);base64,[a-z0-9+/=]+$/i.test(s.icon))return '';
  return '<img class="v-favicon" alt="" src="'+s.icon+'" onerror="this.replaceWith(document.createRange().createContextualFragment(icon(\'layers\',20)))">';
}
function subscriptionFields(s,index=0){
  return field('Название подписки'+(index?' '+index:''),input(index?'v-sub-name-'+index:'v-sub-name',s.name));
}
function subscriptionSettings(id){
  const s=net.sources.find(x=>x.id===id);
  if(!s)return;
  const gb=n=>(n/1073741824).toLocaleString('ru-RU',{maximumFractionDigits:2})+' ГБ';
  const lines=['Серверов · '+net.servers.filter(x=>x.source===id).length,'Обновлено · '+new Date(s.updated).toLocaleString('ru-RU')];
  if(s.used!=null)lines.push('Использовано · '+gb(s.used));
  if(s.total!=null)lines.push(s.total===0?'Без лимита':s.used==null?'Лимит · '+gb(s.total):'Осталось · '+gb(Math.max(0,s.total-s.used)));
  if(s.expires)lines.push('Действует до '+new Date(s.expires*1000).toLocaleDateString('ru-RU'));
  const issue=net.subscriptionIssues?.[id];
  dialog('Настройки подписки',subscriptionFields(s)+'<p>'+lines.map(esc).join('<br>')+'</p>'+
    (issue?'<p class="danger">'+esc(issue)+'</p>':''),'Сохранить',()=>netRequest('rename',{key:id,name:value('v-sub-name')}));
}
function subscriptions(){
  return net.sources.map(s=>{
    const problem=net.subscriptionIssues?.[s.id];
    const actions=netBtn('source:'+s.id,sourceFilter===s.id?'Все серверы':'Показать')+
      netIcon('rename:'+s.id,'tune',problem||'Настройки подписки',!!problem)+
      netIcon('refresh:'+s.id,'refresh','Обновить подписку')+netIcon('unsubscribe:'+s.id,'trash','Удалить подписку');
    const visual=iconForSubscription(s);
    return row('layers',esc(s.name),'',actions,visual?'v-place':'blue',visual);
  }).join('');
}
function protocolName(x){
  const key=x?.protocol||'vless';
  return ({vmess:'VMess',trojan:'Trojan',vless:'VLESS',socks:'SOCKS5',shadowsocks:'Shadowsocks',hysteria:'Hysteria2'})[key]||key;
}
function vpnServers(){
  if(!net.sources.some(s=>s.id===sourceFilter))sourceFilter='';
  const visible=net.servers.filter(x=>(!sourceFilter||sourceFilter===x.source)&&(!favoritesOnly||x.favorite));
  const regions=[...new Set(visible.map(x=>x.country||'?'))].sort((a,b)=>countryOf({country:a==='?'?'':a}).localeCompare(countryOf({country:b==='?'?'':b}),'ru'));
  if(regions.length<2||!regions.includes(countryFilter))countryFilter='';
  const items=visible.filter(x=>!countryFilter||(x.country||'?')===countryFilter);
  if(sortServers==='latency')items.sort((a,b)=>(net.latency[a.id]??Infinity)-(net.latency[b.id]??Infinity));
  if(sortServers==='name')items.sort((a,b)=>a.name.localeCompare(b.name));
  if(sortServers==='country')items.sort((a,b)=>countryOf(a).localeCompare(countryOf(b),'ru'));
  const active=server(net.selected);
  const list=items.map(x=>row('servers',esc(serverText(x)),esc((x.estimated?'По IP · ':x.country?'':'Страна не указана · ')+source(x.source)+' · '+protocolName(x)+' · '+(x.custom||x.port)+delayText(x.id)),
    netIcon('star:'+x.id,'star','Избранное',x.favorite)+netIcon('ports:'+x.id,'routes','Порт сервера')+
    (x.source==='manual'?netIcon('delete:'+x.id,'trash','Удалить сервер'):'')+
    (x===active&&!net.auto?'<span class="tag">Выбран</span>':netBtn('select:'+x.id,'Выбрать')),x.country?'v-place':'mint',flag(x))).join('');
  return card('Подписки',subscriptions()||'<p class="v-hint">Чтобы подключить подписку, нажмите «Добавить профиль».</p>')+
    card('Серверы · '+items.length,
      (regions.length>1?'<div class="v-filter">'+select('v-country',{'':'Все страны',...Object.fromEntries(regions.map(cc=>[cc,cc==='?'?'Страна не указана':countries.of(cc)]))},countryFilter,'Страна сервера')+'</div>':'')+
      (sourceFilter?netBtn('source:'+sourceFilter,'Показать все подписки','layers','text'):'')+
      (net.selected&&!active?'<p class="danger">Выбранного сервера больше нет. Выберите другой.</p>':'')+
      (net.servers.length?row('pulse','Автовыбор по задержке','Для нового подключения. Измеряется время TCP-соединения.',`<button class="switch" role="switch" aria-label="Автовыбор" aria-checked="${net.auto}" data-do="net:auto"></button>`,'blue'):'')+
      (list||'<p class="v-hint">Здесь пока нет серверов.</p>'),
      net.servers.length?`<div class="line">${netIcon('favorites','star','Только избранное',favoritesOnly)}${select('v-order',{source:'По источнику',country:'По стране',latency:'По задержке',name:'По имени'},sortServers,'Порядок серверов')}${netBtn('measure','Задержка','pulse')}</div>`:'')+
    (net.servers.length?`<div class="spread">${netBtn('locations','Определить страны по IP','globe','text')}${btn('open-dbip','IP Geolocation by DB-IP','arrow','text')}</div>`:'');
}
function importReview({preview,more=[],problems=[]}){
  const batches=[preview,...more],multi=more.length>0;
  const p={...preview,servers:batches.flatMap(b=>b.servers),
    errors:batches.flatMap((b,i)=>b.errors.map(e=>multi?'Подписка '+(i+1)+' · '+e:e)),
    skipped:batches.reduce((n,b)=>n+b.skipped,0),duplicates:batches.reduce((n,b)=>n+b.duplicates,0)};
  const titleFields=batches.map((b,i)=>b.source?subscriptionFields(b.source,multi?i+1:0):'').join('');
  const numberOf=new Map(batches.map((b,i)=>[b.source?.id,i+1]));
  const prefix=x=>multi?'№'+numberOf.get(x.source)+' · ':'';
  const old=net.selected;
  const options=Object.fromEntries(p.servers.map(x=>[x.id,prefix(x)+serverText(x)+' · '+protocolName(x)+' · '+x.port]));
  const previous=p.source&&net.sources.find(s=>s.id===p.source.id);
  const removed=previous?net.servers.filter(x=>x.source===previous.id&&!(x.id in options)):[];
  const missing=new Set(removed.map(x=>x.id));
  const lost=[...net.rules,...net.library].filter(r=>[r.primary,r.backup].some(id=>missing.has(id)));
  const total=p.servers.length+p.skipped+p.duplicates;
  if(old)options['']=missing.has(old)?'Оставить без замены':'Сохранить текущий выбор';
  const recap='<p>Получено · '+total+'　 Доступно для импорта · '+p.servers.length+
    '<br>Пропущено · '+p.skipped+'　 Дубликаты · '+p.duplicates+'</p>';
  const errors=p.errors.length?'<details><summary>Причины пропусков</summary><div class="v-list">'+p.errors.map(e=>'<p class="danger">'+esc(e)+'</p>').join('')+'</div></details>':'';
  const warning=(removed.length?'<p class="danger">В обновлении «'+esc(previous.name)+'» отсутствуют серверы ('+removed.length+') — '+removed.slice(0,4).map(x=>esc(serverText(x))).join(', ')+(removed.length>4?'…':'')+'.</p>':'')+
    (missing.has(old)?'<p>Среди них выбранный сервер. Выберите замену или нажмите «Отмена», чтобы оставить прежний список.</p>':'')+
    (lost.length?'<p class="danger">Затронутые правила и прокси · '+lost.length+'. Проверьте назначения.</p>':'');
  const list=p.servers.map(x=>'<p>'+flag(x)+esc(prefix(x)+serverText(x))+' · '+protocolName(x)+' · '+x.port+'</p>').join('');
  dialog(previous?'Обновление подписки':'Проверка импорта',titleFields+problems.map(e=>'<p class="danger">'+esc(e)+'</p>').join('')+recap+errors+warning+
    netPick('Активный сервер','v-pick',options,old?'':p.servers[0].id)+
    '<div class="v-list">'+list+'</div>'+
    (missing.size?flagField('v-loss','Удалить эти серверы из обновляемой подписки',false):''),
    'Сохранить',()=>{
      if(missing.size&&!$('v-loss').checked){$('error').textContent='Если список неполный, нажмите «Отмена». Прежние записи сохранятся.';return}
      const names=Object.fromEntries(batches.filter(b=>b.source).map((b,i)=>[b.source.id,value(multi?'v-sub-name-'+(i+1):'v-sub-name')]));
      netRequest('save',{key:value('v-pick'),names,confirmLoss:!!$('v-loss')?.checked},()=>{
        sourceFilter='';countryFilter='';favoritesOnly=false;sortServers='country';modal.close();go('servers');
      });
    });
  modal.querySelector('form').dataset.review='yes';
}
modal.addEventListener('close',()=>{
  if(modal.querySelector('[data-review]'))call('vpn',{op:'discard'}).catch(()=>{});
  if(!modal.open&&modal.querySelector('.v-private,[data-review],#px-pass'))modal.replaceChildren();
});
