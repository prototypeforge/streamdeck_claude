# Compiles the plugin with the C# compiler that ships with Windows (.NET Framework 4.x)
# and stages a complete .sdPlugin folder. Prints the staged folder path.
param([string]$OutDir = (Join-Path $env:TEMP 'claude-agents-build'))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$name = 'com.claude-agents.deck.sdPlugin'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4) not found.' }

$stage = Join-Path $OutDir $name
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage -Force | Out-Null

# Compile from a local copy: csc is unreliable with \\wsl.localhost paths.
$srcTmp = Join-Path $OutDir 'src'
if (Test-Path $srcTmp) { Remove-Item $srcTmp -Recurse -Force }
Copy-Item (Join-Path $root 'src') $srcTmp -Recurse
Copy-Item (Join-Path $root "plugin\$name\manifest.json") $stage

$exe = Join-Path $stage 'ClaudeAgents.exe'
$sources = Get-ChildItem $srcTmp -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /target:winexe /optimize+ /warn:3 "/out:$exe" /r:System.Web.Extensions.dll /r:System.Drawing.dll $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }

Start-Process -FilePath $exe -ArgumentList '--assets', "`"$(Join-Path $stage 'imgs')`"" -Wait
if (-not (Test-Path (Join-Path $stage 'imgs\key.png'))) { throw 'Icon generation failed.' }
Write-Output $stage
