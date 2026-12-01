# Builds the plugin, installs it into Stream Deck (restarting the Stream Deck app),
# and registers the Claude Code hook for Claude sessions that run on Windows itself.
# Sessions that run inside WSL need hooks/install-hooks.sh as well.
#   powershell -ExecutionPolicy Bypass -File install.ps1 [-NoHooks] [-Uninstall]
param([switch]$NoHooks, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$name = 'com.claude-agents.deck.sdPlugin'
$plugins = Join-Path $env:APPDATA 'Elgato\StreamDeck\Plugins'
$target = Join-Path $plugins $name
$utf8 = New-Object System.Text.UTF8Encoding($false)

if (-not $Uninstall) {
    $prebuilt = Join-Path $root $name
    if (Test-Path (Join-Path $prebuilt 'ClaudeAgents.exe')) {
        $stage = $prebuilt          # running from the distributable package
    } else {
        $stage = & (Join-Path $root 'build.ps1') | Select-Object -Last 1
        Write-Host "Built $stage"
    }
}
if (-not (Test-Path $plugins)) { throw "Stream Deck plugin folder not found: $plugins" }

# Stream Deck only discovers plugins at startup and keeps the plugin exe locked while running.
$sd = Get-Process StreamDeck -ErrorAction SilentlyContinue | Select-Object -First 1
$sdExe = if ($sd -and $sd.Path) { $sd.Path } else { Join-Path $env:ProgramFiles 'Elgato\StreamDeck\StreamDeck.exe' }
Get-Process StreamDeck, ClaudeAgents -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 1500
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
if (-not $Uninstall) {
    Copy-Item $stage $target -Recurse
    New-Item -ItemType Directory -Force -Path (Join-Path $env:USERPROFILE '.claude-streamdeck\events') | Out-Null
    Write-Host "Installed plugin to $target"
}
if (Test-Path $sdExe) { Start-Process $sdExe; Write-Host 'Stream Deck restarted.' }

if (-not $NoHooks) {
    $claudeDir = Join-Path $env:USERPROFILE '.claude'
    $settingsPath = Join-Path $claudeDir 'settings.json'
    $hookPath = Join-Path $claudeDir 'streamdeck-hook.sh'
    $events = 'SessionStart', 'UserPromptSubmit', 'PostToolUse', 'PermissionRequest', 'Notification', 'Stop', 'SubagentStart', 'SubagentStop', 'SessionEnd'
    New-Item -ItemType Directory -Force -Path $claudeDir | Out-Null

    if ($Uninstall) { Remove-Item $hookPath -ErrorAction SilentlyContinue }
    else {
        $dir = (Join-Path $env:USERPROFILE '.claude-streamdeck\events') -replace '\\', '/'
        $sh = [IO.File]::ReadAllText((Join-Path $root 'hooks\streamdeck-hook.sh')).Replace("`r`n", "`n").Replace('__EVENTS_DIR__', $dir)
        [IO.File]::WriteAllText($hookPath, $sh, $utf8)
    }

    $s = New-Object psobject
    if (Test-Path $settingsPath) {
        Copy-Item $settingsPath "$settingsPath.bak-streamdeck" -Force
        $s = [IO.File]::ReadAllText($settingsPath) | ConvertFrom-Json
    }
    if (-not ($s.PSObject.Properties.Name -contains 'hooks')) { $s | Add-Member -NotePropertyName hooks -NotePropertyValue (New-Object psobject) }
    foreach ($p in @($s.hooks.PSObject.Properties)) {
        $keep = @($p.Value | Where-Object { $_ -and -not (@($_.hooks | ForEach-Object { $_.command }) -match 'streamdeck-hook') })
        if ($keep.Count) { $s.hooks | Add-Member -NotePropertyName $p.Name -NotePropertyValue $keep -Force }
        else { $s.hooks.PSObject.Properties.Remove($p.Name) }
    }
    if (-not $Uninstall) {
        foreach ($ev in $events) {
            $entry = [pscustomobject]@{ hooks = @([pscustomobject]@{ type = 'command'; command = 'bash ~/.claude/streamdeck-hook.sh'; timeout = 5 }) }
            $list = @()
            if ($s.hooks.PSObject.Properties.Name -contains $ev) { $list += @($s.hooks.$ev) }
            $list += $entry
            $s.hooks | Add-Member -NotePropertyName $ev -NotePropertyValue $list -Force
        }
    }
    if (-not @($s.hooks.PSObject.Properties).Count) { $s.PSObject.Properties.Remove('hooks') }
    [IO.File]::WriteAllText($settingsPath, ($s | ConvertTo-Json -Depth 32), $utf8)
    Write-Host "Windows-side Claude hooks updated in $settingsPath"

    # Claude sessions that run inside WSL read the settings of the WSL user instead.
    if (Get-Command wsl.exe -ErrorAction SilentlyContinue) {
        $tmp = Join-Path $env:TEMP 'claude-agents-hooks'
        if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $tmp | Out-Null
        foreach ($f in 'streamdeck-hook.sh', 'install-hooks.sh') {
            $text = [IO.File]::ReadAllText((Join-Path $root "hooks\$f")).Replace("`r`n", "`n")
            [IO.File]::WriteAllText((Join-Path $tmp $f), $text, $utf8)
        }
        $mode = if ($Uninstall) { '--uninstall' } else { 'install' }
        & wsl.exe --cd $tmp -e bash ./install-hooks.sh $mode
        if ($LASTEXITCODE -ne 0) { Write-Warning 'WSL hooks were not updated (no WSL distro, or python3 missing in it). Only needed if you run Claude inside WSL.' }
    }
}
Write-Host ''
Write-Host 'Done. Restart open Claude sessions, then add the "Claude Agent" action to your Stream Deck keys.'
