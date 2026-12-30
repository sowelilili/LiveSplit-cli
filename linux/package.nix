{ lib, stdenv, buildDotnetModule, dotnetCorePackages, rustPlatform, autoPatchelfHook, makeWrapper
, sdl3, libGL, fontconfig, freetype, libvlc, zlib, icu, openssl, ffmpeg-headless, xdg-utils, libsecret
, wayland, libxkbcommon, libdecor, libx11, libxcursor, libxi, libxrandr, libxext, libxfixes, libxscrnsaver
, revision ? null }:

let
  version = "1.8.37";

  # Loaded at run time, so nothing records that they are needed.
  libraries = [
    sdl3 libGL fontconfig freetype libvlc icu openssl wayland libxkbcommon libdecor
    libx11 libxcursor libxi libxrandr libxext libxfixes libxscrnsaver
  ];

  # Reads splits files.
  livesplit-core = rustPlatform.buildRustPackage {
    pname = "livesplit-core-capi";
    inherit version;
    src = ../lib/livesplit-core;
    # livesplit-core does not have one in its repository.
    cargoLock.lockFile = ./native/Cargo.lock;
    postPatch = "ln -sf ${./native/Cargo.lock} Cargo.lock";
    buildPhase = ''
      runHook preBuild
      cargo rustc --release --offline -p livesplit-core-capi --crate-type cdylib --no-default-features --features parsing,image-shrinking
      runHook postBuild
    '';
    doCheck = false;
    installPhase = "install -D target/release/liblivesplit_core.so $out/lib/liblivesplit_core.so";
  };
in
buildDotnetModule {
  pname = "livesplit";
  inherit version;
  # Includes the submodules. In a checkout, get them first: git submodule update --init
  src = lib.fileset.toSource {
    root = ../.;
    fileset = lib.fileset.unions [
      ../src ../components ../res (lib.fileset.fileFilter (f: !(f.hasExt "nix" || f.hasExt "md")) ./.) ../lib/CustomFontDialog (../lib + "/WinForms Color Picker")
      (lib.fileset.fileFilter (f: !(f.hasExt "dll")) ../lib/SpeedrunComSharp)
    ];
  };

  projectFile = [ "linux/LiveSplit.Linux.slnx" ];
  nugetDeps = ./deps.json;   # updated by: $(nix build --no-link --print-out-paths .#default.fetch-deps) linux/deps.json
  dotnet-sdk = dotnetCorePackages.sdk_10_0;
  dotnet-runtime = dotnetCorePackages.runtime_10_0;
  executables = [ ];
  env.LIVESPLIT_REVISION = if revision == null then "" else revision;

  nativeBuildInputs = [ autoPatchelfHook makeWrapper ];
  buildInputs = [ stdenv.cc.cc.lib fontconfig freetype zlib ];
  runtimeDeps = libraries;

  preBuild = "cp -f ${livesplit-core}/lib/liblivesplit_core.so linux/native/";

  # Drives the whole program, drawing in software to a display that is not there.
  doCheck = true;
  checkPhase = ''
    runHook preCheck
    HOME=$TMPDIR LIVESPLIT_SOFTWARE=1 LIVESPLIT_TEST_SHOTS=$TMPDIR/screenshots \
      SDL_VIDEO_DRIVER=offscreen SDL_AUDIO_DRIVER=dummy LD_LIBRARY_PATH=${lib.makeLibraryPath (libraries ++ [ stdenv.cc.cc.lib zlib ])} \
      timeout 600 dotnet artifacts/linux/release/LiveSplit.Linux.Tests.dll .
    runHook postCheck
  '';

  # The components are plugins; publishing does not know about them.
  dontDotnetInstall = true;
  installPhase = ''
    runHook preInstall
    mkdir -p $out/lib/livesplit $out/bin $out/share/{applications,mime/packages,icons/hicolor/256x256/apps}
    cp -r artifacts/linux/release/. $out/lib/livesplit
    rm -f $out/lib/livesplit/{LiveSplit.Linux.Tests*,*.pdb,Components/*.pdb,libSDL3.so}
    makeWrapper ${dotnetCorePackages.runtime_10_0}/bin/dotnet $out/bin/livesplit \
      --add-flags $out/lib/livesplit/LiveSplit.dll \
      --prefix LD_LIBRARY_PATH : "$out/lib/livesplit:${lib.makeLibraryPath libraries}" \
      --suffix PATH : ${lib.makeBinPath [ ffmpeg-headless xdg-utils libsecret ]}
    cp linux/packaging/livesplit.desktop $out/share/applications/
    cp linux/packaging/livesplit-mime.xml $out/share/mime/packages/livesplit.xml
    cp res/Icon.png $out/share/icons/hicolor/256x256/apps/livesplit.png
    runHook postInstall
  '';

  passthru = { inherit livesplit-core; };

  meta = {
    description = "Timer program for speedrunners";
    homepage = "https://livesplit.org";
    license = lib.licenses.mit;
    mainProgram = "livesplit";
    platforms = [ "x86_64-linux" ];
  };
}
