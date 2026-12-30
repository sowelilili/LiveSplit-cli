#!/usr/bin/env bash
# Builds the native livesplit-core library (splits file parser) for Linux.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
target="$root/artifacts/livesplit-core"
cd "$root/lib/livesplit-core"
[ -f Cargo.lock ] || cp "$root/linux/native/Cargo.lock" .   # it is not in their repository
cargo rustc --release -p livesplit-core-capi --crate-type cdylib \
  --no-default-features --features parsing,image-shrinking --target-dir "$target"
mkdir -p "$root/linux/native"
cp "$target/release/liblivesplit_core.so" "$root/linux/native/liblivesplit_core.so"
