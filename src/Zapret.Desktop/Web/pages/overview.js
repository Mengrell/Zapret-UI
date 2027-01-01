function strategySelect(){
  const best=state.reports.top;
  if(!best.length)return select('strategy',mapNames(state.strategies),selected,'Стратегия');
  const option=(name,ping)=>`<option value="${esc(name)}" ${name===selected?'selected':''}><span>${esc(name)}</span>${ping==null?'':` <small>· ${ping.toLocaleString('ru-RU')} мс</small>`}</option>`;
  return `<select id="strategy" aria-label="Стратегия"><optgroup label="${best[0].unsupported?'По доступным проверкам':'Без ошибок'} · по пингу">
    ${best.map(r=>option(r.name,r.ping)).join('')}</optgroup>
    <optgroup label="Остальные стратегии">${state.strategies.filter(n=>!best.some(r=>r.name===n)).map(n=>option(n)).join('')}</optgroup></select>`;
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
