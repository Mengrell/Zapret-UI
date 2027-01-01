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
