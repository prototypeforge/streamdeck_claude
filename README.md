# Claude Agents for Stream Deck

See what your Claude agents are doing without looking at the window. This Stream Deck plugin for
Windows puts every running Claude Code agent on its own key: it spins while the agent works, turns
amber when it needs you, and lights up green when it is finished. Press a key to jump to that agent.

Works with Claude Code in the **Claude desktop app** and in a **terminal**, on Windows and in WSL.

![All key states](preview.png)

*Each row is one key state over time: idle logo, unused slot, working session, working subagents,
waiting for permission, finished, and the overflow key.*

## Features

- **One key per agent.** Put the action on as many keys as you like; they fill up left to right as
  agents start, and free up as they finish.
- **Live state.**
  | Key | Meaning |
  | --- | --- |
  | Claude logo | No agent is active. Unused keys show a dimmed logo. |
  | Spinning logo, comet around the border | The agent is working. |
  | Amber, blinking, `!` badge | The agent is waiting for a permission answer. |
  | Green with a check mark | The agent has finished. Stays green until you press it or send a new prompt. |
  | `+N more` | More agents than keys. |
- **Subagents get their own key**, showing the agent type, the last tool it used and its running
  time (`Explore` / `Read 0:42`). A finished subagent stays green for 6 seconds, then frees its key.
- **Short, readable labels.** A session is labelled with the keywords of its title
  (`Fix login bug` / `auth module`), never a cut-off sentence. Until a session has a title it just says `Claude`.
- **Press to focus.** A desktop-app session brings up the Claude app (restoring or launching it if
  needed); a terminal session brings up its terminal window.
- **No runtime, no network.** A single small native exe; agent state travels through local files.

## Requirements

