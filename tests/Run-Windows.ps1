# Windows PowerShell 5.1 test entry for an approved development/CI session.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    & .\tests\Run-EnvironmentPreparation.ps1
    & .\tests\Run-EnvironmentBatch.ps1
    & .\tests\Run-RuntimeDetection.ps1
    & cmd.exe /d /c 'Build_Only.bat --no-pause'
    if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed' }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    & $compiler /nologo /codepage:65001 /out:build\FeatureTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\FeatureTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    & .\build\FeatureTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Feature tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\NetworkToolsTests.exe /reference:build\WinForms.exe /reference:System.Core.dll /reference:System.Xml.dll tests\NetworkToolsTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Network tools test compilation failed' }
    & .\build\NetworkToolsTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Network tools tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\WorkspaceTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\WorkspaceTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Workspace test compilation failed' }
    & .\build\WorkspaceTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Workspace tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\TrialTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\TrialTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Trial test compilation failed' }
    & .\build\TrialTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Trial tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\DesktopTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\DesktopTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Desktop test compilation failed' }
    & .\build\DesktopTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Desktop tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\OptimizationTests.exe /reference:build\WinForms.exe /reference:System.Core.dll /reference:System.Xml.dll tests\OptimizationTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Optimization tests compilation failed' }
    & .\build\OptimizationTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Optimization tests failed' }
    & .\tests\Run-OptimizationScripts.ps1
    & $compiler /nologo /codepage:65001 /out:build\StudentWakeTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\StudentWakeTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Student wake test compilation failed' }
    & .\build\StudentWakeTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Student wake tests failed' }
    & $compiler /nologo /codepage:65001 /out:build\AutomationStopTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\AutomationStopTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Automation stop test compilation failed' }
    & .\build\AutomationStopTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Automation stop tests failed' }
    & .\tests\Run-AutomationStop.ps1
    & $compiler /nologo /codepage:65001 /out:build\ApplicationTrafficTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\ApplicationTrafficTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Application traffic tests compilation failed' }
    & .\build\ApplicationTrafficTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Application traffic tests failed' }
    & .\tests\Run-ApplicationTraffic.ps1
    foreach($platform in @('anycpu','x86')) {
        & $compiler /nologo /codepage:65001 /platform:$platform /out:build\ApplicationWfpTests.exe /reference:build\WinForms.exe /reference:System.Core.dll tests\ApplicationWfpTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'WFP test compilation failed' }
        & .\build\ApplicationWfpTests.exe
        if ($LASTEXITCODE -ne 0) { throw ('WFP mock/layout checks failed: '+$platform) }
    }
    & .\tests\Run-ApplicationWfp.ps1
    foreach($name in @('ApplicationRestrictionTests','NoLogBatTests','DirectoryDeleteTests','ProvisioningTests')) {
        & $compiler /nologo /codepage:65001 "/out:build\$name.exe" /reference:build\WinForms.exe /reference:System.Core.dll "tests\$name.cs"
        if($LASTEXITCODE -ne 0){throw ($name+' compilation failed')}
        & (Join-Path 'build' ($name+'.exe'))
        if($LASTEXITCODE -ne 0){throw ($name+' failed')}
    }
    & .\tests\Run-NoLogBat.ps1
    & .\tests\Run-DirectoryDelete.ps1
    & .\tests\Run-Provisioning.ps1
    & $compiler /nologo /codepage:65001 /out:build\NavigationUiTests.exe /reference:build\WinForms.exe /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll tests\NavigationUiTests.cs tests\AutomationActionsUiTests.cs tests\AutomationV0613UiTests.cs tests\ApplicationTrafficUiTests.cs tests\ApplicationRestrictionsUiTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'UI test compilation failed' }
    & .\build\NavigationUiTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'UI tests failed' }
    & .\tests\Run-TimeoutFixtures.ps1
    # Exercise the exact visible cleanup block with harmless files and no automation payload.
    $cleanupFolder = Join-Path ([IO.Path]::GetTempPath()) ('visible-cleanup-' + [Guid]::NewGuid())
    New-Item -ItemType Directory -Path $cleanupFolder | Out-Null
    try {
        foreach ($expected in @(0, 7)) {
            foreach ($locked in @($false, $true)) { foreach($called in @($false,$true)){
                # Also check CALL returns to its parent, using a filename without percent expansion.
                $name=if($called){"call-fixture-$expected-$locked.bat"}else{"清理 O'Reilly &100%! ($expected-$locked).bat"}
                $fixture=Join-Path $cleanupFolder $name
                $wrapper=@('@echo off','"%IT_TOOLKIT_CLEANUP_FIXTURE%"')
                if($called){$wrapper=@('@echo off','call "%IT_TOOLKIT_CLEANUP_FIXTURE%"','set "CALLER_RC=%errorlevel%"','echo [CALLER RESUMED]','exit /b %CALLER_RC%')}
                [IO.File]::WriteAllLines((Join-Path $cleanupFolder 'run-cleanup.cmd'),[string[]]$wrapper,[Text.Encoding]::ASCII)
                $fixtureBody=[IO.File]::ReadAllText((Join-Path (Resolve-Path 'build\generated-tests') ('visible-cleanup-' + $expected + '.bat')))
                [IO.File]::WriteAllText($fixture,$fixtureBody.Replace('@echo off',('@echo off'+[Environment]::NewLine+'echo [INVOKED]')), [Text.Encoding]::ASCII)
                $env:IT_TOOLKIT_CLEANUP_FIXTURE = $fixture
                $held = $null
                try {
                    # Allow cmd to read the script but deny deletion for the failure case.
                    if ($locked) { $held = [IO.File]::Open($fixture, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read) }
                    # Pass an ASCII wrapper name and let cmd expand the literal path inside the wrapper.
                    $start=New-Object Diagnostics.ProcessStartInfo
                    $start.FileName=$env:ComSpec
                    $start.Arguments='/d /v:off /c run-cleanup.cmd'
                    $start.WorkingDirectory=$cleanupFolder
                    $start.UseShellExecute=$false
                    $start.RedirectStandardOutput=$true
                    $start.RedirectStandardError=$true
                    $process=[Diagnostics.Process]::Start($start)
                    try {
                        $output=$process.StandardOutput.ReadToEndAsync()
                        $errors=$process.StandardError.ReadToEndAsync()
                        if(-not $process.WaitForExit(15000)){ $process.Kill(); throw 'Visible cleanup fixture timed out' }
                        if(-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($output,$errors),10000)){throw 'Visible cleanup output did not close'}
                        $result=$output.GetAwaiter().GetResult()+$errors.GetAwaiter().GetResult()
                        $code=$process.ExitCode
                    } finally { $process.Dispose() }
                    if(-not $locked){
                        $clock=[Diagnostics.Stopwatch]::StartNew()
                        while((Test-Path -LiteralPath $fixture) -and $clock.Elapsed.TotalSeconds -lt 8){Start-Sleep -Milliseconds 100}
                    }
                    if ($code -ne $expected -or (Test-Path -LiteralPath $fixture) -ne $locked -or $result.Contains('[WARNING]') -ne $locked -or -not $result.Contains('[INVOKED]') -or ($called -and -not $result.Contains('[CALLER RESUMED]')) -or $result.Contains('The batch file cannot be found')) { throw ('Visible cleanup failed, exit=' + $code + ', locked=' + $locked + ', called=' + $called + ', fileStillExists=' + (Test-Path -LiteralPath $fixture) + ': ' + $result) }
                    Write-Output ('PASS visible cleanup with original exit code ' + $expected + ', locked=' + $locked + ', called=' + $called)
                }
                finally { if ($null -ne $held) { $held.Dispose() } }
            }}
        }
    }
    finally { Remove-Item Env:IT_TOOLKIT_CLEANUP_FIXTURE -ErrorAction SilentlyContinue; Remove-Item -LiteralPath $cleanupFolder -Recurse -Force }
    # Mock the shell call and token result: no UAC consent, real elevation or input actions.
    foreach ($case in @(@('request', 42), @('cancel', 1), @('already', 0))) {
        $ErrorActionPreference = 'Continue'
        try { $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File (Join-Path 'build\generated-tests' ('uac-' + $case[0] + '-fixture.ps1')) 2>&1 | Out-String); $code = $LASTEXITCODE }
        finally { $ErrorActionPreference = 'Stop' }
        if ($code -ne $case[1]) { throw ('Mock UAC ' + $case[0] + ' returned ' + $code + ': ' + $result) }
        if ($case[0] -eq 'request' -and -not $result.Contains('PASS mock standard UAC request')) { throw ('Mock UAC request did not validate its path: ' + $result) }
        if ($case[0] -eq 'cancel' -and -not $result.Contains('UAC elevation cancelled or failed: mock cancellation')) { throw ('Mock UAC cancellation was not reported: ' + $result) }
        Write-Output ('PASS mock UAC branch: ' + $case[0])
    }
    foreach ($file in Get-ChildItem -LiteralPath build\generated-tests -Filter *.ps1) {
        $tokens = $null; $errors = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
        if ($errors.Count -gt 0) { throw ($file.Name + ': ' + ($errors | Out-String)) }
        Write-Output ('PASS PowerShell parse: ' + $file.Name)
    }
    foreach ($fixture in @('trial-dns-fixture.ps1', 'trial-connections-fixture.ps1', 'configuration-fixture.ps1', 'random-wait-fixture.ps1', 'software-cleanup-fixture.ps1', 'random-ip-fixture.ps1', 'legacy-configuration-fixture.ps1', 'portable-network-backup-fixture.ps1', 'network-audit-fixture.ps1')) {
        $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File (Join-Path 'build\generated-tests' $fixture) 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0 -or -not ($result.Contains('PASS trial fixture') -or $result.Contains('PASS random wait fixture') -or $result.Contains('PASS software cleanup fixture') -or $result.Contains('PASS random IPv4 fixture') -or $result.Contains('PASS legacy configuration fixture') -or $result.Contains('PASS portable network backup fixture') -or $result.Contains('PASS network audit fixture'))) { throw ($fixture + ': ' + $result) }
        Write-Output $result.Trim()
    }
    $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\success.ps1 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $result.Contains('All steps complete.') -or $result.Contains('FAILED:')) { throw ('Conditional success scenario failed: '+$result) }
    Write-Output 'PASS conditional branch executes and retry block succeeds'
    $ErrorActionPreference = 'Continue'
    try { $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\failure.ps1 2>&1 | Out-String) }
    finally { $ErrorActionPreference = 'Stop' }
    if ($result.Contains('All steps complete.') -or -not $result.Contains('FAILED:')) { throw ('Failed retry incorrectly reported success: '+$result) }
    if ([regex]::Matches($result, '步骤 2/3').Count -ne 2) { throw ('Retry did not execute exactly twice: '+$result) }
    Write-Output 'PASS failed retry executes twice and does not report completion'
    $global:LASTEXITCODE=0 # Negative fixtures above were explicitly checked.
    Write-Output 'All automated checks completed. USB registry policies and printer queues were not modified.'
}
finally { Pop-Location }
