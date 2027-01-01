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

const btn=(action,label,symbol='',style='secondary')=>`<button type="button" data-do="${action}" class="${style}">${symbol?icon(symbol,16):''}${label}</button>`;
const row=(symbol,title,desc,action='',color='',visual='')=>`<div class="row"><span class="box ${color}">${visual||icon(symbol,20)}</span><div class="desc"><h3>${title}</h3>${desc?`<p>${desc}</p>`:''}</div>${action}</div>`;
const card=(title,body,action='',extra='')=>`<section class="card ${extra}"><div class="heading"><h2>${title}</h2>${action}</div>${body}</section>`;
function select(id,options,chosen,label){
  return `<select id="${id}" aria-label="${label}">${Object.entries(options).map(([key,value])=>`<option value="${esc(key)}" ${key===chosen?'selected':''}>${esc(value)}</option>`).join('')}</select>`;
}
const mapNames=list=>Object.fromEntries(list.map(n=>[n,n]));

function report(title,output){
  modal.innerHTML=`<div class="heading"><h2>${esc(title)}</h2>${btn('close','','close','icon')}</div><pre>${esc(output)}</pre><div class="actions">${btn('close','Закрыть','','primary')}</div>`;
  if(!modal.open)modal.showModal();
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
