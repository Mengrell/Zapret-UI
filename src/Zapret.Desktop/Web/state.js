'use strict';
const $ = id => document.getElementById(id);

const pages={home:'Обзор',tune:'Настройки',download:'Обновления',tool:'Инструменты'};
const games={disabled:'Выключен',all:'TCP и UDP',tcp:'Только TCP',udp:'Только UDP'};
const ips={loaded:'По списку',none:'Выключен',any:'Все адреса'};
const statuses={running:'Запущена',stopped:'Остановлена',absent:'Не установлена',pending:'Переход…',unknown:'Нет доступа',paused:'Приостановлена'};
let state,page='home',selected='',serial=0,nextVersion='',checkInfo='Проверка ещё не выполнялась',checking=false;
let timer,waiting=false,listNotice=false,resumeFlow=false,pendingUpdate=false;
const callbacks=new Map();
let appVersionAvailable='',appInfo='Проверка ещё не выполнялась',appChecking=false,pendingApp=false;
let xrayAvailable='',xrayInfo='Проверка ещё не выполнялась',xrayChecking=false;
let lastOutput='',lastTitle='';

const modal=$('modal');
