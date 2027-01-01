function pageButton(key,size){
  return `<button title="${pages[key]}" data-do="go-${key}" ${key===page?'aria-current="page"':''}>${icon(key,size)}${pages[key]}</button>`;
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

(async()=>{
  if(await perform('state')){
    if(state.auto||resumeFlow)check(true);
    if(state.autoApp)checkApp(true);
    if(state.autoXray)checkXray(true);
  }
})();
