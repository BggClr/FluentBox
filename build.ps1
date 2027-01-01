<#
  Builds the FluentBox plugin.

    .\build.ps1 -KeePassDir "C:\Program Files\KeePass Password Safe 2"

  Output in .\dist:
    FluentBox.dll   – compiled plugin (copy to KeePass\Plugins)
    FluentBox.plgx  – PLGX package (only with -Plgx; KeePass compiles it at startup)
#>
param(
	[string]$KeePassDir = "",
	[switch]$Plgx,
	[switch]$Install
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root "FluentBox"
$dist = Join-Path $root "dist"

if ($KeePassDir -eq "") {
	foreach ($c in @("$env:ProgramFiles\KeePass Password Safe 2", "${env:ProgramFiles(x86)}\KeePass Password Safe 2", (Join-Path $root "KeePass"))) {
		if (Test-Path (Join-Path $c "KeePass.exe")) { $KeePassDir = $c; break }
	}
}
$kp = Join-Path $KeePassDir "KeePass.exe"
if (-not (Test-Path $kp)) { throw "KeePass.exe not found. Pass -KeePassDir." }

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }

New-Item -ItemType Directory -Force $dist | Out-Null
$files = Get-ChildItem $src -Recurse -Filter *.cs | ForEach-Object { $_.FullName }

& $csc /nologo /target:library /optimize+ /langversion:5 /codepage:65001 `
	"/out:$(Join-Path $dist 'FluentBox.dll')" `
	"/reference:$kp" /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
	$files
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
Write-Host "Built dist\FluentBox.dll"

if ($Plgx) {
	# KeePass builds a PLGX from the source folder (the .csproj lists the files)
	# The folder name becomes the PLGX file name
	$work = Join-Path $env:TEMP "FluentBox-build"
	if (Test-Path $work) { Remove-Item -Recurse -Force $work }
	$tmp = Join-Path $work "FluentBox"
	New-Item -ItemType Directory -Force $tmp | Out-Null
	Copy-Item -Recurse "$src\*" $tmp
	Remove-Item -Recurse -Force (Join-Path $tmp "bin"), (Join-Path $tmp "obj") -ErrorAction SilentlyContinue
	Start-Process -Wait -FilePath $kp -ArgumentList "--plgx-create", "`"$tmp`""
	$plgxFile = Join-Path $work "FluentBox.plgx"
	if (Test-Path $plgxFile) { Move-Item -Force $plgxFile (Join-Path $dist "FluentBox.plgx"); Write-Host "Built dist\FluentBox.plgx" }
	else { Write-Warning "PLGX was not created" }
}

if ($Install) {
	$plugins = Join-Path $KeePassDir "Plugins"
	Copy-Item -Force (Join-Path $dist "FluentBox.dll") $plugins
	Write-Host "Installed to $plugins (restart KeePass)"
}
