const bridge = window.chrome.webview;
let backgroundMode = false;
const send = (type,value) => bridge.postMessage({type,value});
let state, editing = false, selection = 'M1', currentPad;
const ids = () => Object.keys(state.layout.keys);
const decorations = {
  Home: { setting:'logo', name:'飞智图标' },
  Chevron: { setting:'chevron', name:'V 形饰条' }
};
const rule = id => state.settings.buttons[id] ??= { visible:true, mode:null, custom:'' };
const change = () => send('settings',state.settings);
const on = (id,fn) => byId(id).onclick = fn;
function selectItem(id) {
  const decoration = decorations[id];
  if (editing) {
    if (decoration) {
      const key = decoration.setting;
      state.settings[key] = !state.settings[key];
    } else rule(id).visible = !rule(id).visible;
    change();
  } else if (!decoration) {
    selection=id;
    refresh();
  }
}
function refresh() {
  const {settings:s,layout,targets} = state;
  document.body.classList.toggle('editing',editing);
  document.body.classList.toggle('background-mode',backgroundMode);
  byId('backgroundPanel').hidden=!backgroundMode;
  byId('background').textContent=backgroundMode?'完成编辑':'编辑背景';
  byId('background').classList.toggle('primary',backgroundMode);
  byId('edit').hidden=backgroundMode;
  byId('count').hidden=backgroundMode;
  byId('background').hidden=editing;
  byId('bgColor').value=s.backgroundColor;
  byId('bgValue').textContent=s.backgroundColor.toUpperCase();
  byId('bgRange').value=s.backgroundTransparency;
  byId('bgPercent').textContent=s.backgroundTransparency+'%';
  byId('colorHint').hidden=s.backgroundTransparency!==100;
  configure(layout);
  if (currentPad) draw(currentPad);
  const hidden=ids().filter(id=>!rule(id).visible);
  for (const [id, decoration] of Object.entries(decorations)) {
    const visible = s[decoration.setting];
    byId(id).classList.toggle('mutedPart',!visible);
    if (!visible) hidden.push(id);
  }
  const total=ids().length+Object.keys(decorations).length;
  byId('count').textContent = '显示 ' + (total-hidden.length) + ' / ' + total;
  byId('heading').textContent = editing ? '编辑显隐' : '实时预览';
  byId('edit').textContent = editing ? '完成编辑' : '编辑显隐';
  byId('guide').textContent = editing ? '点击按键、飞智图标或 V 形饰条切换显隐' : '点击手柄上的按键，设置它的显示名称';
  if(backgroundMode){
    byId('heading').textContent='背景预览';
    byId('guide').textContent='更改实时同步到 OBS，手柄和按键不受背景透明度影响';
  }
  for(const id of ['all','hiddenPanel']) byId(id).hidden=!editing;
  byId('inspector').hidden=editing;
  if (!editing && !rule(selection).visible) selection=ids().find(id=>rule(id).visible) || 'M1';
  byId('inspector').hidden=editing || !rule(selection).visible;
  const list=byId('list');
  list.replaceChildren();
  if (!hidden.length) list.innerHTML='<small>所有项目均已显示</small>';
  for (const id of hidden) {
    const b=document.createElement('button');
    b.textContent=(decorations[id]?.name ?? id)+' ＋';
    b.onclick=()=>selectItem(id);
    list.append(b);
  }
  for(const id of ids()){
    const g=byId(id);
    g.classList.toggle('picked',!editing && !backgroundMode && id===selection);
    g.onclick=()=>selectItem(id);
    if (editing && g.querySelector('.symbol')) {
      g.querySelector('.symbol').style.display='';
      g.querySelector('text').textContent='';
      continue;
    }
    if (editing && !rule(id).visible) {
      const text=g.querySelector('text');
      text.textContent=id;
      text.removeAttribute('textLength');
      if(text.getComputedTextLength()>23)text.setAttribute('textLength',23);
      const glyph=g.querySelector('.glyph');
      if(glyph)glyph.style.display='none';
    }
  }
  byId('sync').checked=s.autoSync;
  byId('color').value=s.color;
  Array.from(byId('modes').children).forEach((b,i)=>b.classList.toggle('chosen',i===s.mode));
  byId('profile').textContent=state.profile;
  const files=byId('files');
  files.hidden=!s.autoSync || (state.files.length<2 && !s.deviceFile);
  files.replaceChildren(new Option('自动选择',''),...state.files.map((f,i)=>new Option('设备 '+(i+1)+' · '+f.slice(-12),f)));
  files.value=s.deviceFile||'';
  byId('key').textContent=selection;
  byId('target').textContent=targets[selection] || '—';
  const r=rule(selection);
  byId('mode').selectedIndex=(r.mode??-1)+1;
  byId('custom').hidden=(r.mode??s.mode)!==1;
  if(document.activeElement!==byId('custom'))byId('custom').value=r.custom||'';
  byId('address').textContent=state.address||'服务未启动';
  byId('preview').disabled=byId('copy').disabled=!state.address;
  if(byId('port').hidden)byId('port').value=s.port;
}
on('background',()=>{
  backgroundMode=!backgroundMode;
  refresh();
});
byId('bgColor').oninput=e=>{
  state.settings.backgroundColor=e.target.value;
  if(state.settings.backgroundTransparency===100)state.settings.backgroundTransparency=0;
  change();
};
byId('bgRange').oninput=e=>{
  state.settings.backgroundTransparency=e.target.valueAsNumber;
  change();
};
on('transparent',()=>{
  state.settings.backgroundTransparency=100;
  change();
});
on('edit',()=>{
  editing=!editing;
  refresh();
});
on('all',()=>{
  for(const id of ids())rule(id).visible=true;
  state.settings.logo=state.settings.chevron=true;
  change();
});
byId('sync').onchange=e=>{state.settings.autoSync=e.target.checked;change()};
for(const id of Object.keys(decorations)) on(id,()=>selectItem(id));
byId('files').onchange=e=>{state.settings.deviceFile=e.target.value||null;change()};
byId('color').onchange=e=>{state.settings.color=e.target.value;change()};
Array.from(byId('modes').children).forEach((b,i)=>b.onclick=()=>{state.settings.mode=i;change()});
byId('mode').onchange=e=>{
  const i=e.target.selectedIndex;
  rule(selection).mode=i===0?null:i-1;
  change();
};
byId('custom').oninput=e=>{rule(selection).custom=e.target.value;change()};
on('ports',()=>{
  const box=byId('port');
  if(!box.hidden)send('port',Number(box.value));
  box.hidden=!box.hidden;
  byId('address').hidden=!box.hidden;
  byId('ports').textContent=box.hidden?'端口':'应用端口';
});
for(const id of ['exit','copy','preview'])on(id,()=>send(id));
bridge.addEventListener('message',e=>{
  const msg=e.data;
  if(msg.layout){state=msg;refresh()}
  if(msg.pad && state){
    currentPad=msg.pad;
    draw(msg.pad);
    byId('device').textContent=msg.pad.connected?'手柄已连接':'等待连接';
    byId('device').classList.toggle('online',msg.pad.connected);
  }
  if(msg.notice)byId('notice').textContent=msg.notice;
});
send('ready');
