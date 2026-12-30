# Development shell for the Linux port:  nix-shell linux/shell.nix
{ pkgs ? import <nixpkgs> { } }:
let
  runtimeLibs = with pkgs; [
    sdl3 libGL fontconfig freetype libvlc zlib icu openssl stdenv.cc.cc.lib
    wayland libxkbcommon libdecor
    libx11 libxcursor libxi libxrandr libxext libxfixes libxscrnsaver
  ];
in
pkgs.mkShell {
  packages = with pkgs; [
    dotnet-sdk_10 cargo rustc
    # used by the tests and the photo comparison
    (python3.withPackages (p: [ p.numpy p.pillow p.fonttools p.scipy ]))
    xvfb-run xdotool imagemagick ffmpeg
  ];
  LD_LIBRARY_PATH = pkgs.lib.makeLibraryPath runtimeLibs;
  DOTNET_ROOT = "${pkgs.dotnet-sdk_10}/share/dotnet";
  DOTNET_CLI_TELEMETRY_OPTOUT = "1";
  DOTNET_NOLOGO = "1";
}
