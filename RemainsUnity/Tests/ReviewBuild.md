# Remains: Unity — Windows source review

Use the exact Git revision supplied for review. Keep the Git commit ID alongside your build log. Use a fresh checkout with Git LFS installed. From the repository root run `git lfs pull` and check that `RemainsUnity/Assets/Remains/Resources/Original/Pony/render.asset` contains the actual asset. A small Git LFS pointer will break the import.

## Build

Use Windows x64, Unity **6000.0.39f1** with Windows Mono support, PowerShell 7 and the .NET 8 SDK. The editor runs the repository’s Roslyn localization check before a player build. It uses the SDK’s compiler assemblies and a local restore source. Keep `Tools/LocalizationSourceScan` alongside `RemainsUnity`. The built player does not invoke this tool. The project includes Mirror 96.11.3 and KCP. Keep the pinned package files in `RemainsUnity/Packages`. Unity Package Manager needs access to its package registry or a populated package cache during the first import. No Steam account, Steam SDK, original game installation or developer export directory is required to build the player.

Close other Unity instances using this checkout. From the repository root, adjust the editor path and run the following in PowerShell.

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.0.39f1\Editor\Unity.exe'
$project = (Resolve-Path .\RemainsUnity).Path
$log = Join-Path $project 'ReviewBuild.log'
$options = @('-batchmode','-quit','-projectPath',('"{0}"' -f $project),
             '-buildTarget','Win64','-executeMethod','Remains.Editor.CloudGoalAcceptanceChecks.BuildWindowsReleaseBatch',
             '-logFile',('"{0}"' -f $log))
$p = Start-Process $editor -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
if ($p.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -SimpleMatch 'CLOUD_GOAL_PLAYER_BUILD_PASS' -Quiet)) {
    throw "Check $log"
}
& .\RemainsUnity\Tests\TestReviewStartup.ps1
```

The only enabled scene is `Assets/Remains/Scenes/Remains.unity`. Launch `Remains.exe` from `RemainsUnity/Builds/WindowsRelease` without arguments. Keep the player files and data directory together. Exclude Unity's `*_BackUpThisFolder_ButDontShipItWithYourGame` and `*_BurstDebugInformation_DoNotShip` directories, logs and test copies from distribution. Do not add `steam_appid.txt`. Multiplayer currently uses LAN or direct IP. Steam transport and Workshop subscriptions are outside this review.

## What to inspect

- Both normal startup and Play Mode use `WeaponCatalogLoader.LoadBuiltIn`, the built-in cosmetics and `GameplayRuleSet.CreateDefault`. The external loaders in `Assets/Remains/Content` are compiled only under `UNITY_EDITOR`. The editor checks can exercise them explicitly. There is no player switch or configuration file to enable them.
- Localization reads the packaged String Tables. Addressables uses a local catalog with startup updates disabled. The shipped VectorArt package is checked against its manifest. Save files, preferences and multiplayer world snapshots are still used.
- `VerifyReviewBuild.ps1` checks the packaged files, local catalog settings and metadata references in the game assemblies without executing them. It prints SHA-256 values for identification. This is a regression check for known entry points, not a general audit of Unity or third-party libraries.
- `TestReviewStartup.ps1` first runs that check. It then copies the build to a fresh sibling directory, adds enabled entries pointing to missing packages in both former load orders, switches languages and runs the character selection and world continuation probe. It leaves the copy, logs and test saves there for inspection. Allow space for an extra copy and keep UDP port 18841 available or supply `-Port`.
- The test hashes each file in the install copy after inserting the invalid mod lists and compares paths, sizes and SHA-256 after each of the two runs. Logs and test saves are outside that copy. This checks persistent changes, not temporary writes.
- Windows explicitly uses Mono. The vendored DLLs under `Assets/Mirror` are Mono.CecilX editor tooling. The distribution omits the Mirror examples, Edgegap hosting and transport, Encryption, SimpleWeb and Telepathy. The only edit to retained Mirror files is removal of the two unused assembly references in `Transports/Mirror.Transports.asmdef`. Preserve the bundled notices.
