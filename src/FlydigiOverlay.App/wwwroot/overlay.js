"use strict";
const byId = id => document.getElementById(id);
const svg = byId('Home').ownerSVGElement;
const controls = new Map();
let previous = {};
function configure(data) {
  const backdrop = byId('backdrop');
  backdrop.style.backgroundColor = data.backgroundColor ?? '#141B2A';
  backdrop.style.opacity = 1 - (data.backgroundTransparency ?? 100) / 100;
  svg.style.setProperty('--accent', data.color);
  byId('Home').style.display = data.logo ? '' : 'none';
  byId('Chevron').style.display = data.chevron ? '' : 'none';
  let directions = false;
  for (const [id, {bit, label}] of Object.entries(data.keys)) {
    const g = byId(id);
    if (!g) continue;
    controls.set(id, {g, bit});
    g.classList.toggle("hidden-key", !label.visible);
    g.style.display = label.visible ? '' : 'none';
    if (bit < 4 && label.visible) directions = true;
    let text = g.querySelector('text');
    if (!text) {
      g.querySelector('path').classList.add('glyph');
      text = document.createElementNS(svg.namespaceURI, 'text');
      text.setAttribute('class', 'label');
      text.setAttribute('y', bit < 4 ? -23 : 4);
      if (bit < 4) text.setAttribute('transform', 'rotate(' + (-90*bit) + ' 0 -27)');
      g.appendChild(text);
    }
    const symbol = g.querySelector('.glyph');
    if (symbol) symbol.style.display = label.symbol ? '' : 'none';
    text.textContent = label.text || '';
    text.removeAttribute('textLength');
    if (label.visible && label.text) {
      const max = /^M[1-4]$/.test(id) ? 48 : /^[LR][MB]$/.test(id) ? 41 : g.querySelector('.symbol') ? 34 : 23;
      if (text.getComputedTextLength() > max) {
        text.setAttribute('lengthAdjust', 'spacingAndGlyphs');
        text.setAttribute('textLength', max);
      }
    }
  }
  byId('DpadBase').style.display = directions ? '' : 'none';
  document.body.style.visibility = 'visible';
  previous = {};
}
function draw(pad) {
  if (previous.buttons !== pad.buttons) {
    for (const [id,{g,bit}] of controls)
      if (id !== 'LT' && id !== 'RT') g.classList.toggle('active', !!(pad.buttons & (1 << bit)));
  }
  for (const side of ['l','r']) {
    const name = side.toUpperCase();
    const trigger = side+'t', x = side+'x', y = side+'y';
    if (previous[trigger] !== pad[trigger] || previous.buttons !== pad.buttons) {
      const g = byId(name+'T'), bar = g.querySelector('.meter');
      const h = 47 * (pad[trigger] || 0) / 255;
      bar.setAttribute('height', h);
      bar.setAttribute('y', 59-h);
      g.classList.toggle('pressed', !!(pad.buttons & (1 << controls.get(name+'T').bit)));
    }
    if (previous[x] !== pad[x] || previous[y] !== pad[y]) {
      const dx = pad[x] || 0, dy = pad[y] || 0;
      const distance = Math.hypot(dx,dy);
      const scale = distance < 1400 ? 0 : 17 / Math.max(32767,distance);
      byId(name+'3').querySelector('.stick').setAttribute('transform', 'translate('+dx*scale+' '+(-dy*scale)+')');
    }
  }
  previous = pad;
}
function connect() {
  const socket = new WebSocket('ws://' + location.host + '/state');
  let timeout;
  socket.onmessage = event => {
    clearTimeout(timeout);
    timeout = setTimeout(() => socket.close(), 4000);
    const data = JSON.parse(event.data);
    if (data.keys) configure(data);
    else draw(data.pad);
  };
  socket.onclose = () => {
    clearTimeout(timeout);
    if (controls.size) draw({buttons:0,lt:0,rt:0,lx:0,ly:0,rx:0,ry:0});
    setTimeout(connect, 1000);
  };
}
if (!document.getElementById('editor')) connect();
