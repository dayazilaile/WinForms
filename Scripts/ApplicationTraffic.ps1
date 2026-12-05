# WinForms ApplicationTraffic v1 - definitions only; explicit selected application.
function Get-ITTrafficPath([string]$value) {
 if([string]::IsNullOrWhiteSpace($value) -or $value -notmatch '^[A-Za-z]:\\' -or $value -match '[\x00-\x1f*?%\[\]"<>|]' -or $value.Substring(2).Contains(':') -or $value -notmatch '(?i)\.exe$'){throw '请选择本地盘符下的完整EXE路径，不使用通配符、环境变量、UNC或快捷方式'}
 return [IO.Path]::GetFullPath($value)
}
function Get-ITTrafficKey([string]$path) {
 $hash=[Security.Cryptography.SHA256]::Create()
 try{return [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($path.ToUpperInvariant()))).Replace('-','')}finally{$hash.Dispose()}
}
function Assert-ITTrafficAdmin {
 $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
 try{if(-not (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw '修改应用网络规则需要管理员权限，请自行以管理员运行；未自动更改权限'}}finally{$identity.Dispose()}
}
function Get-ITTrafficLock([string]$key) {return New-Object Threading.Mutex($false,('Global\WinForms.AppTraffic.v1.'+$key))}
function Get-ITTrafficService([string]$name) {Add-Type -AssemblyName System.ServiceProcess -ErrorAction Stop;$service=New-Object System.ServiceProcess.ServiceController($name);try{return [string]$service.Status}finally{$service.Dispose()}}
function New-ITTrafficFirewall {return New-Object -ComObject HNetCfg.FwPolicy2 -ErrorAction Stop}
function New-ITTrafficRule {return New-Object -ComObject HNetCfg.FWRule -ErrorAction Stop}
function Release-ITTrafficCom($value) {if($null -ne $value -and [Runtime.InteropServices.Marshal]::IsComObject($value)){try{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($value)}catch [Runtime.InteropServices.InvalidComObjectException]{}}}
function Assert-ITTrafficFirewall($policy) {
 foreach($serviceName in @('BFE','MpsSvc')){if((Get-ITTrafficService $serviceName) -ne 'Running'){throw ('Windows防火墙所需服务未运行：'+$serviceName+'；未自动启用，不会宣称已禁网')}}
 $active=[int]$policy.CurrentProfileTypes
 if($active -lt 1 -or ($active -band 7) -ne $active){throw ('无法读取有效的当前网络防火墙配置：'+$active+'；未更改全局配置')}
 $names=@{1='域';2='专用';4='公用'}
 foreach($profileKind in @(1,2,4)){if(($active -band $profileKind) -ne 0 -and -not $policy.FirewallEnabled($profileKind)){throw ('当前活动的'+$names[$profileKind]+'防火墙未启用；活动配置掩码='+$active+'。未修改全局配置，不能确认禁网生效')}}
 if([int]$policy.LocalPolicyModifyState -ne 0){throw '组织策略/防火墙模式限制本地规则，未更改'}
}
function Get-ITTrafficFirewallRows($policy,[string]$prefix) {
 $rows=@();$collection=$policy.Rules
 try{foreach($row in $collection){if(([string]$row.Name).StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$rows+=,$row}else{Release-ITTrafficCom $row}}}finally{Release-ITTrafficCom $collection}
 return $rows
}
function Assert-ITTrafficOwnedRule($row,[string]$path,[string]$prefix) {
 $direction=[int]$row.Direction
 if($direction -notin @(1,2) -or [string]$row.Name -cne ($prefix+$direction) -or [string]$row.Grouping -cne 'WinForms-AppTraffic-v1' -or [string]$row.Description -ine ('WinForms-AppTraffic-v1|'+$path) -or [string]$row.ApplicationName -ine $path -or [int]$row.Action -ne 0 -or [int]$row.Protocol -ne 256 -or [int]$row.Profiles -ne 2147483647 -or [string]$row.InterfaceTypes -ine 'All'){throw '同名防火墙规则不符合本工具标识或已被修改，拒绝覆盖/删除'}
 foreach($field in @('LocalAddresses','RemoteAddresses','ServiceName')){if(-not [string]::IsNullOrEmpty([string]$row.$field) -and [string]$row.$field -ne '*'){throw ('同名防火墙规则附加条件已变更：'+$field)}}
}
function Invoke-ITTrafficBlock([string]$path,[bool]$remove) {
 $policy=$null;$rows=@();$created=@();$prefix='WinForms.AppBlock.v1.'+(Get-ITTrafficKey $path)+'.'
 try{
  $policy=New-ITTrafficFirewall
  $rows=@(Get-ITTrafficFirewallRows $policy $prefix)
  if($rows.Count -gt 2 -or @($rows|Group-Object Name|Where-Object {$_.Count -gt 1}).Count){throw '同名规则重复/异常，未操作'}
  foreach($row in $rows){Assert-ITTrafficOwnedRule $row $path $prefix}
  if($remove){
   foreach($row in $rows){$policy.Rules.Remove([string]$row.Name)}
   $after=@(Get-ITTrafficFirewallRows $policy $prefix);try{if($after.Count){throw '部分禁网规则可能已移除，但仍有残留，请重新检测'}}finally{foreach($row in $after){Release-ITTrafficCom $row}}
   return '本工具的该EXE入站/出站禁网规则已移除（或原本不存在）；其他规则仍有效，不保证应用已能联网'
  }
  Assert-ITTrafficFirewall $policy
  foreach($row in $rows){if(-not $row.Enabled){throw '本工具的已有规则被停用，未擅自覆盖；请先恢复本工具规则再重新禁止'}}
  if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw '目标EXE不存在，未创建规则'}
  foreach($direction in @(1,2)){
   if(@($rows|Where-Object {[int]$_.Direction -eq $direction}).Count){continue}
   $rule=New-ITTrafficRule
   try{
    $rule.Name=$prefix+$direction;$rule.Grouping='WinForms-AppTraffic-v1';$rule.Description='WinForms-AppTraffic-v1|'+$path;$rule.ApplicationName=$path;$rule.Direction=$direction;$rule.Protocol=256;$rule.Profiles=2147483647;$rule.InterfaceTypes='All';$rule.Action=0;$rule.Enabled=$true
    $policy.Rules.Add($rule);$created+=,[string]$rule.Name
   }finally{Release-ITTrafficCom $rule}
  }
  $after=@(Get-ITTrafficFirewallRows $policy $prefix)
  try{if($after.Count -ne 2){throw '入站/出站规则数量核验不符'};foreach($row in $after){Assert-ITTrafficOwnedRule $row $path $prefix;if(-not $row.Enabled){throw '禁网规则未启用'}};Assert-ITTrafficFirewall $policy}finally{foreach($row in $after){Release-ITTrafficCom $row}}
  return 'Windows防火墙入站/出站阻止规则已保存并核对，当前活动网络配置已启用；未自动启用其他配置。切换网络配置后需重新检测；未实测流量，子进程EXE需分别设置'
 }catch{
  $failure=$_.Exception.Message;$rollback=@()
  foreach($name in $created){try{$check=@(Get-ITTrafficFirewallRows $policy $prefix|Where-Object {[string]$_.Name -ceq $name});try{if($check.Count -ne 1){throw '找不到唯一新建规则'};Assert-ITTrafficOwnedRule $check[0] $path $prefix;$policy.Rules.Remove($name)}finally{foreach($row in $check){Release-ITTrafficCom $row}}}catch{$rollback+=,$_.Exception.Message}}
  if($rollback.Count){$failure+='；回退不完整：'+($rollback -join '；')};throw $failure
 }finally{foreach($row in $rows){Release-ITTrafficCom $row};Release-ITTrafficCom $policy}
}
function Assert-ITTrafficQosCommands([bool]$removeOnly) {
 $commands=@('Get-NetQosPolicy','Remove-NetQosPolicy');if(-not $removeOnly){$commands+=@('New-NetQosPolicy','Set-NetQosPolicy')}
 foreach($commandName in $commands){if(-not (Get-Command ('NetQos\'+$commandName) -ErrorAction SilentlyContinue)){throw '系统没有完整NetQos命令；Win7及精简系统可能不支持，不安装组件、不修改注册表冒充限速'}}
}
function Assert-ITTrafficQos {
 Assert-ITTrafficQosCommands $false
 if((Get-ITTrafficService 'Psched') -ne 'Running'){throw 'QoS数据包计划程序Psched未运行，未自动启用'}
 if(-not (Get-Command 'NetAdapter\Get-NetAdapterBinding' -ErrorAction SilentlyContinue)){throw '缺少读取QoS网卡绑定的系统接口，不能确认限速组件'}
 $bindings=@(NetAdapter\Get-NetAdapterBinding -ComponentID ms_pacer -ErrorAction Stop)
 if(-not @($bindings|Where-Object {$_.Enabled}).Count){throw '未发现启用的QoS网卡绑定，未设置限速'}
}
function Get-ITTrafficQos {return @(NetQos\Get-NetQosPolicy -PolicyStore ActiveStore -ErrorAction Stop)}
function New-ITTrafficQos([string]$name,[string]$path,[UInt64]$bits) {NetQos\New-NetQosPolicy -Name $name -PolicyStore ActiveStore -AppPathNameMatchCondition $path -IPProtocolMatchCondition Both -NetworkProfile All -Precedence 170 -ThrottleRateActionBitsPerSecond $bits -Confirm:$false -ErrorAction Stop|Out-Null}
function Set-ITTrafficQos([string]$name,[UInt64]$bits) {NetQos\Set-NetQosPolicy -Name $name -PolicyStore ActiveStore -ThrottleRateActionBitsPerSecond $bits -Confirm:$false -ErrorAction Stop|Out-Null}
function Remove-ITTrafficQos([string]$name) {NetQos\Remove-NetQosPolicy -Name $name -PolicyStore ActiveStore -Confirm:$false -ErrorAction Stop|Out-Null}
function Assert-ITTrafficOwnedQos($row,[string]$name,[string]$path) {
 if([string]$row.Name -cne $name -or [string]$row.AppPathNameMatchCondition -ine $path -or [int]$row.Precedence -ne 170 -or [string]$row.NetworkProfile -ne 'All' -or [string]$row.IPProtocolMatchCondition -ne 'Both'){throw '同名QoS策略不属于本工具或条件被修改，拒绝覆盖/移除'}
 foreach($field in @('UserMatchCondition','IPSrcPrefixMatchCondition','IPDstPrefixMatchCondition','URIMatchCondition','TemplateMatchCondition')){if(-not [string]::IsNullOrEmpty([string]$row.$field) -and [string]$row.$field -ne 'None'){throw '同名QoS策略存在额外匹配条件，未更改'}}
 foreach($field in @('IPPortMatchCondition','IPSrcPortStartMatchCondition','IPSrcPortEndMatchCondition','IPDstPortStartMatchCondition','IPDstPortEndMatchCondition','NetDirectPortMatchCondition','MinBandwidthWeightAction')){if([long]$row.$field -ne 0){throw '同名QoS策略的端口/带宽条件被修改'}}
 foreach($field in @('DSCPAction','PriorityValue8021Action')){if($null -ne $row.$field -and [int]$row.$field -ne -1){throw '同名QoS策略增加了本工具之外的动作，未更改'}}
 if($null -eq $row.ThrottleRateAction){throw '无法读取QoS限速值，未更改'}
}
function Invoke-ITTrafficLimit([string]$path,[UInt64]$bits,[bool]$remove) {
 if($remove){Assert-ITTrafficQosCommands $true}else{Assert-ITTrafficQos}
 $name='WinForms.AppUpload.v1.'+(Get-ITTrafficKey $path);$all=@(Get-ITTrafficQos);$own=@($all|Where-Object {[string]$_.Name -ieq $name})
 if($own.Count -gt 1){throw '同名QoS策略重复，未更改'}
 foreach($row in $own){Assert-ITTrafficOwnedQos $row $name $path}
 if($remove){if($own.Count){Remove-ITTrafficQos $name};if(@(Get-ITTrafficQos|Where-Object {[string]$_.Name -ieq $name}).Count){throw 'QoS移除后仍有残留，未确认完成'};return '本工具的该EXE临时上传限速策略已移除（或原本不存在）；其他QoS策略保持'}
 if($bits -lt 10000 -or $bits -gt 100000000000){throw '上传上限须为0.01至100000 Mb/s'}
 if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw '目标EXE不存在，未设置限速'}
 foreach($row in $all){if([string]$row.Name -ieq $name){continue};$app=[string]$row.AppPathNameMatchCondition;if([string]::IsNullOrWhiteSpace($app) -or $app -ieq $path -or $path -like $app -or [IO.Path]::GetFileName($path.Replace('\','/')) -like $app){throw ('存在可能重叠的QoS策略，未更改：'+$row.Name)}}
 $created=$false;$changed=$false;$old=[UInt64]0
 try{
  if($own.Count){$old=[UInt64]$own[0].ThrottleRateAction;if($old -ne $bits){$changed=$true;Set-ITTrafficQos $name $bits}}
  else{New-ITTrafficQos $name $path $bits;$created=$true}
  $after=@(Get-ITTrafficQos|Where-Object {[string]$_.Name -ieq $name});if($after.Count -ne 1){throw '活动QoS策略未能读取唯一记录'};Assert-ITTrafficOwnedQos $after[0] $name $path;if([UInt64]$after[0].ThrottleRateAction -ne $bits){throw 'QoS上限与请求不符'}
  return ('临时上传QoS策略已写入活动存储并核对，上限 '+$bits+' bit/s；重启后失效。仅上传，不限制下载；实际速率与协议/网卡支持仍需测试，新连接/重启应用后核对')
 }catch{
  $failure=$_.Exception.Message
  if($created -or $changed){try{$current=@(Get-ITTrafficQos|Where-Object {[string]$_.Name -ieq $name});if($current.Count -eq 1){Assert-ITTrafficOwnedQos $current[0] $name $path;if($created){Remove-ITTrafficQos $name}else{Set-ITTrafficQos $name $old}}elseif($changed){throw '原QoS策略已丢失，无法自动恢复'}}catch{$failure+='；回退未确认：'+$_.Exception.Message}}
  throw $failure
 }
}
function Get-ITTrafficStatus([string]$path) {
 $lines=@('仅检测组件/规则，不证明实际流量效果。下载/双向限速：系统原生按应用方案不提供。')
 foreach($serviceName in @('BFE','MpsSvc','Psched')){try{$lines+=($serviceName+'：'+(Get-ITTrafficService $serviceName))}catch{$lines+=($serviceName+'：读取失败/缺失，'+$_.Exception.Message)}}
 $policy=$null;$rows=@()
 try{$policy=New-ITTrafficFirewall;$lines+=('当前活动防火墙配置掩码：'+$policy.CurrentProfileTypes);foreach($profileKind in @(1,2,4)){$lines+=('防火墙配置 '+$profileKind+' 启用：'+$policy.FirewallEnabled($profileKind))};$lines+=('本地规则修改状态：'+$policy.LocalPolicyModifyState);if($path){$prefix='WinForms.AppBlock.v1.'+(Get-ITTrafficKey $path)+'.';$rows=@(Get-ITTrafficFirewallRows $policy $prefix);foreach($row in $rows){Assert-ITTrafficOwnedRule $row $path $prefix;$lines+=('本工具禁网规则：'+$row.Name+'；启用='+$row.Enabled)};if(-not $rows.Count){$lines+='本工具该应用禁网规则：无'}}}catch{$lines+=('防火墙不可用/规则异常：'+$_.Exception.Message)}finally{foreach($row in $rows){Release-ITTrafficCom $row};Release-ITTrafficCom $policy}
 try{Assert-ITTrafficQos;$lines+='上传QoS命令/组件：可查询；不代表实际限速已生效';if($path){$name='WinForms.AppUpload.v1.'+(Get-ITTrafficKey $path);$own=@(Get-ITTrafficQos|Where-Object {[string]$_.Name -ieq $name});foreach($row in $own){Assert-ITTrafficOwnedQos $row $name $path;$lines+=('本工具上传策略：'+$row.ThrottleRateAction+' bit/s，重启前有效')};if(-not $own.Count){$lines+='本工具该应用上传策略：无'}}}catch{$lines+=('上传QoS不可用/策略异常：'+$_.Exception.Message)}
 return $lines -join [Environment]::NewLine
}
function Invoke-ITAppTraffic([string]$operation,[string]$value,[UInt64]$bits=0) {
 $allowed=@('WFP禁止应用联网','WFP恢复应用联网','检测应用网络组件','禁止应用联网','恢复应用联网','限制应用上传','取消应用上传限速')
 if($operation -notin $allowed){throw '未知应用网络操作'}
 $path='';if(-not [string]::IsNullOrWhiteSpace($value)){$path=Get-ITTrafficPath $value}
 if($operation -eq '检测应用网络组件'){return Get-ITTrafficStatus $path}
 if(-not $path){throw '目标EXE路径不能为空'}
 Assert-ITTrafficAdmin
 $mutex=Get-ITTrafficLock (Get-ITTrafficKey $path);$held=$false
 try{try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true};if(-not $held){throw '同一应用正在执行网络设置，请稍后重试'}
  switch($operation){
   'WFP禁止应用联网'{Initialize-ITWfp;return [WinForms.WfpNativeApi]::Apply($path,$false)}
   'WFP恢复应用联网'{Initialize-ITWfp;return [WinForms.WfpNativeApi]::Apply($path,$true)}
   '禁止应用联网'{return Invoke-ITTrafficBlock $path $false}
   '恢复应用联网'{return Invoke-ITTrafficBlock $path $true}
   '限制应用上传'{return Invoke-ITTrafficLimit $path $bits $false}
   '取消应用上传限速'{return Invoke-ITTrafficLimit $path 0 $true}
  }
 }finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose()}
}

# Read-only enumeration; mutation still uses the exact per-path ownership checks above.
function Write-ITTrafficInventoryRow([string]$kind,[string]$path,[string]$rate,[string]$state,[string]$detail) {
 $fields=@($kind,$path,$rate,$state,$detail)|ForEach-Object {[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_))}
 Write-Output ('ITRESTRICT|'+($fields -join '|'))
}
function Get-ITTrafficInventory {
 $policy=$null;$rows=@();$out=@()
 try{
  $policy=New-ITTrafficFirewall;$groups=@{}
  $rows=@(Get-ITTrafficFirewallRows $policy 'WinForms.AppBlock.v1.')
  foreach($row in $rows){$path=Get-ITTrafficPath ([string]$row.ApplicationName);$prefix='WinForms.AppBlock.v1.'+(Get-ITTrafficKey $path)+'.';Assert-ITTrafficOwnedRule $row $path $prefix;if(-not $groups.ContainsKey($path)){$groups[$path]=@()};$groups[$path]+=,$row}
  foreach($path in $groups.Keys){$items=@($groups[$path]);if($items.Count -gt 2 -or @($items|Group-Object Name|Where-Object {$_.Count -gt 1}).Count){throw '本工具防火墙规则重复/异常，拒绝批量操作'};$on=@($items|Where-Object {$_.Enabled}).Count;$state=if($items.Count -eq 2 -and $on -eq 2){'on'}elseif($on -eq 0){'off'}else{'partial'};$out+=@(Write-ITTrafficInventoryRow 'Firewall' $path '' $state ('规则='+$items.Count+'/2；启用='+$on+'；实际流量未测'))}
  $out;Write-ITTrafficInventoryRow 'Status' 'Firewall' '' 'ok' ''
 }catch{Write-ITTrafficInventoryRow 'Status' 'Firewall' '' 'error' $_.Exception.Message}finally{foreach($row in $rows){Release-ITTrafficCom $row};Release-ITTrafficCom $policy}
 try{
  Assert-ITTrafficQosCommands $true;$out=@();$seen=@{}
  foreach($row in @(Get-ITTrafficQos)){
   if(-not ([string]$row.Name).StartsWith('WinForms.AppUpload.v1.',[StringComparison]::OrdinalIgnoreCase)){continue}
   $path=Get-ITTrafficPath ([string]$row.AppPathNameMatchCondition);$name='WinForms.AppUpload.v1.'+(Get-ITTrafficKey $path);Assert-ITTrafficOwnedQos $row $name $path
   if($seen.ContainsKey($name)){throw '本工具QoS策略重复，拒绝批量操作'};$seen[$name]=$true
   $bits=[UInt64]$row.ThrottleRateAction;if($bits -lt 10000 -or $bits -gt 100000000000 -or $bits%10000 -ne 0){throw '本工具QoS速率超出可恢复范围，拒绝批量操作'}
   $rate=([decimal]$bits/1000000).ToString([Globalization.CultureInfo]::InvariantCulture)
   $out+=@(Write-ITTrafficInventoryRow 'Upload' $path $rate 'on' '临时上传限速；重启失效；实际流量未测')
  }
  $out;Write-ITTrafficInventoryRow 'Status' 'Upload' '' 'ok' ''
 }catch{Write-ITTrafficInventoryRow 'Status' 'Upload' '' 'error' $_.Exception.Message}
}
