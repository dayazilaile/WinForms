namespace WinForms
{
    public static partial class AutomationService
    {
        private const string AddressProvisioningScript=@"
function Get-ITProvisionAdapters { [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() }
function Get-ITProvisionHostName { [Environment]::MachineName }
function Read-ITProvisionInterfaces {
 $physical=@(Get-WmiObject -Class Win32_NetworkAdapter -Filter 'PhysicalAdapter = TRUE' -ErrorAction Stop)
 foreach($iface in (Get-ITProvisionAdapters)){
  if($iface.OperationalStatus -ne 'Up' -or $iface.GetPhysicalAddress().ToString() -notmatch '^[0-9A-F]{12}$'){continue}
  $id=[guid]::Empty
  if(-not [guid]::TryParse($iface.Id,[ref]$id)){continue}
  $hardware=@($physical | Where-Object {$_.GUID -and ([guid]$_.GUID) -eq $id})
  if($hardware.Count -eq 1){$iface}
 }
}
function Read-ITProvisionState($iface) {
 $props=$iface.GetIPProperties()
 $protocol=$props.GetIPv4Properties()
 if($null -eq $protocol){
  throw '无法读取网卡 IPv4 配置。'
 }
 $addresses=@($props.UnicastAddresses | Where-Object {$_.Address.AddressFamily -eq 'InterNetwork'})
 $gateways=@($props.GatewayAddresses | Where-Object {$_.Address.AddressFamily -eq 'InterNetwork'})
 return [pscustomobject]@{Index=$protocol.Index;Dhcp=$protocol.IsDhcpEnabled;Addresses=$addresses;Gateways=$gateways}
}
function Invoke-ITProvisionNetsh([string[]]$arguments) {
 & (Join-Path $env:SystemRoot 'System32\netsh.exe') @arguments | Out-Host
 if($LASTEXITCODE -ne 0){throw ('netsh 返回错误代码：'+$LASTEXITCODE)}
}
function Set-ITProvisionStatic([string]$name,[string]$ip,[string]$mask,[string]$gateway) {
 if($gateway.Length -eq 0){$gateway='none'}
 Invoke-ITProvisionNetsh @('interface','ipv4','set','address',('name='+$name),'source=static',('address='+$ip),('mask='+$mask),('gateway='+$gateway),'store=persistent')
}
function Confirm-ITProvisionRange([string]$ip,[string]$mask,[string]$gateway) {
 $bytes=[Net.IPAddress]::Parse($ip).GetAddressBytes()
 $bits=[Net.IPAddress]::Parse($mask).GetAddressBytes()
 $network=$true;$broadcast=$true
 for($i=0;$i -lt 4;$i++){
  $part=$bytes[$i] -band (255 -bxor $bits[$i])
  if($part -ne 0){$network=$false}
  if($part -ne (255 -bxor $bits[$i])){$broadcast=$false}
 }
 if($network -or $broadcast){throw ($ip+' 是网络或广播地址。')}
 if($gateway.Length -eq 0){return}
 if($ip -eq $gateway){throw ('IP 与网关冲突：'+$ip)}
 $router=[Net.IPAddress]::Parse($gateway).GetAddressBytes()
 for($i=0;$i -lt 4;$i++){
  if(($bytes[$i] -band $bits[$i]) -ne ($router[$i] -band $bits[$i])){throw '目标地址与网关分属不同子网。'}
 }
}
function Find-ITProvisionNeighbor([string]$ip,[string]$source) {
 if([string]::IsNullOrEmpty($source)){return ''}
 if(-not ('ITAddressProvisionArp' -as [type])){
   Add-Type -ErrorAction Stop -TypeDefinition @'
using System;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
public static class ITAddressProvisionArp {
 [DllImport(""iphlpapi.dll"", ExactSpelling=true)]
 private static extern uint SendARP(uint destination,uint source,[Out] byte[] address,ref uint length);
 public static string Probe(string ip,string source) {
  var probe=Task.Factory.StartNew<string>(delegate {
   var bytes=new byte[6]; uint count=6;
   uint status=SendARP(BitConverter.ToUInt32(IPAddress.Parse(ip).GetAddressBytes(),0),
                       BitConverter.ToUInt32(IPAddress.Parse(source).GetAddressBytes(),0),bytes,ref count);
   return status==0 && count==6 ? BitConverter.ToString(bytes).Replace(""-"","""") : """";
  });
  return probe.Wait(1000) ? probe.Result : """";
 }
}
'@
 }
 return [ITAddressProvisionArp]::Probe($ip,$source)
}
function Assert-ITProvisionAddress([string]$id,[string]$ip,[string]$mask,[string]$gateway) {
 $timer=[Diagnostics.Stopwatch]::StartNew()
 do {
  $matching=@(Get-ITProvisionAdapters | Where-Object {$_.Id -eq $id -and $_.OperationalStatus -eq 'Up'})
  if($matching.Count -ne 1){throw '核对期间所选网卡已断开。'}
  $state=Read-ITProvisionState $matching[0]
  $target=@($state.Addresses | Where-Object {$_.Address.ToString() -eq $ip})
  if(@($target | Where-Object {$_.DuplicateAddressDetectionState -eq 'Duplicate'}).Count){throw ('系统检测到重复 IP：'+$ip)}
  $gatewayOK=if($gateway){$state.Gateways.Count -eq 1 -and $state.Gateways[0].Address.ToString() -eq $gateway}else{$state.Gateways.Count -eq 0}
  $ok=-not $state.Dhcp -and $state.Addresses.Count -eq 1 -and $target.Count -eq 1 -and
      $target[0].IPv4Mask.ToString() -eq $mask -and $target[0].DuplicateAddressDetectionState -eq 'Preferred' -and $gatewayOK
  Start-Sleep -Milliseconds 400
 } while($timer.Elapsed.TotalSeconds -lt 10)
 if(-not $ok){throw '核对失败：静态 IPv4、掩码、网关或地址状态没有按预期生效。'}
}
function Get-ITProvisionPendingName {
 return (Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName' -Name ComputerName -ErrorAction Stop).ComputerName
}
function Invoke-ITAddressProvision([string]$Prefix,[string]$Mask,[string]$Gateway,[string]$AdapterName,[hashtable]$Assignments,[hashtable]$Reservations) {
 $changed=$false;$renameSubmitted=$false
 try {
  $interfaces=@(Read-ITProvisionInterfaces)
  $currentName=Get-ITProvisionHostName
  $hostName=$currentName
  $newName=''
  if($null -ne $Assignments){
   $candidates=@($interfaces | Where-Object {$Assignments.ContainsKey($_.GetPhysicalAddress().ToString())})
   if($candidates.Count -ne 1){throw '本机必须唯一匹配分配清单中的已连接物理网卡。未应用任何分配。'}
   $newName=[string]$Assignments[$candidates[0].GetPhysicalAddress().ToString()]
   $hostName=$newName
   $computer=@(Get-WmiObject -Class Win32_ComputerSystem -ErrorAction Stop)
   if($computer.Count -ne 1 -or $computer[0].PartOfDomain){throw '无法确认工作组状态，或此电脑已加入域。请按域管理流程改名。'}
   $pending=Get-ITProvisionPendingName
   if($pending -ine $currentName -and $pending -ine $newName){throw '本机已有其他待生效的主机名，请重启后核对。'}
  } elseif($AdapterName -eq '自动有线'){
   $candidates=@($interfaces | Where-Object {$_.NetworkInterfaceType -in @('Ethernet','FastEthernetT','FastEthernetFx','GigabitEthernet')})
  } else {
   $candidates=@($interfaces | Where-Object {$_.Name -ieq $AdapterName})
  }
  if($candidates.Count -ne 1){throw '未唯一匹配一块已连接的物理网卡，请填写准确网卡名。'}
  $adapter=$candidates[0];$mac=$adapter.GetPhysicalAddress().ToString()
  $suffix=[regex]::Match($hostName,'([0-9]{3})$')
  if(-not $suffix.Success){throw ('主机名末尾没有三位数字：'+$hostName)}
  $number=[int]$suffix.Groups[1].Value
  if($number -lt 1 -or $number -gt 254){throw ('主机名末三位只能是 001–254：'+$hostName)}
  $ip=$Prefix+'.'+$number
  Confirm-ITProvisionRange $ip $Mask $Gateway
  if($null -ne $Reservations -and $Reservations.ContainsKey($ip) -and $Reservations[$ip] -ne $mac){
   throw ('目标 IP 已列为保留或已分配给其他网卡：'+$ip)
  }
  foreach($other in (Get-ITProvisionAdapters)){
   if($other.Id -eq $adapter.Id){continue}
   if(@($other.GetIPProperties().UnicastAddresses | Where-Object {$_.Address.ToString() -eq $ip}).Count){
    throw ('本机其他网卡已占用目标 IP：'+$ip)
   }
  }
  $before=Read-ITProvisionState $adapter
  if($before.Addresses.Count -gt 1 -or $before.Gateways.Count -gt 1 -or (-not $before.Dhcp -and $before.Addresses.Count -ne 1)){
   throw '网卡的原 IPv4 配置包含多地址、多网关或无法安全恢复，已停止。'
  }
  $source=if($before.Addresses.Count -eq 1){$before.Addresses[0].Address.ToString()}else{''}
  if($source -ne $ip){
   $neighbor=Find-ITProvisionNeighbor $ip $source
   if($neighbor -and $neighbor -notin @($mac,'000000000000','FFFFFFFFFFFF')){throw ('检测到目标 IP 已由其他网卡使用：'+$ip)}
  }
  $beforeGateway=if($before.Gateways.Count -eq 1){$before.Gateways[0].Address.ToString()}else{''}
  if($before.Dhcp -or $source -ne $ip -or $before.Addresses[0].IPv4Mask.ToString() -ne $Mask -or $beforeGateway -ne $Gateway){
   Backup-Net
   $changed=$true
   Set-ITProvisionStatic $adapter.Name $ip $Mask $Gateway
  }
  Assert-ITProvisionAddress $adapter.Id $ip $Mask $Gateway
  if($newName -and $pending -ine $newName){
   $rename=$computer[0].Rename($newName,$null,$null)
   if($null -eq $rename -or $rename.ReturnValue -ne 0){throw ('修改主机名失败，Windows 返回：'+$rename.ReturnValue)}
   $renameSubmitted=$true
   if((Get-ITProvisionPendingName) -ine $newName){throw '改名请求已提交，但未能确认待生效名称；请检查系统后重启。'}
  }
  Write-Host ('IPv4 已核对：'+$ip+'，掩码 '+$Mask+'，网关 '+$(if($Gateway){$Gateway}else{'未设置'})+'。仅确认当前在线冲突检查。')
  if($newName -and $newName -ine $currentName){Write-Host ('主机名已排定为 '+$newName+'，请手动重启使其生效。')}
 } catch {
  $reason=$_.Exception.Message
  if($changed){
   try {
    if($before.Dhcp){Invoke-ITProvisionNetsh @('interface','ipv4','set','address',('name='+$adapter.Name),'source=dhcp','store=persistent')}
    else {Set-ITProvisionStatic $adapter.Name $source ($before.Addresses[0].IPv4Mask.ToString()) $beforeGateway}
    $reason+='；已请求恢复原 IPv4，请核对。'
   } catch {$reason+='；恢复原 IPv4 失败：'+$_.Exception.Message}
  }
  if($renameSubmitted){$reason+='；主机名可能已排定，请核对待生效名称。'}
  $script:itAbortWorkflow=$true
  throw $reason
 }
}
";
    }
}
