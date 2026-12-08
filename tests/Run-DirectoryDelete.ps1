$ErrorActionPreference='Stop'
$base=Join-Path (Split-Path $PSScriptRoot -Parent) 'build/generated-directory-delete'
$script:passed=0
function Check($value,[string]$label){if(-not $value){throw $label};$script:passed++;Write-Output ('PASS '+$label)}
foreach($name in @('helper','SendInput','Legacy')){$tokens=$null;$errors=$null;[void][Management.Automation.Language.Parser]::ParseFile((Join-Path $base ($name+'.ps1')),[ref]$tokens,[ref]$errors);Check ($errors.Count -eq 0) ('Exact generated directory script parses: '+$name)}
. (Join-Path $base 'helper.ps1')
$root=Join-Path $base ('runtime-'+[guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($root)
$oldBat=$env:IT_TOOLKIT_BAT;$env:IT_TOOLKIT_BAT=Join-Path $root 'outside.bat'
# Only the Windows path-syntax boundary is substituted on Linux. Windows uses the exact production validator.
if([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT){function Get-ITDirectoryDeleteFullPath([string]$path){return [IO.Path]::GetFullPath($path).TrimEnd([IO.Path]::DirectorySeparatorChar)}}
function Fail([scriptblock]$action,[string]$label){$script:itAbortWorkflow=$false;$errorText='';try{& $action}catch{$errorText=$_.Exception.Message};Check ($errorText.Length -gt 0 -and $script:itAbortWorkflow) $label | Out-Host;return $errorText}
$nativeDelete=(Get-Command Remove-ITDirectoryDeleteEntry).ScriptBlock;$links=@()
try{
 $outside=Join-Path $root 'outside.txt';[IO.File]::WriteAllText($outside,'outside sentinel');[IO.File]::WriteAllText((Join-Path $root 'Logs'),'blocked logging path')
 $work=Join-Path $root "中文 [1] O'Reilly &100%!";[void][IO.Directory]::CreateDirectory((Join-Path $work 'sub/deep'))
 [IO.File]::WriteAllText((Join-Path $work '.hidden'),'hidden');$readOnly=Join-Path $work 'sub/readonly.txt';[IO.File]::WriteAllText($readOnly,'readonly');[IO.File]::SetAttributes($readOnly,[IO.FileAttributes]::ReadOnly)
 [IO.File]::WriteAllText((Join-Path $work 'sub/deep/nested.txt'),'nested')
 Invoke-ITDirectoryDelete $work $false
 Check ([IO.Directory]::Exists($work) -and @([IO.Directory]::EnumerateFileSystemEntries($work)).Count -eq 0) 'Clear removes nested, hidden and readonly content but retains selected directory'
 Check ([IO.File]::ReadAllText($outside) -eq 'outside sentinel') 'Clear preserves files outside the selected tree'
 [IO.File]::WriteAllText((Join-Path $work 'again.txt'),'again');Invoke-ITDirectoryDelete $work $true
 Check (-not [IO.Directory]::Exists($work)) 'Delete removes the selected directory itself with its contents'
 $script:itAbortWorkflow=$false;Invoke-ITDirectoryDelete $work $true
 Check (-not $script:itAbortWorkflow) 'Already absent directory is explicitly skipped without a fabricated deletion'
 $null=Fail {Invoke-ITDirectoryDelete $outside $true} 'A regular file cannot be treated as a directory'
 $null=Fail {Invoke-ITDirectoryDelete ([IO.Path]::GetPathRoot($root)) $false} 'Volume root cannot be cleared'
 $self=Join-Path $root 'self';[void][IO.Directory]::CreateDirectory($self);[IO.File]::WriteAllText((Join-Path $self 'keep.txt'),'keep');$env:IT_TOOLKIT_BAT=Join-Path $self 'running.bat'
 $null=Fail {Invoke-ITDirectoryDelete $self $false} 'Directory containing this BAT is protected'
 Check ([IO.File]::ReadAllText((Join-Path $self 'keep.txt')) -eq 'keep') 'Self-parent refusal happens before deleting any file'
 $env:IT_TOOLKIT_BAT=Join-Path $root 'outside.bat'
 $target=Join-Path $root 'link-target';[void][IO.Directory]::CreateDirectory((Join-Path $target 'sub'));[IO.File]::WriteAllText((Join-Path $target 'sub/sentinel.txt'),'linked sentinel')
 $linked=Join-Path $root 'linked-tree';[void][IO.Directory]::CreateDirectory($linked);[IO.File]::WriteAllText((Join-Path $linked 'ordinary.txt'),'ordinary');$link=Join-Path $linked 'junction'
 $linkType=if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){'Junction'}else{'SymbolicLink'}
 $null=New-Item -ItemType $linkType -Path $link -Target $target -ErrorAction Stop;$links+=,$link
 $null=Fail {Invoke-ITDirectoryDelete $linked $false} 'A descendant link is refused during complete-tree preflight'
 Check ([IO.File]::Exists((Join-Path $linked 'ordinary.txt')) -and [IO.File]::ReadAllText((Join-Path $target 'sub/sentinel.txt')) -eq 'linked sentinel') 'Link preflight preserves ordinary siblings and external link targets'
 $null=Fail {Invoke-ITDirectoryDelete (Join-Path $link 'sub') $true} 'A target reached through an ancestor link is refused'
 $partial=Join-Path $root 'partial';[void][IO.Directory]::CreateDirectory($partial);[IO.File]::WriteAllText((Join-Path $partial 'one.txt'),'one');[IO.File]::WriteAllText((Join-Path $partial 'two.txt'),'two');$script:deletes=0
 function Remove-ITDirectoryDeleteEntry($item){$script:deletes++;if($script:deletes -eq 2){throw 'fixture access denied'};& $nativeDelete $item}
 $message=Fail {Invoke-ITDirectoryDelete $partial $false} 'A mid-operation failure aborts subsequent workflow without reporting success'
 Check ($message.Contains('已删除文件=1') -and @([IO.Directory]::GetFiles($partial)).Count -eq 1) 'Partial deletion is reported accurately and not described as rolled back'
 Set-Item Function:Remove-ITDirectoryDeleteEntry $nativeDelete
 if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){
  $locked=Join-Path $root 'locked';[void][IO.Directory]::CreateDirectory($locked);$file=Join-Path $locked 'held.txt';[IO.File]::WriteAllText($file,'held');$handle=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
  try{$null=Fail {Invoke-ITDirectoryDelete $locked $true} 'Real Windows locked file prevents completion';Check ([IO.File]::Exists($file)) 'Locked file remains in place after reported failure'}finally{$handle.Dispose()}
 }
 Check ([IO.File]::ReadAllText((Join-Path $root 'Logs')) -eq 'blocked logging path' -and -not [IO.Directory]::Exists((Join-Path $root 'Logs'))) 'Directory actions do not create or append runtime logs'
}finally{
 $env:IT_TOOLKIT_BAT=$oldBat
 foreach($link in $links){try{[IO.Directory]::Delete($link,$false)}catch{try{[IO.File]::Delete($link)}catch{}}}
 if([IO.Directory]::Exists($root)){Microsoft.PowerShell.Management\Remove-Item -LiteralPath $root -Recurse -Force}
}
Write-Output ('DIRECTORY DELETE SCRIPT TOTAL PASS '+$script:passed)
$global:LASTEXITCODE=0
