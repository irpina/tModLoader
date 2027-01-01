#requires -Version 5.1
param([Parameter(Mandatory)][string]$Lab,[switch]$CheckOnly)
$ErrorActionPreference='Stop'
$Lab=(Resolve-Path -LiteralPath $Lab).Path
$game=Join-Path $Lab 'Client'
$profile=Join-Path $Lab 'Profile'
if (!(Test-Path "$game\singleplayer.lab") -or (Get-Item "$game\tModLoader.dll").VersionInfo.ProductVersion -notlike '1.4.6.2+*') {throw 'Expected a 1.4.6.2 lab'}
if ($Lab -match 'steamapps' -or (Get-FileHash "$game\tModLoader.dll").Hash -ne (Get-Content "$game\isolated.sha256" -Raw).Trim()){
    throw 'Unexpected game build. Refusing to start.'
}
if (!(Test-Path "$Lab\Terraria\Content\Images\Projectile_981.xnb")) {throw 'Missing local content copy'}
if (Test-Path "$profile\Mods\TerrariaCI.tmod"){throw 'CI mod found in play profile. Move it to Tests first.'}
if (!(Get-Process steam -ErrorAction SilentlyContinue)){throw 'Start Steam and sign in before playing.'}
$mods=Get-Content "$profile\Mods\enabled.json" -Raw | ConvertFrom-Json
foreach ($mod in $mods){
    if ($mod -notmatch '^\w+$' -or !(Test-Path "$profile\Mods\$mod.tmod")){throw "Missing local package for $mod"}
}
$lock=[IO.File]::Open("$game\session.lock",'OpenOrCreate','ReadWrite','None')
Push-Location $game
try {
    Write-Host "Terraria 1.4.6.2 with $($mods.Count) local mods"
    Write-Host "Saves: $profile"
    if (!$CheckOnly) {
        $env:TML_CI_PROFILE=$null
        $env:TML_CI_STAGE=$null
        dotnet.exe tModLoader.dll -singleplayerlab -tmlsavedirectory $profile -savedirectory $profile -disableugcplaytime
        if ($LASTEXITCODE){throw "tModLoader exited $LASTEXITCODE. Check Client\tModLoader-Logs\client.log"}
    }
} finally {
    Pop-Location
    $lock.Dispose()
}
