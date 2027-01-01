#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Terraria,
    [Parameter(Mandatory)][string]$BuiltClient,
    [Parameter(Mandatory)][string]$PortDirectory,
    [Parameter(Mandatory)][string]$DefaultInput
)
$ErrorActionPreference='Stop'
$Lab=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Lab)
if ((Test-Path $Lab) -or $Lab -match 'steamapps') {throw 'Use a new local directory outside Steam.'}
$version=(Get-Item -LiteralPath "$BuiltClient\tModLoader.dll").VersionInfo.ProductVersion
if ($version -notlike '1.4.6.2+*|*|singleplayer-146|dev|*') {throw 'Use a local singleplayer-146 development build for 1.4.6.2.'}
if ((Get-Item "$Terraria\Terraria.exe").VersionInfo.ProductVersion -ne '1.4.6.2') {throw 'Expected Terraria 1.4.6.2'}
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
function Copy-LabTree([string]$source, [string]$destination) {
    robocopy $source $destination /E /XJ /R:1 /W:1 /MT:8 /NFL /NDL /NP /NJH /NJS | Out-Null
    if ($LASTEXITCODE -gt 7){throw "Copy failed from $source"}
}
Copy-LabTree "$Terraria\Content" "$Lab\Terraria\Content"
foreach ($file in 'Terraria.exe','TerrariaServer.exe','steam_api.dll') {Copy-Item -LiteralPath "$Terraria\$file" "$Lab\Terraria"}
Copy-LabTree $BuiltClient "$Lab\Client"
Set-Content "$Lab\Client\singleplayer.lab" '1.4.6.2'
(Get-FileHash "$Lab\Client\tModLoader.dll").Hash | Set-Content "$Lab\Client\isolated.sha256"
foreach ($mod in $mods){Copy-Item -LiteralPath "$PortDirectory\$mod.tmod" "$Lab\Profile\Mods"}
$mods|ConvertTo-Json|Set-Content "$Lab\Profile\Mods\enabled.json"
$inputProfile|ConvertTo-Json -Depth 12|Set-Content "$Lab\Tests\input profiles.json"
Copy-Item "$Lab\Tests\input profiles.json" "$Lab\Profile"
@{Language='en-US';LastLaunchedVersion=329;LastLaunchedTModLoaderVersion='9999.0';LastLaunchedTModLoaderAlphaSha=$version.Split('|')[4];ShowNewUpdatedModsInfo=$false;Fullscreen=$false;DisplayWidth=1600;DisplayHeight=900} |ConvertTo-Json|Set-Content "$Lab\Profile\config.json"
& "$PSScriptRoot\Build-Tests.ps1" -Lab $Lab
