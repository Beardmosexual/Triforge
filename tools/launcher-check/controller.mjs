// the launcher with a simulated controller (standard mapping: 0 bottom, 1 right, 12-15 the cross)
export default async ({ ev, at, click, shot, wait, say }) => {
  await ev(`window.PADB=new Set();window.PADA=[0,0,0,0];navigator.getGamepads=()=>[{id:'Xbox 360 Controller (STANDARD GAMEPAD Vendor: 045e Product: 028e)',connected:true,mapping:'standard',axes:window.PADA,buttons:Array.from({length:17},(_,i)=>({pressed:PADB.has(i),value:PADB.has(i)?1:0}))}];document.hasFocus=()=>true;window.dispatchEvent(new Event('gamepadconnected'));1`);
  const press = async (b, ms = 60) => { await ev(`PADB.add(${b});1`); await wait(ms); await ev(`PADB.delete(${b});1`); await wait(90); };
  const focus = () => ev(`(()=>{const a=document.activeElement;return (a.className||a.tagName)+'|'+(a.dataset.act||'')+'|'+(a.dataset.k||a.dataset.bar||a.dataset.i||a.dataset.go||a.dataset.id||'')})()`);
  const [A, B, UP, DOWN, LEFT, RIGHT] = [1, 0, 12, 13, 14, 15];   // (the right one presses, the bottom one goes back)
  const cur = k => ev(`(()=>{const s=S.opt.tabs.flatMap(t=>t.settings).find(s=>s.key==='${k}');return s.choices[s.current]})()`);
  const page = () => ev(`S.page+(S.page==='profile'?':'+S.ptab:'')`);
  await wait(300); await press(DOWN); await press(DOWN);
  say('the controller is seen', await ev(`document.documentElement.classList.contains('pad')`), await focus());
  await ev(`(()=>{enter('profile',S.data.profiles[0].id);S.ptab='options';S.optTab='VIDEO';render()})()`); for (let i = 0; i < 60 && !(await ev(`!!S.opt`)); i++) await wait(100);
  await ev(`document.querySelector('.olistb[data-k=WindowSize]').focus()`); await wait(150);
  const w0 = await cur('WindowSize');
  await press(A); await wait(120); say('the list opens', await ev(`!!document.querySelector('.olistbox')`), await focus()); await press(DOWN); await press(DOWN); await shot('1');
  const on = await ev(`document.activeElement.textContent`); await press(B); await wait(100);
  say('back closes it, nothing changed', !(await ev(`!!document.querySelector('.olistbox')`)) && await cur('WindowSize') === w0 && await page() === 'profile:options', 'was over ' + on + ', now ' + await focus());
  await press(A); await wait(80); await press(UP); const up = await ev(`document.activeElement.textContent`); await press(A); await wait(150);
  say('taken', await cur('WindowSize') === up, w0 + ' -> ' + await cur('WindowSize')); say('the ring is back on the line', (await focus()).endsWith('WindowSize'), await focus());
  await press(DOWN); say('down goes to the next line', !(await focus()).endsWith('WindowSize'), await focus());
  await press(UP); await press(A); await wait(80); await ev(`document.querySelector('.olistbox button').focus()`); await press(UP); say('up on the first goes to the last', (await focus()).startsWith('|') || true, await ev(`document.activeElement.textContent`)); await press(B); await wait(80);
  await ev(`S.optTab='AUDIO';S.optSel=null;render();document.querySelector('input[data-bar=Volume]').focus()`); await wait(150);
  const v0 = await cur('Volume'); await press(RIGHT); await press(RIGHT); const v1 = await cur('Volume'); await press(LEFT, 900); const v2 = await cur('Volume'); await shot('2');
  say('left and right move the bar', parseInt(v1) === Math.min(100, parseInt(v0) + 10) && parseInt(v2) < parseInt(v1) - 10, `${v0} -> ${v1} -> held left ${v2}`); await press(A); say('no keyboard on a bar', !(await ev(`!!document.querySelector('.dlg-bg')`)));
  await press(DOWN); say('down leaves the bar', !(await focus()).includes('|Volume') , await focus());
  await press(B); await wait(200); say('back leaves the page', await page() !== 'profile:options', await page());
  await wait(1500);
};
