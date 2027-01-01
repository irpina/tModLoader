# Single-player Terraria 1.4.5.8

This Windows branch adds an isolated client and single-player regression suite on top of official tModLoader commit [c4c4f7b](https://github.com/tModLoader/tModLoader/commit/c4c4f7be785c8621455f360fb341dc3d729c10a7). It uses the matching official dev artifact as input. It does not build a replacement Terraria executable from source.

## Local requirements

- Windows x64, .NET 10 SDK, PowerShell 7 for setup and an interactive desktop with the signed-in Steam client for playing and integration tests.
- A licensed Steam Terraria installation. The lab copies its Content folder and required files, and leaves the original directory alone.
- The pinned upstream [Release Build artifact](https://api.github.com/repos/tModLoader/tModLoader/actions/artifacts/18087830755) as a ZIP. GitHub expires artifacts. Keep a local copy for rebuilds. Setup checks the ZIP and assembly SHA-256.
- Eleven locally built 1.4.5 mod packages named in [mods.txt](mods.txt) and a clean 1.4.5 input profile with a Custom keyboard section. Existing 1.4.4 Workshop binaries are incompatible. Private ports, saves, and game files are excluded from this branch.

## Prepare and run

Use an empty destination outside Steam and the repository. Supply your own input paths in PowerShell 7.

```powershell
./SinglePlayer/New-Lab.ps1 -Lab $lab -Terraria $vanilla -BuildZip $zip -PortDirectory $ports -DefaultInput $inputJson
./SinglePlayer/Play.ps1 -Lab $lab
./SinglePlayer/Test-World.ps1 -Lab $lab
```

The isolation tool edits a local copy, leaving normal Steam initialization and installation verification in place. It selects the local content directory, omits Steam Cloud registration and migration, excludes Workshop subscription discovery, and skips changing the Windows file association. Use the supplied launcher to set both save paths. Do not use the generic start scripts bundled with the upstream archive.

## Test coverage

[TerrariaCI](TerrariaCI) runs only in a disposable profile created by the runner. The test launches two real clients sequentially with muted test audio. Close the play client first. The world and character use local storage. Each run has its own TestRuns subdirectory, package hashes, client logs, events and JUnit XML. The runner returns a nonzero status on timeout, wrong packages, missing checkpoints, failed assertions or save errors. Run [Build-Tests.ps1](Build-Tests.ps1) with the same Lab argument to rebuild the probe after source changes.

- Generate a small world, enter single player, craft and save a work bench, then reopen the player and world in a new process.
- Verify a linked Magic Storage heart, storage unit and crafting access, stacking, modded item persistence, duplicate station rejection and withdrawals. SerousCommonLib is exercised through Magic Storage.
- Check Auto Trash pickup, Auto Reforge pricing, Munchies counts, Ore Excavator whitelist and simulated loot teleport.
- Check Boss Checklist and Boss Cursor status, Census criteria, Recipe Browser catalogue filtering, Recipe Favorites Sync registration, selection, and serialized favorites migration.

The GitHub workflow runs the [tool checks](Test-Tools.ps1) without game files. The full game suite stays local. Results cover selected behaviors in new single-player worlds. Multiplayer, existing save migration and complete playthroughs remain untested.
