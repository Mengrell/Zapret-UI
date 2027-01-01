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
