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
let state,page='home',selected='',serial=0,stamp='',nextVersion='',checkInfo='Проверка ещё не выполнялась',checking=false;
let timer,waiting=false,watch,listNotice=false,resumeFlow=false,pendingUpdate=false;
const callbacks=new Map();
let appVersionAvailable='',appInfo='Проверка ещё не выполнялась',appChecking=false,pendingApp=false;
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
function ranking(){
  const info=state.reports;
  if(!info.top.length)return `<section class="card">${row('pulse','Рейтинг стратегий',esc(info.reason),btn('tests','Тестировать','play'),'mint')}</section>`;
  const {ok,unsupported}=info.top[0];
  const title=unsupported?'Лучшие по доступным проверкам':'Лучшие стратегии';
  const checks=unsupported?`HTTP/TLS · успешно ${ok}, недоступно ${unsupported}`:'Без ошибок';
  const rows=info.top.map((r,i)=>`<button class="score ${selected===r.name?'picked':''}" data-do="pick-${i}" title="Выбрать ${esc(r.name)} · ${checks} · Ответов ping — ${r.targets} из ${r.targets}"><b>${i+1}</b><span>${esc(r.name.replace(/^general \((.*)\)$/,'$1'))}</span><strong>${r.ping.toLocaleString('ru-RU')} мс</strong></button>`).join('');
  return card(title,`<div class="scores">${rows}</div><p class="caption">${checks} · Средний пинг · ${esc(info.date)}</p>`,btn('tests','Новый тест','play','text'),'ratings');
}
const modal=$('modal');
new MutationObserver(()=>window.chrome.webview.postMessage({id:0,cmd:'dialog',open:modal.open}))
  .observe(modal,{attributes:true,attributeFilter:['open']});
