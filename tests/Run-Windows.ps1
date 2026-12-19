# Windows PowerShell 5.1
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    & .\tests\Run-EnvironmentPreparation.ps1
    & .\tests\Run-EnvironmentBatch.ps1
    & .\tests\Run-RuntimeDetection.ps1
    & cmd.exe /d /c 'Build_Only.bat --no-pause'
    if ($LASTEXITCODE -ne 0) { throw 'Standalone application compilation failed' }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    foreach ($name in @('StandaloneTests', 'StandaloneUiTests', 'AutomationStopTests', 'ApplicationTrafficTests', 'ApplicationWfpTests','NoLogBatTests','DirectoryDeleteTests','ProvisioningTests')) {
        $extra=@();if($name -eq 'StandaloneUiTests'){$extra=@('tests\AutomationActionsUiTests.cs','tests\AutomationV0613UiTests.cs','tests\ApplicationTrafficUiTests.cs')}
        & $compiler /nologo /langversion:5 /codepage:65001 "/out:build\$name.exe" /reference:build\WinForms-BAT.exe /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "tests\$name.cs" @extra
        if ($LASTEXITCODE -ne 0) { throw ($name + ' compilation failed') }
    }
    $published = Join-Path ([IO.Path]::GetTempPath()) ('bat-published-' + [Guid]::NewGuid())
    New-Item -ItemType Directory -Path $published | Out-Null
    try {
        Copy-Item WinForms-BAT.exe, build\StandaloneTests.exe, build\StandaloneUiTests.exe, build\ApplicationTrafficTests.exe -Destination $published
        Copy-Item Scripts -Destination $published -Recurse -Force
        Push-Location $published
        try {
            & .\StandaloneTests.exe
            if ($LASTEXITCODE -ne 0) { throw 'Published EXE fails Windows automation tests' }
            & .\ApplicationTrafficTests.exe
            if ($LASTEXITCODE -ne 0) { throw 'Published EXE fails Windows native-traffic generation checks' }
            $ErrorActionPreference='Continue'
            try { $uiOutput=(& .\StandaloneUiTests.exe 2>&1 | Out-String);$uiStatus=$LASTEXITCODE }
            finally { $ErrorActionPreference='Stop' }
            Write-Output $uiOutput
            if ($uiStatus -ne 0) { throw ('Published EXE fails Windows UI tests: '+$uiOutput.Substring([Math]::Max(0,$uiOutput.Length-2800))) }
        }
        finally { Pop-Location }
    }
    finally { Remove-Item -LiteralPath $published -Recurse -Force }
    Write-Output 'PASS exact published EXE on Windows before testing locally rebuilt EXE'
    & .\build\StandaloneTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Standalone tests failed' }
    & .\build\AutomationStopTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Automation stop and rename tests failed' }
    & .\tests\Run-AutomationStop.ps1
    & .\build\ApplicationTrafficTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Application traffic tests failed' }
    & .\build\NoLogBatTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'No-log BAT checks failed' }
    & .\tests\Run-NoLogBat.ps1
    & .\build\DirectoryDeleteTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Directory tests failed' }
    & .\tests\Run-DirectoryDelete.ps1
    & .\build\ProvisioningTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Provisioning tests failed' }
    & .\tests\Run-Provisioning.ps1
    & .\tests\Run-ApplicationTraffic.ps1
    foreach($platform in @('anycpu','x86')) {
        & $compiler /nologo /codepage:65001 /platform:$platform /out:build\ApplicationWfpTests.exe /reference:build\WinForms-BAT.exe /reference:System.Core.dll tests\ApplicationWfpTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'WFP tests compilation failed' }
        & .\build\ApplicationWfpTests.exe
        if ($LASTEXITCODE -ne 0) { throw ('WFP checks failed: '+$platform) }
    }
    & .\tests\Run-ApplicationWfp.ps1
    $clean = Join-Path ([IO.Path]::GetTempPath()) ('bat-standalone-ui-' + [Guid]::NewGuid())
    New-Item -ItemType Directory -Path $clean | Out-Null
    try {
        Copy-Item build\WinForms-BAT.exe, build\StandaloneUiTests.exe -Destination $clean
        Copy-Item Scripts -Destination $clean -Recurse -Force
        Push-Location $clean
        try { & .\StandaloneUiTests.exe; if ($LASTEXITCODE -ne 0) { throw 'Standalone UI tests failed' } }
        finally { Pop-Location }
        Copy-Item (Join-Path $clean '*.png') -Destination build
    }
    finally { Remove-Item -LiteralPath $clean -Recurse -Force }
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
    $auditResult = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\network-audit-fixture.ps1 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $auditResult.Contains('PASS network audit fixture')) { throw ('Network audit fixture failed: '+$auditResult) }
    $ipResult = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\random-ip-fixture.ps1 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $ipResult.Contains('PASS random IPv4 fixture')) { throw ('Random IPv4 runtime fixture failed: ' + $ipResult) }
    Write-Output 'PASS mocked random IPv4 conflicts, rollback and both success modes'
    $randomResult = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\random-wait-fixture.ps1 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $randomResult.Contains('PASS random wait fixture')) { throw ('Random-wait runtime fixture failed: ' + $randomResult) }
    Write-Output 'PASS runtime random-wait resampling and inclusive bounds without sleeping'
    $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\success.ps1 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $result.Contains('All steps complete.') -or $result.Contains('FAILED:')) { throw ('Conditional success scenario failed: ' + $result) }
    $ErrorActionPreference = 'Continue'
    try { $result = (& powershell.exe -NoLogo -NoProfile -NonInteractive -File build\generated-tests\failure.ps1 2>&1 | Out-String) }
    finally { $ErrorActionPreference = 'Stop' }
    if ($result.Contains('All steps complete.') -or -not $result.Contains('FAILED:') -or [regex]::Matches($result, '步骤 2/3').Count -ne 2) { throw ('Retry fixture failed: ' + $result) }
    Write-Output 'PASS PowerShell conditional success and bounded retry failure fixtures'
    $stage = Join-Path $repo 'build\portable'
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item build\WinForms-BAT.exe, README.md, START_HERE.txt, Build_Only.bat, Build_And_Run.bat, SOURCE_PROVENANCE.json, BUILD_INFO.json, app.manifest, Check_Runtime.bat, Diagnose_Runtime.bat, release-policy.json -Destination $stage
    Copy-Item src, tests, docs, examples, tools, Scripts -Destination $stage -Recurse -Force
    $envStage=Join-Path $stage '环境准备'
    New-Item -ItemType Directory -Path (Join-Path $envStage 'Installers') -Force | Out-Null
    foreach($file in @('01_检测环境.bat','02_安装缺少组件.bat','Environment.cmd','README.md')){Copy-Item -LiteralPath (Join-Path (Join-Path $repo '环境准备') $file) -Destination (Join-Path $envStage $file)}
    Copy-Item -LiteralPath (Join-Path $repo '环境准备/Installers/README.md') -Destination (Join-Path $envStage 'Installers/README.md')
    Move-Item (Join-Path $stage 'BUILD_INFO.json') (Join-Path $stage 'PUBLISHED_BUILD_INFO.json') -Force
    $windowsBuild = @{ assembly='WinForms-BAT.exe'; sha256=(Get-FileHash build\WinForms-BAT.exe -Algorithm SHA256).Hash.ToLowerInvariant(); compiler='Windows .NET Framework csc'; type_reference_check='Windows runtime tests passed'; source_package_build='PUBLISHED_BUILD_INFO.json' }
    [IO.File]::WriteAllText((Join-Path $stage 'BUILD_INFO.json'), ($windowsBuild | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
    $rows = Get-ChildItem $stage -File -Recurse | Where-Object { $_.FullName -ne (Join-Path $stage 'SHA256SUMS.txt') } | Sort-Object FullName | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.FullName.Substring($stage.Length + 1).Replace('\', '/') }
    [IO.File]::WriteAllLines((Join-Path $stage 'SHA256SUMS.txt'), $rows, (New-Object Text.UTF8Encoding($false)))
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath build\WinForms-BAT-v0.6.13-Windows.zip -Force
    $global:LASTEXITCODE=0 # Negative fixtures above were explicitly checked.
    Write-Output 'Standalone Windows validation and package completed.'
}
finally { Pop-Location }
