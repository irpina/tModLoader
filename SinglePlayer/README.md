# Terraria 1.4.6.2 single player

This experimental Windows branch integrates [upstream PR 5670](https://github.com/tModLoader/tModLoader/pull/5670) at [d01764a](https://github.com/tModLoader/tModLoader/commit/d01764a2677095e2e6e911a6b8d40cd70b6ca76a). Lab mode is compiled into the loader. The `-singleplayerlab` switch or a `singleplayer.lab` file beside the DLL selects a local Content directory and profile. The client skips Cloud registration and migration, Workshop subscription discovery, and file association changes. Steam initialization and license checks still run. Avoid Workshop updates from the development client.

## Local build

Use Windows x64, PowerShell 7, Git, the .NET 10 SDK, a clean checkout of the singleplayer-146 branch and licensed Steam Terraria 1.4.6.2. Run these commands at the repository root. Set $vanilla to the installed Terraria folder and $scratch to a new working directory outside Steam and the repository. Setup creates generated sources and versioned copies of game files. Keep them local.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ((Test-Path $scratch) -or $scratch -match 'steamapps') { throw 'Choose a fresh local directory outside Steam' }
if ((Get-Item "$vanilla/Terraria.exe").VersionInfo.ProductVersion -ne '1.4.6.2') {throw 'Expected 1.4.6.2'}
git submodule update --init --recursive
New-Item -ItemType Directory "$scratch/Terraria","$scratch/Game"
foreach ($file in 'Terraria.exe','TerrariaServer.exe','steam_api.dll') {
    Copy-Item "$vanilla/$file" "$scratch/Terraria"
}
dotnet build setup/CLI/Setup.CLI.csproj -c Release -m:1 -nr:false
dotnet setup/CLI/bin/Release/net10.0/setup-cli.dll setup --plain-progress --no-prompts --terraria-steam-dir "$scratch/Terraria" --tml-dev-steam-dir "$scratch/Game"
dotnet build src/tModLoader/Terraria/Terraria.csproj -c Release -m:1 -nr:false -p:BuildTasksTaskFactory= -p:BuildInParallel=false -p:UseSharedCompilation=false
```

## Package and run

Set $ports to a directory with the eleven [required packages](mods.txt) built against that client and $inputJson to a clean input profiles JSON with a Custom keyboard section. The ports are local dependencies. Older Workshop packages are incompatible. Neither the game nor private packages are included here. Set $lab to a new destination outside Steam, the repository and $scratch. Use a signed-in Steam client and an interactive desktop for both launch commands.

```powershell
./SinglePlayer/New-Lab.ps1 -Lab $lab -Terraria $vanilla -BuiltClient "$scratch/Game" -PortDirectory $ports -DefaultInput $inputJson
./SinglePlayer/Play.ps1 -Lab $lab
# Close the game before running CI.
./SinglePlayer/Test-World.ps1 -Lab $lab
```

The play profile is under `Profile`. Use a fresh player and world for this development build. The scripts check the lab marker, runtime version and assembly hash, then take an exclusive lock to prevent overlapping sessions.

## Test coverage

[TerrariaCI](TerrariaCI) runs only in a disposable profile created by the runner. The test launches two real clients sequentially with muted test audio. Close the play client first. The world and character use local storage. Each run has its own TestRuns subdirectory, package hashes, client logs, events and JUnit XML. The runner returns a nonzero status on timeout, wrong packages, missing checkpoints, failed assertions or save errors. Run [Build-Tests.ps1](Build-Tests.ps1) with the same Lab argument to rebuild the probe after source changes.

- Generate a small world, enter single player, craft and save a work bench, then reopen the player and world in a new process.
- Verify a linked Magic Storage heart, storage unit and crafting access, stacking, modded item persistence, duplicate station rejection and withdrawals. SerousCommonLib is exercised through Magic Storage.
- Check Auto Trash pickup, Auto Reforge pricing, Munchies counts, Ore Excavator whitelist and simulated loot teleport.
- Check Boss Checklist and Boss Cursor status, Census criteria, Recipe Browser catalogue filtering, Recipe Favorites Sync registration, selection, and serialized favorites migration.
- Check 1.4.6.2 runtime identity, minion slots, multi-bank coin totals above the 32-bit range, Ore Excavator mana payment and refusal, and modded world item dimensions.

The GitHub workflow builds the setup CLI and runs the [tool checks](Test-Tools.ps1) without game files. The full game suite stays local. Results cover selected behaviors in new single-player worlds. Multiplayer, existing save migration and complete playthroughs remain untested.
