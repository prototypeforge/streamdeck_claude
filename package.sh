#!/usr/bin/env bash
# Builds dist/ClaudeAgents-StreamDeck-<version>.zip: a prebuilt package that installs on any
# Windows PC by unzipping and double-clicking Install.cmd (no compiler needed there).
set -euo pipefail
root=$(cd "$(dirname "$0")" && pwd)
name=com.claude-agents.deck.sdPlugin
pkg=ClaudeAgents-StreamDeck
# Version comes from the plugin manifest ("0.7.0.0" -> "0.7").
ver=$(python3 -c "import json,sys; v=json.load(open(sys.argv[1]))['Version'].split('.'); print('.'.join(v[:3] if v[2] != '0' else v[:2]))" "$root/plugin/$name/manifest.json")

stage_win=$(cd /mnt/c && powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(wslpath -w "$root/build.ps1")" | tr -d '\r' | tail -n 1)
stage=$(wslpath "$stage_win")
[ -f "$stage/ClaudeAgents.exe" ] || { echo "build failed" >&2; exit 1; }

out="$root/dist"
rm -rf "$out/$pkg" "$out/$pkg-$ver.zip"
mkdir -p "$out/$pkg/hooks"
cp -r "$stage" "$out/$pkg/$name"
cp "$root/install.ps1" "$out/$pkg/"
cp "$root/hooks/streamdeck-hook.sh" "$root/hooks/install-hooks.sh" "$out/$pkg/hooks/"
cp "$root/docs/states.png" "$out/$pkg/preview.png"
printf '@echo off\r\npowershell -NoProfile -ExecutionPolicy Bypass -File "%%~dp0install.ps1"\r\necho.\r\npause\r\n' > "$out/$pkg/Install.cmd"
printf '@echo off\r\npowershell -NoProfile -ExecutionPolicy Bypass -File "%%~dp0install.ps1" -Uninstall\r\necho.\r\npause\r\n' > "$out/$pkg/Uninstall.cmd"
sed -e "s/__VER__/$ver/" -e 's/$/\r/' > "$out/$pkg/README.txt" <<'EOF'
Claude Agents for Stream Deck __VER__
==================================

Shows your running Claude Code agents on Stream Deck keys. Press a key to jump
to the Claude desktop app or the terminal that agent runs in.
preview.png shows every key state.

Requirements: Windows 10/11, Stream Deck app 6.5 or newer, Claude Code
(in the Claude desktop app or a terminal).

Install
  1. Unzip this folder anywhere.
  2. Double-click Install.cmd.
     It installs the plugin, restarts the Stream Deck app and registers a small
     hook in your Claude settings (Windows, and WSL if you have it). Your
     previous settings are backed up as settings.json.bak-streamdeck.
  3. Restart any Claude sessions that are already open.
  4. In the Stream Deck app, find the "Claude Agents" category and drag
     "Claude Agent" onto as many keys as you want agents shown.

If Windows warns about an unknown publisher: the plugin is not code-signed.
Right-click the zip > Properties > Unblock before unzipping, or choose
"More info > Run anyway".

Uninstall: double-click Uninstall.cmd.
EOF
(cd "$out" && python3 -c "import shutil; shutil.make_archive('$pkg-$ver', 'zip', '.', '$pkg')")
rm -rf "$out/$pkg"
(cd "$out" && sha256sum "$pkg-$ver.zip")
