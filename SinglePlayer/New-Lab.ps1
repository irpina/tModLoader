#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Terraria,
    [Parameter(Mandatory)][string]$BuildZip,
    [Parameter(Mandatory)][string]$PortDirectory,
    [Parameter(Mandatory)][string]$DefaultInput
)
$ErrorActionPreference='Stop'
$Lab=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Lab)
if ((Test-Path $Lab) -or $Lab -match 'steamapps') {throw 'Use a new local directory outside Steam.'}
if ((Get-FileHash -LiteralPath $BuildZip).Hash -ne 'a4cf5df093fc1e365de34fdc8aed4c078e754a8046bf12f2b2b9cdae0c55994e') {
    throw 'Expected upstream Release Build artifact 18087830755'
}
if (!(Test-Path "$Terraria\Content\Images\Projectile_981.xnb")) {throw 'Missing Terraria content'}
$mods=Get-Content "$PSScriptRoot\mods.txt" | ForEach-Object {$_.Trim()}
foreach ($mod in $mods) {
    if(!(Test-Path -LiteralPath "$PortDirectory\$mod.tmod")){throw "Missing $mod.tmod"}
}
$inputProfile=Get-Content -LiteralPath $DefaultInput -Raw | ConvertFrom-Json -AsHashtable
$map=Get-Content "$PSScriptRoot\keybinds.json" -Raw| ConvertFrom-Json -AsHashtable
$inputProfile['Selected Profile']='Custom'
foreach($key in $map.Keys){$inputProfile.Custom['Mouse And Keyboard'][$key]=@($map[$key])}
New-Item -ItemType Directory -Path "$Lab\Client","$Lab\Terraria","$Lab\Tests","$Lab\Profile\Mods","$Lab\Profile\Players","$Lab\Profile\Worlds"|Out-Null
Copy-Item -LiteralPath "$Terraria\Content" "$Lab\Terraria" -Recurse
foreach ($file in 'Terraria.exe','TerrariaServer.exe','steam_api.dll') {Copy-Item -LiteralPath "$Terraria\$file" "$Lab\Terraria"}
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $BuildZip).Path,"$Lab\Client")
dotnet build "$PSScriptRoot\Isolation" -c Release -m:1 -p:BuildInParallel=false -p:UseSharedCompilation=false
if ($LASTEXITCODE) {throw 'Cannot build isolation tool'}
dotnet "$PSScriptRoot\Isolation\bin\Release\net10.0\Isolation.dll" "$Lab\Client\tModLoader.dll" "$Lab\Client\local.dll"
if ($LASTEXITCODE) {throw 'Isolation patch failed'}
Move-Item "$Lab\Client\local.dll" "$Lab\Client\tModLoader.dll" -Force
(Get-FileHash "$Lab\Client\tModLoader.dll").Hash | Set-Content "$Lab\Client\isolated.sha256"
foreach ($mod in $mods){Copy-Item -LiteralPath "$PortDirectory\$mod.tmod" "$Lab\Profile\Mods"}
$mods|ConvertTo-Json|Set-Content "$Lab\Profile\Mods\enabled.json"
$inputProfile|ConvertTo-Json -Depth 12|Set-Content "$Lab\Tests\input profiles.json"
Copy-Item "$Lab\Tests\input profiles.json" "$Lab\Profile"
@{Language='en-US';LastLaunchedVersion=326;LastLaunchedTModLoaderVersion='9999.0';LastLaunchedTModLoaderAlphaSha='c4c4f7be785c8621455f360fb341dc3d729c10a7';ShowNewUpdatedModsInfo=$false;Fullscreen=$false;DisplayWidth=1600;DisplayHeight=900} |ConvertTo-Json|Set-Content "$Lab\Profile\config.json"
& "$PSScriptRoot\Build-Tests.ps1" -Lab $Lab
