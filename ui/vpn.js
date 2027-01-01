// Состояние VPN и черновики правил не меняют состояние службы Zapret.
let net, browsers=[], sortServers='source', favoritesOnly=false;
const vpnTabs=['vpn','servers','proxy','routes'];
Object.assign(pages,{vpn:'VPN',servers:'Серверы',proxy:'Прокси',routes:'Маршрутизация'});
Object.assign(paths,{
  vpn:paths.shield,servers:'M3 3h18v7H3zM3 14h18v7H3zM7 6.5h1M7 17.5h1',
  proxy:'M3 4h18v16H3zM3 9h18M7 6.5h.2M10 6.5h.2M9 15h6m-2-2 2 2-2 2',
  routes:'M6 5a2 2 0 1 1-4 0 2 2 0 0 1 4 0ZM6 5h10a3.5 3.5 0 0 1 0 7H8a3.5 3.5 0 0 0 0 7h12m-3-3 3 3-3 3',
  grid:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  star:'m12 2 3 6.5 7 1-5 5 1.2 7L12 18l-6.2 3.5 1.2-7-5-5 7-1z',
  pencil:'m15 5 4 4M4 20l4-1L21 6l-4-4L4 15z',
  check:'m4 12 5 5L20 6'
});
const directions={vpn:'VPN',zapret:'Zapret',direct:'Напрямую'};
const modes={foreign:'Зарубежный',selected:'Только выбранные'};
const protocols={both:'TCP и UDP',tcp:'TCP',udp:'UDP'};
const ruleTypes={site:'Сайт',app:'Приложение'};
let ruleKind='site';
const server=id=>net.servers.find(s=>s.id===id);
const source=id=>net.sources.find(s=>s.id===id)?.name||'Вручную';
const delayText=id=>server(id)?.protocol==='hysteria'?' · QUIC':net.latency[id]===undefined?'':net.latency[id]===null?' · нет ответа':' · '+net.latency[id]+' мс';
const labelServer=id=>server(id)?serverText(server(id))+' · '+source(server(id).source)+delayText(id):id?'Сервер удалён':'По умолчанию';
const netBtn=(k,text,ic='',style='secondary')=>btn('net:'+k,text,ic,style);
const field=(label,content)=>`<label>${label}${content}</label>`;
const input=(id,value='',placeholder='')=>`<input id="${id}" autocomplete="off" spellcheck="false" value="${esc(value??'')}" placeholder="${esc(placeholder)}">`;
const flagField=(id,label,checked)=>`<label class="check"><input type="checkbox" id="${id}" ${checked?'checked':''}>${label}</label>`;
const netPick=(label,id,options,value)=>field(label,select(id,options,value,label));
const value=id=>$(id).value.trim();
const netIcon=(op,ic,label,active=false)=>`<button type="button" class="icon ${active?'v-active':''}" data-do="net:${op}" title="${label}" aria-label="${label}">${icon(ic,16)}</button>`;
let inFlight='';
function vpnLabel(){
  return net?.error?'Недоступен':inFlight==='vpn'?'Подключение…':net?.live?.routeLost?'Маршрут недоступен':net?.live?.connected?'Подключён':net?.live?.errors?.['']?'Ошибка подключения':'Отключён';
}
function liveIndicators(){
  const vpn=document.querySelector('[data-do=go-vpn]'),proxy=document.querySelector('[data-do=go-proxy]');
  if(!vpn||!proxy)return;
  vpn.title='VPN · '+vpnLabel();
  vpn.setAttribute('aria-label',vpn.title);
  vpn.classList.toggle('v-error',!!net?.live?.errors?.['']||!!net?.live?.routeLost);
  vpn.classList.toggle('v-online',!!net?.live?.connected&&!net?.live?.routeLost);
  vpn.classList.toggle('v-busy',inFlight==='vpn');
  const list=net?.live?.browsers||[],extensions=net?.live?.extensions||{};
  const active=list.filter(k=>!extensions[k]||extensions[k]==='applied').length;
  proxy.classList.toggle('v-online',active>0);
  proxy.classList.toggle('v-error',Object.values(extensions).some(s=>s==='error'||s==='conflict'));
  proxy.classList.toggle('v-busy',inFlight==='proxy'||Object.values(extensions).includes('waiting'));
  proxy.title=active?'Прокси · подключено браузеров — '+active:list.length?'Прокси · проверьте расширение':'Прокси';
}
function networkEvent(live){
  if(!net||net.error)return;
  net.live=live;
  if(state && live.xrayVersion && !state.xrayVersion){
    state.xrayVersion=live.xrayVersion;
    if(xrayAvailable===live.xrayVersion){
      xrayAvailable='';
      xrayInfo='Установлена последняя версия';
      refreshOffers();
    }
  }
  liveIndicators();
  if(['vpn','proxy'].includes(page)&&!waiting)render();
}
function requestLink(key){
  const active=key?net.live.browsers.includes(key):net.live.connected;
  if(active){
    if(!key||net.live.extensions?.[key])return netRequest('disconnect',{key});
    return dialog('Отключить прокси?','<p>Запросим закрытие отдельного окна браузера Zapret UI. Сохраните изменения в его вкладках.</p>','Отключить',()=>netRequest('disconnect',{key}));
  }
  if(!key&&net.mode==='selected'&&!net.rules.some(r=>r.enabled&&r.route==='vpn')){
    return dialog('Нет правил VPN','<p>В режиме «Только выбранные» нужен хотя бы один сайт, порт или приложение с направлением VPN. Также можно выбрать другой режим.</p>','Добавить правило',()=>{modal.close();go('routes');ruleForm()});
  }
  const action=key?'Открыть отдельное окно':'Подключить VPN';
  const notice=key?'Откроется отдельный профиль браузера с локальным HTTP-прокси. Обычные окна сохранят свои настройки.':
    'Xray создаст виртуальный адаптер Windows. Выбран режим «'+modes[net.mode]+'». DNS адаптера — Cloudflare. При обрыве соединение может вернуться к обычному маршруту.';
  dialog(action,`<p>${notice}</p><small>${net.live.xrayVersion?'Проверим файлы ядра.':'С GitHub загрузятся Xray-core, Wintun, GeoIP и GeoSite.'}${key?'':' Для проверки соединения выполним HTTPS-запрос через сервер к www.cloudflare.com.'}</small>`,action,()=>netRequest('connect',{key}));
}
function vpnNav(){
  const tab=document.querySelector('[data-do=go-vpn]');
  tab.title='VPN · '+(net?.error||'Выключен');
  tab.setAttribute('aria-label',tab.title);
  liveIndicators();
  $('v-head')?.remove();
  if(page!=='vpn'&&vpnTabs.includes(page)&&!net?.error){
    $('title').insertAdjacentHTML('afterend','<div id="v-head">'+({
      servers:netBtn('import','Добавить профиль','plus','primary'),
      routes:netBtn('probe','Проверить правило','pulse'),
      proxy:netBtn('addproxy','Добавить прокси','plus','primary')
    })[page]+'</div>');
  }
}
function modeButtons(){
  const captions={foreign:'Российские сервисы напрямую',selected:'Сайты, приложения и порты'};
  return Object.entries(modes).map(([id,title])=>{
    const checked=net.mode===id;
    const locked=net.live.connected?'disabled title="Для смены режима отключите VPN"':'';
    return `<button data-do="net:mode:${id}" aria-pressed="${checked}" ${locked}>
      ${icon(id==='foreign'?'globe':'grid',24)}
      <span>${title}<small>${captions[id]}</small></span>
      <span class="mode-mark">${checked?icon('check',14):''}</span>
    </button>`;
  }).join('');
}
function fastestServer(){
  return net.servers.filter(x=>net.latency[x.id]!=null).sort((a,b)=>net.latency[a.id]-net.latency[b.id])[0];
}
function vpnMain(){
  const live=net.live, online=live.connected, error=live.errors[''];
  const x=online?server(live.id):net.auto?fastestServer():server(net.selected);
  const name=x?(net.auto?'Автовыбор · ':'')+serverText(x)+delayText(x.id):
    net.auto?'Измерьте задержку на вкладке «Серверы»':net.selected?'Выбранный сервер удалён':net.servers.length?'Выбрать сервер':'Добавьте сервер или подписку';
  const ports=online?'HTTP '+live.http+' · SOCKS5 '+live.socks:net.socks||net.http||x?.custom?'Вручную':'Автоматически · HTTP и SOCKS5';
  const active=online&&!live.routeLost;
  return `<section class="hero vpn-hero ${active?'vpn-online':''}">
    ${vpnMap()}
    <div class="summary">
      <div class="label"><i class="${active?'on':''}"></i> XRAY · ${x?esc(protocolName(x)):'VPN'}</div>
      <div class="headline" aria-live="polite">${vpnLabel()}</div>
      <button class="vpn-server" data-do="go-servers" title="${x?esc(labelServer(x.id)):'Серверы и подписки'}">
        ${x?flag(x):''}<span>${esc(name)}</span>${icon('right',15)}
      </button>
    </div>
    <div class="vpn-tools">
      ${net.servers.length?netIcon('import','plus','Добавить профиль'):''}
      ${netIcon('ports','tune','Порты подключения · '+ports)}
    </div>
    ${error?'<p class="vpn-error" role="alert">'+esc(error)+'</p>':''}
    ${online?netBtn('link','Отключиться','stop','primary connected'):net.servers.length?netBtn('link','Подключить','power','primary'):netBtn('import','Добавить профиль','plus','primary')}
    <div class="launch" role="group" aria-label="Режим VPN">${modeButtons()}</div>
  </section>`;
}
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
function ruleRow(r){
  const name=r.kind==='port'?r.ports:r.kind==='app'?r.target.split('\\').pop():r.target;
  const dest=[directions[r.route]];
  if(r.route==='vpn')dest.push(labelServer(r.primary),...(r.backup?['резерв — '+labelServer(r.backup)]:[]));
  const desc=[protocols[r.protocol],r.kind!=='port'?r.ports:'',r.subs?'с поддоменами':'',...dest].filter(Boolean).join(' · ');
  const title=r.kind==='app'?'<span title="'+esc(r.target)+'">'+esc(name)+'</span>':esc(name);
  return row(({site:'globe',app:'chip',port:'routes'})[r.kind],title,esc(desc),
    `<button class="switch" role="switch" aria-label="Активное правило" aria-checked="${r.enabled}" data-do="net:toggle:${r.id}"></button>`+
    netBtn('rule:'+r.id,'Изменить')+netIcon('remove:'+r.id,'trash','Удалить правило'),r.enabled?'mint':'');
}
function vpnRoutes(){
  const tabs=Object.entries(ruleTypes).map(([id,label])=>
    `<button data-do="net:ruleKind:${id}" aria-pressed="${ruleKind===id}">${icon(id==='site'?'globe':'chip',17)}${label}</button>`).join('');
  const selected=net.rules.filter(r=>r.kind===ruleKind);
  const ports=net.rules.filter(r=>r.kind==='port');
  const hint=net.mode==='foreign'?'Сейчас выбран режим «Зарубежный». Правила действуют только в режиме «Только выбранные».':
    'В режиме «Только выбранные» правило сайта имеет приоритет над правилом приложения.';
  const empty=ruleKind==='site'?'Сайтов пока нет.':'Приложений пока нет.';
  return `<section class="card rule-panel">
    <div class="heading">
      <div class="rule-kinds" role="group" aria-label="Тип правила">${tabs}</div>
      ${netBtn('rule','Добавить','plus','primary')}
    </div>
    <p class="rule-hint">${hint}</p>
    ${selected.length?selected.map(ruleRow).join(''):'<p class="rule-empty">'+empty+'</p>'}
  </section>`+(ports.length?card('Сохранённые правила портов',ports.map(ruleRow).join('')):'');
}
const proxyTypes={http:'HTTP',https:'HTTPS',socks5:'SOCKS5',vless:'Сервер Xray из подписки или профиля'};
function browserList(){return Array.from(new Set([...net.proxies.map(p=>p.path),...browsers]))}
function browserName(path){
  const exe=path.split('\\').pop().toLowerCase();
  return ({'chrome.exe':'Google Chrome','msedge.exe':'Microsoft Edge','firefox.exe':'Mozilla Firefox','brave.exe':'Brave','browser.exe':'Яндекс Браузер','opera.exe':path.toLowerCase().includes('opera gx')?'Opera GX':'Opera'})[exe]||exe;
}
function proxyInfo(p){
  return p.type==='vless'?'Xray · '+labelServer(p.primary):proxyTypes[p.type]+' · '+p.host+':'+p.port;
}
function proxyName(p){return p.label||proxyInfo(p)}
function assignProxy(index){
  const path=browserList()[index],current=net.proxies.find(x=>x.path===path);
  const choices=Object.fromEntries(net.library.map(p=>[p.id,p.label?p.label+' · '+proxyInfo(p):proxyInfo(p)]));
  dialog('Прокси для '+browserName(path),
    netPick('Сохранённый прокси','px-assign',choices,current?.id||net.library[0].id)+
    (current?'<small>Список доменов браузера сохранится.</small>':''),
    'Назначить',()=>netRequest('assign',{key:path,profileId:value('px-assign')}));
}
function proxyForm(id=''){
  const p=net.library.find(x=>x.id===id);
  const options=Object.fromEntries(net.servers.map(x=>[x.id,labelServer(x.id)]));
  dialog(p?'Изменить прокси':'Добавить прокси',field('Название',input('px-name',p?.label,'Необязательно'))+
    netPick('Протокол','px-type',proxyTypes,p?.type||'http')+
    `<div id="px-remote"><div class="v-pair v-address">${field('Сервер',input('px-host',p?.host,'proxy.example'))}${field('Порт',input('px-port',p?.port,'8080'))}</div>
    ${p?.hasAuth?flagField('px-keep','Сохранить текущие логин и пароль',true):''}
    <div id="px-auth"><div class="v-pair">${field('Логин',input('px-user'))}
    ${field('Пароль','<input type="password" id="px-pass" autocomplete="new-password" maxlength="255">')}</div></div>
    <small>Если авторизация не нужна, оставьте оба поля пустыми.</small><small id="px-warning">HTTP передаёт данные авторизации прокси без шифрования.</small></div>
    <div id="px-server">${netPick('Основной сервер','px-first',{'':'Выберите сервер',...options},p?.primary)}
    ${netPick('Резервный сервер','px-back',{'':'Без резерва',...options},p?.backup)}</div>
    <small>${p?'Изменения применятся ко всем назначениям этого прокси.':'После сохранения выберите прокси в строке нужного браузера.'}</small>`,
    'Сохранить',()=>{
      return netRequest('profile',{key:id,label:value('px-name'),keepAuth:!!$('px-keep')?.checked,profile:{
        path:'',type:value('px-type'),host:value('px-host'),port:value('px-port'),username:value('px-user'),password:$('px-pass').value,
        primary:value('px-first'),backup:value('px-back'),domains:[]
      }});
    });
  function sync(){
    $('px-remote').hidden=value('px-type')==='vless';
    $('px-server').hidden=!$('px-remote').hidden;
    $('px-auth').hidden=!!$('px-keep')?.checked;
    $('px-warning').hidden=value('px-type')!=='http';
  }
  $('px-type').onchange=sync;
  if($('px-keep'))$('px-keep').onchange=sync;
  sync();
}
function proxyDomains(index){
  const path=browserList()[index],p=net.proxies.find(x=>x.path===path);
  const items=[...p.domains];
  function normalize(text){
    const input=text.includes('://')?text:'https://'+text;
    // WebView2 кодирует звёздочку в имени узла, поэтому снимаем маску до разбора URL.
    const plain=input.replace(/^(https?:\/\/)\*?\./i,'$1');
    const url=new URL(plain);
    let host=url.hostname.toLowerCase().replace(/\.$/,'');
    if(!['http:','https:'].includes(url.protocol)||url.username||url.password||!host||
       !/^[a-z0-9-]+(?:\.[a-z0-9-]+)*$/.test(host)||/^[\d.]+$/.test(host))throw Error();
    if(!host.includes('.')&&plain!==input)throw Error();
    while(host.startsWith('www.')&&host.indexOf('.',4)>=0)host=host.slice(4);
    return host.includes('.')?'*.'+host:host;
  }
  function draw(){
    const list=$('px-in-list');
    list.innerHTML=items.map((name,i)=>`<div>${icon('globe',15)}<span>${esc(name)}</span>
      <button type="button" title="Удалить" aria-label="Удалить ${esc(name)}" data-remove="${i}">${icon('trash',15)}</button></div>`).join('');
    list.querySelectorAll('[data-remove]').forEach(button=>button.onclick=()=>{
      items.splice(+button.dataset.remove,1);draw();$('error').textContent='';
    });
  }
  function add(){
    const raw=value('px-in');
    if(!raw)return true;
    try{
      const names=raw.split(/\s+/).filter(Boolean).map(normalize);
      for(const name of names)if(!items.includes(name))items.push(name);
      $('px-in').value='';
      $('error').textContent='';
      draw();$('px-in').focus();return true;
    }catch{$('error').textContent='Укажите домен, маску или URL сайта.';return false}
  }
  dialog('Домены · '+browserName(path),
    '<label for="px-in">Домены через прокси</label>'+
    '<div class="v-domain-entry">'+input('px-in','','https://example.com/')+
    '<button type="button" class="secondary" id="px-in-add">'+icon('plus',15)+'Добавить</button></div>'+
    '<div class="v-domain-list" id="px-in-list"></div>',
    'Сохранить',()=>{
      if(!add())return;
      netRequest('domains',{key:path,domains:items});
    });
  draw();
  $('px-in-add').onclick=add;
  $('px-in').onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();add()}};
}
function proxyGuide(i){
  const path=browserList()[i];
  const address=path.toLowerCase().endsWith('msedge.exe')?'edge://extensions':'chrome://extensions';
  dialog('Подключить обычный браузер',`<p>Один раз добавьте расширение в профиль ${esc(path.split('\\').pop())}.</p>
    <ol class="v-guide"><li>Нажмите «Открыть папку» и скопируйте путь из адресной строки Проводника.</li>
    <li>Откройте <code>${address}</code> в выбранном браузере и включите режим разработчика.</li>
    <li>Нажмите «Загрузить распакованное расширение» и выберите эту папку.</li></ol>
    <small>При работающем Zapret UI расширение направит выбранные сайты через локальный прокси. Остальные сайты открываются напрямую. Настройки другого расширения сохраняются.</small>`,
    'Открыть папку',()=>netRequest('folder',{key:path}));
}
function automaticProxy(i){
  const path=browserList()[i],p=net.proxies.find(x=>x.path===path);
  if(!p.domains.length)return proxyDomains(i);
  dialog('Прокси в обычном браузере',`<p>${esc(path.split('\\').pop())} · ${'Сайтов через прокси — '+p.domains.length}</p>
    <small>Требуется разовая установка расширения. Прокси будет включаться при запуске Zapret UI независимо от VPN и Zapret. Отключить его можно здесь или в трее.</small>
    ${net.live.xrayVersion?'':'<small>С GitHub загрузятся Xray-core, Wintun, GeoIP и GeoSite.</small>'}`,
    'Включить',()=>netRequest('autoproxy',{key:path},()=>{
      modal.close();
      if(net.live.extensions[path]==='waiting')setTimeout(()=>proxyGuide(browserList().indexOf(path)),80);
    }));
}
function vpnProxy(){
  const extLabels={waiting:'Ожидание расширения',applied:'Активен в браузере',conflict:'Другой прокси уже управляет браузером',error:'Ошибка расширения'};
  const list=browserList().map((path,i)=>{
    const p=net.proxies.find(x=>x.path===path);
    const name=path.split('\\').pop(),online=net.live.browsers.includes(path);
    const ext=net.live.extensions?.[path],canAuto=name.toLowerCase()!=='firefox.exe';
    const status=ext?extLabels[ext]:online?'Отдельное окно':p?'Назначен':'';
    const label=p?proxyName(p)+' · Доменов — '+p.domains.length:'Прокси не назначен';
    const actions=!p?(net.library.length?netBtn('assign:'+i,'Выбрать прокси','plus'):''):
      (online?'':netIcon('forget:'+i,'close','Отвязать прокси')+netBtn('assign:'+i,'Сменить'))+
      (online&&!ext?'':netBtn('domains:'+i,'Домены','globe'))+
      (online?netBtn('link:'+i,'Отключить','stop'):!p.domains.length?'':canAuto?netBtn('autoproxy:'+i,'Включить','power','primary'):netBtn('link:'+i,'Открыть','play','primary'));
    const controls=p&&canAuto?'<div class="v-extra">'+(ext?netBtn('guide:'+i,'Установить расширение','folder','text'):online||!p.domains.length?'':netBtn('link:'+i,'Открыть в отдельном окне','arrow','text'))+'</div>':'';
    return '<div class="v-browser-row">'+row('globe',esc(browserName(path))+(status?' <span class="tag">'+esc(status)+'</span>':''),esc(label)+(net.live.errors[path]?'<br><span class="danger">'+esc(net.live.errors[path])+'</span>':''),actions,online?'mint':'blue')+controls+'</div>';
  }).join('');
  const saved=net.library.map(p=>{
    const assigned=net.proxies.filter(x=>x.id===p.id).map(x=>browserName(x.path));
    const details=[p.label?proxyInfo(p):'',p.hasAuth?'С авторизацией':'',assigned.join(', ')||'Не назначен'];
    return row('proxy',esc(proxyName(p)),esc(details.filter(Boolean).join(' · ')),
      netIcon('profile:'+p.id,'pencil','Изменить прокси')+netIcon('deleteProxy:'+p.id,'trash','Удалить прокси'),'mint');
  }).join('');
  return card('Мои прокси',saved||'<p class="v-hint">Нажмите «Добавить прокси». После сохранения его можно назначить одному или нескольким браузерам.</p>')+
    card('Браузеры',list||'<p class="v-hint">Укажите EXE вручную или повторите поиск установленных браузеров.</p>','<div class="line">'+netBtn('browsers','Найти браузеры','refresh','text')+netBtn('browser','Указать EXE','folder','ghost')+'</div>');
}
function vpnPage(){
  if(!net||net.error)return card('Недоступно','<p class="v-hint">'+esc(net?.error||'Проверьте профиль.')+'</p>');
  if(page==='vpn')return vpnMain();
  return ({servers:vpnServers,proxy:vpnProxy,routes:vpnRoutes})[page]()+
    '<p class="v-note">Предварительная сборка · При активном VPN или прокси кнопка закрытия сворачивает приложение в трей.</p>';
}
async function netRequest(op,props={},done){
  if(waiting)return;
  waiting=true;
  const previous=modal.querySelector('form');
  if(op==='connect'||op==='autoproxy'||op==='disconnect'){
    inFlight=op!=='disconnect'?(props.key?'proxy':'vpn'):'';
    liveIndicators();
    working(op!=='disconnect'?'Подготовка подключения…':'Отключение…');
    if(op!=='disconnect')modal.insertAdjacentHTML('beforeend','<div class="actions">'+netBtn('cancel','Отменить')+'</div>');
  }
  if(op==='locations'||op==='save')working('Определяем страны серверов…');
  if(['preview','refresh','measure'].includes(op))working(op==='measure'?'Измеряем задержку…':'Проверяем профиль…');
  try{
    const {result}=await call('vpn',{op,...props});
    if(result.vpn){net=result.vpn;render()}
    if(done)done(result);
    else if(modal.open)modal.close();
  }catch(e){
    if(previous&&modal.open){
      modal.replaceChildren(previous);
      $('error').textContent=e.message;
    }else{
      if(modal.open)modal.close();
      toast(e.message,true);
    }
  }finally{waiting=false;inFlight='';if(op==='connect'||op==='autoproxy'||op==='disconnect')render()}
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
function ruleForm(r={id:'',kind:ruleKind,target:'',subs:true,protocol:'both',ports:'',route:'vpn',primary:'',backup:'',enabled:true}){
  const options=Object.fromEntries(net.servers.map(x=>[x.id,labelServer(x.id)]));
  for(const id of [r.primary,r.backup])if(id&&!options[id])options[id]='Сервер удалён';
  const site=r.kind==='site',app=r.kind==='app';
  const title=r.id?'Изменить правило':site?'Добавить сайт':'Добавить приложение';
  const target=site?field('Домен или URL',input('v-site',r.target,'example.com'))+flagField('v-subs','Включая поддомены',r.subs):
    app?field('Приложение',`<span class="rule-app">${input('v-app',r.target,'Путь к файлу EXE')}${netBtn('pick','Выбрать EXE','folder')}</span>`):'';
  dialog(title,target+
    `<div class="v-pair">${netPick('Протокол','v-proto',protocols,r.protocol)}${field('Порты назначения',input('v-ports',r.ports,'443, 8000-8100'))}</div>
    ${netPick('Направление','v-route',directions,r.route)}
    <div id="v-dest">${netPick('Основной сервер','v-first',{'':'По умолчанию',...options},r.primary)}
    ${netPick('Резервный сервер','v-backup',{'':'Без резерва',...options},r.backup)}</div>
    <p id="v-direct">При работающем Zapret обход WinDivert пока не подтверждён.</p>`,'Сохранить',()=>{
      netRequest('rule',{rule:{id:r.id,kind:r.kind,target:site?value('v-site'):app?value('v-app'):'',subs:site&&$('v-subs').checked,
        protocol:value('v-proto'),ports:value('v-ports'),route:value('v-route'),primary:value('v-first'),backup:value('v-backup'),enabled:r.enabled}});
    });
  const sync=()=>{
    $('v-dest').hidden=value('v-route')!=='vpn';
    $('v-direct').hidden=value('v-route')!=='direct';
  };
  $('v-route').onchange=sync;
  sync();
}
function netAction(key){
  const [,op,id='']=key.split(':');
  switch(op){
    case 'mode':if(id!==net.mode)return netRequest(op,{key:id});return;
    case 'link':return requestLink(id===''?'':browserList()[+id]);
    case 'autoproxy':return automaticProxy(+id);
    case 'guide':return proxyGuide(+id);
    case 'source':sourceFilter=sourceFilter===id?'':id;countryFilter='';favoritesOnly=false;render();return;
    case 'domains':return proxyDomains(+id);
    case 'addproxy':return proxyForm();
    case 'assign':return assignProxy(+id);
    case 'profile':return proxyForm(id);
    case 'deleteProxy':{
      if(net.proxies.some(x=>x.id===id))return toast('Сначала отвяжите прокси от браузеров.',true);
      const p=net.library.find(x=>x.id===id);
      return dialog('Удалить прокси?','<p>'+esc(proxyName(p))+'</p>','Удалить',()=>netRequest(op,{key:id}),true);
    }
    case 'forget':{
      const path=browserList()[+id];
      return dialog('Отвязать прокси?','<p>Для '+esc(browserName(path))+' будет удалён список доменов. Сам прокси останется в «Мои прокси».</p>','Отвязать',()=>netRequest('forget',{key:path}),true);
    }
    case 'import':
      dialog('Добавить профиль',field('Вставьте ссылку или конфигурацию','<textarea class="v-private" id="v-import" required maxlength="1048576" autocomplete="off" spellcheck="false" placeholder="vless://… или https://…"></textarea>')+
        '<small>Ссылки на подписки вставляйте по одной на строку. Поддерживаются HTTPS, happ://add/https://…, списки, Base64, JSON и YAML.</small>',
        'Проверить',()=>netRequest('preview',{input:value('v-import')},importReview));
      return;
    case 'rename':return subscriptionSettings(id);
    case 'refresh':return netRequest(op,{key:id},importReview);
    case 'measure':
      return dialog('Измерить задержку','<p>Приложение установит TCP-соединение с каждым сервером из списка. Это проверит доступность порта без передачи ключей. Используйте только доверенные профили.</p>','Измерить',()=>netRequest('measure'));
    case 'favorites':favoritesOnly=!favoritesOnly;render();return;
    case 'delete':case 'unsubscribe':case 'remove':
      dialog('Подтвердите удаление','<p>'+(op==='remove'?'Удалить правило?':op==='delete'?'Удалить сервер? Назначения в правилах потребуется проверить.':'Удалить подписку и её серверы? Проверьте назначения в правилах.')+'</p>',
        'Удалить',()=>netRequest(op,{key:id}),true);
      return;
    case 'ports':{
      const x=server(id||net.selected);
      dialog('Порты подключения',`<p>Оставьте поле пустым для автоматического выбора.</p>
        <div class="v-pair">${field('Локальный HTTP',input('v-http',net.http,'Авто'))}${field('Локальный SOCKS5',input('v-socks',net.socks,'Авто'))}</div>
        ${x?field('Порт сервера · '+esc(x.name),input('v-remote',x.custom,'Из профиля · '+x.port)):''}${netBtn('reset','Вернуть автоматически','refresh','text')}`,
        'Сохранить',()=>netRequest(op,{key:x?.id||'',http:value('v-http'),socks:value('v-socks'),remote:x?value('v-remote'):''}));
      return;
    }
    case 'reset':for(const el of modal.querySelectorAll('input'))el.value='';return;
    case 'ruleKind':
      if(Object.keys(ruleTypes).includes(id)&&ruleKind!==id){
        ruleKind=id;
        render();
        document.querySelector('.rule-kinds [aria-pressed=true]')?.focus({preventScroll:true});
      }
      return;
    case 'rule':return ruleForm(net.rules.find(r=>r.id===id));
    case 'pick':case 'browser':return netRequest('pick',{},({path})=>{
      if(!path)return;
      if(op==='pick')$('v-app').value=path;
      else{browsers=[...new Set([...browsers,path])];render()}
    });
    case 'browsers':return netRequest(op,{},data=>{browsers=Array.from(new Set([...data.browsers,...browsers]));render()});
    case 'probe':
      dialog('Проверить правило',field('Сайт',input('v-site','','example.com'))+field('Приложение',input('v-app'))+netBtn('pick','Выбрать EXE','folder')+
        `<div class="v-pair">${netPick('Протокол','v-proto',{tcp:'TCP',udp:'UDP'},'tcp')}${field('Порт',input('v-port','443'))}</div><p id="v-result">Проверка правил режима «Только выбранные» без отправки трафика.</p>`,
        'Проверить',()=>netRequest('probe',{site:value('v-site'),app:value('v-app'),port:value('v-port'),protocol:value('v-proto')},
          ({route,reason})=>{$('error').textContent='';$('v-result').textContent=(directions[route]||'Обычная сеть')+' · '+reason}));
      return;
    default:return netRequest(op,{key:id});
  }
}
document.addEventListener('change',e=>{
  if(e.target.id==='v-order'){sortServers=e.target.value;render()}
  if(e.target.id==='v-country'){countryFilter=e.target.value;render()}
});

function vpnMap(){
 const color='#5adda9'
 const pts=[154,90]
 const path=`M${pts.join(' ')} Q226 -14 302 82`
 return `<svg class="globe" viewBox="44 0 326 204" aria-hidden="true">
 <defs>
 <pattern id="sea" width="12" height="12" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r=".75" fill="#70ffdb" opacity=".13"/></pattern>
 <pattern id="land" width="4.3" height="4.3" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r="1.25" fill="${color}" opacity=".57"/></pattern>
 <radialGradient id="veil" gradientUnits="userSpaceOnUse" cx="0" cy="0" r="1" gradientTransform="translate(207 102) scale(163 102)">
   <stop offset=".42" stop-color="#fff"/><stop offset=".74" stop-color="#aaa"/><stop offset="1" stop-color="#000"/>
 </radialGradient>
 <mask id="fader"><rect width="370" height="204" fill="url(#veil)"/></mask>
 </defs>
 <g mask="url(#fader)"><rect width="370" height="204" fill="url(#sea)"/>
 <path fill="url(#land)" d="M25 29l15-9 10 5 17-3-7 12-27 4zM76 84l10-17 8 4 2 11-7 10-14 3ZM96 98l11-12-6-12 5-9-5-6 10-12 7 8-7 9 10 9 4 11 8 4-2 8-24 2ZM148 68l-9-12 8-15 19-9 10-21 25-18 25-3 13 12-3 9-16-3-2 16-11 13-18 8-3 13-12 14-9-12 4-16-6-4-4 17zM187 58l16-15 20-7 3-19 10-1 16 11 19 1 13-12 7 5 13-15 13 8 28-19h60v189l-43 5-16-20 1-20-26-21-19-2-2-15-17 7-29 1-22 13-14 13-9 9-2 15-6-5-12-23-21-13-7-1 9 14 12 9-1 16-9 10-8-4 7-9-8-11-14-12-9-14-16-1-8 9-7 20-15 12-27-4 4-25 8-13 23 1 5-14-16-7-3-8 14 1 12-10 11-5 6-14 8 2-1 13 13 3 12-9 10 2 11-11 14-6-19-2zM69 213l7-21 12-14 32-4 28 3 18 10 20-2 21 17 20-7 17 15zM226 158l16-13 19 3 24 6 18 23-19 9-33-2-20-5z"/>
 <g fill="#113432"><path d="M229 134l13-10 22 4 5 8-14 7-20-1ZM204 63l19-9 3 8-15 9-2 12-9-6Z"/></g>
 <g fill="none" stroke="${color}" opacity=".3"><path d="M57 155Q81 45 154 90M154 90Q290 52 334 187M154 90Q109 150 178 201" stroke-dasharray="3 4"/></g>
 </g>
 <path class="vpn-line" d="${path}" fill="none" stroke="${color}" stroke-width="1.6" stroke-dasharray="5 4"/>
 ${[pts,[302,82]].map(([x,y])=>`<g transform="translate(${x} ${y})"><circle class="vpn-ring" r="16" fill="${color}" opacity=".13"/><circle r="10" stroke="${color}" stroke-opacity=".6" fill="#164940"/><circle r="4" fill="#b5ffee"/></g>`).join('')}
 </svg>`
}