window.chrome.webview.addEventListener('message',({data})=>{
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
const row=(symbol,title,desc,action='',color='')=>`<div class="row"><span class="box ${color}">${icon(symbol,20)}</span><div class="desc"><h3>${title}</h3>${desc?`<p>${desc}</p>`:''}</div>${action}</div>`;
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
  const panel=(type,title,description,action,color)=>`<section class="card release">${row(type,esc(title),description,btn(action,'Обновить','download','primary'),color)}</section>`;
  return (appVersionAvailable && !appChecking ? panel('layers','Zapret UI · '+appOfferLabel(),confirmation+
    ' Перезапустится только окно приложения. Служба продолжит работать.','offerApp','purple') : '')+
    (nextVersion && !checking ? panel('download','Компоненты Flowseal · Zapret '+nextVersion,confirmation+' Перед установкой остановите службу и закройте стратегии.','offer','mint') : '');
}
function externalRows(){
  return (state.external||[]).map((proc,i)=>`<section class="card external">${row('terminal',
    esc(proc.name)+' · PID '+proc.pid,proc.canStop?'Запущено вне Zapret UI':'Путь не подтверждён. Закройте процесс вручную.',
    proc.canStop?btn('stopExternal-'+i,'Остановить','stop','secondary danger'):'','blue')}</section>`).join('');
}
function home(){
  const present=state.status!=='absent',running=state.status==='running';
  const manageable=['running','stopped','absent'].includes(state.status);
  const strategy=strategySelect();
  const remove=btn('remove','Удалить службы','trash','ghost danger');
  const toggle=btn(running?'stop':'start',running?'Остановить':'Запустить',running?'stop':'power','primary');
  const cleanup=state.process||state.driver!=='absent'||state.hasLeftovers;
  const install=strategy+btn('install','Установить службу','plus','primary');
  const controls=manageable ? (present?toggle+remove:install) : btn('refresh','Проверить статус','refresh');
  return `<section class="hero">
    <canvas id="art" aria-hidden="true"></canvas>
    <div class="label">${icon('layers',17)} Управление службой <span class="tag">Ядро v${esc(state.version)}</span></div>
    <div class="headline"><i class="${running?'on':''}"></i>${statuses[state.status]}</div>
    ${present?`<p style="margin:-11px 0 18px">Стратегия службы · ${esc(state.installed||'Не определена')}</p>`:''}
    ${present?'':'<p class="strategy-label">Стратегия запуска</p>'}
    <div class="line">${controls}</div>
    ${!present&&cleanup&&!state.external?.length?`<div class="actions"><p>Остались компоненты Zapret или WinDivert</p>${remove}</div>`:''}
    ${present&&manageable?`<div class="actions">${strategy}${btn('install','Переустановить','refresh','text')}</div>`:''}
    </section>
    ${externalRows()}
    ${ranking()}
    <div class="cols">${card('Быстрые настройки',filterRows(),btn('go-tune','Все '+icon('right',14),'','text'),'quick')}${components()}</div>`;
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
    autoRow(),btn('open-releases','Релизы на GitHub','arrow','text'));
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
  const available=[appVersionAvailable&&'Zapret UI',nextVersion&&'Flowseal'].filter(Boolean);
  tab.classList.toggle('has-update',available.length>0);
  tab.title=available.length?'Доступно обновление для '+available.join(' и '):pages.download;
  tab.setAttribute('aria-label',available.length?pages.download+'. '+tab.title:pages.download);
}
function render(){
  if(!state)return;
  watch?.disconnect();
  $('nav').innerHTML=['home','tune','tool'].map(key=>pageButton(key,19)).join('');
  $('foot').innerHTML=`<hr><button data-do="open-repo" title="GitHub">${icon('github',17)}GitHub</button>${pageButton('download',17)}<button data-do="open-folder" title="Локальная папка">${icon('folder',17)}Локальная папка</button>`;
  markUpdates();
  $('title').textContent=pages[page];
  $('refresh').innerHTML=page==='home'?`<small>Обновлено в ${stamp}</small><button class="icon" data-do="refresh" title="Обновить состояние" aria-label="Обновить состояние">${icon('refresh',16)}</button>`:'';
  $('content').innerHTML=({home,tune:settings,download:updates,tool:tools})[page]();
  if($('strategy')) $('strategy').onchange=e=>{
    selected=e.target.value;
    document.querySelectorAll('.score').forEach((card,i)=>card.classList.toggle('picked',state.reports.top[i].name===selected));
  };
  if($('art')){watch=new ResizeObserver(draw);watch.observe($('art'));}
}
function accept(data){
  state=data.state;
  if(!state.strategies.includes(selected))selected=state.strategies.includes(state.installed)?state.installed:state.reports.top[0]?.name||state.strategies[0]||'';
  stamp=new Date().toLocaleTimeString('ru-RU');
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
  if(cmd==='updateApp'||cmd==='update')modal.close();
  else if(!isSetting && cmd!=='auto' && cmd!=='autoApp' && cmd!=='state')working(interactive?(cmd==='tests'?'Подготовка тестов… Проверка может занять несколько минут.':'Проверяем компоненты Windows…'):'Выполняем операцию…');
  try{
    const result=await call(cmd,props);
    const changed=(isSetting||cmd==='ips')&&['game','tcp','udp','ipHash','youtube','discord','games']
      .some(key=>state[key]!==result.state[key]);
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
        const first=state.reports.top[0];
        const message=first?.unsupported?'Рейтинг составлен по доступным проверкам.':'Рейтинг обновлён.';
        toast('Тест завершён. '+(first?message:state.reports.reason));
      }else report(lastTitle,lastOutput);
      return true;
    }
    if(changed)toast(applyNotice);
    else if(cmd!=='state'&&!isSetting)toast(result.message||'Готово');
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
function offerApp(){
  if(!appVersionAvailable)return;
  if(modal.open||waiting){pendingApp=true;return}
  pendingApp=false;
  confirmAction('Обновить Zapret UI?',
    `Установлена версия ${state.appVersion}. ${appOfferLabel()} доступна для установки.\n\nСкачать EXE из Mengrell/zapret-ui и перезапустить приложение? Служба, настройки и отчёты сохранятся.`,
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
  if(waiting)return;
  if(key==='close'){modal.close();return}
  if(key==='refresh'){if(await perform('state'))toast('Состояние обновлено');return}
  if(key.startsWith('pick-')){selected=state.reports.top[Number(key.slice(5))].name;render();return}
  if(key==='last'){report(lastTitle,lastOutput);return}
  if(key.startsWith('go-')){go(key.slice(3));return}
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
      confirmAction(reinstall?'Переустановить службу?':'Установить службу?',`Стратегия — ${selected}.\n\n${state.reports.top.length&&!state.reports.top.some(r=>r.name===selected)?'Стратегия вне пятёрки лучших. Проверьте её результат перед установкой.\n\n':''}${reinstall?'Текущая служба будет заменена. ':''}Zapret запустится сейчас и будет стартовать вместе с Windows. Штатный скрипт также включает метки времени TCP. Windows запросит права администратора.`,reinstall?'Переустановить':'Установить',key,{strategy:selected});break;
    }
    case 'start':case 'stop':case 'hosts':await perform(key);break;
    case 'ips':confirmAction('Обновить IPSet?','Текущий список будет заменён версией из репозитория. Фильтр перейдёт в режим «По списку».','Обновить',key);break;
    case 'remove':confirmAction('Удалить службы?','Штатная команда остановит процессы winws и winws2, удалит службы Zapret, WinDivert и WinDivert14. Это может затронуть другие приложения.','Удалить',key,{},true);break;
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
        dialog('Тестирование стратегий','<p>Для штатного теста требуется удалить службу Zapret и закрыть отдельные стратегии. После тестирования службу можно установить снова.</p>','К обзору',()=>{modal.close();go('home')});break;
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
function draw(){
  const canvas=$('art'); if(!canvas)return;
  const w=canvas.clientWidth,h=canvas.clientHeight,dpr=window.devicePixelRatio;
  canvas.width=w*dpr;canvas.height=h*dpr;
  const c=canvas.getContext('2d');c.scale(dpr,dpr);
  const cx=w*.79,cy=h*.53,r=Math.min(w*.162,h*.59);
  const glow=c.createRadialGradient(cx,cy,2,cx,cy,r*1.72);
  glow.addColorStop(0,'#0e3d41');glow.addColorStop(.54,'#14555288');glow.addColorStop(1,'#10483c00');
  c.fillStyle=glow;c.fillRect(0,0,w,h);
  c.translate(cx,cy);c.rotate(-.32);
  const point=(x,y,r,fill)=>{c.fillStyle=fill;c.beginPath();c.arc(x,y,r,0,Math.PI*2);c.fill()};
  for(let x=-r*2.6;x<r*2;x+=16)for(let y=-2*r;y<r*2;y+=16)point(x,y,.7,'#88ffe021');
  c.strokeStyle='#6effce25';c.lineWidth=.7;
  for(let i=0;i<3;i++){
    c.beginPath();c.ellipse(0,0,r*(1.07+.115*i),r*(1.07+.115*i),0,0,Math.PI*2);c.stroke();
  }
  for(let i=0;i<76;i++){
    const t=Math.PI*(i+.5)/76,rad=Math.sin(t),y=-Math.cos(t);
    const steps=Math.round(rad*164);
    for(let j=0;j<steps;j++){
      const a=j*Math.PI*2/steps+.25*Math.sin(3*t),x=rad*Math.cos(a),z=rad*Math.sin(a);
      const light=(.48+.52*Math.sin(x*5+y*3+Math.cos(y*7+z*2)*2+z*4))**2;
      const alpha=z>0?.19+light*.68:.055;
      point(x*r,y*r,r/142*(.76+light*.6),`rgba(100,249,209,${alpha})`);
    }
  }
  c.strokeStyle='#84eed683';c.lineWidth=1;
  for(const [angle,rx,ry,phase] of [[-.23,1.68,.48,2.69],[.64,1.39,.63,.51]]){
    c.save();c.rotate(angle);c.beginPath();c.ellipse(0,0,r*rx,r*ry,0,0,Math.PI);c.stroke();
    c.strokeStyle='#a2fff826';c.beginPath();c.ellipse(0,0,r*rx,r*ry,0,Math.PI,Math.PI*2);c.stroke();
    c.shadowBlur=12;c.shadowColor='#66ffcf';point(Math.cos(phase)*r*rx,Math.sin(phase)*r*ry,3,'#b3ffec');c.restore();
  }
  for(const [x,y] of [[-.58,-.47],[.63,.39],[.23,-.18],[-.38,.66],[.88,-.39]]){
    point(x*r,y*r,6,'#8bffe429');point(x*r,y*r,2.2,'#b6ffed');
  }
}
(async()=>{
  if(await perform('state')){
    if(state.auto||resumeFlow)check(true);
    if(state.autoApp)checkApp(true);
  }
})();
