// CDP real-time capture driver for y2k-menu-demo NEW GAME shots.
// Usage: node _cdp-shot.mjs
import { writeFileSync } from 'node:fs';

const OUT = 'D:/VibeGame/playtest/menu-shots/html';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function getWsUrl() {
  for (let i = 0; i < 30; i++) {
    try {
      const list = await (await fetch('http://127.0.0.1:9222/json/list')).json();
      const page = list.find((t) => t.type === 'page');
      if (page) return page.webSocketDebuggerUrl;
    } catch {}
    await sleep(500);
  }
  throw new Error('no debug target');
}

const wsUrl = await getWsUrl();
const ws = new WebSocket(wsUrl);
await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

let id = 0;
const pending = new Map();
ws.onmessage = (ev) => {
  const msg = JSON.parse(ev.data);
  if (msg.id && pending.has(msg.id)) { pending.get(msg.id)(msg); pending.delete(msg.id); }
};
function send(method, params = {}) {
  return new Promise((res) => {
    const mid = ++id;
    pending.set(mid, res);
    ws.send(JSON.stringify({ id: mid, method, params }));
  });
}
async function evaluate(expression) {
  const r = await send('Runtime.evaluate', { expression, returnByValue: true });
  return r.result?.result?.value;
}
async function shot(path) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  writeFileSync(path, Buffer.from(r.result.data, 'base64'));
  console.log('wrote', path);
}
const key = (k) => evaluate(`window.dispatchEvent(new KeyboardEvent('keydown',{key:${JSON.stringify(k)},bubbles:true,cancelable:true}))`);

await send('Page.enable');
await send('Emulation.setDeviceMetricsOverride', { width: 1280, height: 720, deviceScaleFactor: 1, mobile: false });
await send('Page.navigate', { url: 'http://127.0.0.1:8765/.superpowers/y2k-menu-demo.html' });
// wait for load + three.js init
await sleep(2500);
// settle CSS transitions instantly
await evaluate(`(()=>{const s=document.createElement('style');s.textContent='*{transition:none!important}';document.head.appendChild(s);return document.readyState})()`);

// Shot 1: PRESS START -> main menu -> Enter on bar 1 (NEW GAME)
await key('Enter');            // PRESS START
await sleep(1500);             // main menu bars settle
await key('Enter');            // activate NEW GAME
await sleep(1800);             // difficulty screen: bars enter, palette lerps
await shot(OUT + '/newgame.png');

// Shot 2: ArrowDown (NORMAL) + Enter, toast visible
await key('ArrowDown');
await sleep(400);
await key('Enter');
await sleep(1200);
await shot(OUT + '/newgame-diff.png');

ws.close();
console.log('done');
process.exit(0);