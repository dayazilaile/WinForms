using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
namespace WinForms
{
    public sealed class ApplicationRestriction
    {
        public string Kind,Path,Rate="",Detail="",Result="";
        public bool Present,Enabled,Known,Complete;
        public string Key {get{return Kind+"|"+(Path??"").ToUpperInvariant();}}
        public string Method {get{return Kind=="WFP"?"WFP 禁网":Kind=="Firewall"?"防火墙禁网":"上传限速";}}
        public string State {get{return !Known?"未能读取":!Present?"已停用":Enabled?(Complete?"已启用":"部分启用"):"已停用（规则仍在）";}}
        public ApplicationRestriction Copy(){return (ApplicationRestriction)MemberwiseClone();}
    }
    public sealed class RestrictionSnapshot
    {
        public readonly List<ApplicationRestriction> Rows=new List<ApplicationRestriction>();
        public readonly HashSet<string> ReadKinds=new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Warnings=new List<string>();
        public bool CatalogHealthy=true;
    }
    public static class ApplicationRestrictionService
    {
        private const string Header="# WinForms application restriction settings v1";
        internal static string StorePath {get{return System.IO.Path.Combine(Paths.MachineDir,"application-restrictions-v1.tsv");}}
        public static ApplicationRestriction Validate(ApplicationRestriction row)
        {
            if(row==null||!new[]{"WFP","Firewall","Upload"}.Contains(row.Kind))throw new InvalidDataException("限制方式无效。");
            row.Path=ApplicationTrafficService.PathValue(row.Path);
            if(row.Kind=="Upload")ApplicationTrafficService.RateBits(row.Rate);else if(!String.IsNullOrEmpty(row.Rate))throw new InvalidDataException("禁网记录不能包含限速值。");
            return row;
        }
        public static List<ApplicationRestriction> Load(string file)
        {
            var rows=new List<ApplicationRestriction>();if(!File.Exists(file))return rows;
            if(new FileInfo(file).Length>2000000)throw new InvalidDataException("限网设置清单过大。");
            string[] lines=File.ReadAllLines(file,new UTF8Encoding(false,true));if(lines.Length==0||lines[0]!=Header||lines.Length>5001)throw new InvalidDataException("限网设置清单格式无效。");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in lines.Skip(1)){var fields=line.Split('\t');if(fields.Length!=3)throw new InvalidDataException("限网设置字段数无效。");var row=Validate(new ApplicationRestriction{Kind=Decode(fields[0]),Path=Decode(fields[1]),Rate=Decode(fields[2])});if(!seen.Add(row.Key))throw new InvalidDataException("限网设置记录重复。");rows.Add(row);}
            return rows;
        }
        private static string Decode(string value){return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(value));}
        public static void Save(string file,IEnumerable<ApplicationRestriction> items)
        {
            var rows=items.Select(r=>Validate(r.Copy())).OrderBy(r=>r.Key,StringComparer.OrdinalIgnoreCase).ToArray();
            if(rows.Length>5000||rows.Select(r=>r.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Length)throw new InvalidDataException("限网设置重复或过多。");
            var text=new StringBuilder(Header+"\n");foreach(var row in rows)text.AppendLine(String.Join("\t",new[]{row.Kind,row.Path,row.Rate}.Select(x=>Convert.ToBase64String(Encoding.UTF8.GetBytes(x))).ToArray()));
            string folder=System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file));Directory.CreateDirectory(folder);string temp=System.IO.Path.Combine(folder,"restriction-settings-"+Guid.NewGuid().ToString("N")+".tmp");
            try{File.WriteAllText(temp,text.ToString(),new UTF8Encoding(true));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}
        }
        public static void ParseLegacy(string raw,RestrictionSnapshot snapshot)
        {
            if(!Regex.IsMatch(raw,@"返回代码：[ ]*0(?:\D|$)"))throw new InvalidDataException("规则查询命令未成功返回；不能把失败当成空列表。");
            var rows=new List<ApplicationRestriction>();var states=new Dictionary<string,bool>(StringComparer.Ordinal);
            foreach(string line in raw.Replace("\r","").Split('\n')){
                if(!line.StartsWith("ITRESTRICT|",StringComparison.Ordinal))continue;
                string[] parts=line.Split('|');if(parts.Length!=6)throw new InvalidDataException("规则查询记录不完整。");string[] cells=parts.Skip(1).Select(Decode).ToArray();
                if(cells[0]=="Status"){
                    if(!new[]{"Firewall","Upload"}.Contains(cells[1])||states.ContainsKey(cells[1])||!new[]{"ok","error"}.Contains(cells[3]))throw new InvalidDataException("规则查询状态无效/重复。");
                    states.Add(cells[1],cells[3]=="ok");if(cells[3]!="ok")snapshot.Warnings.Add(cells[1]+"："+cells[4]);
                }else{
                    if(!new[]{"Firewall","Upload"}.Contains(cells[0])||!new[]{"on","off","partial"}.Contains(cells[3]))throw new InvalidDataException("规则查询类型/状态无效。");
                    rows.Add(Validate(new ApplicationRestriction{Kind=cells[0],Path=cells[1],Rate=cells[2],Present=true,Known=true,Enabled=cells[3]!="off",Complete=cells[3]=="on",Detail=cells[4]}));
                }
            }
            if(states.Count!=2)throw new InvalidDataException("规则查询被截断，缺少完整状态，未确认空列表。");
            var selected=rows.Where(r=>states[r.Kind]).ToArray();if(selected.Select(r=>r.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=selected.Length)throw new InvalidDataException("规则查询返回重复应用。");
            snapshot.Rows.AddRange(selected);foreach(var pair in states)if(pair.Value)snapshot.ReadKinds.Add(pair.Key);
        }
        public static List<ApplicationRestriction> Merge(RestrictionSnapshot snapshot,IEnumerable<ApplicationRestriction> stored)
        {
            var map=new Dictionary<string,ApplicationRestriction>(StringComparer.OrdinalIgnoreCase);
            foreach(var value in stored){var row=Validate(value.Copy());row.Known=snapshot.ReadKinds.Contains(row.Kind);row.Present=false;row.Enabled=false;row.Detail=row.Known?"已解除，保留设置以便重新启用；未自动应用":"当前组件未能读取，不以历史设置判断实际状态";map.Add(row.Key,row);}
            foreach(var value in snapshot.Rows){var row=Validate(value.Copy());if(!snapshot.ReadKinds.Contains(row.Kind))continue;map[row.Key]=row;}
            return map.Values.OrderBy(r=>r.Path,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Kind,StringComparer.Ordinal).ToList();
        }
        public static RestrictionSnapshot Read()
        {
            var snapshot=new RestrictionSnapshot();
            try{var rows=WfpNativeApi.Inventory();snapshot.Rows.AddRange(rows.Select(x=>new ApplicationRestriction{Kind="WFP",Path=x.Path,Present=true,Known=true,Enabled=x.Enabled>0,Complete=x.Count==4&&x.Enabled==4,Detail="过滤器="+x.Count+"/4；未标记停用="+x.Enabled+"；实际流量未测"}));snapshot.ReadKinds.Add("WFP");}catch(Exception ex){snapshot.Warnings.Add("WFP："+ex.Message);}
            try{var legacy=new RestrictionSnapshot();ParseLegacy(PowerShellService.RunScript("$ErrorActionPreference='Stop'\r\n"+ApplicationTrafficService.LoadHelper(false)+"\r\nGet-ITTrafficInventory",2),legacy);snapshot.Rows.AddRange(legacy.Rows);foreach(var kind in legacy.ReadKinds)snapshot.ReadKinds.Add(kind);snapshot.Warnings.AddRange(legacy.Warnings);}catch(Exception ex){snapshot.Warnings.Add("防火墙/上传限速："+ex.Message);}
            List<ApplicationRestriction> stored;try{stored=Load(StorePath);}catch(Exception ex){stored=new List<ApplicationRestriction>();snapshot.CatalogHealthy=false;snapshot.Warnings.Add("设置清单未能读取，未覆盖："+ex.Message);}
            var merged=Merge(snapshot,stored);snapshot.Rows.Clear();snapshot.Rows.AddRange(merged);return snapshot;
        }
        public static void Remember(RestrictionSnapshot snapshot)
        {if(!snapshot.CatalogHealthy)return;Save(StorePath,snapshot.Rows);}
        public static string Change(ApplicationRestriction value,bool enable,Func<string,string,string,string> execute,Func<string,bool> exists)
        {
            var row=Validate(value.Copy());if(!row.Known)throw new InvalidOperationException("该方式尚未读取成功，请先刷新核对。");
            if(enable&&!exists(row.Path))throw new FileNotFoundException("目标EXE不存在，未重新创建限制。",row.Path);
            string add=row.Kind=="WFP"?ApplicationTrafficService.WfpBlock:row.Kind=="Firewall"?ApplicationTrafficService.Block:ApplicationTrafficService.Limit;
            string remove=row.Kind=="WFP"?ApplicationTrafficService.WfpUnblock:row.Kind=="Firewall"?ApplicationTrafficService.Unblock:ApplicationTrafficService.Unlimit;
            if(enable&&row.Present&&row.Enabled)return "当前已启用；未重复修改。";
            // Every existing executor revalidates exact scope/ownership under its per-application lock.
            if(!enable)return CheckedResult(execute(remove,row.Path,""));
            if(row.Present)CheckedResult(execute(remove,row.Path,""));
            try{return CheckedResult(execute(add,row.Path,row.Kind=="Upload"?row.Rate:""));}catch(Exception ex){throw new InvalidOperationException("启用未完成；若旧限制已移除，则保持解除状态，请刷新核对："+ex.Message,ex);}
        }
        private static string CheckedResult(string result)
        {
            if(result==null||result.Contains("失败或未确认")||Regex.IsMatch(result,@"返回代码：[ ]*(?!0(?:\D|$))-?\d+"))throw new InvalidOperationException(result??"没有收到操作结果。");return result;
        }
    }
}
