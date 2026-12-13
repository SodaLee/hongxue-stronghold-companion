"""Opt-in output adapters for local source checkouts. No changes to game files."""
import argparse
from pathlib import Path

vue = r'''
// QuinCoach: publish a minimal preparation snapshot for the local player only.
let qcSending = false;
async function qcExport(s: LiveRounds) {
  const p = s.records?.players.find(v => v.index === s.records?.selfIndex);
  if (qcSending || !IS_LIVE || !s.running || !p || p.index < 1 || p.index > 4 ||
      seasonMismatch.value || !s.session?.startedAt || s.session.endedAt || s.status?.state !== 3) return;
  if (s.scene?.selfIndex && s.scene.selfIndex !== p.index) return;
  const round = s.status.round;
  if (!p.rounds.some(r => r.round === round)) return;
  const current = p;
  const look = recLook.value;
  const units = current.chess.filter(c => c.kind === 0).map(c => {
    const op = look.chess(c.id);
    let letter = 0;
    for (const item of current.chess) {
      if (item.kind !== 1 || !item.carrier || item.carrier !== c.inst) continue;
      const gear = look.chess(item.id);
      if (gear?.name === "卫戍推荐信") letter += gear.golden ? 2 : 1;
    }
    return {Name:op?.name, Elite:op?.golden, On:c.posKnown ? c.pos > 0 : null, Letter:letter};
  });
  const bonds = current.bonds.filter(b => b.total >= 0 && b.persist + b.tmp === b.total && look.bond(b.id))
    .map(b => ({Name:look.bond(b.id)?.name, Total:b.total, Active:b.chars > 0}));
  const ok = units.length > 0 && units.every(u => u.Name && !u.Name.startsWith("chess_"));
  const body = {Source:"HUD", Match:String(s.session.startedAt), At:Date.now(), Round:round, Seat:p.index,
    Units:ok ? units : null, Bonds:bonds, Level:p.shopLv || null, Band:p.band, Partial:!ok};
  qcSending = true;
  try {
    const { invoke } = await import("@tauri-apps/api/core");
    await invoke("quincoach_publish", {body:JSON.stringify(body)});
  } catch { /* A stopped reader is harmless. */ }
  finally { qcSending = false; }
}
'''

rust = r'''
#[tauri::command]
fn quincoach_publish(body: String) -> Result<(), String> {
    if body.len() > 65536 { return Err("size".into()); }
    let root = std::path::PathBuf::from(std::env::var_os("LOCALAPPDATA").ok_or("home")?).join("QuinCoach");
    if !root.join("hud.enabled").is_file() { return Ok(()); }
    let tmp = root.join("hud.tmp");
    std::fs::write(&tmp, body).map_err(|e| e.to_string())?;
    std::fs::rename(tmp, root.join("hud.json")).map_err(|e| e.to_string())
}
'''

def replace(text, before, after):
    if text.count(before) != 1:
        raise ValueError("Source revision mismatch or adapter already present: " + before)
    return text.replace(before, after)

def enable(repo, kind):
    if kind == "ark":
        source = repo / "stronghold/plugin.cpp"
        header = source.with_name("quincoach.hpp")
        if header.exists():
            raise ValueError("quincoach.hpp exists")
        cpp = replace(source.read_text(encoding="utf8"), '#include "shop_counter.h"',
                      '#include "shop_counter.h"\n#include "quincoach.hpp"')
        cpp = replace(cpp, "g_shop_counter.apply(observation);",
                      "{ g_shop_counter.apply(observation); quincoach::publish(observation, shops.incomplete); }")
        header.write_bytes(Path(__file__).with_name("quincoach.hpp").read_bytes())
        source.write_text(cpp, encoding="utf8")
    else:
        view = repo / "src/components/HudApp.vue"
        lib = repo / "src-tauri/src/lib.rs"
        front = replace(view.read_text(encoding="utf8"), "const recLook = computed<RecLook>",
                        vue + "\nconst recLook = computed<RecLook>")
        listener = 'await listen<LiveRounds>("rounds-update", (e) => {'
        front = replace(front, listener, listener + "\n      if (e.payload) void qcExport(e.payload);")
        back = replace(lib.read_text(encoding="utf8"), "mod config;", rust + "\nmod config;")
        back = replace(back, "rounds_state,", "rounds_state,\n            quincoach_publish,")
        view.write_text(front, encoding="utf8")
        lib.write_text(back, encoding="utf8")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("kind", choices=["ark","hud"])
    parser.add_argument("checkout", type=Path)
    args = parser.parse_args()
    enable(args.checkout, args.kind)
