using System;
using System.Text.RegularExpressions;
namespace WinForms
{
    public static partial class AutomationService
    {
        public const string ClearDirectoryContents="清空指定文件夹内容",DeleteDirectory="删除指定文件夹";
        public static bool IsDirectoryDeleteAction(string type){return type==ClearDirectoryContents||type==DeleteDirectory;}
        public static string CheckDirectoryDeletePath(string value)
        {
            if(value!=null&&value!=value.Trim())throw new ArgumentException("目录路径不能包含首尾空白。请填写明确的完整路径。");
            string path=CheckRenamePath(value);
            bool drive=Regex.IsMatch(path,@"^[A-Za-z]:\\");
            string[] parts=path.Substring(drive?3:2).Split('\\');int start=drive?0:2;
            for(int i=start;i<parts.Length;i++){CheckRenameName(parts[i]);if(Regex.IsMatch(parts[i],@"~[0-9]+(?:\.|$)"))throw new ArgumentException("请使用文件夹完整长名称，不接受8.3短路径别名。");}
            if(drive&&Regex.IsMatch(parts[0],@"^(Windows|Winnt|Boot|EFI|Recovery|System Volume Information|\$Recycle\.Bin|Config\.Msi)$",RegexOptions.IgnoreCase))throw new ArgumentException("不允许自动清理系统、启动或卷保护目录。");
            if(drive&&parts[0].Equals("Users",StringComparison.OrdinalIgnoreCase)&&parts.Length<=2)throw new ArgumentException("不允许清理用户目录根或整个用户配置文件。");
            return path;
        }
        public static void CheckDirectoryDeleteAction(AutoStep step)
        {
            if(!IsDirectoryDeleteAction(step.Type))return;
            CheckDirectoryDeletePath(step.A);
            if(!String.IsNullOrWhiteSpace(step.B)||!String.IsNullOrWhiteSpace(step.C))throw new ArgumentException("目录清理只填写完整文件夹路径，参数2/3留空。");
        }
        private const string DirectoryDeleteHelper=@"
function Get-ITDirectoryDeleteFullPath([string]$path) {
 if([string]::IsNullOrWhiteSpace($path) -or $path -notmatch '^(?:[A-Za-z]:\\|\\\\[^\\]+\\[^\\]+\\).+' -or $path -match '[\x00-\x1f*?""<>|]' -or $path.StartsWith('\\?\') -or $path.StartsWith('\\.\')){throw '目录路径必须是本地盘符或UNC下的完整普通路径，不允许根目录、设备路径或通配符'}
 $parts=$path.Replace('/','\').Split('\');$start=if($path.StartsWith('\\')){4}else{1}
 for($i=$start;$i -lt $parts.Length;$i++) { $part=$parts[$i];if($i -eq $parts.Length-1 -and $part -eq ''){continue};if($part -eq '' -or $part -eq '.' -or $part -eq '..' -or $part -match '~[0-9]+(?:\.|$)' -or $part -match '[. ]$|:|^(?i:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\..*)?$'){throw '目录路径包含歧义、备用数据流或保留名称'} }
 return [IO.Path]::GetFullPath($path).TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar)
}
function Get-ITDirectoryDeleteItem([string]$path) {
 try{return Microsoft.PowerShell.Management\Get-Item -LiteralPath $path -Force -ErrorAction Stop}
 catch [System.Management.Automation.ItemNotFoundException] {return $null}
}
function Get-ITDirectoryLocalization([string]$full) {
 if([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT){return 0}
 if(-not ('ITKnownFolderPath' -as [type])){
  Add-Type -ErrorAction Stop -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ITKnownFolderPath {
 [DllImport(""shell32.dll"")] private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
 public static string Current(string id) {
  var folder=new Guid(id); IntPtr path;
  int result=SHGetKnownFolderPath(ref folder,0x4000,IntPtr.Zero,out path);
  try { return result==0 ? Marshal.PtrToStringUni(path) : null; }
  finally { if(path!=IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
 }
}
'@
 }
 $folders=@(
  @{Id='B4BFCC3A-DB2C-424C-B029-7FE99A87C641';Resource=21769},
  @{Id='FDD39AD0-238F-46AF-ADB4-6C85480369C7';Resource=21770},
  @{Id='374DE290-123F-4565-9164-39C4925E467B';Resource=21798},
  @{Id='4BD8D571-6D19-48D3-BE97-422220080E43';Resource=21790},
  @{Id='33E28130-4E1E-4676-835A-98395C3BC3BB';Resource=21779},
  @{Id='18989B1D-99B5-455B-841C-AB7C74E4DDFC';Resource=21791}
 )
 $matches=@(foreach($folder in $folders){
  $path=[ITKnownFolderPath]::Current($folder.Id)
  if(-not [string]::IsNullOrWhiteSpace($path) -and $full -ieq [IO.Path]::GetFullPath($path).TrimEnd([char]92)){ $folder.Resource }
 })
 if($matches.Count -eq 1){return $matches[0]}
 return 0
}
function Restore-ITDirectoryLocalization([string]$full,[int]$resource) {
 $ini=Join-Path $full 'desktop.ini'
 if($null -ne (Get-ITDirectoryDeleteItem $ini)){return}
 Assert-ITDirectoryDeleteNoLinks $full
 $stream=[IO.File]::Open($ini,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try {
  $writer=New-Object IO.StreamWriter($stream,[Text.Encoding]::Unicode)
  try{$writer.WriteLine('[.ShellClassInfo]');$writer.WriteLine(('LocalizedResourceName=@%SystemRoot%\system32\shell32.dll,-'+$resource))}
  finally{$writer.Dispose()}
 } finally {$stream.Dispose()}
 [IO.File]::SetAttributes($ini,[IO.FileAttributes]::Hidden -bor [IO.FileAttributes]::System)
 Write-Host '已补回当前账户标准文件夹的本地化配置。'
}
function Assert-ITDirectoryDeleteLocation([string]$full,[bool]$removeRoot) {
 $root=[IO.Path]::GetPathRoot($full);$separator=[IO.Path]::DirectorySeparatorChar
 if([string]::IsNullOrEmpty($root) -or $full -ieq $root.TrimEnd($separator,[IO.Path]::AltDirectorySeparatorChar)){throw '禁止清理磁盘或共享根目录'}
 $volume=Microsoft.PowerShell.Management\Get-Item -LiteralPath $root -Force -ErrorAction Stop
 if($volume.PSProvider.Name -ne 'FileSystem' -or -not $volume.PSIsContainer){throw '目标卷/共享不是可访问的文件系统目录'}
 foreach($kind in @('Windows','System','ProgramFiles','ProgramFilesX86','CommonApplicationData','ApplicationData','LocalApplicationData','UserProfile')){
  $special=[Environment]::GetFolderPath([Environment+SpecialFolder]::$kind)
  if([string]::IsNullOrWhiteSpace($special)){continue};$special=[IO.Path]::GetFullPath($special).TrimEnd($separator,[IO.Path]::AltDirectorySeparatorChar)
  if($full -ieq $special -or $special.StartsWith($full+$separator,[StringComparison]::OrdinalIgnoreCase)){throw ('禁止清理系统、程序/用户配置根或其父目录：'+$full)}
 }
 foreach($kind in @('Windows','System','CommonProgramFiles','CommonProgramFilesX86')){
  $special=[Environment]::GetFolderPath([Environment+SpecialFolder]::$kind)
  if(-not [string]::IsNullOrWhiteSpace($special)){$special=[IO.Path]::GetFullPath($special).TrimEnd($separator,[IO.Path]::AltDirectorySeparatorChar);if($full -ieq $special -or $full.StartsWith($special+$separator,[StringComparison]::OrdinalIgnoreCase)){throw '禁止清理系统或共享程序组件目录'}}
 }
 foreach($name in @('Windows','Winnt','Boot','EFI','Recovery','System Volume Information','$Recycle.Bin','Config.Msi')){
  $special=[IO.Path]::Combine($root,$name);if($full -ieq $special -or $full.StartsWith($special+$separator,[StringComparison]::OrdinalIgnoreCase)){throw '禁止清理系统、启动或卷保护目录'}
 }
 $relative=$full.Substring($root.Length)
 if($relative -match '^(?i:Users)[\\/][^\\/]+$' -or $relative -ieq 'Users'){throw '禁止清理用户配置文件根'}
 if($removeRoot){foreach($kind in @('DesktopDirectory','CommonDesktopDirectory','MyDocuments','MyMusic','MyPictures','MyVideos','StartMenu','Programs','Startup')){
  $special=[Environment]::GetFolderPath([Environment+SpecialFolder]::$kind);if(-not [string]::IsNullOrWhiteSpace($special) -and $full -ieq [IO.Path]::GetFullPath($special).TrimEnd($separator,[IO.Path]::AltDirectorySeparatorChar)){throw '不能删除标准用户文件夹本身，请选择普通子文件夹'}
 }}
 if(-not [string]::IsNullOrWhiteSpace($env:IT_TOOLKIT_BAT)){$bat=[IO.Path]::GetFullPath($env:IT_TOOLKIT_BAT);if($bat -ieq $full -or $bat.StartsWith($full+$separator,[StringComparison]::OrdinalIgnoreCase)){throw '不能删除当前BAT或清理它所在的父目录'}}
}
function Assert-ITDirectoryDeleteNoLinks([string]$path) {
 $root=[IO.Path]::GetPathRoot($path).TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar);$probe=$path
 while(-not [string]::IsNullOrEmpty($probe)){
  $item=Get-ITDirectoryDeleteItem $probe
  if($null -ne $item){if($item.PSProvider.Name -ne 'FileSystem' -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw ('路径包含链接/重解析点，未跟随：'+$probe)}}
  if($probe.TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar) -ieq $root){break}
  $parent=[IO.Path]::GetDirectoryName($probe);if($parent -eq $probe){break};$probe=$parent
 }
}
function Remove-ITDirectoryDeleteEntry($item) {
 if($item.PSIsContainer){[IO.Directory]::Delete($item.FullName,$false)}
 else{if(($item.Attributes -band [IO.FileAttributes]::ReadOnly) -ne 0){[IO.File]::SetAttributes($item.FullName,[IO.FileAttributes]([int]$item.Attributes -band (-bnot [int][IO.FileAttributes]::ReadOnly)))};[IO.File]::Delete($item.FullName)}
}
function Invoke-ITDirectoryDelete([string]$path,[bool]$removeRoot) {
 $files=0;$folders=0;$active=$path
 try{
  $full=Get-ITDirectoryDeleteFullPath $path;Assert-ITDirectoryDeleteLocation $full $removeRoot;Assert-ITDirectoryDeleteNoLinks $full
  $target=Get-ITDirectoryDeleteItem $full
  if($null -eq $target){Write-Host ('[SKIP] 目录不存在，未删除：'+$full);return}
  if(-not $target.PSIsContainer){throw '目标是文件，不是文件夹'}
  $localization=Get-ITDirectoryLocalization $full
  if($removeRoot -and $localization -gt 0){throw '不能删除标准用户文件夹本身，请选择普通子文件夹'}
  $rootIni=Join-Path $full 'desktop.ini'
  $entries=New-Object 'Collections.Generic.List[object]';$stack=New-Object 'Collections.Generic.Stack[object]';$stack.Push([pscustomobject]@{Item=$target;Depth=0})
  while($stack.Count -gt 0){$node=$stack.Pop();$dir=$node.Item;$active=$dir.FullName;Assert-ITDirectoryDeleteNoLinks $dir.FullName;if($node.Depth -gt 128){throw '目录超过128层，预检停止，未删除'};$entries.Add($dir)
   foreach($childPath in [IO.Directory]::EnumerateFileSystemEntries($dir.FullName)){
    $child=Get-ITDirectoryDeleteItem $childPath;if($null -eq $child){continue}
    if(($child.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw ('目标树含链接/重解析点，预检停止，未删除：'+$child.FullName)}
    if(-not $removeRoot -and -not $child.PSIsContainer -and $child.FullName -ieq $rootIni){continue}
    if($child.PSIsContainer){$stack.Push([pscustomobject]@{Item=$child;Depth=$node.Depth+1})}else{$entries.Add($child)};if($entries.Count+$stack.Count -gt 200000){throw '目录超过20万项，预检停止，未删除'}
   }
   if($entries.Count+$stack.Count -gt 200000){throw '目录超过20万项，预检停止，未删除'}
  }
  Write-Host ($(if($removeRoot){'删除文件夹及全部内容：'}else{'清空内容并保留文件夹：'})+$full)
  for($i=$entries.Count-1;$i -ge 0;$i--){$saved=$entries[$i];if($i -eq 0 -and -not $removeRoot){continue};$active=$saved.FullName;Assert-ITDirectoryDeleteNoLinks $active;$now=Get-ITDirectoryDeleteItem $active;if($null -eq $now){continue}
   if([bool]$now.PSIsContainer -ne [bool]$saved.PSIsContainer){throw ('目标类型在运行中改变，停止：'+$active)}
   Remove-ITDirectoryDeleteEntry $now;if($now.PSIsContainer){$folders++}else{$files++}
  }
  Assert-ITDirectoryDeleteNoLinks $full;$after=Get-ITDirectoryDeleteItem $full
  if($removeRoot){if($null -ne $after){throw '删除后目标目录仍存在'}}else{if($null -eq $after -or -not $after.PSIsContainer){throw '无法确认保留的目标目录'};$remaining=@(Microsoft.PowerShell.Management\Get-ChildItem -LiteralPath $full -Force -ErrorAction Stop | Where-Object {$_.PSIsContainer -or $_.FullName -ine $rootIni})
   if($remaining.Count){throw '清理后仍有普通内容（可能被其他程序新建）'}
   if($localization -gt 0 -and -not $full.StartsWith('\\')){Restore-ITDirectoryLocalization $full $localization}}
  Write-Host ('[OK] 已删除文件 '+$files+' 个、文件夹 '+$folders+' 个；'+$(if($removeRoot){'目标文件夹已删除'}else{'目标文件夹已保留'}))
 }catch{$script:itAbortWorkflow=$true;throw ('目录清理未完成；已删除文件='+$files+'，文件夹='+$folders+'；已删除内容无法回滚；失败位置='+$active+'；'+$_.Exception.Message)}
}
";
    }
}
