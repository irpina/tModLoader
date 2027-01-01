#requires -Version 5.1
param([Parameter(Mandatory)][string]$Lab)
$ErrorActionPreference='Stop'
$Lab=(Resolve-Path $Lab).Path
$game="$Lab\Client"
if (!(Test-Path "$game\singleplayer.lab") -or (Get-Item "$game\tModLoader.dll").VersionInfo.ProductVersion -notlike '1.4.6.2+*') {throw 'Expected a 1.4.6.2 lab'}
if ($Lab -match 'steamapps' -or (Get-FileHash "$game\tModLoader.dll").Hash -ne (Get-Content "$game\isolated.sha256" -Raw).Trim()){throw 'Unexpected game build'}
$lock=[IO.File]::Open("$game\session.lock",'OpenOrCreate','ReadWrite','None')
$build="$Lab\Build\"+[guid]::NewGuid().ToString('N')
Push-Location $game
try {
    New-Item -ItemType Directory -Force "$build\Mods","$Lab\Tests"|Out-Null
    foreach($name in 'SerousCommonLib','MagicStorage'){Copy-Item "$Lab\Profile\Mods\$name.tmod" "$build\Mods"}
    dotnet.exe tModLoader.dll -singleplayerlab -server -build "$PSScriptRoot\TerrariaCI" -tmlsavedirectory $build -savedirectory $build
    if ($LASTEXITCODE -or !(Test-Path "$build\Mods\TerrariaCI.tmod")){throw 'Test mod compilation failed'}
    Copy-Item "$build\Mods\TerrariaCI.tmod" "$Lab\Tests" -Force
} finally {
    Pop-Location
    $lock.Dispose()
}
