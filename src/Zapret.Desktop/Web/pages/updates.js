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

const autoRow=()=>row('refresh','Автопроверка Zapret','При запуске приложения и стратегий',`<button class="switch" data-do="auto" role="switch" aria-label="Автопроверка обновлений" aria-checked="${state.auto}"></button>`,'mint');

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

function markUpdates(){
  const tab=document.querySelector('#foot [data-do="go-download"]');
  const available=[appVersionAvailable&&'Zapret UI',nextVersion&&'Flowseal',xrayAvailable&&'Xray-core'].filter(Boolean);
  tab.classList.toggle('has-update',available.length>0);
  tab.title=available.length?'Доступно обновление для '+available.join(', '):pages.download;
  tab.setAttribute('aria-label',available.length?pages.download+'. '+tab.title:pages.download);
}

function showPending(){
  if(waiting||modal.open)return;
  if(page!=='download')pendingUpdate=pendingApp=false;
  if(pendingUpdate&&nextVersion)offer();
  else if(pendingApp&&appVersionAvailable)offerApp();
  else notifyList();
}
modal.onclose=showPending;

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
