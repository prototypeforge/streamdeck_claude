#!/usr/bin/env bash
# Registers the Stream Deck hook with Claude Code inside WSL (~/.claude/settings.json).
#   ./install-hooks.sh              install / update
#   ./install-hooks.sh --uninstall  remove
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
claude_dir="$HOME/.claude"
settings="$claude_dir/settings.json"
hook="$claude_dir/streamdeck-hook.sh"
mode=${1:-install}

if [ "$mode" != "--uninstall" ]; then
  winhome=$(cd /mnt/c && cmd.exe /c 'echo %USERPROFILE%' 2>/dev/null | tr -d '\r')
  [ -n "$winhome" ] || { echo "Could not find the Windows user profile (is WSL interop enabled?)" >&2; exit 1; }
  events="$(wslpath "$winhome")/.claude-streamdeck/events"
  mkdir -p "$events" "$claude_dir"
  sed "s|__EVENTS_DIR__|$events|" "$here/streamdeck-hook.sh" > "$hook"
  chmod +x "$hook"
  echo "Hook script: $hook"
  echo "Events dir:  $events"
else
  rm -f "$hook"
fi

python3 - "$settings" "$mode" <<'EOF'
import json, os, shutil, sys
path, mode = sys.argv[1], sys.argv[2]
EVENTS = ["SessionStart", "UserPromptSubmit", "PostToolUse", "PermissionRequest", "Notification",
          "Stop", "SubagentStart", "SubagentStop", "SessionEnd"]
CMD = "bash ~/.claude/streamdeck-hook.sh"
data = {}
if os.path.exists(path):
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    shutil.copy2(path, path + ".bak-streamdeck")
hooks = data.setdefault("hooks", {})
def ours(group):
    return any("streamdeck-hook" in h.get("command", "") for h in group.get("hooks", []))
for ev in list(hooks.keys()):
    hooks[ev] = [g for g in hooks[ev] if not ours(g)]
    if not hooks[ev]:
        del hooks[ev]
if mode != "--uninstall":
    for ev in EVENTS:
        hooks.setdefault(ev, []).append({"hooks": [{"type": "command", "command": CMD, "timeout": 5}]})
if not hooks:
    del data["hooks"]
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, indent=2, ensure_ascii=False)
    f.write("\n")
print(("Removed hooks from " if mode == "--uninstall" else "Registered hooks in ") + path)
EOF
echo "Restart running Claude sessions (or start new ones) for the hooks to take effect."
