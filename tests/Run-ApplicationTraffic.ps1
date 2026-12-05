$ErrorActionPreference='Stop'
$folder=Join-Path (Split-Path $PSScriptRoot -Parent) 'build/generated-app-traffic'
$script:passed=0
function Assert-Traffic($value,[string]$message){if(-not $value){throw $message};$script:passed++;Write-Output ('PASS '+$message)}
function Expect-TrafficFailure([scriptblock]$work,[string]$message){$failed=$false;try{& $work}catch{$failed=$true};Assert-Traffic $failed $message}
foreach($name in @('helper.ps1','SendInput.ps1','Legacy.ps1','visible.ps1')){$tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $folder $name),[ref]$tokens,[ref]$errors);Assert-Traffic ($errors.Count -eq 0) ('Exact generated application traffic script parses: '+$name);if($name -eq 'helper.ps1'){Assert-Traffic (@($ast.EndBlock.Statements|Where-Object {$_ -isnot [Management.Automation.Language.FunctionDefinitionAst]}).Count -eq 0) 'Loading the helper only defines functions and makes no rule changes'}}
. (Join-Path $folder 'helper.ps1')
$script:application='D:\Programs\Demo.exe'
foreach($bad in @('demo.exe','\\host\share\a.exe','C:\a*.exe','C:\a[1].exe','C:\a.exe:stream.exe')){Expect-TrafficFailure {Get-ITTrafficPath $bad} ('Runtime also rejects ambiguous path: '+$bad)}
Assert-Traffic ((Get-ITTrafficKey $script:application) -ceq (Get-ITTrafficKey $script:application.ToUpperInvariant())) 'Stable application identity is insensitive to Windows path casing'
# Only OS boundaries are replaced below. The exact production rule operations remain intact.
$script:services=@{BFE='Running';MpsSvc='Running';Psched='Running'}
function Get-ITTrafficService([string]$name){if(-not $script:services.ContainsKey($name)){throw 'mock missing service'};return $script:services[$name]}
function New-ITTrafficRule {return [pscustomobject]@{Name='';Grouping='';Description='';ApplicationName='';Direction=0;Protocol=0;Profiles=0;InterfaceTypes='';Action=0;Enabled=$false;LocalAddresses='*';RemoteAddresses='*';LocalPorts='';RemotePorts='';ServiceName=''}}
function New-TrafficPolicy {
 $rules=[pscustomobject]@{Rows=(New-Object Collections.ArrayList);Adds=0;Removes=0;FailDirection=0;FailRemove=$false}
 $rules|Add-Member ScriptMethod Add {param($row);if($this.FailDirection -eq $row.Direction){throw 'mock add denied'};if(@($this.Rows|Where-Object {$_.Name -ieq $row.Name}).Count){throw 'mock duplicate name'};[void]$this.Rows.Add($row);$this.Adds++}
 $rules|Add-Member ScriptMethod Remove {param($name);if($this.FailRemove){throw 'mock remove denied'};foreach($row in @($this.Rows.ToArray())){if($row.Name -ieq $name){[void]$this.Rows.Remove($row);$this.Removes++}}}
 $policy=[pscustomobject]@{Rules=$rules;Enabled=@{1=$true;2=$true;4=$true};LocalPolicyModifyState=0;CurrentProfileTypes=4}
 $policy|Add-Member ScriptMethod FirewallEnabled {param($kind);return $this.Enabled[$kind]}
 return $policy
}
$script:policy=New-TrafficPolicy
function New-ITTrafficFirewall{return $script:policy}
function Get-ITTrafficFirewallRows($policy,[string]$prefix){return @($policy.Rules.Rows.ToArray()|Where-Object {$_.Name.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)})}
$script:testFile=Join-Path ([IO.Path]::GetTempPath()) ('app-traffic-sample-'+[Guid]::NewGuid()+'.exe');[IO.File]::WriteAllText($script:testFile,'harmless fixture - never executed')
# Literal existence is an OS boundary: use a disposable existing sample, not a real application.
function Test-Path {param([string]$LiteralPath,[string]$PathType);if($LiteralPath -eq $script:application){return [IO.File]::Exists($script:testFile)};return Microsoft.PowerShell.Management\Test-Path -LiteralPath $LiteralPath -PathType $PathType}
try{
 $key=Get-ITTrafficKey $script:application;$prefix='WinForms.AppBlock.v1.'+$key+'.'
 $text=Invoke-ITTrafficBlock $script:application $false
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 2 -and $script:policy.Rules.Adds -eq 2 -and $text.Contains('未实测')) 'Creates exactly both application-scoped directions and does not claim measured connectivity'
 Assert-Traffic (@($script:policy.Rules.Rows|Where-Object {$_.ApplicationName -ne $script:application -or $_.Action -ne 0 -or -not $_.Enabled}).Count -eq 0) 'Both rules block only the exact requested EXE path'
 $null=Invoke-ITTrafficBlock $script:application.ToUpperInvariant() $false
 Assert-Traffic ($script:policy.Rules.Adds -eq 2) 'Repeated block is idempotent'
 $foreign=New-ITTrafficRule;$foreign.Name='UserRule';[void]$script:policy.Rules.Rows.Add($foreign)
 $null=Invoke-ITTrafficBlock $script:application $true
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 1 -and $script:policy.Rules.Rows[0].Name -eq 'UserRule') 'Restore removes only toolkit-owned application rules'
 $null=Invoke-ITTrafficBlock $script:application $true
 Assert-Traffic ($script:policy.Rules.Removes -eq 2) 'Repeated restore leaves unrelated rules alone'
 $script:policy=New-TrafficPolicy;$script:policy.Rules.FailDirection=2
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Second-direction failure is reported'
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 0) 'Failed create rolls back only the first newly-created direction'
 $script:policy=New-TrafficPolicy;$null=Invoke-ITTrafficBlock $script:application $false;[void]$script:policy.Rules.Rows.Add($script:policy.Rules.Rows[0]);$adds=$script:policy.Rules.Adds
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Duplicate owned rule names are rejected before mutation'
 Assert-Traffic ($script:policy.Rules.Adds -eq $adds) 'Duplicate-name rejection creates no extra direction'
 $script:policy=New-TrafficPolicy;$script:policy.Rules.FailDirection=2;$script:policy.Rules.FailRemove=$true
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Incomplete firewall rollback is reported rather than completion'
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 1) 'Partial rollback retains visible residual rule for later inspection'
 $script:policy=New-TrafficPolicy;$script:policy.Enabled[4]=$false
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Disabled profile refuses false block success'
 Assert-Traffic ($script:policy.Rules.Adds -eq 0) 'Disabled firewall preflight creates no rule and does not enable the profile'
 $script:policy=New-TrafficPolicy;$script:policy.CurrentProfileTypes=2;$script:policy.Enabled[1]=$false;$script:policy.Enabled[4]=$false
 $text=Invoke-ITTrafficBlock $script:application $false
 Assert-Traffic ($script:policy.Rules.Adds -eq 2 -and $text.Contains('当前活动')) 'Only active private profile needs enabling; inactive domain/public stay unchanged'
 Assert-Traffic (-not $script:policy.Enabled[1] -and -not $script:policy.Enabled[4]) 'Inactive firewall configurations are never automatically enabled'
 $script:policy=New-TrafficPolicy;$script:policy.CurrentProfileTypes=6;$script:policy.Enabled[4]=$false
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Both simultaneous active profiles must be enabled'
 Assert-Traffic ($script:policy.Rules.Adds -eq 0) 'Disabled active profile cannot get false block success'
 $script:policy=New-TrafficPolicy;$script:policy.CurrentProfileTypes=0
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'No active profile is reported accurately'
 $script:policy=New-TrafficPolicy;$script:policy.LocalPolicyModifyState=1
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Organization override refuses application writes'
 $script:policy=New-TrafficPolicy;$script:services.MpsSvc='Stopped'
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'Stopped firewall service is not silently enabled'
 Assert-Traffic ($script:policy.Rules.Adds -eq 0) 'Stopped service causes zero mutation'
 $script:services.MpsSvc='Running';$script:policy=New-TrafficPolicy;$null=Invoke-ITTrafficBlock $script:application $false;$script:policy.Rules.Rows[0].ApplicationName='D:\Other.exe'
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $true} 'Foreign or modified same-name application rule cannot be deleted'
 Assert-Traffic ($script:policy.Rules.Removes -eq 0) 'Ownership conflict is validated for all rules before deleting any'
 $script:policy=New-TrafficPolicy;$null=Invoke-ITTrafficBlock $script:application $false;$script:policy.Rules.Rows[0].Enabled=$false
 Expect-TrafficFailure {Invoke-ITTrafficBlock $script:application $false} 'A manually disabled existing rule is not overwritten'
 $script:policy=New-TrafficPolicy;$null=Invoke-ITTrafficBlock $script:application $false;$script:services.MpsSvc='Stopped';$null=Invoke-ITTrafficBlock $script:application $true
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 0) 'Existing rule restore does not require enabling a stopped firewall'
 $script:services.MpsSvc='Running'
 $script:qos=@();$script:qosAdds=0;$script:qosRemoves=0;$script:qosSets=0;$script:qosAvailable=$true;$script:wrongRate=$false;$script:setWrongOnce=$false
 function Assert-ITTrafficQos {if(-not $script:qosAvailable){throw 'mock missing QoS'}}
 function Assert-ITTrafficQosCommands([bool]$removeOnly){if(-not $script:qosAvailable){throw 'mock missing QoS commands'}}
 function Get-ITTrafficQos {return $script:qos}
 function New-ITTrafficQos([string]$name,[string]$path,[UInt64]$bits){$script:qosAdds++;$script:qos+=,[pscustomobject]@{Name=$name;AppPathNameMatchCondition=$path;Precedence=170;NetworkProfile='All';IPProtocolMatchCondition='Both';ThrottleRateAction=$(if($script:wrongRate){$bits+1}else{$bits})}}
 function Set-ITTrafficQos([string]$name,[UInt64]$bits){$script:qosSets++;foreach($row in $script:qos){if($row.Name -eq $name){$row.ThrottleRateAction=if($script:setWrongOnce){$script:setWrongOnce=$false;$bits+1}else{$bits}}}}
 function Remove-ITTrafficQos([string]$name){$script:qosRemoves++;$script:qos=@($script:qos|Where-Object {$_.Name -ne $name})}
 $text=Invoke-ITTrafficLimit $script:application 1250000 $false
 Assert-Traffic ($script:qos.Count -eq 1 -and $script:qos[0].ThrottleRateAction -eq 1250000 -and $text.Contains('不限制下载') -and $text.Contains('重启后失效')) 'Upload limit is exact, explicitly temporary and never marketed as download control'
 $null=Invoke-ITTrafficLimit $script:application 1250000 $false
 Assert-Traffic ($script:qosAdds -eq 1 -and $script:qosSets -eq 0) 'Repeated same upload limit is idempotent'
 $null=Invoke-ITTrafficLimit $script:application 2000000 $false
 Assert-Traffic ($script:qosSets -eq 1 -and $script:qos[0].ThrottleRateAction -eq 2000000) 'Owned limit update changes only its rate'
 $script:setWrongOnce=$true
 Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application 3000000 $false} 'Mismatched active rate fails verification'
 Assert-Traffic ($script:qos[0].ThrottleRateAction -eq 2000000) 'Failed update restores prior owned upload value'
 $script:qos[0].AppPathNameMatchCondition='D:\Other.exe'
 Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application 0 $true} 'QoS collision cannot delete another application policy'
 $script:qos=@();$script:qosAvailable=$false
 Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application 1000000 $false} 'Unavailable QoS reports failure'
 $script:qosAvailable=$true;$script:wrongRate=$true
 Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application 1000000 $false} 'New policy with wrong stored rate fails'
 Assert-Traffic ($script:qos.Count -eq 0) 'Failed new limit verification removes its own new policy'
 $script:wrongRate=$false;$script:qos=@([pscustomobject]@{Name='OtherPolicy';AppPathNameMatchCondition='Demo.exe';ThrottleRateAction=4000000})
 $before=$script:qosAdds
 Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application 1000000 $false} 'Potential overlapping policy is reported rather than overridden'
 Assert-Traffic ($script:qosAdds -eq $before -and $script:qos[0].Name -eq 'OtherPolicy') 'QoS conflict leaves existing policy unchanged'
 $script:qos=@();$null=Invoke-ITTrafficLimit $script:application 1000000 $false;$null=Invoke-ITTrafficLimit $script:application 0 $true;$null=Invoke-ITTrafficLimit $script:application 0 $true
 Assert-Traffic ($script:qos.Count -eq 0) 'Cancel upload policy is scoped and idempotent'
 foreach($bits in @([UInt64]0,[UInt64]9999,[UInt64]100000000001)){Expect-TrafficFailure {Invoke-ITTrafficLimit $script:application $bits $false} ('Runtime rejects invalid upload rate '+$bits)}
 function Assert-ITTrafficAdmin {throw 'mock admin denied'}
 function Get-ITTrafficPath([string]$value){return $value}
 Expect-TrafficFailure {Invoke-ITAppTraffic '禁止应用联网' $script:application 0} 'No privilege attempt occurs after administrator check fails'
 Expect-TrafficFailure {Invoke-ITAppTraffic '双向限速' $script:application 1000000} 'Unsupported bidirectional operation is explicitly rejected'
 function Assert-ITTrafficAdmin {}
 $script:policy=New-TrafficPolicy
 $text=Invoke-ITAppTraffic '禁止应用联网' $script:application 0
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 2 -and $text.Contains('规则已保存')) 'Public dispatcher acquires a real harmless mutex before mocked rule creation'
 $null=Invoke-ITAppTraffic '恢复应用联网' $script:application 0
 Assert-Traffic ($script:policy.Rules.Rows.Count -eq 0) 'Dispatcher releases its mutex so the following restore can run'
 $read=Invoke-ITAppTraffic '检测应用网络组件' '' 0
 Assert-Traffic ($read.Contains('下载/双向限速') -and $read.Contains('仅检测')) 'Read-only inspection reports feature boundary without requesting admin'
 # Inventory must be read-only and refuse modified rules before returning actionable rows.
 $script:policy=New-TrafficPolicy;$script:qos=@();$script:qosAvailable=$true
 $null=Invoke-ITTrafficBlock $script:application $false
 $null=Invoke-ITTrafficLimit $script:application 1250000 $false
 $script:policy.Rules.Rows[0].Enabled=$false;$adds=$script:policy.Rules.Adds;$removes=$script:policy.Rules.Removes;$qAdds=$script:qosAdds;$qRemoves=$script:qosRemoves
 function Read-InventoryCells($lines){return @($lines|Where-Object {$_ -like 'ITRESTRICT|*'}|ForEach-Object {$parts=$_.Split('|');,@($parts[1..5]|ForEach-Object {[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_))})})}
 $inventory=@(Read-InventoryCells @(Get-ITTrafficInventory))
 Assert-Traffic (@($inventory|Where-Object {$_[0] -eq 'Firewall' -and $_[3] -eq 'partial'}).Count -eq 1) 'Inventory accurately shows partially enabled owned firewall rules'
 Assert-Traffic (@($inventory|Where-Object {$_[0] -eq 'Upload' -and $_[2] -eq '1.25'}).Count -eq 1) 'Inventory preserves exact owned upload speed for later re-enable'
 Assert-Traffic ($script:policy.Rules.Adds -eq $adds -and $script:policy.Rules.Removes -eq $removes -and $script:qosAdds -eq $qAdds -and $script:qosRemoves -eq $qRemoves) 'Refreshing inventory changes no rule or policy'
 $script:policy.Rules.Rows[0].RemoteAddresses='192.0.2.9'
 $inventory=@(Read-InventoryCells @(Get-ITTrafficInventory))
 Assert-Traffic (@($inventory|Where-Object {$_[0] -eq 'Status' -and $_[1] -eq 'Firewall' -and $_[3] -eq 'error'}).Count -eq 1 -and @($inventory|Where-Object {$_[0] -eq 'Firewall'}).Count -eq 0) 'Modified firewall scope rejects its whole inventory without adopting unsafe rows'
 $script:qos[0].Name='ForeignPolicy';$inventory=@(Read-InventoryCells @(Get-ITTrafficInventory))
 Assert-Traffic (@($inventory|Where-Object {$_[0] -eq 'Upload'}).Count -eq 0) 'Other software upload policies do not appear as controllable rows'
 $script:qosAvailable=$false;$inventory=@(Read-InventoryCells @(Get-ITTrafficInventory))
 Assert-Traffic (@($inventory|Where-Object {$_[0] -eq 'Status' -and $_[1] -eq 'Upload' -and $_[3] -eq 'error'}).Count -eq 1) 'Unsupported QoS is explicit, never false complete clearing'
}finally{[IO.File]::Delete($script:testFile)}
Write-Output ('APPLICATION TRAFFIC SCRIPT TOTAL PASS '+$script:passed)
$global:LASTEXITCODE=0
