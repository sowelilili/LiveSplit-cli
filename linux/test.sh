#!/usr/bin/env bash
# Builds the port and drives the real program through its tests.
#   linux/test.sh [offscreen|x11|wayland] [section]
# offscreen (the default) needs no display. Screenshots end up in artifacts/linux/screenshots.
# LIVESPLIT_TEST_DATA names a directory with one .lss and one .lsl to use instead of tests/data. If it also has screenshots
# of them made on Windows (detailed.png, in Game Time) and of the default layout (default.png, 286x519), those are compared.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
driver="${1:-offscreen}"
cd "$root"
if command -v ffmpeg > /dev/null; then
  LIVESPLIT_TEST_MEDIA="$(mktemp -d)"; export LIVESPLIT_TEST_MEDIA
  trap 'rm -rf "$LIVESPLIT_TEST_MEDIA"' EXIT
  for format in mp3 wav ogg; do ffmpeg -v error -f lavfi -i "sine=frequency=440:duration=1" -ac 2 "$LIVESPLIT_TEST_MEDIA/test.$format"; done
  ffmpeg -v error -f lavfi -i "testsrc=duration=3:size=640x360:rate=30" -pix_fmt yuv420p "$LIVESPLIT_TEST_MEDIA/test.mp4"
fi
dotnet build linux/LiveSplit.Linux.slnx -c Release -v quiet -clp:ErrorsOnly
rm -rf artifacts/linux/screenshots
run=(dotnet artifacts/linux/release/LiveSplit.Linux.Tests.dll "$root" "${2:-}")
[ "$driver" = x11 ] && [ -z "${DISPLAY:-}" ] && run=(xvfb-run -s "-screen 0 1920x1200x24" "${run[@]}")
SDL_VIDEO_DRIVER="$driver" SDL_AUDIO_DRIVER="${SDL_AUDIO_DRIVER:-dummy}" "${run[@]}"
