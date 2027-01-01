function modeButtons(){
  const captions={foreign:'Российские сервисы напрямую',selected:'Сайты, приложения и порты'};
  return Object.entries(modes).map(([id,title])=>{
    const checked=net.mode===id;
    const locked=net.live.connected?'disabled title="Для смены режима отключите VPN"':'';
    return `<button data-do="net:mode:${id}" aria-pressed="${checked}" ${locked}>
      ${icon(id==='foreign'?'globe':'grid',24)}
      <span>${title}<small>${captions[id]}</small></span>
      <span class="mode-mark">${checked?icon('check',14):''}</span>
    </button>`;
  }).join('');
}
function fastestServer(){
  return net.servers.filter(x=>net.latency[x.id]!=null).sort((a,b)=>net.latency[a.id]-net.latency[b.id])[0];
}
function vpnMain(){
  const live=net.live, online=live.connected, error=live.errors[''];
  const x=online?server(live.id):net.auto?fastestServer():server(net.selected);
  const name=x?(net.auto?'Автовыбор · ':'')+serverText(x)+delayText(x.id):
    net.auto?'Измерьте задержку на вкладке «Серверы»':net.selected?'Выбранный сервер удалён':net.servers.length?'Выбрать сервер':'Добавьте сервер или подписку';
  const ports=online?'HTTP '+live.http+' · SOCKS5 '+live.socks:net.socks||net.http||x?.custom?'Вручную':'Автоматически · HTTP и SOCKS5';
  const active=online&&!live.routeLost;
  return `<section class="hero vpn-hero ${active?'vpn-online':''}">
    ${vpnMap()}
    <div class="summary">
      <div class="label"><i class="${active?'on':''}"></i> XRAY · ${x?esc(protocolName(x)):'VPN'}</div>
      <div class="headline" aria-live="polite">${vpnLabel()}</div>
      <button class="vpn-server" data-do="go-servers" title="${x?esc(labelServer(x.id)):'Серверы и подписки'}">
        ${x?flag(x):''}<span>${esc(name)}</span>${icon('right',15)}
      </button>
    </div>
    <div class="vpn-tools">
      ${net.servers.length?netIcon('import','plus','Добавить профиль'):''}
      ${netIcon('ports','tune','Порты подключения · '+ports)}
    </div>
    ${error?'<p class="vpn-error" role="alert">'+esc(error)+'</p>':''}
    ${online?netBtn('link','Отключиться','stop','primary connected'):net.servers.length?netBtn('link','Подключить','power','primary'):netBtn('import','Добавить профиль','plus','primary')}
    <div class="launch" role="group" aria-label="Режим VPN">${modeButtons()}</div>
  </section>`;
}
function vpnMap(){
 const color='#5adda9'
 const pts=[154,90]
 const path=`M${pts.join(' ')} Q226 -14 302 82`
 return `<svg class="globe" viewBox="44 0 326 204" aria-hidden="true">
 <defs>
 <pattern id="sea" width="12" height="12" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r=".75" fill="#70ffdb" opacity=".13"/></pattern>
 <pattern id="land" width="4.3" height="4.3" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r="1.25" fill="${color}" opacity=".57"/></pattern>
 <radialGradient id="veil" gradientUnits="userSpaceOnUse" cx="0" cy="0" r="1" gradientTransform="translate(207 102) scale(163 102)">
   <stop offset=".42" stop-color="#fff"/><stop offset=".74" stop-color="#aaa"/><stop offset="1" stop-color="#000"/>
 </radialGradient>
 <mask id="fader"><rect width="370" height="204" fill="url(#veil)"/></mask>
 </defs>
 <g mask="url(#fader)"><rect width="370" height="204" fill="url(#sea)"/>
 <path fill="url(#land)" d="M25 29l15-9 10 5 17-3-7 12-27 4zM76 84l10-17 8 4 2 11-7 10-14 3ZM96 98l11-12-6-12 5-9-5-6 10-12 7 8-7 9 10 9 4 11 8 4-2 8-24 2ZM148 68l-9-12 8-15 19-9 10-21 25-18 25-3 13 12-3 9-16-3-2 16-11 13-18 8-3 13-12 14-9-12 4-16-6-4-4 17zM187 58l16-15 20-7 3-19 10-1 16 11 19 1 13-12 7 5 13-15 13 8 28-19h60v189l-43 5-16-20 1-20-26-21-19-2-2-15-17 7-29 1-22 13-14 13-9 9-2 15-6-5-12-23-21-13-7-1 9 14 12 9-1 16-9 10-8-4 7-9-8-11-14-12-9-14-16-1-8 9-7 20-15 12-27-4 4-25 8-13 23 1 5-14-16-7-3-8 14 1 12-10 11-5 6-14 8 2-1 13 13 3 12-9 10 2 11-11 14-6-19-2zM69 213l7-21 12-14 32-4 28 3 18 10 20-2 21 17 20-7 17 15zM226 158l16-13 19 3 24 6 18 23-19 9-33-2-20-5z"/>
 <g fill="#113432"><path d="M229 134l13-10 22 4 5 8-14 7-20-1ZM204 63l19-9 3 8-15 9-2 12-9-6Z"/></g>
 <g fill="none" stroke="${color}" opacity=".3"><path d="M57 155Q81 45 154 90M154 90Q290 52 334 187M154 90Q109 150 178 201" stroke-dasharray="3 4"/></g>
 </g>
 <path class="vpn-line" d="${path}" fill="none" stroke="${color}" stroke-width="1.6" stroke-dasharray="5 4"/>
 ${[pts,[302,82]].map(([x,y])=>`<g transform="translate(${x} ${y})"><circle class="vpn-ring" r="16" fill="${color}" opacity=".13"/><circle r="10" stroke="${color}" stroke-opacity=".6" fill="#164940"/><circle r="4" fill="#b5ffee"/></g>`).join('')}
 </svg>`
}
