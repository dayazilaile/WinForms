using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WinForms
{
    public sealed class AddressRosterEntry
    {
        public string Mac,Name,Address;
    }

    public sealed class AddressAssignment
    {
        public string Mac,OldName,NewName,Address;
    }

    public sealed class AddressNetwork
    {
        public readonly string Prefix,Mask,Gateway;
        private readonly uint netmask,gateway;

        private static uint IPv4(string text)
        {
            if(!Regex.IsMatch(text??"", @"\A(?:[0-9]{1,3}\.){3}[0-9]{1,3}\z"))
                throw new ArgumentException("请输入点分十进制 IPv4 地址："+text);
            uint result=0;
            foreach(string part in text.Split('.')) {
                uint octet=UInt32.Parse(part,CultureInfo.InvariantCulture);
                if(octet>255) throw new ArgumentException("IPv4 每段只能是 0–255："+text);
                result=(result<<8)|octet;
            }
            return result;
        }

        private static string Dotted(uint value)
        {
            return String.Join(".",new[]{value>>24,(value>>16)&255,(value>>8)&255,value&255});
        }

        public AddressNetwork(string prefix,string mask,string gatewayText)
        {
            uint address=IPv4((prefix??"").Trim()+".0");
            uint first=address>>24;
            if(first==0 || first==127 || first>=224) throw new ArgumentException("IP 前三段必须属于可配置的单播地址。");
            Prefix=Dotted(address).Substring(0,Dotted(address).LastIndexOf('.'));
            netmask=IPv4((mask??"").Trim());
            uint hostMask=~netmask;
            if(netmask==0 || hostMask<3 || (hostMask&(hostMask+1))!=0)
                throw new ArgumentException("子网掩码必须是连续的 /1–/30 掩码。");
            Mask=Dotted(netmask);
            Gateway=(gatewayText??"").Trim();
            if(Gateway.Length>0) {
                gateway=IPv4(Gateway);
                Gateway=Dotted(gateway);
                uint gatewayFirst=gateway>>24;
                if(gatewayFirst==0 || gatewayFirst==127 || gatewayFirst>=224)
                    throw new ArgumentException("网关必须是可配置的单播地址。");
                bool possible=false;
                for(int host=1;host<=254;host++) {
                    uint candidate=address|(uint)host;
                    if(IsHost(candidate) && candidate!=gateway && (candidate&netmask)==(gateway&netmask)) {
                        possible=true;
                        break;
                    }
                }
                if(!possible || !IsHost(gateway))
                    throw new ArgumentException("网关和目标 IP 必须是同一子网内的有效主机地址。");
            }
        }

        private bool IsHost(uint value)
        {
            uint host=value&~netmask;
            return host!=0 && host!=~netmask;
        }

        public static int HostNumber(string name)
        {
            Match suffix=Regex.Match(name??"",@"([0-9]{3})\z");
            if(!suffix.Success) throw new ArgumentException("当前主机名末尾需要有三位数字。");
            return Int32.Parse(suffix.Groups[1].Value,CultureInfo.InvariantCulture);
        }

        public string AddressFor(int number)
        {
            if(number<1 || number>254) throw new ArgumentException("IP 末段必须是 001–254。");
            string ip=Prefix+"."+number.ToString(CultureInfo.InvariantCulture);
            uint address=IPv4(ip);
            if(!IsHost(address)) throw new ArgumentException(ip+" 是该子网的网络或广播地址。");
            if(Gateway.Length>0 && ((address&netmask)!=(gateway&netmask) || address==gateway))
                throw new ArgumentException(ip+" 与网关冲突或分属不同子网。");
            return ip;
        }

        internal string Encode() { return Prefix+"|"+Mask+"|"+Gateway; }
        internal static string NormalizeAddress(string text) { return Dotted(IPv4(text.Trim())); }
        internal static AddressNetwork Decode(string raw)
        {
            string[] fields=(raw??"").Split('|');
            if(fields.Length!=3) throw new ArgumentException("IPv4 配置必须包含前三段、子网掩码和网关字段。");
            return new AddressNetwork(fields[0],fields[1],fields[2]);
        }
    }

    public static class AddressProvisioning
    {
        public const string ByHostname="按主机名设置 IPv4", ByMac="按 MAC 分配主机名和 IPv4";

        public static bool IsAction(string type) { return type==ByHostname || type==ByMac; }

        public static string NormalizeMac(string mac)
        {
            string text=(mac??"").Trim();
            if(!Regex.IsMatch(text,@"\A(?:[0-9a-fA-F]{12}|[0-9a-fA-F]{2}([:-])(?:[0-9a-fA-F]{2}\1){4}[0-9a-fA-F]{2})\z"))
                throw new ArgumentException("无效的 MAC 地址："+text);
            text=text.Replace("-","").Replace(":","").ToUpperInvariant();
            if(text=="000000000000" || (Convert.ToInt32(text.Substring(0,2),16)&1)!=0)
                throw new ArgumentException("MAC 必须是有效的单播硬件地址："+mac);
            return text;
        }

        internal static List<AddressAssignment> Plan(AddressNetwork network,string prefix,int start,IEnumerable<AddressRosterEntry> devices,IEnumerable<AddressRosterEntry> known)
        {
            if(start<1 || start>254) throw new ArgumentException("起始编号必须是 001–254。");
            var sorted=new SortedDictionary<string,AddressRosterEntry>(StringComparer.Ordinal);
            foreach(var device in devices) {
                string mac=NormalizeMac(device.Mac);
                if(sorted.ContainsKey(mac)) throw new ArgumentException("选中列表中 MAC 重复："+mac);
                sorted.Add(mac,device);
            }
            if(sorted.Count==0) throw new ArgumentException("请选择机房电脑，或填写 MAC 列表。");
            if(sorted.Count>255-start) throw new ArgumentException("分配后的编号超过 254。请减少台数或调整起始编号。");

            var result=new List<AddressAssignment>();
            foreach(var pair in sorted) {
                string name=(prefix??"").Trim()+start.ToString("000",CultureInfo.InvariantCulture);
                if(!Regex.IsMatch(name,@"\A(?=.*[A-Za-z])[A-Za-z0-9][A-Za-z0-9-]{2,14}\z"))
                    throw new ArgumentException("主机名由 3–15 位英文、数字或短横线组成，开头不能是短横线，至少含一个字母。");
                string address=network.AddressFor(start++);
                foreach(var other in known) {
                    if(NormalizeMac(other.Mac)==pair.Key) continue;
                    if(String.Equals(other.Name,name,StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException(name+" 已登记给另一台电脑。请调整前缀或起始编号。");
                    if(!String.IsNullOrEmpty(other.Address) && AddressNetwork.NormalizeAddress(other.Address)==address)
                        throw new ArgumentException(address+" 已登记给另一块网卡。请调整地址或先解除旧分配。");
                }
                result.Add(new AddressAssignment{Mac=pair.Key,OldName=pair.Value.Name,NewName=name,Address=address});
            }
            return result;
        }

        internal static AutoStep MacStep(AddressNetwork network,List<AddressAssignment> assignments)
        {
            var rows=new List<string>();
            foreach(var item in assignments) rows.Add(item.Mac+"="+item.NewName);
            return new AutoStep{Type=ByMac,A="",B=network.Encode(),C=String.Join(";",rows.ToArray())};
        }

        internal static AutoStep HostStep(AddressNetwork network,string nic,string reservations)
        {
            return new AutoStep{Type=ByHostname,A=nic,B=network.Encode(),C=reservations};
        }

        internal static void Validate(AutoStep step)
        {
            if(!IsAction(step.Type)) return;
            AddressNetwork network=AddressNetwork.Decode(step.B);
            if(step.Type==ByHostname) {
                if(String.IsNullOrWhiteSpace(step.A) || step.A.Length>128 || Regex.IsMatch(step.A,@"[\x00-\x1f]"))
                    throw new ArgumentException("请输入目标网卡名称，或选择自动有线。");
                Reservations(step.C);
            } else {
                var usedIp=new HashSet<string>();
                var usedMac=new HashSet<string>();
                foreach(var item in Mapping(step.C))
                    if(!usedMac.Add(item.Mac) || !usedIp.Add(network.AddressFor(AddressNetwork.HostNumber(item.NewName))))
                        throw new ArgumentException("MAC 或目标 IP 重复。");
            }
        }

        internal static List<AddressAssignment> Mapping(string raw)
        {
            var result=new List<AddressAssignment>();
            foreach(string row in (raw??"").Split(';')) {
                string[] fields=row.Split('=');
                if(fields.Length!=2 || !Regex.IsMatch(fields[1],@"\A(?=.*[A-Za-z])[A-Za-z0-9][A-Za-z0-9-]{2,14}\z"))
                    throw new ArgumentException("MAC 分配表缺失或格式无效。");
                result.Add(new AddressAssignment{Mac=NormalizeMac(fields[0]),NewName=fields[1]});
            }
            return result;
        }

        internal static Dictionary<string,string> Reservations(string raw)
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string item in (raw??"").Split(new[]{';',',','\r','\n',' '},StringSplitOptions.RemoveEmptyEntries)) {
                string[] fields=item.Split('=');
                if(fields.Length>2) throw new ArgumentException("保留地址格式应为 IPv4 或 IPv4=MAC。");
                string address=AddressNetwork.NormalizeAddress(fields[0]);
                string owner=fields.Length==2?NormalizeMac(fields[1]):"";
                string old;
                if(result.TryGetValue(address,out old) && old!=owner)
                    throw new ArgumentException("已知分配里有重复地址："+address);
                result[address]=owner;
            }
            return result;
        }

        internal static string Emit(AutoStep step,Func<string,string> quote)
        {
            AddressNetwork net=AddressNetwork.Decode(step.B);
            var items=new List<string>();
            string values;
            if(step.Type==ByMac) {
                foreach(var item in Mapping(step.C)) items.Add(quote(item.Mac)+"="+quote(item.NewName));
                values="-Assignments @{"+String.Join(";",items.ToArray())+"}";
            } else {
                foreach(var entry in Reservations(step.C)) items.Add(quote(entry.Key)+"="+quote(entry.Value));
                values="-AdapterName "+quote(step.A)+" -Reservations @{"+String.Join(";",items.ToArray())+"}";
            }
            return "Invoke-ITAddressProvision -Prefix "+quote(net.Prefix)+" -Mask "+quote(net.Mask)+" -Gateway "+quote(net.Gateway)+" "+values;
        }
    }
}
