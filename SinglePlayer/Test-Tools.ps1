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
dotnet build "$PSScriptRoot/Isolation" -c Release -m:1 -p:BuildInParallel=false -p:UseSharedCompilation=false
if ($LASTEXITCODE){throw 'Isolation build failed'}
$tool="$PSScriptRoot/Isolation/bin/Release/net10.0/Isolation.dll"
$temp=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$null=New-Item -ItemType Directory -Path $temp
try {
    $fake="$temp/sample.txt"
    $result="$temp/invalid.dll"
    Set-Content $fake 'invalid build'
    $output=dotnet $tool $fake $result 2>&1 | Out-String
    if (!$LASTEXITCODE -or $output -notmatch 'Expected upstream' -or (Test-Path $result)){throw 'Expected a rejected binary'}
    Write-Host 'Tool build, script parsing, manifests and binary version guard passed.'
} finally {
    if(Test-Path $fake){Remove-Item -LiteralPath $fake}
    if(Test-Path $result){Remove-Item -LiteralPath $result}
    Remove-Item -LiteralPath $temp
}
# The expected rejection above sets LASTEXITCODE. Return success only after every assertion passes.
exit 0
