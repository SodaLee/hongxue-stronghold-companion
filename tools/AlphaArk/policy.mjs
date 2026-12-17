// Local inference only. Read one self-contained observation per request, never replay player inputs.
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import assert from 'node:assert/strict';
import { setTimeout as sleep } from 'node:timers/promises';
import { createInterface } from 'node:readline';

const [mode, model, dir] = process.argv.slice(2);
const REPO = process.env.SP_REPO;
const upstream = p => import(pathToFileURL(path.join(REPO, p)));
const econ = p => import(pathToFileURL(path.resolve('training/econ', p)));
process.argv.push('--version', process.env.ECON_VERSION);
await upstream('tools/versions/runtime.mjs');
const { getData } = await upstream('server/data.js');
const { Match } = await upstream('server/match/Match.js');
const { computeBonds } = await upstream('server/match/bondsMeta.js');
const C = await econ('full/cands.mjs');
const A = await econ('full/attn/attn.mjs');
const { scoreLineup } = await econ('score7.mjs');
const data = getData();
assert.equal(data.config.version.id, process.env.ECON_VERSION);
const net = A.loadAttn(model);
assert.equal(net.dynW, C.DYN);
const tokens = await A.makeTokenizer({ REPO, C, V: C.vocab(data) });
const units = new Map(Object.values(data.chess).filter(c => !c.isGolden && !c.isDiy && !c.isHidden).map(c => [c.name, c]));
const gear = new Map(Object.values(data.items).filter(c => !c.isGolden).map(c => [c.name, c]));
const bonds = new Map(Object.values(data.bonds).map(c => [c.name, c.bondId]));
function number(n, min, max) {
  if (!Number.isInteger(n) || n < min || n > max) throw Error('请核对局面数值');
  return n;
}
function predict(s) {
  if (s.band !== 'band_bonus' || !s.shop?.length || s.shop.length > 8 ||
      (s.reward && s.shop.length !== 3) || !Array.isArray(s.units) || s.units.length > 24)
    throw Error('请核对复奏、阵容和商店');
  const modeId = 'mode_single_20';
  const m = new Match({ data, seed: 1, modeId, mode:'solo', difficulty:data.config.modes[modeId].difficulty,
    seats:[{seat:0, playerId:'coach', name:'coach'}], send(){}, broadcast(){}, onEnd(){} });
  const ps = m.order[0], gd = ps.gd;
  // Do not carry over the simulator's random opening or pretend to see the real map.
  m.mapFeatUnknown = true;
  m.stageId = m.stage = m.bossId = m.hiddenBossId = null;
  m.disabledBonds = (s.disabled ?? []).map(n => bonds.get(n)).filter(Boolean);
  m.staticInactiveBonds = [...gd.modeInactiveBonds];
  m.bannedChess = (s.banned ?? []).map(n => units.get(n)?.chessId).filter(Boolean);
  m.pool = new Set(gd.visibleChess.filter(id => !m.bannedChess.includes(id) &&
    !gd.chess(id).bonds?.some(b => m.disabledBonds.includes(b))));
  m.round = number(s.round,1,15);
  ps.bandId = s.band;
  ps.lp = number(s.lp ?? gd.startLp(ps.bandId),1,999);
  ps.funds = number(s.money,0,999);
  ps.shop.level = number(s.level,1,6);
  ps.shop.upgradePrice = number(s.upgrade ?? gd.upgradeBase(s.level) ?? 0,0,999);
  ps.shop.freeRefreshes = number(s.free ?? 0,0,99);
  ps.shop.frozen = !!s.frozen;
  let bench = 0;
  const unknown = s.units.some(u => typeof u.on !== 'boolean');
  const pieces = new Map();
  for (const [i,u] of s.units.entries()) {
    const rec = units.get(u.name), id = u.elite ? rec?.goldenId : rec?.chessId;
    if (!id || !gd.chess(id)) throw Error('未匹配干员 ' + u.name);
    const p = { kind:'chess', id, uid:i+1, boughtRound:m.round, items:[] };
    pieces.set(p.uid,u);
    if (u.on) ps.board.set('9,' + (2+ps.board.size),p);
    else {
      if (bench >= ps.hand.length) throw Error('请核对整备区和在场位置');
      ps.hand[bench++] = p;
    }
  }
  if (ps.deployCount > ps.deployCap) throw Error('请核对上场数量');
  for (const [name,value] of Object.entries(s.stacks ?? {})) {
    if (bonds.has(name)) ps.layers[bonds.get(name)] = number(value,0,9999);
  }
  ps.bonds = computeBonds(gd,ps);
  const slots = s.shop.map(x => {
    const op = units.get(x.name), item = gear.get(x.name);
    if (!op && !item) throw Error('未匹配商店卡 ' + x.name);
    if (op && m.bannedChess.includes(op.chessId)) throw Error('请核对禁用干员 ' + x.name);
    return {kind:op?'chess':'item',id:op?.chessId ?? item.id,
      price:s.reward ? 0 : number(x.price,1,99),sold:false};
  });
  ps.priceOf = slot => slot.price; // observed prices already include discounts
  if (s.reward) ps.offers = [{slots}];
  else ps.shop.slots = slots;
  const phase = s.reward ? 'offer' : 'econ', ctx = C.context(m,ps);
  const ok = ({act:a}) => {
    const u = pieces.get(a.uid);
    switch (a.kind) {
      case 'buy': return !s.skip?.includes(s.shop[a.idx].name);
      case 'offer': return true;
      case 'level': return s.upgrade != null && !s.stay;
      case 'freeze': return s.frozen === false;
      case 'sell': return !unknown && !u.elite && !u.on && !s.keep?.includes(u.name) &&
        s.units.filter(x => x.name === u.name).length === 1;
      case 'field': return !unknown;
      case 'refresh': return s.free != null || ps.funds > 0;
      case 'end': return true;
      default: return false;
    }
  };
  const cands = C.enumerate(m,ps,ctx,phase).filter(ok);
  if (!cands.length) throw Error('整备区已满，先腾位再领奖');
  const st = {refreshes:number(s.rolls??0,0,999), buys:0, sells:0, steps:s.rolls??0};
  const score = scoreLineup(gd,ps,{round:m.round,breakdown:false});
  const tk = tokens(m,ps,ctx,st,phase,score,cands);
  // Board cells are anonymous in this snapshot, zero their positional features.
  for (let i=0;i<tk.ti.length/A.TI;i++) if (tk.ti[i*A.TI]===1) {
    tk.ti[i*A.TI+5]=0; tk.tf[i*A.TF+19]=tk.tf[i*A.TF+20]=0;
  }
  const {logits} = A.forward(net,tk.ti,tk.tf,tk.ptr,cands);
  if (!logits.every(Number.isFinite)) throw Error('模型输出异常');
  return cands.map(({act:a},i) => ({kind:a.kind, index:a.idx ?? (a.uid == null ? -1 : a.uid-1),
    score:logits[i]})).sort((a,b)=>b.score-a.score);
}
function reply(req) {
  const start = performance.now();
  try {
    return {id:req.id, model:path.basename(model), actions:predict(req.state).slice(0,3),
      ms:Math.round(performance.now()-start)};
  } catch(e) { return {id:req.id,error:e.message}; }
}
if (mode === 'smoke') {
  const s = JSON.parse(fs.readFileSync(new URL('sample.json',import.meta.url)));
  const a = predict(s);
  assert.deepEqual(a,predict(s));
  assert.ok(a.some(c=>c.kind==='buy') && !a.some(c=>c.kind==='level'));
  assert.ok(!predict({...s,money:0}).some(c=>c.kind==='buy'));
  assert.ok(predict({...s,reward:true,money:0}).every(c=>c.kind==='offer'));
  assert.throws(()=>predict({...s,band:'band_copy'}));
  console.log(JSON.stringify(reply({state:s})));
} else if (mode === 'predict') {
  for await (const line of createInterface({input:process.stdin})) {
    try { console.log(JSON.stringify(reply({state:JSON.parse(line)}))); }
    catch { console.log(JSON.stringify({error:'Invalid JSON'})); }
  }
} else if (mode === 'serve') {
  if (!path.isAbsolute(dir)) throw Error('需要指定本地交换目录');
  fs.mkdirSync(dir,{recursive:true});
  const input=path.join(dir,'request.json'), output=path.join(dir,'reply.json');
  let last;
  console.log('QuinCoach · 复奏',model,dir);
  for (;;) {
    await sleep(90);
    try {
      if (!fs.existsSync(input) || fs.statSync(input).size>65536) continue;
      const req=JSON.parse(fs.readFileSync(input,'utf8'));
      if (!/^[a-f0-9]{32}$/.test(req.id) || req.id===last || Math.abs(Date.now()-req.at)>3000) continue;
      const result=reply(req);
      fs.writeFileSync(output+'.tmp',JSON.stringify(result));
      fs.renameSync(output+'.tmp',output);
      last=req.id;
    } catch(e) { if (e.code!=='ENOENT') console.error(e.message); }
  }
}
