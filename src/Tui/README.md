# LiveSplit in the terminal

![The timer with insights](docs/timer.png)

The same LiveSplit, running in a terminal on Linux. It is meant to work on macOS too, but has not been tried there yet. It uses the backend and the components of the Windows version, so splits (`.lss`), layouts (`.lsl`) and settings are interchangeable.

```sh
./livesplit-tui                       # opens the splits and layout used last
./livesplit-tui run.lss layout.lsl
src/Tui/build-native.sh               # optional, see below
```

The [.NET 10 SDK](https://dotnet.microsoft.com/download) is needed. With Nix, it is fetched when it's missing. The script builds the program whenever something has changed.

`build-native.sh` needs Rust and builds two libraries. Without them, only `.lss` files can be opened (not the formats of other timers), and there are no auto splitters.

## Keys

Press `M` or right click for a menu with everything, and `?` for all keys. The most important ones: `Space` starts and splits, `U` undoes, `S` skips, `P` pauses, `R` resets, `E` edits the splits, `L` edits the layout, `I` shows insights, and `,` opens the settings.

The hotkeys from the settings work as well. To use them while the game has the focus, turn on **Global Hotkeys**. They are read from `/dev/input`, which works on X11 and Wayland, but your user has to be allowed to do that: `sudo usermod -aG input $USER`, then log in again. Note that this lets every program you run read the keyboard.

## The native theme

`N`, the menu, or `--theme native` switches from the look of your layout to one that is made for terminals. The layout still decides which components there are, and in which order they appear. In wide terminals, the splits get a column of their own.

Small components say more than on Windows: how the last segment compares to what was possible, where time can still be
saved, how close your best is to the sum of best, or which days you played. In tall terminals, free space goes to larger
rows and to how the current segment went in earlier runs. A horizontal layout becomes a strip in low terminals (up to 21
rows), with the splits side by side and the timer on the right. Colors you have changed in the layout are kept,
everything else follows the palette. `Ctrl+K` finds every command by its name, and with the Manual Game Time component
you type the times right into the layout.

The colors come from your desktop's palette (`$TESSERA_PALETTE`, or what DankMaterialShell and dux write) and follow it while LiveSplit runs. The choice is kept in `terminal.json` next to the settings.

It is drawn by Tessera, which has to be built and lie in `../Projects/tessera` next to this repository, or wherever `dotnet build -p:TesseraPath=…` says. Without it, LiveSplit builds and works as before, just without this theme.

## What's different

| | |
|---|---|
| Script (ASL) and .NET auto splitters | Not supported. WebAssembly ones are, and they are offered for games that have both. |
| Races | Not supported. |
| Components of other people | They are Windows programs. They are kept in the layout, but not shown. |
| Fonts, shadows, window options | Up to the terminal. They are kept in the layout. |
| Video component | Opens a synchronized [mpv](https://mpv.io) window. |
| Sound component | Plays through mpv, ffplay, PipeWire, PulseAudio or `afplay`. |
| Global hotkeys and gamepads | Linux only. Other programs still see the keys. |
| Tokens for sharing | Stored in `~/.config/LiveSplit/credentials.json`, readable only by you, but not encrypted. |

A terminal with true color and the [kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/) (kitty, Ghostty, foot, WezTerm, Alacritty) works best. In others, `1` and `Numpad 1` are the same key.

If the terminal is closed during a run, unsaved splits are written to `~/.config/LiveSplit/Recovered ….lss`.

## How it works

![Settings of a component](docs/settings.png)

Nothing of the original source is copied or changed. The projects in this folder link it in and compile it for .NET 10:

- **LiveSplit.Compat** has the parts of Windows Forms and GDI+ that the backend refers to, without any windows. Message boxes and file dialogs are forwarded to the frontend, and controls keep their values, bindings and events.
- **LiveSplit.Core** is `src/LiveSplit.Core`. The few files that call Windows directly have replacements in `Platform/`.
- **Components** are the submodules in `components/`, one project each.
- **LiveSplit.Tui/Native** is the native theme, with one renderer per component (`NativeBlock.cs`). They read what the original components have worked out, and Tessera's cells are copied to the canvas that everything else is drawn to.
- **LiveSplit.Tui** is the frontend. It lets the components update and draw onto a surface that measures text in cells, then shows what their labels contain (`Rendering/LayoutView.cs`). The graph is drawn with the original code onto braille dots. Settings pages are generated from the original forms (`Ui/ControlForm.cs`), so new settings show up on their own.

## Tests

```sh
dotnet test test/LiveSplit.Tui.Tests
```

This includes the tests of the backend from `test/LiveSplit.Tests`. Set `LIVESPLIT_PICTURES` to a folder to get a picture of every screen.
