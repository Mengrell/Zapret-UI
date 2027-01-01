'use strict';
const $ = id => document.getElementById(id);
const paths = {
 home:'M3 10 12 3l9 7v10a1 1 0 0 1-1 1h-5v-7H9v7H4a1 1 0 0 1-1-1Z',
 tune:'M4 6h6m4 0h6M4 12h11m4 0h1M4 18h2m4 0h10M10 4v4m5 2v4m-5 2v4M6 18h4M10 6h4m1 6h4',
 download:'M12 3v12m-5-5 5 5 5-5M4 15v4a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-4',
 tool:'M21 6a6 6 0 0 1-7.6 7.6L6 21a2.12 2.12 0 0 1-3-3l7.4-7.4A6 6 0 0 1 18 3l-4 4 3 3Z',
 folder:'M3 18V6a2 2 0 0 1 2-2h5l2 3h7a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2Z',
 github:'M9 22v-4c-4 1.5-4-2-6-2.5m12 6.5v-3.5c0-1-.2-1.6-.8-2.2 3.8-.4 6.8-1.8 6.8-7a5.4 5.4 0 0 0-1.5-3.8A5 5 0 0 0 19 2s-1-.3-4 1.4a12 12 0 0 0-6 0C6 1.7 5 2 5 2a5 5 0 0 0-.5 3.5A5.4 5.4 0 0 0 3 9.3c0 5.2 3 6.6 6.8 7-.5.5-.8 1.1-.8 2.2',
 refresh:'M20 11a8 8 0 0 0-14-4L3 10m0-6v6h6m-5 3a8 8 0 0 0 14 4l3-3m-6 0h6v6',
 right:'m9 6 6 6-6 6',close:'M6 6l12 12M6 18 18 6',plus:'M12 5v14M5 12h14',
 power:'M12 2v10M6 5a9 9 0 1 0 12 0',play:'m6 4 14 8-14 8Z',
 game:'M8 6h8c3 0 4 2 5 7l1 4c.4 3-2.5 4-4 2l-3-3H9l-3 3c-1.5 2-4.4 1-4-2l1-4c1-5 2-7 5-7ZM6 11h4M8 9v4m7-1h.1m2-2h.1',
 globe:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM2 12h20M12 2c-6 5-6 15 0 20 6-5 6-15 0-20Z',
 yt:'M3 7q0-2 3-2h12q3 0 3 2v10q0 2-3 2H6q-3 0-3-2ZM10 9l5 3-5 3Z',
 pulse:'M2 12h5l3-9 4 18 3-9h5',chip:'M5 5h14v14H5ZM9 9h6v6H9ZM9 2v3m6-3v3M9 19v3m6-3v3M2 9h3m-3 6h3M19 9h3m-3 6h3',
 file:'M5 3h10l4 4v14H5ZM14 3v5h5M9 12h6m-6 4h5',
 shield:'M12 2 3 6v5q0 7 9 11 9-4 9-11V6ZM8 12l3 3 5-6',
 terminal:'M3 4h18v16H3ZM7 9l3 3-3 3m6 0h4',
 layers:'M2 8 12 3l10 5-10 5ZM2 12l10 5 10-5M2 16l10 5 10-5',
 trash:'M3 6h18M9 6V3h6v3M5 6l1 14h12l1-14M10 10v6m4-6v6',
 arrow:'M5 19 19 5M6 5h13v13'
};
const icon=(name,size=19)=>`<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${name==='stop'?'<rect x="4" y="4" width="16" height="16" rx="3" fill="currentColor" stroke="none"/>':`<path d="${paths[name]}"/>`}</svg>`;
const esc=value=>String(value).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const pages={home:'Обзор',tune:'Настройки',download:'Обновления',tool:'Инструменты'};
const games={disabled:'Выключен',all:'TCP и UDP',tcp:'Только TCP',udp:'Только UDP'};
const ips={loaded:'По списку',none:'Выключен',any:'Все адреса'};
const statuses={running:'Запущена',stopped:'Остановлена',absent:'Не установлена',pending:'Переход…',unknown:'Нет доступа',paused:'Приостановлена'};
let state,page='home',selected='',serial=0,nextVersion='',checkInfo='Проверка ещё не выполнялась',checking=false;
let timer,waiting=false,listNotice=false,resumeFlow=false,pendingUpdate=false;
const callbacks=new Map();
let appVersionAvailable='',appInfo='Проверка ещё не выполнялась',appChecking=false,pendingApp=false;
let xrayAvailable='',xrayInfo='Проверка ещё не выполнялась',xrayChecking=false;
let lastOutput='',lastTitle='';
function report(title,output){
  modal.innerHTML=`<div class="heading"><h2>${esc(title)}</h2>${btn('close','','close','icon')}</div><pre>${esc(output)}</pre><div class="actions">${btn('close','Закрыть','','primary')}</div>`;
  if(!modal.open)modal.showModal();
}
function strategySelect(){
  const best=state.reports.top;
  if(!best.length)return select('strategy',mapNames(state.strategies),selected,'Стратегия');
  const option=(name,ping)=>`<option value="${esc(name)}" ${name===selected?'selected':''}><span>${esc(name)}</span>${ping==null?'':` <small>· ${ping.toLocaleString('ru-RU')} мс</small>`}</option>`;
  return `<select id="strategy" aria-label="Стратегия"><optgroup label="${best[0].unsupported?'По доступным проверкам':'Без ошибок'} · по пингу">
    ${best.map(r=>option(r.name,r.ping)).join('')}</optgroup>
    <optgroup label="Остальные стратегии">${state.strategies.filter(n=>!best.some(r=>r.name===n)).map(n=>option(n)).join('')}</optgroup></select>`;
}
const modal=$('modal');
new MutationObserver(()=>window.chrome.webview.postMessage({id:0,cmd:'dialog',open:modal.open}))
  .observe(modal,{attributes:true,attributeFilter:['open']});
