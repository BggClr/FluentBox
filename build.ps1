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

# File paths stored in a PLGX (KeePass format: header, then type/length/value fields)
function Get-PlgxPaths([string]$path) {
	$b = [IO.File]::ReadAllBytes($path)
	$p = 12
	while ($p -le $b.Length - 6) {
		$t = [BitConverter]::ToUInt16($b, $p); $l = [BitConverter]::ToInt32($b, $p + 2); $p += 6
		if (($l -lt 0) -or ($p + $l -gt $b.Length)) { break }
		$q = $p
		while (($l -gt 6) -and ($q -le $p + $l - 6)) {
			$t2 = [BitConverter]::ToUInt16($b, $q); $l2 = [BitConverter]::ToInt32($b, $q + 2)
			if (($l2 -lt 0) -or ($q + 6 + $l2 -gt $p + $l)) { break }
			if ($t2 -eq 1) { [Text.Encoding]::UTF8.GetString($b, $q + 6, $l2) }
			$q += 6 + $l2
		}
		$p += $l
	}
}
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
	# Work folder inside the project, with the long form of its path: KeePass stores
	# each file path relative to the .csproj folder, and a short 8.3 path (such as
	# %TEMP% = C:\Users\RUNNER~1\... on GitHub runners) next to long file paths
	# would produce "../../.." entries that KeePass refuses to load.
	$work = Join-Path $root "obj\plgx"
	New-Item -ItemType Directory -Force $work | Out-Null
	$work = (Get-Item -LiteralPath $work).FullName
	Get-ChildItem -LiteralPath $work -Force | Remove-Item -Recurse -Force
	$tmp = Join-Path $work "FluentBox"
	New-Item -ItemType Directory -Force $tmp | Out-Null
	Copy-Item -Recurse "$src\*" $tmp
	Remove-Item -Recurse -Force (Join-Path $tmp "bin"), (Join-Path $tmp "obj") -ErrorAction SilentlyContinue
	Start-Process -Wait -FilePath $kp -ArgumentList "--plgx-create", "`"$tmp`""
	$plgxFile = Join-Path $work "FluentBox.plgx"
	if (Test-Path $plgxFile) {
		# Every stored path has to be a plain relative path, or KeePass refuses the package
		$bad = @(Get-PlgxPaths $plgxFile | Where-Object { ($_ -match '(^|[\\/])\.\.([\\/]|$)') -or ($_ -match '^[\\/]') -or ($_ -match '^[A-Za-z]:') })
		if ($bad.Count -gt 0) { throw "PLGX contains invalid paths: $($bad -join ', ')" }
		Move-Item -Force $plgxFile (Join-Path $dist "FluentBox.plgx"); Write-Host "Built dist\FluentBox.plgx"
	}
	else { Write-Warning "PLGX was not created" }
}

if ($Install) {
	$plugins = Join-Path $KeePassDir "Plugins"
	Copy-Item -Force (Join-Path $dist "FluentBox.dll") $plugins
	Write-Host "Installed to $plugins (restart KeePass)"
}
