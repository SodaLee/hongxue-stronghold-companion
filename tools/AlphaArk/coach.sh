#!/usr/bin/env bash
# Single-player 20, band_bonus. All third-party code, weights and runs stay outside QuinCoach.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
home=${QUIN_ALPHA_HOME:-"$HOME/.local/share/quin-alpha"}
mkdir -p "$home"
home=$(cd "$home" && pwd)
root="$home/alpha-ark"
pin=832e8b46e581e0ad26911746934d6c0d6ba3df75
py="$home/venv/bin/python"
export PATH="$home/venv/bin:$HOME/.cargo/bin:$PATH"
die() { echo "$*" >&2; exit 1; }
check_pin() { [[ $(git -C "$root" rev-parse HEAD) == "$pin" ]] || die "Alpha-Ark version mismatch. Use a new QUIN_ALPHA_HOME."; }
if [[ ${1:-} == setup ]]; then
  backend=${2:-cpu}
  [[ $backend == cpu || $backend == cu128 || $backend == lite ]] || die "setup [lite|cpu|cu128]"
  for dep in git curl python3 sha256sum flock; do command -v "$dep" >/dev/null || die "Missing $dep"; done
  if [[ ! -x $py ]]; then python3 -m venv "$home/venv"; fi
  if ! node -e 'if (+process.versions.node.split(".")[0]<22) process.exit(1)' 2>/dev/null; then
    "$py" -m pip install nodejs-wheel==22.20.0
    hash -r
  fi
  node --version
  if ! git -C "$root" rev-parse --verify HEAD >/dev/null 2>&1; then
    git init -q "$root"
    git -C "$root" fetch --depth=1 https://github.com/Archettto/alpha-ark.git "$pin"
    git -C "$root" checkout --detach FETCH_HEAD
  fi
  check_pin
  cd "$root"
  # Never reset or clean an existing checkout.
  sp=third_party/Stronghold-Protocol
  source data/upstream.env
  if ! git -C "$sp" rev-parse --verify HEAD >/dev/null 2>&1; then
    git init -q "$sp"
    git -C "$sp" fetch --depth=1 "$SP_URL" "$SP_COMMIT"
    git -C "$sp" checkout --detach FETCH_HEAD
  fi
  [[ $(git -C "$sp" rev-parse HEAD) == "$SP_COMMIT" ]] || die "Unexpected Stronghold-Protocol version"
  if ! git -C "$sp" apply --reverse --check "$root/data/sp-"{data,code}.patch 2>/dev/null; then
    git -C "$sp" apply "$root/data/sp-"{data,code}.patch
  fi
  mkdir -p models
  (cd models
   while read -r sha file; do
     if [[ $backend == lite && ( $file == *.pt || $file == *.genrs ) ]]; then continue; fi
     if ! echo "$sha  $file" | sha256sum -c - >/dev/null 2>&1; then
       curl -fL --retry 3 "https://github.com/Archettto/alpha-ark/releases/download/v0.3.0/$file" -o "$file.part"
       echo "$sha  $file.part" | sha256sum -c -
       mv "$file.part" "$file"
     fi
   done <"$here/SHA256SUMS")
  if [[ $backend == lite ]]; then exec bash "$here/coach.sh" smoke; fi
  for dep in cc cargo; do command -v "$dep" >/dev/null || die "Missing $dep"; done
  "$py" -m pip install "numpy>=1.26,<3"
  "$py" -m pip install "torch==2.8.0+$backend" --index-url "https://download.pytorch.org/whl/$backend"
  "$py" -c 'import torch;print("PyTorch",torch.__version__, "CUDA",torch.cuda.is_available())'
  CARGO_PROFILE_RELEASE_LTO=off CARGO_PROFILE_RELEASE_CODEGEN_UNITS=8 cargo build --manifest-path engine/Cargo.toml --release --locked --bin sh_env
  exec bash "$here/coach.sh" smoke
fi
[[ -d "$root/.git" ]] || die "Run bash coach.sh setup first"
check_pin
cd "$root"
# Isolate this experiment from unrelated Alpha-Ark runs in the same shell.
for var in ${!ECON_@} ${!SH_@} SP_REPO GENRS NET; do unset "$var"; done
export ECON_MODE=mode_single_20 ECON_BAND=band_bonus
source env.sh
export ECON_SH_ENV="$SH_BIN" OMP_NUM_THREADS=2 MKL_NUM_THREADS=2
export SH_MAP_FEAT=1 SH_CORE_CHOICE=model SH_BOSSES=1 SH_ITEM_ROW=1 SH_NO_AUTOSELL=1
export SH_COCOON_FIX=1 SH_OFFER_LOCK=1 SH_DEV_FIXES=all SH_REAL_FIXES=all SH_LIVE_LAYERS=all
export ECON_NO_ITEM_SELL=1 ECON_OFFER_WAIT=1 ECON_OFFER_FEAT=1 ECON_MERGE_FEAT=1
jobs=${JOBS:-4}
positive() { [[ $1 =~ ^[1-9][0-9]*$ ]] || die "Expected positive integer, got '$1'"; }
positive "$jobs"
base="$root/models/econ-v0.3.0"
name=${RUN:-local}
[[ $name =~ ^[a-zA-Z0-9_-]+$ ]] || die "Invalid RUN name"
run="$home/runs/$name"
case ${1:-} in
  train)
    [[ -x $SH_BIN && -f $base.pt ]] || die "Run setup cpu or setup cu128 first"
    iters=${2:-1}; games=${3:-8}
    positive "$iters"; positive "$games"; positive "${MB:-64}"; positive "${EVAL:-4}"
    export ECON_MB=${MB:-64} ECON_LR=${LR:-0.000003} ECON_ROLL_RM=1 ECON_EVAL_GAMES=${EVAL:-4}
    mkdir -p "$run"
    exec 9>"$run/train.lock"
    flock -n 9 || die "Already training RUN=$name"
    "$py" training/econ/full/attn/ppo_attn.py --mode single_20 "$base.pt" "$run" "$iters" "$games" "$jobs"
    ;;
  test|compare)
    [[ -x $SH_BIN ]] || die "Run setup cpu or setup cu128 first"
    mkdir -p "$run"
    positive "${2:-16}"
    [[ -d "$run" ]] || die "Run train first"
    exec 9>"$run/train.lock"
    flock -n 9 || die "Training in progress"
    "$py" "$here/compare.py" "$SH_BIN" "$base" "$run" "${2:-16}" "$jobs" "$1"
    ;;
  smoke|serve|predict)
    case ${2:-base} in
      base) model=$base ;;
      local) [[ -f "$run/state.pt" ]] || die "No completed iteration"
             model="$run/cur" ;;
      *) die "Expected base or local" ;;
    esac
    [[ -f $model && -f $model.json ]] || die "Model missing: $model"
    dir=${3:-}
    if [[ $1 == serve && $dir != /* ]]; then
      [[ -n $dir ]] || die "Pass Windows LOCALAPPDATA/QuinCoach/alpha or an absolute folder"
      dir=$(wslpath -u "$dir")
    fi
    exec node "$here/policy.mjs" "$1" "$model" "$dir"
    ;;
  *) die "setup [lite|cpu|cu128] | train [total_iterations] [games_per_iteration] | test|compare [games] | smoke|predict|serve [base|local]" ;;
esac