window.chrome.webview.addEventListener('message',({data})=>{
  if(data.subscriptions){
    if(!waiting&&!modal.open){net=data.subscriptions;if(vpnTabs.includes(page))render()}
    return;
  }
  if(data.network){networkEvent(data.network);return}
  if(data.activated){refreshOnReturn();return}
  if(data.listsChanged){listNotice=true;notifyList();return}
  if(data.progress){if($('progress'))$('progress').textContent=data.progress;return}
  const cb=callbacks.get(data.id);
  if(cb){callbacks.delete(data.id); data.error ? cb.reject(new Error(data.error)) : cb.resolve(data);}
});
function call(cmd,props={}){
  return new Promise((resolve,reject)=>{
    const id=++serial;
    callbacks.set(id,{resolve,reject});
    window.chrome.webview.postMessage({id,cmd,...props});
  });
}
const applyNotice='Чтобы применить изменения, перезапустите стратегию или переустановите службу.';
function notifyList(){
  if(!listNotice||waiting||modal.open)return;
  listNotice=false;
  toast(applyNotice);
}
function toast(text,bad=false){
  clearTimeout(timer); $('toast').textContent=text; $('toast').className=bad?'bad':''; $('toast').hidden=false;
  timer=setTimeout(()=>$('toast').hidden=true,bad?9000:5200);
}
const btn=(action,label,symbol='',style='secondary')=>`<button type="button" data-do="${action}" class="${style}">${symbol?icon(symbol,16):''}${label}</button>`;
const row=(symbol,title,desc,action='',color='',visual='')=>`<div class="row"><span class="box ${color}">${visual||icon(symbol,20)}</span><div class="desc"><h3>${title}</h3>${desc?`<p>${desc}</p>`:''}</div>${action}</div>`;
const card=(title,body,action='',extra='')=>`<section class="card ${extra}"><div class="heading"><h2>${title}</h2>${action}</div>${body}</section>`;
function select(id,options,chosen,label){
  return `<select id="${id}" aria-label="${label}">${Object.entries(options).map(([key,value])=>`<option value="${esc(key)}" ${key===chosen?'selected':''}>${esc(value)}</option>`).join('')}</select>`;
}
const mapNames=list=>Object.fromEntries(list.map(n=>[n,n]));
function quick(key,symbol,title,text,color){
  return `<button class="row" data-do="${key}"><span class="box ${color}">${icon(symbol,21)}</span><div class="desc"><h3>${title}</h3><p>${text}</p></div><span class="chev">${icon('right',16)}</span></button>`;
}
function status(symbol,title,value,ok){
  return `<div class="row">${icon(symbol,17)}${title}<span class="${ok?'good':''}"><i class="${ok?'on':''}"></i>${value}</span></div>`;
}
function components(){
  return card('Компоненты',
    status('pulse','winws2.exe',state.process?'Запущен':'Не запущен',state.process)+
    status('shield','WinDivert',({running:'Активен',stopped:'Остановлен',absent:'Не активен'})[state.driver]||statuses[state.driver],state.driver==='running')+
    status('chip','Ядро winws2',state.hasEngine?'Найдено':'Отсутствует',state.hasEngine)+
    status('file','WinDivert64.sys',state.hasDriver?'Найден':'Отсутствует',state.hasDriver),'','status');
}
const filterRows=()=>quick('game','game','Игровой фильтр',games[state.game],'purple')+
    quick('ip','globe','Фильтр IPSet',ips[state.ip]+(state.ip==='loaded'?' · '+state.count.toLocaleString('ru-RU')+' записей':''),'blue')+
    quick('youtube','yt','YouTube WS',state.youtube==='disabled'?'Выключен':esc(state.youtube),'coral');
