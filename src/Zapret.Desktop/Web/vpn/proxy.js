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
