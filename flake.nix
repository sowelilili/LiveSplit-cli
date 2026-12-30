{
  description = "LiveSplit for Linux, a timer program for speedrunners";

  inputs = {
    nixpkgs.url = "nixpkgs";
    # The components and livesplit-core are submodules. Needs Nix 2.27.
    self.submodules = true;
  };

  outputs =
    { self, nixpkgs }:
    let
      system = "x86_64-linux";
      pkgs = nixpkgs.legacyPackages.${system};
    in
    {
      packages.${system}.default = pkgs.callPackage ./linux/package.nix {
        revision = self.rev or self.dirtyRev or null;
      };

      devShells.${system}.default = import ./linux/shell.nix { inherit pkgs; };

      # Presses real keys and uses the file dialogs in a virtual machine with niri: nix build .#checks.x86_64-linux.desktop
      checks.${system}.desktop = pkgs.callPackage ./linux/tests/desktop.nix {
        livesplit = self.packages.${system}.default;
      };
    };
}
