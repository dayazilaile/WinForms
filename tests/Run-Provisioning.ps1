$ErrorActionPreference='Stop'
$fixtures=Join-Path (Split-Path $PSScriptRoot -Parent) 'build/generated-provisioning'
$tests=0
function Check($condition,[string]$name){if(-not $condition){throw $name};$script:tests++;Write-Host ('PASS '+$name)}
foreach($engine in @('SendInput','Legacy')){
 $tokens=$null;$errors=$null
 $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $fixtures ($engine+'.ps1')),[ref]$tokens,[ref]$errors)
 Check ($errors.Count -eq 0) ('Exact '+$engine+' payload parses: '+($errors -join ','))
 if($engine -eq 'SendInput'){
  $functions=$ast.FindAll({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -match '^(Get|Read|Invoke|Confirm|Find|Set|Assert)-ITProvision|^Invoke-ITAddressProvision$'},$true)
  . ([scriptblock]::Create(($functions.Extent.Text -join [Environment]::NewLine)))
 }
}
$script:changes=New-Object 'Collections.Generic.List[string]'
$script:backup=0
$script:hostname='PC-023'
$script:pending='PC-023'
$script:domain=$false
$script:ip='192.168.30.10'
$script:failReadback=$false
$script:arp=''
$script:renames=0
$script:adapters=@()
$one=[pscustomobject]@{Id='fixture-adapter';Name='Ethernet';NetworkInterfaceType='Ethernet';OperationalStatus='Up'}
$one | Add-Member ScriptMethod GetPhysicalAddress { [Net.NetworkInformation.PhysicalAddress]::Parse('0200000000FF') }
function Read-ITProvisionInterfaces { $script:adapters }
function Get-ITProvisionAdapters { $script:adapters }
function Get-ITProvisionHostName { $script:hostname }
function Get-ITProvisionPendingName { $script:pending }
function Get-WmiObject {
 $computer=[pscustomobject]@{PartOfDomain=$script:domain}
 $computer | Add-Member ScriptMethod Rename {param($name,$unused1,$unused2) $script:pending=$name;$script:renames++;[pscustomobject]@{ReturnValue=0} }
 $computer
}
function Read-ITProvisionState($iface){
 [pscustomobject]@{Dhcp=$false;Addresses=@([pscustomobject]@{Address=[Net.IPAddress]::Parse($script:ip);IPv4Mask=[Net.IPAddress]::Parse('255.255.255.0')});Gateways=@([pscustomobject]@{Address=[Net.IPAddress]::Parse('192.168.30.254')})}
}
function Backup-Net { $script:backup++ }
function Find-ITProvisionNeighbor([string]$ip,[string]$source){$script:arp}
function Set-ITProvisionStatic([string]$name,[string]$ip,[string]$mask,[string]$gateway){$script:changes.Add($ip)}
function Assert-ITProvisionAddress([string]$id,[string]$ip,[string]$mask,[string]$gateway){if($script:failReadback){throw 'fixture DAD failed'}}
function Reject([scriptblock]$action,[string]$reason){
 $script:itAbortWorkflow=$false
 $message=''
 try{& $action}catch{$message=$_.Exception.Message}
 Check ($script:itAbortWorkflow -and $message -like ('*'+$reason+'*')) ('Reject: '+$reason+' '+$message)
}
$script:adapters=@($one)
$common=@{Prefix='192.168.30';Mask='255.255.255.0';Gateway='192.168.30.254'}
Reject { Invoke-ITAddressProvision @common -AdapterName '自动有线' -Reservations @{'192.168.30.23'='020000000001'} } '保留'
Check ($script:changes.Count -eq 0 -and $script:backup -eq 0) 'Known conflict causes no write'
$script:arp='020000000001'
Reject { Invoke-ITAddressProvision @common -AdapterName '自动有线' } '其他网卡使用'
Check ($script:changes.Count -eq 0) 'ARP conflict causes no write'
$script:arp=''
$script:hostname='PC-254'
Reject { Invoke-ITAddressProvision @common -AdapterName '自动有线' } '网关冲突'
$script:hostname='LAB'
Reject { Invoke-ITAddressProvision @common -AdapterName '自动有线' } '三位数字'
$script:hostname='PC-023'
Invoke-ITAddressProvision @common -AdapterName '自动有线' -Reservations @{'192.168.30.23'='0200000000FF'}
Check ($script:changes.Count -eq 1 -and $script:changes[0] -eq '192.168.30.23' -and $script:backup -eq 1) 'Host-only assigns decimal suffix and takes backup'
Reject { Invoke-ITAddressProvision @common -Assignments @{'020000000001'='PC-021'} } '唯一匹配'
$script:domain=$true
Reject { Invoke-ITAddressProvision @common -Assignments @{'0200000000FF'='PC-022'} } '已加入域'
$script:domain=$false
$script:failReadback=$true
Reject { Invoke-ITAddressProvision @common -Assignments @{'0200000000FF'='PC-022'} } 'fixture DAD failed'
Check ($script:changes.Count -eq 3 -and $script:changes[1] -eq '192.168.30.22' -and $script:changes[2] -eq '192.168.30.10' -and $script:renames -eq 0) 'DAD failure restores prior address and skips rename'
$script:failReadback=$false
Invoke-ITAddressProvision @common -Assignments @{'0200000000FF'='PC-022';'020000000001'='PC-021'}
Check ($script:changes.Count -eq 4 -and $script:changes[3] -eq '192.168.30.22' -and $script:pending -eq 'PC-022' -and $script:renames -eq 1) 'Selected MAC receives only its assigned IP and new name'
Write-Output ('PROVISIONING SCRIPT TOTAL PASS '+$script:tests)
