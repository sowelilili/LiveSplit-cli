# LiveSplit on a real Wayland desktop: a virtual machine running niri, with keys pressed on its keyboard and the file dialogs of the
# desktop portal. Not part of the build, as it needs KVM: nix build .#checks.x86_64-linux.desktop
{ testers, livesplit }:

testers.runNixOSTest {
  name = "livesplit-desktop";
  enableOCR = false;

  nodes.machine = { pkgs, lib, ... }: {
    virtualisation = {
      memorySize = 3072;
      cores = 4;
      qemu.options = [ "-vga none -device virtio-gpu-pci,xres=1280,yres=1024" ];
    };
    users.users.alice = { isNormalUser = true; uid = 1000; extraGroups = [ "input" ]; };
    hardware.graphics.enable = true;
    programs.niri.enable = true;
    services.greetd = {
      enable = true;
      settings.default_session = { user = "alice"; command = "${pkgs.weston}/bin/weston --socket=outer --shell=kiosk --idle-time=0"; };
    };
    # niri refuses to draw to a display without a GPU, but not to a window of another compositor.
    systemd.user.services.nested-niri = {
      bindsTo = [ "graphical-session.target" ];
      before = [ "graphical-session.target" ];
      wants = [ "graphical-session-pre.target" ];
      after = [ "graphical-session-pre.target" ];
      enableDefaultPath = false;
      environment = { WAYLAND_DISPLAY = "outer"; XDG_CURRENT_DESKTOP = "niri"; };
      serviceConfig.ExecStart = "${pkgs.niri}/bin/niri";   # with --session it would insist on the display
    };
    environment.systemPackages = [ livesplit pkgs.foot pkgs.wl-clipboard ];
    systemd.tmpfiles.rules = [
      "d /home/alice/.config 0755 alice users"
      "d /home/alice/.config/niri 0755 alice users"
      "L /home/alice/.config/niri/config.kdl - - - - ${pkgs.writeText "config.kdl" ''
        hotkey-overlay { skip-at-startup; }
        animations { off; }
        window-rule {
          match app-id="org.livesplit.LiveSplit"
          open-floating true
          default-floating-position x=40 y=40 relative-to="top-left"
        }
        binds {
          Mod+F1 { spawn "livesplit" "--command" "startorsplit"; }
        }
      ''}"
    ];
  };

  testScript = ''
    import json
    import time

    user = "XDG_RUNTIME_DIR=/run/user/1000 DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus "

    def run(command):
        """As alice, inside the session."""
        return machine.succeed(f"su - alice -c '{user} NIRI_SOCKET=$(ls /run/user/1000/niri.*.sock) WAYLAND_DISPLAY=wayland-1 {command}'")

    def start(command):
        machine.succeed(f"su - alice -c '{user} WAYLAND_DISPLAY=wayland-1 {command} > /tmp/livesplit.log 2>&1 &'")

    def windows():
        return json.loads(run("niri msg --json windows"))

    def wait_window(what, matches, present=True):
        for _ in range(60):
            if any(matches(w) for w in windows()) == present:
                return
            time.sleep(0.5)
        machine.screenshot("failed")
        print(machine.succeed("cat /tmp/livesplit.log"))
        raise Exception(f"{what}: windows are {windows()}")

    def phase(expected):
        for _ in range(20):
            now = run("livesplit --command getcurrenttimerphase").strip()
            if now == expected:
                return
            time.sleep(0.3)
        machine.screenshot("failed")
        raise Exception(f"the timer is {now}, not {expected}")

    def mouse(x, y, button=None):
        def send(events):
            assert machine.qmp_client
            machine.qmp_client.send("input-send-event", {"events": events})
        send([{"type": "abs", "data": {"axis": a, "value": int(v * 32767 / s)}} for a, v, s in (("x", x, 1280), ("y", y, 1024))])
        time.sleep(0.4)
        if button:
            for down in (True, False):
                send([{"type": "btn", "data": {"down": down, "button": button}}])
                time.sleep(0.15)
        time.sleep(0.4)

    is_timer = lambda w: w["app_id"] == "org.livesplit.LiveSplit" and w["title"] == "LiveSplit"

    machine.wait_for_unit("multi-user.target")
    machine.wait_for_file("/run/user/1000/outer")
    machine.succeed(f"su - alice -c 'export {user}; systemctl --user set-environment WAYLAND_DISPLAY=wayland-1 XDG_CURRENT_DESKTOP=niri XDG_SESSION_TYPE=wayland && systemctl --user start nested-niri'")
    machine.wait_until_succeeds("ls /run/user/1000/niri.*.sock", timeout=__import__("datetime").timedelta(seconds=90))
    run("cp ${./data}/example.lss ${./data}/example.lsl /home/alice/ && chmod u+w /home/alice/example.*")

    with subtest("settings are saved on exit"):
        start("livesplit")
        wait_window("the timer opens", is_timer)
        run("pkill -TERM -x dotnet")
        machine.wait_until_succeeds("test -s /home/alice/.config/LiveSplit/settings.cfg")
        wait_window("the timer closes", is_timer, False)
        machine.succeed("sed -i 's/<GlobalHotkeysEnabled>False/<GlobalHotkeysEnabled>True/' /home/alice/.config/LiveSplit/settings.cfg")
        machine.succeed("grep '<GlobalHotkeysEnabled>True' /home/alice/.config/LiveSplit/settings.cfg")

    with subtest("it opens as a window of niri"):
        start("livesplit -s example.lss -l example.lsl")
        wait_window("the timer opens", is_timer)
        time.sleep(2)
        machine.screenshot("timer")

    with subtest("hotkeys work while another window has the focus"):
        start("foot")
        wait_window("a terminal opens", lambda w: w["app_id"] == "foot" and w["is_focused"])
        phase("NotRunning")
        machine.send_key("kp_1")
        phase("Running")
        time.sleep(1)
        machine.screenshot("hotkey")
        run("pkill -x foot")
        wait_window("the terminal closes", lambda w: w["app_id"] == "foot", False)

    with subtest("a keybind of niri works too"):
        machine.send_key("alt-f1")   # Mod is Alt when niri is nested
        for _ in range(20):
            if run("livesplit --command getsplitindex").strip() == "1":
                break
            time.sleep(0.3)
        else:
            raise Exception("the keybind did not split")
        run("livesplit --command reset")
        phase("NotRunning")

    with subtest("save splits with the file dialog"):
        mouse(140, 300, "right")
        machine.screenshot("menu")
        mouse(200, 380, "left")   # Save Splits As...
        wait_window("the dialog opens", lambda w: w["title"] == "Save File" and w["is_focused"])
        time.sleep(2)
        machine.screenshot("save-dialog")
        machine.send_chars("saved\n")
        machine.wait_until_succeeds("grep '<GameName>Example Game' /home/alice/saved.lss")
        wait_window("the dialog closes", lambda w: w["title"] == "Save File", False)

    with subtest("open splits with the file dialog"):
        machine.succeed("sed 's/Example Game/Another Game/' /home/alice/saved.lss > /home/alice/other.lss; chown alice /home/alice/other.lss")
        mouse(140, 300, "right")
        mouse(200, 336)   # Open Splits
        time.sleep(1)
        machine.screenshot("submenu")
        mouse(340, 364, "left")   # From File..., below the recent splits
        wait_window("the dialog opens", lambda w: w["title"] == "Open File" and w["is_focused"])
        time.sleep(2)
        machine.screenshot("open-dialog")
        mouse(450, 180, "left")   # other.lss
        mouse(832, 561, "left")   # Select
        for _ in range(20):
            if run("livesplit --command getgamename").strip() == "Another Game":
                break
            time.sleep(0.5)
        else:
            machine.screenshot("failed")
            raise Exception("the splits were not opened")

    with subtest("the clipboard is shared with other programs"):
        mouse(140, 300, "right")
        mouse(200, 314, "left")   # Edit Splits...
        wait_window("the editor opens", lambda w: w["title"] == "Splits Editor")
        time.sleep(1)
        machine.screenshot("editor")
        machine.send_key("ctrl-a")
        machine.send_key("ctrl-c")
        time.sleep(0.5)
        copied = run("wl-paste -n")
        assert copied == "0.000", f"the clipboard has {copied!r}"
        run("wl-copy 12.5")
        machine.send_key("ctrl-v")
        machine.send_key("ctrl-a")
        machine.send_key("ctrl-c")
        time.sleep(0.5)
        copied = run("wl-paste -n")
        assert copied.startswith("12.5"), f"the clipboard has {copied!r}"
  '';
}
