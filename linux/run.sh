#!/usr/bin/env bash
# Builds if necessary and starts LiveSplit. Arguments are passed on. On NixOS, run it through: nix-shell linux/shell.nix --run linux/run.sh
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
[ -f "$root/linux/native/liblivesplit_core.so" ] || "$root/linux/build-livesplit-core.sh"
[ -f "$root/artifacts/linux/release/LiveSplit.dll" ] || dotnet build "$root/linux/LiveSplit.Linux.slnx" -c Release -v quiet -clp:ErrorsOnly
exec dotnet "$root/artifacts/linux/release/LiveSplit.dll" "$@"
