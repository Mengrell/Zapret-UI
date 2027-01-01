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

function tools(){
  return card('Диагностика и тесты',(lastOutput?row('file',lastTitle,'Последний запуск в этом сеансе',btn('last','Посмотреть')):'')+row('pulse','Диагностика','Проверить службы Windows и возможные конфликты',btn('diagnostics','Запустить','play'),'mint')+
    row('layers','Тестирование стратегий','Стандартный тест с пингом или проверка DPI',btn('tests','Запустить','play'),'purple')+
    row('folder','Результаты тестов',`Сохранено отчётов — ${state.reports.count} из ${state.reportLimit}`,btn('open-results','Открыть','arrow'),'blue'))+
    card('Сетевые списки',row('globe','IPSet','Загрузить актуальный список адресов из репозитория',btn('ips','Обновить','download'),'blue')+
    row('file','Системный файл hosts','Сверить записи и открыть новые данные для ручного переноса',btn('hosts','Проверить','refresh'),'purple'))+
    components();
}
