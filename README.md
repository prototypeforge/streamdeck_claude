<div align="center">

<img src="docs/logo.svg" width="120" alt="Claude Agents for Stream Deck logo">

# Claude Agents for Stream Deck

**See what your Claude Code agents are doing, without looking at the window.**

[![Release](https://img.shields.io/github/v/release/prototypeforge/streamdeck_claude?color=D97757)](https://github.com/prototypeforge/streamdeck_claude/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-3DDC84.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
![Stream Deck 6.5+](https://img.shields.io/badge/Stream%20Deck-6.5%2B-1F1F1F)

[Install](#install) · [Usage](#usage) · [How it works](#how-it-works) · [Troubleshooting](#troubleshooting) · [Development](#development)

<br>

<img src="docs/demo-xl.gif" width="820" alt="Animation: Claude agents starting, working, waiting and finishing on a Stream Deck XL">

</div>

<br>

Every running Claude Code agent gets its own Stream Deck key. The key spins while the agent works,
turns amber when it needs you, and lights up green when it is finished. Press it to jump straight
to that agent.

Works with Claude Code in the **Claude desktop app** and in a **terminal**, for sessions on
**Windows** and in **WSL**.

## Features

- 🎛️ **One key per agent** – put the action on as many keys as you like. They fill up as agents
  start and free up as they finish.
- 🚦 **Live state at a glance** – working, waiting for permission, finished.
- 🧩 **Subagents included** – each gets its own key with its type, last tool and running time.
- 🏷️ **Readable labels** – short keywords from the session title, never a cut-off sentence.
- 🎯 **Press to focus** – jumps to the Claude desktop app, or to the terminal a console session runs in.
- 🪶 **Tiny and private** – one small native exe, no runtime to install, no network connections.

### Key states

<img src="docs/keys.png" width="820" alt="Stream Deck keys: idle, working session, working subagent, waiting, finished, overflow">

| Key | Meaning |
| --- | --- |
| Claude logo | No agent is active. Spare keys show a dimmed logo. |
| Spinning logo, comet around the border | The agent is working. |
| Amber, blinking, `!` badge | The agent is waiting for a permission answer. |
| Green with a check mark | The agent has finished. Stays green until you press it or send a new prompt. |
| `+N more` | There are more agents than keys. |

### On a smaller deck

The same session on a 15-key Stream Deck with five keys reserved. When there are more agents than
keys, the last key counts the rest.

<img src="docs/demo-mk2.gif" width="560" alt="Animation: the same agents on a 15-key Stream Deck, with an overflow key">

<details>
<summary>Every state, frame by frame</summary>
<br>
<img src="docs/states.png" width="620" alt="All key states over time">
</details>

## Requirements

- Windows 10 or 11
- [Stream Deck](https://www.elgato.com/downloads) app 6.5 or newer
- [Claude Code](https://claude.com/claude-code), in the Claude desktop app and/or a terminal
- For Claude sessions inside WSL: `python3` in the distro (used only by the installer)

## Install

### Prebuilt package (recommended)

1. Download the latest `ClaudeAgents-StreamDeck-<version>.zip` from
   [Releases](https://github.com/prototypeforge/streamdeck_claude/releases/latest).
2. Right-click the zip → **Properties** → tick **Unblock**. Then unzip it into a
   normal folder where you keep applications — **not `Downloads` or a temporary
   location** — and run the installer from there.
   The plugin is not code-signed, so Windows would otherwise warn about it. Some
   antivirus/EDR tools (e.g. Palo Alto **Cortex XDR**) also apply stricter heuristics
   to executables launched from `Downloads`/`%TEMP%` and may flag the freshly built
   `ClaudeAgents.exe`; running from a stable app folder avoids that.
3. Double-click **`Install.cmd`**.
4. Restart any Claude sessions that are already open.
5. In the Stream Deck app, open the **Claude Agents** category and drag **Claude Agent** onto as
   many keys as you want agents shown.

### From source

There is nothing to install first: the plugin is compiled with the C# compiler that ships with Windows.

```powershell
git clone https://github.com/prototypeforge/streamdeck_claude.git
cd streamdeck_claude
powershell -ExecutionPolicy Bypass -File install.ps1
```

From a clone inside WSL, run the same installer through Windows:

```bash
powershell.exe -ExecutionPolicy Bypass -File "$(wslpath -w install.ps1)"
```

Then continue with steps 4 and 5 above.

### What the installer changes

| Where | What |
| --- | --- |
| `%APPDATA%\Elgato\StreamDeck\Plugins` | Copies the plugin there and **restarts the Stream Deck app**. |
| `~/.claude/settings.json` (Windows, and the default WSL distro) | Adds a hook entry per event. Existing settings are kept; a backup is saved as `settings.json.bak-streamdeck`. |
| `~/.claude/streamdeck-hook.sh` | The hook script itself. |
| `%USERPROFILE%\.claude-streamdeck` | Event drop folder, log and state file. |

Pass `-NoHooks` to install only the plugin.

### Uninstall

Double-click `Uninstall.cmd` from the package, or run `install.ps1 -Uninstall`. Both remove the
plugin and the hooks. Delete `%USERPROFILE%\.claude-streamdeck` to remove the log and state file.

## Usage

**How many keys?** As many agents as you want to see at once; a row of four is a good start.
Keys are filled in reading order, left to right and top to bottom.

**Which agents get a key?** Sessions that are working, waiting, or finished and not yet seen, each
followed by its running subagents. Sessions that are open but idle take no key.

**Clearing a green key.** Press it, or send that session a new prompt. An unseen green key expires
by itself after 4 hours. A finished subagent stays green for 6 seconds, then frees its key.

**Labels.** A session is labelled with the keywords of its title (`Fix login bug` / `auth module`).
Until it has a title, a desktop session says `Claude` and a terminal session shows its folder name.
A working subagent shows its type, last tool and running time (`Explore` / `Read 0:42`).

**Terminal sessions.** The plugin remembers the window you typed your prompt in, and focuses that
window when you press the key. It cannot switch tabs inside a terminal.

## How it works

```mermaid
flowchart LR
    A["Claude Code<br>(desktop app or terminal)"] -- "hook on each event" --> B["streamdeck-hook.sh"]
    B -- "one small JSON file" --> C[("~/.claude-streamdeck/events")]
    C -- "polled 4× per second" --> D["ClaudeAgents.exe"]
    D -- "key images over WebSocket" --> E["Stream Deck"]
    E -- "key press" --> D
    D -- "focus window" --> A
```

| Part | Role |
| --- | --- |
| [`hooks/streamdeck-hook.sh`](hooks/streamdeck-hook.sh) | Runs on `SessionStart`, `UserPromptSubmit`, `PostToolUse`, `PermissionRequest`, `Notification`, `Stop`, `SubagentStart`, `SubagentStop` and `SessionEnd`. |
| [`src/Plugin.cs`](src/Plugin.cs) | Turns events into agent state and assigns agents to keys. |
| [`src/Render.cs`](src/Render.cs) | Draws the 144×144 key images, about 12 frames a second while animating. |
| [`src/Focus.cs`](src/Focus.cs) | Finds and focuses the Claude app or the terminal window. |

### Privacy

The hook records only the event name, session id, working folder, session title, tool name,
subagent type and, for notifications, the notification text. It never records prompts, tool input
or tool output. Everything stays in local files on your PC; nothing is sent over the network.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| The **Claude Agents** category is missing | Restart the Stream Deck app. Look for errors in `%APPDATA%\Elgato\StreamDeck\logs\StreamDeck.log`. |
| Keys never leave the logo | Claude reads hooks when a session starts, so restart the session. Check that `~/.claude/settings.json` contains `streamdeck-hook`. On Windows the hook needs `bash` (Git for Windows). |
| WSL sessions are not shown | Run `bash hooks/install-hooks.sh` inside the distro. The installer only covers the default distro. |
| A key stays on "working" | The session ended without telling the plugin, for example it was killed. It clears after 60 minutes without activity. |
| Pressing a key does not bring the window forward | Windows sometimes blocks focus changes and flashes the taskbar button instead. Press again. |
| Antivirus/EDR blocks `ClaudeAgents.exe` ("suspicious executable") | The exe is unsigned and compiled on your PC, so heuristics are touchy about temporary locations. Unzip and run the installer from a permanent app folder, not `Downloads`/`%TEMP%`. If it still fires, have IT allow it by its SHA-256. |


The plugin writes a log to `%USERPROFILE%\.claude-streamdeck\plugin.log`.

## Development

| Command | Result |
| --- | --- |
| `powershell -ExecutionPolicy Bypass -File build.ps1` | Compiles to `%TEMP%\claude-agents-build` and prints the folder. |
| `ClaudeAgents.exe --preview out.png` | Renders the sheet of all key states, no device needed. |
| `ClaudeAgents.exe --strip out.png` | Renders the row of keys at the top of this page. |
| `ClaudeAgents.exe --demo frames 8 4 8` | Renders frames of a simulated deck (columns, rows, keys used) playing a scripted scenario. |
| `python3 tools/make_gif.py frames docs/demo-xl.gif 900` | Turns those frames into an animation like the ones on this page (needs Pillow). |
| `./package.sh` (WSL) | Builds `dist/ClaudeAgents-StreamDeck-<version>.zip`; the version comes from `manifest.json`. |
| `python3 tools/gen_logo.py icon.svg > src/Logo.cs` | Regenerates the key logo outline from an SVG. |

The code targets .NET Framework 4.x and C# 5 on purpose, so the compiler built into every Windows
installation can build it. Timeouts are constants at the top of `Program` in `src/Plugin.cs`.

```
├── src/              plugin source (C#)
├── hooks/            Claude Code hook and its WSL installer
├── plugin/           Stream Deck manifest
├── tools/            logo generator
├── docs/             images used on this page
├── build.ps1         compile
├── install.ps1       build, install, register hooks
└── package.sh        build the release zip
```

### Contributing

Issues and pull requests are welcome. Please describe what you changed and how you tested it, and
include a `--preview` render if you touched the key drawing.

## Limitations

- Windows only.
- A key press focuses a window, not a specific session, terminal tab or subagent inside it.
- The amber "waiting" state depends on Claude Code reporting permission prompts through its hooks.
- Labels come from the session title Claude generates, so they are only as descriptive as that title.

## Disclaimer

This is an unofficial community project. It is not affiliated with, endorsed by or supported by
Anthropic or Elgato. "Claude" and the Claude logo are trademarks of Anthropic; "Stream Deck" is a
trademark of Corsair. The Claude logo appears on the keys only to identify the product they refer to.

## License

[MIT](LICENSE) © Bartosz Sroka
