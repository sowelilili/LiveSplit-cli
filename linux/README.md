# LiveSplit for Linux

The Windows sources in `src`, `components` and `lib`, compiled for .NET 10 against replacements for the Windows-only parts:

- `System.Drawing` on SkiaSharp and OpenGL, and `System.Windows.Forms` on SDL3 (`src/LiveSplit.Platform`)
- hotkeys from `/dev/input`, sound through SDL, video through libvlc

The components are unmodified. Splits, layouts and settings can be exchanged with Windows in both directions.

## Building and running

With Nix (2.27 or newer), from the root of the repository:

    nix run                      # or: nix build && ./result/bin/livesplit
    nix profile install          # adds it to the application menu

As a flake input, `packages.x86_64-linux.default` is the package. The input needs a `git+https://` or `git+ssh://` URL: `github:` URLs come
without the submodules.

Otherwise you need the .NET 10 SDK, SDL3, FreeType, fontconfig, libvlc and a Rust toolchain (`nix develop` has all of them):

    git submodule update --init
    linux/run.sh -s splits.lss -l layout.lsl

`livesplit --help` lists the options. Settings are in `~/.config/LiveSplit`.

## Tests

`linux/test.sh` drives the program without needing a display; the Nix build runs the same tests. A virtual machine with niri, in which keys are
pressed on a keyboard and files chosen in the file dialogs, is started by:

    nix build .#checks.x86_64-linux.desktop

## Hotkeys

Hotkeys work in every window system if you can read `/dev/input`: `sudo usermod -aG input $USER`, then log in again. Without that they are
global under X11 and otherwise only work while LiveSplit is focused. As on Windows, "Global Hotkeys" has to be switched on in the settings.

Alternatively bind keys in the compositor to commands, for example in niri:

    Mod+F1 { spawn "livesplit" "--command" "startorsplit"; }

## Wayland

Programs cannot place themselves or stay on top under Wayland; that is up to the compositor. For niri:

    window-rule {
        match app-id="org.livesplit.LiveSplit"
        open-floating true
    }

Drag the timer to move it and its edges to resize it. With `SDL_VIDEO_DRIVER=x11` it runs through XWayland, where position and "Always on Top"
are requested as on Windows.

## Auto splitting

Windows auto splitters do not work. Start the LiveSplit Server (right click, Control, Start TCP Server) and have the splitter send commands to
port 16834, connect to `ws://localhost:16834/livesplit`, or use `livesplit --command`. See the main README for the commands.

## Not available

- Racing (SpeedRunsLive, racetime.gg), auto splitters and the update check
- "Deactivate For Other Programs": keys always reach the focused program as well
- Components from other sources need to be rebuilt. A layout that uses one still loads; its settings are kept when saving.
  `LiveSplit.DetailedTimeSave.dll` is replaced by the Detailed Timer, which has the same settings.
