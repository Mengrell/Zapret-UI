function quick(key,symbol,title,text,color){
  return `<button class="row" data-do="${key}"><span class="box ${color}">${icon(symbol,21)}</span><div class="desc"><h3>${title}</h3><p>${text}</p></div><span class="chev">${icon('right',16)}</span></button>`;
}

const filterRows=()=>quick('game','game','Игровой фильтр',games[state.game],'purple')+
    quick('ip','globe','Фильтр IPSet',ips[state.ip]+(state.ip==='loaded'?' · '+state.count.toLocaleString('ru-RU')+' записей':''),'blue')+
    quick('youtube','yt','YouTube WS',state.youtube==='disabled'?'Выключен':esc(state.youtube),'coral');

function settings(){
  return card('Фильтры',filterRows())+
    card('Активные файлы UDP',row('layers','Discord UDP',esc(state.discord||'Не определён'),btn('fake-DISCORD','Заменить'),'blue')+
        row('game','GameFilter UDP',esc(state.games||'Не определён'),btn('fake-GAME','Заменить'),'purple'))+
    card('Пользовательские списки',state.lists.map((file,i)=>row('file',['Домены для обработки','Исключённые домены','Исключённые IP-адреса'][i],esc(file),btn('list-'+i,'Открыть','arrow'))).join(''));
}
