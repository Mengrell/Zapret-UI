const tau = Math.PI * 2;
const mix = (a, b, t) => a + (b - a) * t;
const orbits = [[-.55, 1.58, .48], [.32, 1.39, .63]];
const innerOrbit = [-.32, .81, .69];
const tiltCos = Math.cos(.32), tiltSin = Math.sin(.32);

// Геометрия параллелей общая для сферы и волны. От времени зависит только поворот.
const parallels = Array.from({length: 76}, (_, i) => {
  const t = Math.PI * (i + .5) / 76;
  const radius = Math.sin(t);
  return {
    radius, y: -Math.cos(t), v: i / 75 - .5,
    phase: .25 * Math.sin(3 * t), points: Math.round(radius * 174),
    opacity: i % 2 ? 0 : .36 + .51 * Math.cos(i * .25) ** 2
  };
});

let frame, progress;
function animateOverview() {
  const canvas = $('art'), g = canvas.getContext('2d');
  const target = Number(state.status === 'running');
  const summary = document.querySelector('.summary');
  const button = document.querySelector('.hero .primary');
  let last = 0;
  progress ??= target;

  function dot(x, y, size, alpha) {
    g.globalAlpha = alpha;
    g.beginPath();
    g.arc(x, y, size, 0, tau);
    g.fill();
  }

  function draw(ms) {
    frame = requestAnimationFrame(draw);
    if (ms - last < 30) return;

    const dt = Math.min(48, ms - last);
    last = ms;
    if (progress !== target)
      progress = target ? Math.min(1, progress + dt / 1550) : Math.max(0, progress - dt / 1550);
    const s = progress * progress * (3 - 2 * progress), time = ms * .001;

    // Центр и радиус зависят от места между подписью и кнопкой.
    const {width: w, height: h, top} = canvas.getBoundingClientRect();
    if (!w || !h) return;
    const upper = summary.getBoundingClientRect().bottom - top;
    const lower = button.getBoundingClientRect().top - top;
    const cy = (upper + lower) / 2, r = Math.max(1, Math.min((lower - upper) * .395, w * .235));
    const scale = Math.min(devicePixelRatio, 2);
    if (canvas.width !== Math.round(w * scale)) canvas.width = Math.round(w * scale);
    if (canvas.height !== Math.round(h * scale)) canvas.height = Math.round(h * scale);
    g.setTransform(canvas.width / w, 0, 0, canvas.height / h, canvas.width / 2, cy * canvas.height / h);
    g.clearRect(-w / 2, -cy, w, h);
    const amplitude = Math.min(h * .1365, w * .21);
    function wave(u, v) {
      return amplitude * (.46 * Math.cos(u * 13 - time * .75 + v * 2.4)
        + .27 * Math.sin(u * 17 + time * .61 + v * 4.8)
        + .18 * Math.sin(u * 29 - time * .63 - v * 1.6) + .10 * v);
    }

    g.fillStyle = '#73ffdb';
    g.strokeStyle = '#59f4cd';
    if (s < 1) {
      g.globalAlpha = .15 * (1 - s);
      g.lineWidth = .65;
      for (let i = 0; i < 3; i++) {
        g.beginPath();
        g.arc(0, 0, r * (1 + i * .074), 0, tau);
        g.stroke();
      }
      for (const [a, rx, ry] of orbits) {
        g.globalAlpha = .42 * (1 - s);
        g.beginPath();
        g.ellipse(0, 0, r * rx * (1 + s), r * ry, a * (1 - s), 0, tau);
        g.stroke();
      }
    }

    for (const {radius, y, v, points, phase, opacity} of parallels) {
      const turn = phase + time * .14;
      if (s < 1) {
        for (let j = 0; j < points; j++) {
          const u = j / points, angle = u * tau + turn;
          const x = radius * Math.cos(angle), z = radius * Math.sin(angle);
          const light = (.48 + .52 * Math.sin(x * 5 + y * 3 + Math.cos(y * 7 + z * 2) * 2 + z * 4)) ** 2;
          dot(mix((x * tiltCos + y * tiltSin) * r, w * (u - .5), s),
              mix((y * tiltCos - x * tiltSin) * r, s ? wave(u, v) : 0, s),
              .58 + .6 * light, (1 - s * s) * (z > 0 ? .21 + light * .74 : .065));
        }
      }
      if (!s || !opacity) continue;
      g.globalAlpha = s * s * opacity;
      g.lineWidth = 1.05;
      g.beginPath();
      for (let j = 0; j <= 250; j++) {
        const u = j / 250, endX = w * (u - .5), endY = wave(u, v);
        // Когда переход завершён, не вычисляем координаты сферы для каждой точки волны.
        if (s === 1) {
          g.lineTo(endX, endY);
        } else {
          const x = radius * Math.cos(u * tau + turn);
          g.lineTo(mix((x * tiltCos + y * tiltSin) * r, endX, s), mix((y * tiltCos - x * tiltSin) * r, endY, s));
        }
      }
      g.stroke();
    }

    for (let i = 0; i < 7; i++) {
      const [tilt, rx, ry] = orbits[i] || innerOrbit;
      const a = i < 2 ? i * 3.14 + .27 + time * .23 : i * 2.4 + time * .23;
      const dx = r * rx * Math.cos(a) * (i < 2 ? 1 + s : 1), dy = r * ry * Math.sin(a);
      const angle = tilt * (i < 2 ? 1 - s : 1);
      const u = .055 + i * .148 + .026 * Math.sin(time + i);
      const x = mix(dx * Math.cos(angle) - dy * Math.sin(angle), w * (u - .5), s);
      const y = mix(dx * Math.sin(angle) + dy * Math.cos(angle), wave(u, (i * 10 + 4) / 75 - .5), s);
      g.shadowBlur = 12;
      g.shadowColor = '#45ffd3';
      dot(x, y, 6, .16);
      g.fillStyle = '#cefff5';
      dot(x, y, 2.4, .95);
      g.fillStyle = '#73ffdb';
      g.shadowBlur = 0;
    }
  }
  frame = requestAnimationFrame(draw);
}