function appOfferLabel(){
  return appVersionAvailable===state.appVersion?'Новая сборка '+appVersionAvailable:'Версия '+appVersionAvailable;
}
function updateCards(){
  const confirmation='Установка требует подтверждения.';
  const panel=(type,title,description,action,color,label='Обновить')=>`<section class="card release">${row(type,esc(title),description,btn(action,label,'download','primary'),color)}</section>`;
  return (appVersionAvailable && !appChecking ? panel('layers','Zapret UI · '+appOfferLabel(),confirmation+
    ' Перезапустится только окно приложения. Служба продолжит работать.','offerApp','purple') : '')+
    (nextVersion && !checking ? panel('download','Компоненты Flowseal · Zapret '+nextVersion,confirmation+' Перед установкой остановите службу и закройте стратегии.','offer','mint') : '')+
    (xrayAvailable && !xrayChecking ? panel('vpn','Xray-core '+xrayAvailable,confirmation+' Перед установкой отключите VPN и прокси.','offerXray','blue',state.xrayVersion?'Обновить':'Установить') : '');
}
function externalRows(){
  return (state.external||[]).map((proc,i)=>`<section class="card external">${row('terminal',
    esc(proc.name)+' · PID '+proc.pid,proc.canStop?'Запущено вне Zapret UI':'Путь не подтверждён. Закройте процесс вручную.',
    proc.canStop?btn('stopExternal-'+i,'Остановить','stop','secondary danger'):'','blue')}</section>`).join('');
}
function home(){
  const present=state.status!=='absent',running=state.status==='running';
  const manageable=['running','stopped','absent'].includes(state.status);
  const toggle=!manageable?btn('refresh','Проверить статус','refresh','primary'):
    running?btn('disconnect','Отключиться','stop','primary connected'):
    btn(present&&state.installed===selected?'start':'install','Подключить','power','primary');
  const selectedPing=state.reports.top.find(r=>r.name===selected)?.ping;
  const name=running?state.installed:selected;
  const ping=state.reports.top.find(r=>r.name===name)?.ping;
  const detail=running?(ping==null?'Служба запущена':ping.toLocaleString('ru-RU')+' мс'):
    !present?'Служба не установлена':manageable?'Готово к запуску':statuses[state.status];
  return `<section class="hero">
    <canvas id="art" aria-hidden="true"></canvas>
    <div class="summary">
      <div class="label"><i class="${running?'on':''}"></i> WINWS2 · <span class="tag">Ядро v${esc(state.version)}</span></div>
      <div class="headline">${running?'Подключено':manageable?'Отключено':statuses[state.status]}</div>
      <p>${esc(name||'Стратегия не определена')} · ${detail}</p>
    </div>
    ${toggle}
    <div class="launch">
      <label><strong>${esc(selected.replace(/^general \((.*)\)$/,'$1').slice(0,7))}</strong><span>Выбранная стратегия<b>${esc(selected)}${selectedPing==null?"":" · "+selectedPing.toLocaleString("ru-RU")+" мс"}</b></span>${strategySelect()}</label>
      <button data-do="tests">${icon('pulse',26)}<span>Проверка стратегий<small>Подобрать лучшую</small></span></button>
    </div>
  </section>
  ${externalRows()}`;
}
const autoRow=()=>row('refresh','Автопроверка Zapret','При запуске приложения и стратегий',`<button class="switch" data-do="auto" role="switch" aria-label="Автопроверка обновлений" aria-checked="${state.auto}"></button>`,'mint');
function settings(){
  return card('Фильтры',filterRows())+
    card('Активные файлы UDP',row('layers','Discord UDP',esc(state.discord||'Не определён'),btn('fake-DISCORD','Заменить'),'blue')+
        row('game','GameFilter UDP',esc(state.games||'Не определён'),btn('fake-GAME','Заменить'),'purple'))+
    card('Пользовательские списки',state.lists.map((file,i)=>row('file',['Домены для обработки','Исключённые домены','Исключённые IP-адреса'][i],esc(file),btn('list-'+i,'Открыть','arrow'))).join(''));
}
function updates(){
  return `<div id="offers">${updateCards()}</div>`+
    card('Приложение',
    row('layers','Zapret UI '+esc(state.appVersion),esc(appChecking?'Проверяем GitHub…':appInfo),
      appChecking?'':btn('checkApp','Проверить','refresh',appVersionAvailable?'secondary':'primary'),'purple')+
    row('refresh','Автопроверка Zapret UI','При запуске приложения',
      `<button class="switch" data-do="autoApp" role="switch" aria-label="Автопроверка Zapret UI" aria-checked="${state.autoApp}"></button>`,'purple'),
    btn('open-ui-releases','Релизы на GitHub','arrow','text'),'app-updates')+
    card('Компоненты Flowseal',
    row('download','Zapret '+esc(state.version),esc(checking?'Проверяем GitHub…':checkInfo),checking?'':btn('check','Проверить','refresh',nextVersion?'secondary':'primary'),'mint')+
    autoRow(),btn('open-releases','Релизы на GitHub','arrow','text'),'app-updates')+
    (state.xraySupported?card('Ядро VPN и прокси',
    row('vpn','Xray-core '+(state.xrayVersion?esc(state.xrayVersion):'· не установлено'),esc(xrayChecking?'Проверяем GitHub…':xrayInfo),
      xrayChecking?'':btn('checkXray','Проверить','refresh',xrayAvailable?'secondary':'primary'),'blue')+
    row('refresh','Автопроверка Xray-core','При запуске приложения',
      `<button class="switch" data-do="autoXray" role="switch" aria-label="Автопроверка Xray-core" aria-checked="${state.autoXray}"></button>`,'blue'),
    btn('open-xray-releases','Релизы на GitHub','arrow','text'),'app-updates'):'');
}
function tools(){
  return card('Диагностика и тесты',(lastOutput?row('file',lastTitle,'Последний запуск в этом сеансе',btn('last','Посмотреть')):'')+row('pulse','Диагностика','Проверить службы Windows и возможные конфликты',btn('diagnostics','Запустить','play'),'mint')+
    row('layers','Тестирование стратегий','Стандартный тест с пингом или проверка DPI',btn('tests','Запустить','play'),'purple')+
    row('folder','Результаты тестов',`Сохранено отчётов — ${state.reports.count} из ${state.reportLimit}`,btn('open-results','Открыть','arrow'),'blue'))+
    card('Сетевые списки',row('globe','IPSet','Загрузить актуальный список адресов из репозитория',btn('ips','Обновить','download'),'blue')+
    row('file','Системный файл hosts','Сверить записи и открыть новые данные для ручного переноса',btn('hosts','Проверить','refresh'),'purple'))+
    components();
}
function pageButton(key,size){
  return `<button title="${pages[key]}" data-do="go-${key}" ${key===page?'aria-current="page"':''}>${icon(key,size)}${pages[key]}</button>`;
}
function markUpdates(){
  const tab=document.querySelector('#foot [data-do="go-download"]');
  const available=[appVersionAvailable&&'Zapret UI',nextVersion&&'Flowseal',xrayAvailable&&'Xray-core'].filter(Boolean);
  tab.classList.toggle('has-update',available.length>0);
  tab.title=available.length?'Доступно обновление для '+available.join(', '):pages.download;
  tab.setAttribute('aria-label',available.length?pages.download+'. '+tab.title:pages.download);
}
function render(){
  if(!state)return;
  cancelAnimationFrame(frame);
  $('nav').innerHTML=['home','tune','tool'].map(key=>pageButton(key,19)).join('')+'<hr>'+vpnTabs.map(key=>pageButton(key,19)).join('');
  vpnNav();
  $('foot').innerHTML=`<hr><button data-do="open-repo" title="GitHub">${icon('github',17)}GitHub</button>${pageButton('download',17)}<button data-do="open-folder" title="Локальная папка">${icon('folder',17)}Локальная папка</button>`;
  markUpdates();
  const heroPage=page==='home'||(page==='vpn'&&net&&!net.error);
  $('title').textContent=heroPage?'':pages[page];
  $('title').parentElement.hidden=!!heroPage;
  $('content').innerHTML=vpnTabs.includes(page)?vpnPage():({home,tune:settings,download:updates,tool:tools})[page]();
  if($('strategy')) $('strategy').onchange=async e=>{
    const strategy=e.target.value;
    if(waiting){e.target.value=selected;return}
    if(state.status==='running' && strategy!==state.installed){
      e.target.value=selected;
      await perform('switchStrategy',{strategy,previous:state.installed});
    }else{
      selected=strategy;
      render();
    }
    $('strategy')?.focus({preventScroll:true});
  };
  if($('art'))animateOverview();
}
// При возврате в окно не прерываем диалоги и не применяем устаревший ответ.
let refreshing=false;
async function refreshOnReturn(){
  if(!state||waiting||refreshing)return;
  if(modal.open){
    modal.removeEventListener('close',refreshOnReturn);
    modal.addEventListener('close',refreshOnReturn,{once:true});
    return;
  }
  const previous=state;
  refreshing=true;
  try{
    const result=await call('state');
    if(!waiting && previous===state && !modal.open &&
       JSON.stringify(previous)!==JSON.stringify(result.state))accept(result);
  }catch(e){if(!waiting)toast(e.message,true)}
  finally{refreshing=false}
}
function accept(data){
  state=data.state;
  if(data.vpn)net=data.vpn;
  if(state.status==='running' && state.strategies.includes(state.installed))selected=state.installed;
  if(!state.strategies.includes(selected))selected=state.strategies.includes(state.installed)?state.installed:state.reports.top[0]?.name||state.strategies[0]||'';
  render();
}
function dialog(title,body,ok,submit,danger=false,cancel='Отмена'){
  modal.innerHTML=`<form><div class="heading"><h2>${esc(title)}</h2>${btn('close','','close','icon')}</div>${body}
    <div id="error" role="alert"></div><div class="actions">${btn('close',cancel)}<button type="submit" class="primary ${danger?'danger':''}">${ok==='Остановить'?icon('stop',16):''}${esc(ok)}</button></div></form>`;
  modal.querySelector('form').onsubmit=e=>{e.preventDefault();submit()};
  if(!modal.open)modal.showModal();
}
function confirmAction(title,desc,ok,cmd,props={},danger=false,cancel='Отмена'){
  dialog(title,`<p>${esc(desc)}</p>`,ok,()=>perform(cmd,props),danger,cancel);
}
function working(text){
  modal.innerHTML=`<div class="spinner"></div><p id="progress" style="text-align:center">${esc(text)}</p>`;
  if(!modal.open)modal.showModal();
}
modal.oncancel=e=>{if(waiting)e.preventDefault()};
function showPending(){
  if(waiting||modal.open)return;
  if(page!=='download')pendingUpdate=pendingApp=false;
  if(pendingUpdate&&nextVersion)offer();
  else if(pendingApp&&appVersionAvailable)offerApp();
  else notifyList();
}
modal.onclose=showPending;
async function perform(cmd,props={}){
  if(waiting)return;
  waiting=true;
  const previous=modal.querySelector('form');
  const interactive=['diagnostics','tests'].includes(cmd);
  const isSetting=['game','ip','youtube','fake'].includes(cmd);
  if(cmd==='updateApp'||cmd==='update'||cmd==='updateXray')modal.close();
  else if(!isSetting && cmd!=='auto' && cmd!=='autoApp' && cmd!=='autoXray' && cmd!=='state')working(cmd==='switchStrategy'?'Переключаем стратегию…':interactive?(cmd==='tests'?'Подготовка тестов… Проверка может занять несколько минут.':'Проверяем компоненты Windows…'):'Выполняем операцию…');
  try{
    const result=await call(cmd,props);
    const changed=(isSetting||cmd==='ips')&&['game','tcp','udp','ipHash','youtube','discord','games']
      .some(key=>state[key]!==result.state[key]);
    if(cmd==='updateXray'){xrayAvailable='';xrayInfo='Установлена последняя версия'}
    if(cmd==='update'){nextVersion='';checkInfo='Установлена последняя версия';pendingUpdate=false}
    if(cmd==='tests'&&props.kind==='standard')selected='';
    accept(result);
    if(result.afterUpdate){
      resumeFlow=result.resumeFlow;
      await call('uiReady');
      toast('Zapret UI обновлён до '+state.appVersion);
    }
    if(modal.open)modal.close();
    if(interactive){
      lastOutput=result.output;
      lastTitle=cmd==='tests'?'Отчёт тестирования':'Диагностика';
      if(cmd==='tests'&&props.kind==='standard'){
        go('home');
      }else report(lastTitle,lastOutput);
      return true;
    }
    if(changed)toast(applyNotice);
    else if(cmd!=='state'&&!isSetting&&result.message)toast(result.message,cmd==='disconnect');
    return true;
  }catch(e){
    if(isSetting && previous && $('error'))$('error').textContent=e.message;
    else{
      if(modal.open)modal.close();
      toast(e.message,true);
      if(!state)$('content').innerHTML=`<div class="notice">${esc(e.message)}</div><div>${btn('refresh','Повторить','refresh')}</div>`;
      if(cmd!=='state'&&state){try{accept(await call('state'))}catch{}}
    }
    return false;
  }finally{
    waiting=false;
    showPending();
  }
}
function offerXray(){
  if(!xrayAvailable||modal.open||waiting)return;
  if(net?.live?.connected||net?.live?.browsers?.length)return toast('Перед обновлением Xray-core отключите VPN и прокси.',true);
  const label=state.xrayVersion?'Обновить':'Установить';
  confirmAction(label+' Xray-core?',`Скачать Xray-core ${xrayAvailable} из XTLS/Xray-core вместе с базами GeoIP и GeoSite? Профили и правила сохранятся.`,
    label,'updateXray',{version:xrayAvailable},false,'Позже');
}
async function checkXray(auto=false){
  if(xrayChecking||!state.xraySupported)return;
  xrayChecking=true;
  refreshOffers();
  try{
    const result=await call('checkXray');
    xrayAvailable=result.version||'';
    xrayInfo=xrayAvailable?'Доступна версия '+xrayAvailable:state.xrayVersion?'Установлена последняя версия':'Подходящая версия не найдена';
    if(!auto&&page==='download'){
      if(xrayAvailable)offerXray();else toast('Xray-core · '+xrayInfo);
    }
  }catch(e){
    xrayAvailable='';
    xrayInfo=e.message;
    if(!auto)toast(e.message,true);
  }finally{
    xrayChecking=false;
    refreshOffers();
  }
}
function offerApp(){
  if(!appVersionAvailable)return;
  if(modal.open||waiting){pendingApp=true;return}
  pendingApp=false;
  confirmAction('Обновить Zapret UI?',
    `Установлена версия ${state.appVersion}. ${appOfferLabel()} доступна для установки.\n\nСкачать EXE из Mengrell/Zapret-UI и перезапустить приложение? Служба, настройки и отчёты сохранятся.`,
    'Обновить и перезапустить','updateApp',{version:appVersionAvailable},false,'Позже');
}
async function checkApp(auto=false){
  if(appChecking)return;
  appChecking=true;
  refreshOffers();
  try{
    const result=await call('checkApp');
    appVersionAvailable=result.version||'';
    appInfo=appVersionAvailable?appOfferLabel()+' доступна для установки':'Установлена последняя версия';
    if(!auto && page==='download'){
      if(appVersionAvailable)offerApp();else toast('Zapret UI · '+appInfo);
    }
  }catch(e){
    appVersionAvailable='';
    appInfo=e.message;
    if(!auto)toast(e.message,true);
  }finally{
    appChecking=false;
    refreshOffers();
  }
}
function refreshOffers(){
  if(page==='download')$('content').innerHTML=updates();
  markUpdates();
}
function offer(){
  if(!nextVersion)return;
  if(modal.open||waiting){pendingUpdate=true;return}
  pendingUpdate=false;
  const active=!['stopped','absent'].includes(state.status)||state.process||state.external?.length;
  if(active){
    dialog('Обновить Zapret до '+nextVersion+'?','<p>Сначала остановите службу на экране «Обзор» и закройте запущенные стратегии. Затем вернитесь в «Обновления» и нажмите «Обновить» на плашке Flowseal.</p>','Да, к обзору',()=>{modal.close();go('home')},false,'Нет');
    return;
  }
  confirmAction('Обновить Zapret?',`Доступна стабильная версия ${nextVersion}. Сейчас установлена ${state.version}.\n\nСкачать и установить обновление из GitHub? Настройки и пользовательские списки сохранятся. Службу потребуется переустановить.`,'Да, обновить','update',{version:nextVersion},false,'Нет');
}
async function check(auto=false){
  if(checking)return;
  checking=true;
  refreshOffers();
  try{
    const result=await call('check');
    nextVersion=result.version||'';
    checkInfo=nextVersion?'Доступна версия '+nextVersion:'Установлена последняя версия';
    if(!auto && page==='download'){
      if(nextVersion)offer();else toast(checkInfo);
    }
  }catch(e){
    nextVersion='';checkInfo=e.message;
    if(!auto)toast(e.message,true);
  }finally{
    checking=false;
    refreshOffers();
  }
}
function go(key){page=key;render();document.querySelector('main').scrollTop=0}
async function action(key){
  if(key==='net:cancel'){await call('cancelVpn');return}
  if(waiting)return;
  if(key.startsWith('net:'))return netAction(key);
  if(key==='close'){modal.close();return}
  if(key==='refresh'){if(await perform('state'))toast('Состояние обновлено');return}
  if(key==='last'){report(lastTitle,lastOutput);return}
  if(key.startsWith('go-')){go(key.slice(3));if(page==='proxy'&&!net?.error&&!browsers.length)return netAction('net:browsers');return}
  if(key.startsWith('open-')||key.startsWith('list-')){
    const target=key.startsWith('list-')?state.lists[+key.slice(5)]:key.slice(5);
    await call('open',{target});return;
  }
  if(key.startsWith('stopExternal-')){
    const proc=state.external[Number(key.slice(13))];
    if(proc?.canStop)confirmAction('Остановить внешнюю стратегию?',
      `Приложение завершит ${proc.name} (PID ${proc.pid}). Другие процессы продолжат работу.`,
      'Остановить','stopExternal',{pid:proc.pid,key:proc.key},true);
    return;
  }
  if(key.startsWith('fake-')){
    const type=key.slice(5),discord=type==='DISCORD';
    dialog(discord?'Discord UDP':'GameFilter UDP',`<p>Выберите файл из папки bin. Его содержимое будет скопировано в ACTIVE_${type}_UDP.bin.</p><label>Файл UDP${select('file',mapNames(state.files),discord?state.discord:state.games,'Файл UDP')}</label>`,'Заменить',()=>perform('fake',{type,file:$('file').value}));return;
  }
  switch(key){
    case 'game':
      dialog('Игровой фильтр',`<label>Режим${select('mode',games,state.game,'Режим')}</label>
      <label>Порты TCP<input id="tcp" maxlength="1024" value="${esc(state.tcp)}" required></label>
      <label>Порты UDP<input id="udp" maxlength="1024" value="${esc(state.udp)}" required></label>
      <small>Порты от 1 до 65535 и диапазоны через запятую. Например, 1024-1934,1936-65535.</small>`,'Сохранить',()=>perform(key,{mode:$('mode').value,tcp:$('tcp').value,udp:$('udp').value}));break;
    case 'ip':
      dialog('Фильтр IPSet',`<label>Режим${select('mode',{'loaded':'По списку (loaded)','none':'Выключен (none)','any':'Все адреса (any)'},state.ip,'Фильтр IPSet')}</label><small>Режим «Все адреса» может мешать открытию сайтов. При отключении текущий список сохранится в резервной копии.</small>`,'Сохранить',()=>perform(key,{mode:$('mode').value}));break;
    case 'youtube':
      dialog('YouTube WS',`<label>Режим${select('mode',mapNames(state.modes),state.youtube,'YouTube WS')}</label><small>Чтобы отключить YouTube WS, выберите disabled.</small>`,'Сохранить',()=>perform(key,{mode:$('mode').value}));break;
    case 'auto':await perform(key,{enabled:!state.auto});break;
    case 'autoXray':await perform(key,{enabled:!state.autoXray});break;
    case 'checkXray':await checkXray();break;
    case 'offerXray':offerXray();break;
    case 'autoApp':
      await perform('autoApp',{enabled:!state.autoApp});
      break;
    case 'checkApp':await checkApp();break;
    case 'offerApp':offerApp();break;
    case 'check':await check();break;
    case 'offer':offer();break;
    case 'install':{
      if(!selected)throw Error('В локальной папке нет стратегий.');
      const reinstall=state.status!=='absent';
      confirmAction(reinstall?'Переустановить службу?':'Установить службу?',`Стратегия — ${selected}.\n\n${state.reports.top.length&&!state.reports.top.some(r=>r.name===selected)?'Стратегия вне пятёрки лучших. Проверьте её результат перед установкой.\n\n':''}${reinstall?'Текущая служба будет заменена. ':''}Zapret запустится сейчас и будет стартовать вместе с Windows. Штатный скрипт также включает метки времени TCP.`,reinstall?'Переустановить':'Установить',key,{strategy:selected});break;
    }
    case 'start':case 'disconnect':case 'hosts':await perform(key);break;
    case 'ips':confirmAction('Обновить IPSet?','Текущий список будет заменён версией из репозитория. Фильтр перейдёт в режим «По списку».','Обновить',key);break;
    case 'diagnostics':
      dialog('Диагностика Windows',`<p>Штатный скрипт может включить метки времени TCP, удалить неиспользуемый WinDivert и конфликтующую службу GoodbyeDPI.</p>
      <label class="check"><input type="checkbox" id="conflicts">Также удалить другие конфликтующие службы</label>
      <label class="check"><input type="checkbox" id="cache">Закрыть Discord и очистить его кэш</label>`,
        'Запустить',()=>perform(key,{conflicts:$('conflicts').checked,cache:$('cache').checked}));break;
    case 'tests':{
      // Перед каждым тестом запрашиваем список процессов заново. Пользователь мог уже закрыть окно BAT-файла.
      waiting=true;
      try{accept(await call('state'))}finally{waiting=false}
      const blocked=state.external?.[0];
      if(blocked){
        toast(`Закройте процесс ${blocked.name} (PID ${blocked.pid}) и повторите тестирование стратегий.`,true);
        break;
      }
      if(state.status!=='absent'||state.process){
        dialog('Тестирование стратегий','<p>Для штатного теста требуется удалить службу Zapret и закрыть отдельные стратегии. После тестирования службу можно установить снова.</p>',state.status==='running'?'К обзору':'К инструментам',()=>{modal.close();go(state.status==='running'?'home':'tool')});break;
      }
      dialog('Тестирование стратегий',`<label>Тип теста${select('kind',{standard:'HTTP и пинг · обновить рейтинг',dpi:'Проверка DPI · без пинга'},'standard','Тип теста')}</label>
        <label class="check"><input id="all" type="checkbox" checked>Все стратегии (${state.strategies.length})</label>
        <div id="choices" hidden>${state.strategies.map((n,i)=>`<label class="check"><input type="checkbox" value="${i}" ${n===selected?'checked':''}>${esc(n)}</label>`).join('')}</div>
        <small>Тест запускает стратегии по очереди и обращается к тестовым адресам. Проверка DPI временно изменит IPSet. Дождитесь завершения.</small>`,
        'Начать тест',()=>{
          const chosen=$('all').checked?state.strategies:Array.from($('choices').querySelectorAll('input:checked'),c=>state.strategies[+c.value]);
          if(!chosen.length){$('error').textContent='Выберите хотя бы одну стратегию.';return}
          perform('tests',{kind:$('kind').value,selected:chosen});
        });
      $('all').onchange=()=>{$('choices').hidden=$('all').checked};break;
    }
  }
}
document.addEventListener('click',e=>{
  const el=e.target.closest('[data-do]');
  if(el)action(el.dataset.do).catch(e=>toast(e.message,true));
});
const tau=Math.PI*2,mix=(a,b,t)=>a+(b-a)*t;
let frame,progress;
function animateOverview(){
  const c=$('art'),g=c.getContext('2d'),target=Number(state.status==='running');
  const summary=document.querySelector('.summary'),btn=document.querySelector('.hero .primary');
  let last=0;
  progress??=target;
  function draw(ms){
    frame=requestAnimationFrame(draw);
    if(ms-last<30)return;
    let p=progress;
    const dt=Math.min(48,ms-last);last=ms;
    if(p!==target){p=target?Math.min(1,p+dt/1550):Math.max(0,p-dt/1550);progress=p;}
    // Центр и радиус зависят от свободного места между подписью и кнопкой.
    const s=p*p*(3-2*p),time=ms*.001;
    const {width:w,height:h,top}=c.getBoundingClientRect();
    const A=summary.getBoundingClientRect().bottom-top,B=btn.getBoundingClientRect().top-top;
    const cy=(A+B)/2,r=Math.max(1,Math.min((B-A)*.395,w*.235));
    const C=Math.cos(.32),S=Math.sin(.32),orbits=[[-.55,1.58,.48],[.32,1.39,.63]],d=Math.min(devicePixelRatio,2);
    if(c.width!==Math.round(w*d)||c.height!==Math.round(h*d)){c.width=Math.round(w*d);c.height=Math.round(h*d)}
    g.setTransform(c.width/w,0,0,c.height/h,c.width/2,cy*c.height/h);g.clearRect(-w/2,-cy,w,h);
    function wave(u,v){return Math.min(h*.1365,w*.21)*(.46*Math.cos(u*13-time*.75+v*2.4)+.27*Math.sin(u*17+time*.61+v*4.8)+.18*Math.sin(u*29-time*.63-v*1.6)+.10*v)}
    function dot(x,y,size,a){g.globalAlpha=a;g.beginPath();g.arc(x,y,size,0,tau);g.fill()}
    g.fillStyle='#73ffdb';g.strokeStyle='#59f4cd';
    if(s<1){
    g.globalAlpha=.15*(1-s);g.lineWidth=.65;for(let i=0;i<3;i++){g.beginPath();g.arc(0,0,r*(1+i*.074),0,tau);g.stroke()}
    for(const [a,rx,ry] of orbits){g.globalAlpha=.42*(1-s);g.beginPath();g.ellipse(0,0,r*rx*(1+s),r*ry,a*(1-s),0,tau);g.stroke()}}
    // Точки сферы и нити волны используют общие координаты вдоль параллелей.
    for(let i=0;i<76;i++){
      const t=Math.PI*(i+.5)/76,rad=Math.sin(t),y=-Math.cos(t),v=i/75-.5;
      const phase=.25*Math.sin(3*t)+time*.14;
      if(s<1){
        const n=Math.round(rad*174);
        for(let j=0;j<n;j++){
          const u=j/n,a=u*tau+phase,x=rad*Math.cos(a),z=rad*Math.sin(a);
          const l=(.48+.52*Math.sin(x*5+y*3+Math.cos(y*7+z*2)*2+z*4))**2;
          dot(mix((x*C+y*S)*r,w*(u-.5),s),mix((y*C-x*S)*r,s?wave(u,v):0,s),
              .58+.6*l,(1-s*s)*(z>0?.21+l*.74:.065));
        }
      }
      if(s>0&&i%2===0){
        g.globalAlpha=s*s*(.36+.51*Math.cos(i*.25)**2);
        g.lineWidth=1.05;
        g.beginPath();
        for(let j=0;j<=250;j++){
          const u=j/250,x=rad*Math.cos(u*tau+phase);
          g.lineTo(mix((x*C+y*S)*r,w*(u-.5),s),mix((y*C-x*S)*r,wave(u,v),s));
        }
        g.stroke();
      }
    }
    for(let i=0;i<7;i++){
    const [tilt,rx,ry]=orbits[i]||[-.32,.81,.69],a=i<2?i*3.14+.27+time*.23:i*2.4+time*.23,dx=r*rx*Math.cos(a)*(i<2?1+s:1),dy=r*ry*Math.sin(a),angle=tilt*(i<2?1-s:1),u=.055+i*.148+.026*Math.sin(time+i),x=mix(dx*Math.cos(angle)-dy*Math.sin(angle),w*(u-.5),s),y=mix(dx*Math.sin(angle)+dy*Math.cos(angle),wave(u,(i*10+4)/75-.5),s);
    g.shadowBlur=12;g.shadowColor='#45ffd3';dot(x,y,6,.16);g.fillStyle='#cefff5';dot(x,y,2.4,.95);g.fillStyle='#73ffdb';g.shadowBlur=0}
  }
  frame=requestAnimationFrame(draw);
}
(async()=>{
  if(await perform('state')){
    if(state.auto||resumeFlow)check(true);
    if(state.autoApp)checkApp(true);
    if(state.autoXray)checkXray(true);
  }
})();
