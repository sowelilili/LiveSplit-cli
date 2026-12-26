#!/usr/bin/env bash
# Builds the two native libraries for this machine. They are optional:
#   livesplit_core  opens the splits of other timers. Without it, only .lss files can be opened.
#   asr_capi        runs WebAssembly auto splitters.
set -euo pipefail
cd "$(dirname "$0")"
root=$(cd ../.. && pwd)
target="$root/artifacts/native"
mkdir -p native "$target"

run() {
    if command -v cargo >/dev/null && command -v cc >/dev/null; then
        "$@"
    elif command -v nix >/dev/null; then
        nix --extra-experimental-features 'nix-command flakes' shell nixpkgs#cargo nixpkgs#rustc nixpkgs#gcc -c "$@"
    else
        echo "Rust is needed to build these: https://rustup.rs" >&2
        exit 1
    fi
}

# Built from copies, so nothing is left behind in the submodules.
rm -rf "$target/livesplit-core" "$target/asr-capi"
cp -r "$root/lib/livesplit-core" "$target/livesplit-core"
cp -r "$root/components/LiveSplit.AutoSplittingRuntime/src/asr-capi" "$target/asr-capi"
rm -f "$target/livesplit-core/.git"

export CARGO_TARGET_DIR="$target/target"
(cd "$target/livesplit-core" && run cargo rustc --release -p livesplit-core-capi --crate-type cdylib --no-default-features --features parsing,image-shrinking)
(cd "$target/asr-capi" && run cargo build --release --locked)

for name in livesplit_core asr_capi; do
    for extension in so dylib; do
        if [ -f "$target/target/release/lib$name.$extension" ]; then
            cp "$target/target/release/lib$name.$extension" native/
        fi
    done
done
ls -l native
