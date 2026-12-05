$ErrorActionPreference='Stop'
$folder=Join-Path (Split-Path $PSScriptRoot -Parent) 'build/generated-no-log'
foreach($name in @('SendInput','Legacy')){
 $file=Join-Path $folder ($name+'.ps1');$tokens=$null;$errors=$null
 [void][Management.Automation.Language.Parser]::ParseFile($file,[ref]$tokens,[ref]$errors)
 if($errors.Count){throw ($errors|Out-String)}
 $global:LASTEXITCODE=0
 & $file
 if($LASTEXITCODE -ne 0){throw ('No-log runtime fixture failed: '+$name)}
}
$global:LASTEXITCODE=0
