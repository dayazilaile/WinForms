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
 $ini=Join-Path $work 'desktop.ini'
 $originalIni=[byte[]](255,254,65,0,13,0,10,0)
 [IO.File]::WriteAllBytes($ini,$originalIni)
 $iniAttrs=[IO.FileAttributes]::ReadOnly
 if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){$iniAttrs=$iniAttrs -bor [IO.FileAttributes]::Hidden -bor [IO.FileAttributes]::System}
 [IO.File]::SetAttributes($ini,$iniAttrs)
 $initialIniAttributes=[IO.File]::GetAttributes($ini)
 $originalDirAttributes=[IO.File]::GetAttributes($work)
 $nestedIni=Join-Path $work 'child/desktop.ini';[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($nestedIni));[IO.File]::WriteAllText($nestedIni,'ordinary nested file')
 [IO.File]::WriteAllText((Join-Path $work 'ordinary.txt'),'ordinary')
 Invoke-ITDirectoryDelete $work $false
 Check (([Convert]::ToBase64String([IO.File]::ReadAllBytes($ini)) -eq [Convert]::ToBase64String($originalIni)) -and [IO.File]::GetAttributes($ini) -eq $initialIniAttributes -and [IO.File]::GetAttributes($work) -eq $originalDirAttributes) 'Root desktop.ini bytes and file/folder attributes are unchanged'
 Check (@([IO.Directory]::EnumerateFileSystemEntries($work)).Count -eq 1 -and -not [IO.File]::Exists($nestedIni)) 'Ordinary content including nested desktop.ini is removed'
 $repair=Join-Path $root 'confirmed-standard';$ordinary=Join-Path $root 'Downloads'
 [void][IO.Directory]::CreateDirectory($repair);[void][IO.Directory]::CreateDirectory($ordinary)
 $nativeKnownFolder=(Get-Command Get-ITDirectoryLocalization).ScriptBlock
 function Get-ITDirectoryLocalization([string]$full){if($full -eq $repair){21798}else{0}}
 Invoke-ITDirectoryDelete $repair $false;Invoke-ITDirectoryDelete $ordinary $false
 $repaired=Join-Path $repair 'desktop.ini'
 Check ([IO.File]::ReadAllText($repaired).Contains('shell32.dll,-21798') -and -not [IO.File]::Exists((Join-Path $ordinary 'desktop.ini'))) 'Missing localization is repaired only for an identified standard folder'
 Set-Item Function:Get-ITDirectoryLocalization $nativeKnownFolder
 if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){
  [IO.File]::SetAttributes($repair,([IO.File]::GetAttributes($repair) -bor [IO.FileAttributes]::ReadOnly))
  Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class DirectoryLocalizationFixture {
 [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
 private static extern int SHGetLocalizedName(string path, StringBuilder module, uint capacity, out int resource);
 public static bool HasDownloadsDisplayName(string path) {
  var module=new StringBuilder(1024);int resource;
  return SHGetLocalizedName(path,module,(uint)module.Capacity,out resource)==0
      && Math.Abs(resource)==21798 && module.ToString().EndsWith("shell32.dll",StringComparison.OrdinalIgnoreCase);
 }
}
'@
  Check ([DirectoryLocalizationFixture]::HasDownloadsDisplayName($repair)) 'The Windows Shell recognizes the restored Downloads display-name resource'
  $nativeDesktop=[Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
  if($nativeDesktop -and [IO.Path]::IsPathRooted($nativeDesktop) -and -not $nativeDesktop.StartsWith('\\\\')){
   Check ((Get-ITDirectoryLocalization $nativeDesktop) -eq 21769) 'Windows Shell resolves actual current-user Desktop without modifying it'
  }
 }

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
