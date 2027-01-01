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