- Windows 10 or 11
- [Stream Deck](https://www.elgato.com/downloads) app 6.5 or newer
- [Claude Code](https://claude.com/claude-code), in the Claude desktop app and/or a terminal
- For Claude sessions inside WSL: `python3` in the distro (only used by the installer)

## Install

### Option 1: prebuilt package

1. Download the latest `ClaudeAgents-StreamDeck-<version>.zip` from the [Releases](../../releases) page.
2. Right-click the zip, choose **Properties**, tick **Unblock**, then unzip it anywhere.
   (The plugin is not code-signed, so Windows would otherwise warn about it.)
3. Double-click **`Install.cmd`**.
4. Restart any Claude sessions that are already open.
5. In the Stream Deck app, open the **Claude Agents** category and drag **Claude Agent** onto as
   many keys as you want agents shown.

### Option 2: from source

Nothing to download besides this repository: the plugin is compiled with the C# compiler that ships
with Windows.

From PowerShell on Windows:

```powershell
git clone https://github.com/prototypeforge/streamdeck_claude.git
cd streamdeck_claude
powershell -ExecutionPolicy Bypass -File install.ps1
```

Or from a clone inside WSL:

```bash
powershell.exe -ExecutionPolicy Bypass -File "$(wslpath -w install.ps1)"
```

Then follow steps 4 and 5 above.

### What the installer does

- Copies the plugin to `%APPDATA%\Elgato\StreamDeck\Plugins` and **restarts the Stream Deck app**.
- Adds a hook to your Claude Code settings (`~/.claude/settings.json`) on Windows and, if WSL is
  installed, in the default WSL distro. Your existing settings are kept, and a backup is written to
  `settings.json.bak-streamdeck` first.
- Creates `%USERPROFILE%\.claude-streamdeck`, where the hook leaves events for the plugin.

Use `install.ps1 -NoHooks` to install only the plugin.

### Uninstall

Double-click `Uninstall.cmd` from the package, or run `install.ps1 -Uninstall`. This removes the
plugin and the hooks. Delete `%USERPROFILE%\.claude-streamdeck` to remove the log and state file.

## Using it

- **How many keys?** As many as the agents you want to see at once. A row of four is a good start.
  Keys are filled in reading order (left to right, top to bottom).
- **Which agents get a key?** Sessions that are working, waiting or finished-and-unseen, each
  followed by its running subagents. Sessions that are open but idle take no key.
- **Clearing green.** Press the green key, or send the session a new prompt. An unseen green key
  expires on its own after 4 hours.
- **Terminal sessions.** The plugin remembers the window you typed your prompt in and focuses that
  window when you press the key. It cannot switch tabs inside a terminal. Sessions without a title
  are labelled with their folder name.

## How it works

```
Claude Code hook  ──►  %USERPROFILE%\.claude-streamdeck\events\*.json  ──►  ClaudeAgents.exe  ──►  Stream Deck
   (bash)                 one tiny file per event                            polls, draws keys      (WebSocket)
```

- [`hooks/streamdeck-hook.sh`](hooks/streamdeck-hook.sh) is registered for the Claude Code events
  `SessionStart`, `UserPromptSubmit`, `PostToolUse`, `PermissionRequest`, `Notification`, `Stop`,
  `SubagentStart`, `SubagentStop` and `SessionEnd`. It writes the event name, session id, folder,
  session title, tool name, subagent type and (for notifications) the notification text to a small
  file. It never writes prompts, tool input or tool output, and it opens no network connection.
- [`src/Plugin.cs`](src/Plugin.cs) turns those events into agent state and assigns agents to keys.
- [`src/Render.cs`](src/Render.cs) draws the 144×144 key images, about 12 frames a second while animating.
- [`src/Focus.cs`](src/Focus.cs) finds and focuses the Claude app or the terminal window.

## Troubleshooting

| Problem | Check |
| --- | --- |
| The **Claude Agents** category is missing | Restart the Stream Deck app. Look for errors in `%APPDATA%\Elgato\StreamDeck\logs\StreamDeck.log`. |
| Keys never leave the logo | Claude reads hooks when a session starts: restart the session. Confirm `~/.claude/settings.json` contains `streamdeck-hook`. On Windows the hook needs `bash` (Git for Windows). |
| WSL sessions are not shown | Run `bash hooks/install-hooks.sh` inside the distro. The installer only covers the default distro. |
| A key stays on "working" | The session ended without telling the plugin (for example it was killed). It clears after 60 minutes without activity. |
| Pressing a key does not bring the window forward | Windows sometimes blocks focus changes; the taskbar button flashes instead. Press again. |

The plugin logs to `%USERPROFILE%\.claude-streamdeck\plugin.log`.

## Development

| Command | What it does |
| --- | --- |
| `powershell -ExecutionPolicy Bypass -File build.ps1` | Compiles to `%TEMP%\claude-agents-build` and prints the folder. |
| `ClaudeAgents.exe --preview out.png` | Renders the sheet of all key states shown above, no device needed. |
| `./package.sh` (WSL) | Builds `dist/ClaudeAgents-StreamDeck-<version>.zip` for a release; the version comes from `manifest.json`. |
| `python3 tools/gen_logo.py icon.svg > src/Logo.cs` | Regenerates the logo outline from an SVG. |

The code targets .NET Framework 4.x and C# 5, so that the compiler built into every Windows
installation can build it. Timeouts are constants at the top of `Program` in `src/Plugin.cs`.

## Limitations

- Windows only.
- The amber "waiting" state depends on Claude Code reporting permission prompts through its hooks.
- A key press focuses a window, not a specific session, tab or subagent inside it.
- Labels come from the session title Claude generates, so they are only as descriptive as that title.

## Disclaimer

This is an unofficial, community project. It is not affiliated with, endorsed by or supported by
Anthropic or Elgato. "Claude" and the Claude logo are trademarks of Anthropic; "Stream Deck" is a
trademark of Corsair. The logo is used here only to identify the product the keys refer to.

## License

[MIT](LICENSE)
