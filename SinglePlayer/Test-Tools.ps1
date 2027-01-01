#requires -Version 7
$ErrorActionPreference = 'Stop'
foreach ($file in Get-ChildItem $PSScriptRoot -Filter '*.ps1') {
    $tokens=$null
    $issues=$null
    [Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$tokens,[ref]$issues)|Out-Null
    if ($issues.Count){throw $issues[0]}
}
$mods=@(Get-Content "$PSScriptRoot/mods.txt"|ForEach-Object {$_.Trim()})
if ($mods.Count -ne 11 -or ($mods|Sort-Object -Unique).Count -ne 11 -or ($mods -notmatch '^\w+$')){
    throw 'Invalid package manifest'
}
$bindings=Get-Content "$PSScriptRoot/keybinds.json" -Raw|ConvertFrom-Json -AsHashtable
foreach ($name in $bindings.Keys){
    if ($name.Split('/')[0] -notin $mods -or !$bindings[$name]){throw "Invalid binding $name"}
}
dotnet build "$PSScriptRoot/../setup/CLI/Setup.CLI.csproj" -c Release -m:1 -nr:false -p:BuildInParallel=false -p:UseSharedCompilation=false
if ($LASTEXITCODE){throw 'Setup CLI build failed'}
$temp=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$client=New-Item -ItemType Directory -Path "$temp/Client"
try {
    foreach ($marked in $false,$true) {
        if ($marked) {
            New-Item -ItemType File "$client/singleplayer.lab" | Out-Null
            Copy-Item "$PSScriptRoot/../setup/CLI/bin/Release/net10.0/setup-cli.dll" "$client/tModLoader.dll"
        }
        foreach ($script in 'Play','Build-Tests','Test-World') {
            try {
                & "$PSScriptRoot/$script.ps1" -Lab $temp
                throw "$script accepted a missing or incompatible build"
            } catch {
                if ($_.Exception.Message -ne 'Expected a 1.4.6.2 lab'){throw}
            }
        }
        if (Test-Path "$temp/TestRuns"){throw 'A rejected build created a test profile'}
    }
    Write-Host 'Setup CLI, script syntax, manifests and launch guards passed.'
} finally {
    foreach ($name in 'singleplayer.lab','tModLoader.dll') {
        if (Test-Path "$client/$name"){Remove-Item -LiteralPath "$client/$name"}
    }
    Remove-Item -LiteralPath $client.FullName
    Remove-Item -LiteralPath $temp
}
