#!/usr/bin/env bash
# Writes what the about box shows to the directory given: version.txt, branch.txt and revision.txt.
cd "$(dirname "$0")/.." || exit 1
revision="$(git rev-parse HEAD 2> /dev/null || echo "${LIVESPLIT_REVISION:-}")"
{ git describe --tags --long --dirty 2> /dev/null || echo "1.8.37-0-g${revision:0:8}"; } > "$1/version.txt"
{ git rev-parse --abbrev-ref HEAD 2> /dev/null || echo master; } > "$1/branch.txt"
echo "$revision" > "$1/revision.txt"
