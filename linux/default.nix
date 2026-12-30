# nix-build linux            builds ./result/bin/livesplit
# nix-env -f linux -i        installs it for the current user
# In a NixOS configuration:  environment.systemPackages = [ (pkgs.callPackage /path/to/LiveSplit/linux/package.nix { }) ];
{ pkgs ? import <nixpkgs> { } }: pkgs.callPackage ./package.nix { }
