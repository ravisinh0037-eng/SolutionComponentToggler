# Pack-Release.ps1
# Builds a share-ready zip of the Solution Component Toggler tool from the Release build.
#
# Run (from PowerShell):
#   powershell -ExecutionPolicy Bypass -File .\Pack-Release.ps1
# Optional:
#   -Version 1.0.1
#   -XrmToolBoxFolder "C:\XrmToolBox"   (skips DLLs that your XrmToolBox already has, so the zip is smaller)

param(
    [string]$ProjectFolder = "D:\SolutionComponentToggler\SolutionComponentToggler\SolutionComponentToggler",
    [string]$Version = "1.0.0",
    [string]$XrmToolBoxFolder = ""
)

$ErrorActionPreference = "Stop"
$toolName = "SolutionComponentToggler"
$release  = Join-Path $ProjectFolder "bin\Release"
$toolDll  = Join-Path $release "$toolName.dll"

if (-not (Test-Path $toolDll)) {
    throw "Release build not found: $toolDll`nIn Visual Studio switch Debug -> Release and run Build > Rebuild Solution first."
}

$outRoot = Join-Path $ProjectFolder "package"
$stage   = Join-Path $outRoot ("{0}_v{1}" -f $toolName, $Version)
$zip     = "$stage.zip"

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip)   { Remove-Item $zip -Force }

New-Item -ItemType Directory -Path $stage | Out-Null
$deps = Join-Path $stage $toolName          # XrmToolBox looks here for the tool's own libraries
New-Item -ItemType Directory -Path $deps | Out-Null

# 1) the tool itself
Copy-Item $toolDll $stage

# 2) supporting libraries (ClosedXML etc.)
$copied = 0
$skipped = 0
Get-ChildItem $release -Filter *.dll | Where-Object { $_.Name -ne "$toolName.dll" } | ForEach-Object {
    if ($XrmToolBoxFolder -and (Test-Path (Join-Path $XrmToolBoxFolder $_.Name))) {
        $skipped++
        return
    }
    Copy-Item $_.FullName $deps
    $copied++
}

# 3) install instructions
$readme = @"
Solution Component Toggler v$Version
====================================
Turns cloud flows, classic workflows and plugin steps ON/OFF by solution (XrmToolBox tool).

INSTALL
1. If you received this as a zip: right-click the zip > Properties > tick "Unblock" > OK. Then extract it.
2. CLOSE XrmToolBox completely.
3. Copy BOTH of these from the extracted folder:
      $toolName.dll
      the folder named $toolName
   into:
      %APPDATA%\MscrmTools\XrmToolBox\Plugins
   (paste that path into the File Explorer address bar; if you use a portable XrmToolBox,
    use the Plugins folder next to XrmToolBox.exe instead)
4. Start XrmToolBox and open "Solution Component Toggler" from the tool list.

HOW TO USE
- Load solutions > tick the solution(s) > Load components.
- "Show" filters All / Only enabled / Only disabled. "Export to Excel" saves the list.
- "Dry run" is ON by default: it only shows what would change. Untick it to make real changes.
- Disable selected saves a snapshot file in Documents\SolutionComponentToggler\Snapshots first.
- Restore snapshot turns ON everything that was ON in the chosen snapshot.
- "Protect env" makes the tool ask you to type the environment name before any real change.

UPDATE
Close XrmToolBox, then replace the .dll and the folder with the new ones.
"@
Set-Content -Path (Join-Path $stage "README.txt") -Value $readme -Encoding UTF8

# 4) zip
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -Force

Write-Host ""
Write-Host "Done."
Write-Host "  Libraries copied : $copied   (skipped because XrmToolBox already has them: $skipped)"
Write-Host "  Folder           : $stage"
Write-Host "  Zip to share     : $zip"
