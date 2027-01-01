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
