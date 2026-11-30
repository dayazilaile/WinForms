$ErrorActionPreference='Stop'
$folder=Join-Path (Split-Path $PSScriptRoot -Parent) 'build/generated-wfp'
$passed=0
foreach($name in @('loader.ps1','SendInput.ps1','Legacy.ps1')){
 $tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseFile((Join-Path $folder $name),[ref]$tokens,[ref]$errors)
 if($errors.Count){throw ($errors|Out-String)}
 $passed++;Write-Output ('PASS exact WFP script parse: '+$name)
}
# Windows only: compile the same canonical embedded C# but never call native WFP methods.
# This check does not create or remove filters, change a service or contact an external host.
if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){
 . (Join-Path $folder 'loader.ps1')
 Initialize-ITWfp
 $key=[WinForms.WfpPolicy]::Key('D:\WfpTest\Demo.exe',0)
 if($key -eq [Guid]::Empty){throw 'Compiled WFP policy model did not return deterministic key'}
 $passed++;Write-Output 'PASS Windows Add-Type compiles canonical native source without executing WFP operations'
}
Write-Output ('APPLICATION WFP SCRIPT TOTAL PASS '+$passed)
$global:LASTEXITCODE=0
