#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Lab, [ValidateRange(20,1800)][int]$TimeoutSeconds=240)
$ErrorActionPreference='Stop'
$Lab=(Resolve-Path -LiteralPath $Lab).Path
$game=Join-Path $Lab 'Client'
if (!(Test-Path "$game\singleplayer.lab") -or (Get-Item "$game\tModLoader.dll").VersionInfo.ProductVersion -notlike '1.4.6.2+*') {throw 'Expected a 1.4.6.2 lab'}
if ($Lab -match 'steamapps' -or !(Test-Path "$game\isolated.sha256") -or
 (Get-FileHash "$game\tModLoader.dll").Hash -ne (Get-Content "$game\isolated.sha256" -Raw).Trim()){
    throw 'Expected the isolated CI client. Refusing to launch.'
}
$mods=@(Get-Content "$PSScriptRoot\mods.txt"|Where-Object {$_}|ForEach-Object {$_.Trim()})
if ($mods.Count -ne 11 -or ($mods|Sort-Object -Unique).Count -ne 11) {throw 'Invalid mod manifest'}
$run=Join-Path $Lab ("TestRuns\"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory "$run\Mods","$run\Worlds","$run\Players" | Out-Null
Write-Host "Test results in $run"
$cases=[Collections.Generic.List[string]]::new()
$step='preflight'
$failed=0
$lock=$null
try {
    $lock=[IO.File]::Open("$game\session.lock",'OpenOrCreate','ReadWrite','None')
    $mods | Set-Content "$run\expected.txt" -Encoding ascii
    New-Item -ItemType File "$run\.disposable" | Out-Null
    foreach ($mod in $mods+@('TerrariaCI')){
        $source=if($mod -eq 'TerrariaCI'){"$Lab\Tests\TerrariaCI.tmod"}else{"$Lab\Profile\Mods\$mod.tmod"}
        Copy-Item -LiteralPath $source -Destination "$run\Mods"
    }
    ConvertTo-Json -InputObject ($mods+@('TerrariaCI')) | Set-Content "$run\Mods\enabled.json" -Encoding ascii
    Copy-Item "$Lab\Tests\input profiles.json" $run
    @{
        LastLaunchedTModLoaderVersion='9999.0'
        LastLaunchedTModLoaderAlphaSha=((Get-Item "$game\tModLoader.dll").VersionInfo.ProductVersion.Split("|")[4])
        LastPreviewFreezeNotificationSeen='9999.0'
        LastLaunchedVersion=329
        ShowNewUpdatedModsInfo=$false
        Language='en-US'
        Fullscreen=$false
        DisplayWidth=1024
        DisplayHeight=720
        PlayWhenUnfocused=$true
        VolumeMusic=0
        VolumeSound=0
        VolumeAmbient=0
        AutoPause=$false
    } | ConvertTo-Json | Set-Content "$run\config.json" -Encoding ascii
    Get-ChildItem "$run\Mods\*.tmod" | Get-FileHash | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } | Set-Content "$run\mods.sha256"
    $dotnet=(Get-Command dotnet.exe).Source
    $cases.Add('<testcase name="preflight"/>')
    foreach ($stage in 'create','reload'){
        $step="$stage.client"
        $procInfo=[Diagnostics.ProcessStartInfo]::new()
        $procInfo.FileName=$dotnet
        $procInfo.WorkingDirectory=$game
        $procInfo.UseShellExecute=$false
        $procInfo.CreateNoWindow=$true
        $procInfo.WindowStyle='Hidden'
        $procInfo.EnvironmentVariables['TML_CI_PROFILE']=$run
        $procInfo.EnvironmentVariables['TML_CI_STAGE']=$stage
        $procInfo.EnvironmentVariables['SDL_AUDIODRIVER']='dummy'
        $procInfo.Arguments='tModLoader.dll -singleplayerlab -tmlsavedirectory "'+$run+'" -savedirectory "'+$run+'" -disableugcplaytime -windowed -w 1024 -h 720 -nominidump'
        $proc=[Diagnostics.Process]::Start($procInfo)
        Write-Host "$stage client PID $($proc.Id)"
        $log="$game\tModLoader-Logs\client.log"
        $deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
        try {
            while (!$proc.WaitForExit(1500)) {
                if ([DateTime]::UtcNow -gt $deadline){throw "Timed out in $stage"}
                if ((Test-Path "$run\events.txt") -and (Select-String "$run\events.txt" -Pattern '^FAIL ' -Quiet)){throw 'In-game test failed. See events.txt'}
                if ((Test-Path $log) -and (Get-Item $log).LastWriteTime -gt $proc.StartTime -and
                    (Select-String $log -Pattern '/FATAL\]|/ERROR\] \[tML\]: An error occurred while loading|Newtonsoft.Json.JsonReaderException:' -Quiet)){
                    throw "tModLoader failed. See $stage.log"
                }
            }
            if ($proc.ExitCode -ne 0){throw "Client exited $($proc.ExitCode) in $stage"}
        } finally {
            if (!$proc.HasExited){$proc.Kill(); $proc.WaitForExit()}
            $proc.Dispose()
            if(Test-Path $log){Copy-Item $log "$run\$stage.log"}
            if(Test-Path "$run\events.txt"){Get-Content "$run\events.txt"}
        }
        $step="$stage.assertions"
        $checks=@(Get-Content "$run\events.txt"|Where-Object {$_ -match '^(PASS|FAIL) '})
        $expected='PASS runtime|PASS load|PASS worldgen|PASS singleplayer|PASS crafting|PASS gameplay|PASS compatibility|PASS browser|PASS deposit|PASS save'
        if ($stage -eq 'reload'){$expected+='|PASS runtime|PASS load|PASS singleplayer|PASS crafting|PASS gameplay|PASS compatibility|PASS browser|PASS persistence|PASS save'}
        if (($checks -join '|') -ne $expected){throw "Unexpected or missing results for $stage"}
        if (Select-String "$run\$stage.log" -Pattern '/(ERROR|FATAL)\]|Failed to find Recipe Browser nested crafting station predicate' -Quiet) {throw 'Unexpected client error'}
        foreach ($check in ($checks | Select-Object -Skip $(if($stage -eq 'reload'){10}else{0}))){
            $cases.Add('<testcase name="'+$stage+'.'+$check.Substring(5)+'"/>')
        }
        $step="$stage.files"
        foreach ($ext in 'Worlds\*.wld','Worlds\*.twld','Players\*.plr','Players\*.tplr'){
            if(!(Get-ChildItem "$run\$ext"|Where-Object Length -gt 0)){throw "Missing $ext after $stage"}
        }
        $cases.Add('<testcase name="'+$step+'"/>')
    }
    Write-Host "Verified $($mods.Count) mods in two single-player sessions."
} catch {
    $failed=1
    $cases.Add('<testcase name="'+$step+'"><failure message="'+[Security.SecurityElement]::Escape($_.Exception.Message)+'"/></testcase>')
    throw
} finally {
    if ($lock){$lock.Dispose()}
    $xml='<testsuite name="Terraria" tests="'+$cases.Count+'" failures="'+$failed+'">'+($cases -join [Environment]::NewLine)+'</testsuite>'
    [IO.File]::WriteAllText("$run\junit.xml",$xml)
}
