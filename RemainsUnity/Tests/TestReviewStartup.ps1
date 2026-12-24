#requires -Version 7.0
param([string]$Build = (Join-Path $PSScriptRoot '../Builds/WindowsRelease'), [ushort]$Port = 18841)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
& "$PSScriptRoot/VerifyReviewBuild.ps1" -Build $Build

# Never put test content in the deliverable. Use a fresh copy and profile for every run.
$root = Join-Path (Split-Path (Resolve-Path -LiteralPath $Build).Path) ('ReviewTest-' + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $root | Out-Null
Write-Output "Test output: $root"
$player = Join-Path $root 'Player'
Copy-Item -LiteralPath $Build -Destination $player -Recurse
$streaming = Join-Path $player 'Remains_Data/StreamingAssets'
foreach ($directory in 'Mods','LocalizationMods') {
    New-Item -ItemType Directory -Path "$streaming/$directory" | Out-Null
}
# The retired loaders would reject a missing enabled package at startup.
Set-Content -LiteralPath "$streaming/Mods/load-order.json" -Value '{"mods":["missing"]}' -Encoding utf8NoBOM
Set-Content -LiteralPath "$streaming/LocalizationMods/load-order.json" -Encoding utf8NoBOM -Value '{"schema":1,"mods":[{"id":"test:missing","path":"missing","enabled":true}]}'

function Get-InstallSnapshot {
    foreach ($file in Get-ChildItem -LiteralPath $player -Recurse -File -Force | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($player,$file.FullName)
        "$relative $($file.Length) $((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)"
    }
}
$before = @(Get-InstallSnapshot)

function Invoke-ReviewProbe([string]$Name,[string[]]$Options) {
    $log = Join-Path $root "$Name.log"
    $arguments = @('-batchmode','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
                   '-logFile',('"' + $log + '"'),'--save-dir',('"' + $root + '/save"'),'--port',$Port) + $Options
    $process = Start-Process -FilePath "$player/Remains.exe" -WorkingDirectory $player -WindowStyle Hidden -ArgumentList $arguments -PassThru
    if (!$process.WaitForExit(180000)) { throw "Timeout: $Name PID $($process.Id), log $log" }
    if ($process.ExitCode -ne 0 -or (Select-String -LiteralPath $log -Pattern 'Exception:|^Error:' -Quiet)) {
        throw "Failed: $Name exit $($process.ExitCode), log $log"
    }
    $changes = Compare-Object $before @(Get-InstallSnapshot) -CaseSensitive
    if ($changes) { throw "Install changed after $Name in $player : $($changes.InputObject -join ', ')" }
    Write-Output "PASS: $Name left $($before.Count) install files unchanged."
}
Invoke-ReviewProbe 'locales' @('--localization-check')
if (!(Select-String -LiteralPath "$root/locales.log" -SimpleMatch 'LOCALIZATION PLAYER PASS' -Quiet)) {
    throw 'No localization success marker'
}
Invoke-ReviewProbe 'menu' @('--role','menu','--character','pony-one','--smoke','characters-selection','--report',('"' + $root + '/menu.json"'))
$report = Get-Content -Raw -LiteralPath "$root/menu.json" | ConvertFrom-Json
if (!$report.success -or !$report.directContinued) { throw "Menu probe failed: $($report.detail)" }
Write-Output 'PASS: localization and character/world selection with invalid external load orders.'
