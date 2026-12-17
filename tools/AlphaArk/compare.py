"""Paired, greedy, single_20 evaluation. Keep per-game evidence next to the report."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

binary, baseline, run, count, jobs, mode = sys.argv[1:]
root = Path(run)
if mode == 'compare' and not (root / 'state.pt').exists():
    sys.exit("No completed training iteration. Run train first.")
out = Path(tempfile.mkdtemp(prefix='paired-', dir=root))
seed = 9_700_000
cores = ['boss_' + str(i) for i in (8, 9, 10, 14, 15, 16)]
env = dict(os.environ, SH_LITE='1', SH_HC_BRANCH=','.join(k + ':0.1666667' for k in cores))
report = dict(seed=seed, games=int(count), mode='mode_single_20', band='band_bonus',
              alpha=subprocess.check_output(['git', 'rev-parse', 'HEAD'], text=True).strip())
scores = {}
nets = [('base', Path(baseline))]
if mode == 'compare':
    nets.append(('local', root / 'cur'))
for label, net in nets:
    dest = out / label
    subprocess.run([binary, dest, 'policy', count, str(seed), net, '1', jobs], env=env, check=True)
    games = json.loads((dest / 'games.json').read_text())['games']
    results = {}
    for game in games:
        if game.get('err') or not game.get('real') or game['band'] != 'band_bonus':
            raise ValueError(f"Invalid simulation {game['seed']} in {dest}")
        actual = game['real']
        cleared = 0
        if actual.get('hid'):
            branches = [(actual['hcBoss'], actual)] + [(b['hc'], b['real']) for b in game['br']['x']]
            if sorted(b for b, _ in branches) != sorted(cores):
                raise ValueError(f"Incomplete hidden-core branches in {dest}")
            cleared = sum(bool(r['hcl']) for _, r in branches)
        results[game['seed']] = cleared
    if len(games) != int(count) or set(results) != set(range(seed, seed + int(count))):
        raise ValueError(f"Seed coverage mismatch in {dest}")
    scores[label] = results
    report[label] = dict(sha256=hashlib.sha256(net.read_bytes()).hexdigest(),
                         reached=sum(bool(g['real'].get('hid')) for g in games),
                         clears=sum(results.values()), total=len(results)*6,
                         clear_rate=sum(results.values())/(len(results)*6))
if mode == 'compare':
    delta = [scores['local'][s] - v for s, v in scores['base'].items()]
    report.update(improved=sum(x > 0 for x in delta), tied=delta.count(0), regressed=sum(x < 0 for x in delta))
print(json.dumps(report, indent=2))
(out / 'report.json').write_text(json.dumps(report, indent=2))
print(out / 'report.json')
