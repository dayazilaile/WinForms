// WinForms WFP v1. Local ALE application blocks; no callout/driver, global policy switch or permit override.
// Structure fields/constants follow the Microsoft Windows SDK fwpmtypes.h/fwptypes.h/fwpmu.h.
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;

namespace WinForms
{
    public sealed class WfpRule
    {
        public Guid Key,Layer,Provider,SubLayer,ConditionKey,ActionKey;
        public uint Flags,Action,ConditionCount,MatchType,ValueType;
        public ulong Weight;
        public bool PlainContext;
        public byte[] AppId,Data;
        public string Name,Description;
    }
    public interface IWfpBackend:IDisposable
    {
        byte[] ApplicationId(string path);
        void Begin();bool EnsureNamespace(bool create);WfpRule Find(Guid key);
        void Add(WfpRule rule);void Delete(Guid key);void Commit();void Abort();
    }
    public sealed class WfpInventoryItem
    {
        public string Path;public int Count,Enabled;
    }
    public static class WfpPolicy
    {
        public static readonly Guid Provider=Guid.Empty,SubLayer=new Guid("3dd5ac4b-2237-4fc7-a8c3-f7f89440b773"),AppCondition=new Guid("d78e1e87-8644-4ea5-9437-d809ecefc971");
        public static readonly Guid[] Layers={new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82"),new Guid("4a72393b-319f-44bc-84c3-ba54dcb3b6b4"),new Guid("e1cd9fe7-f4b5-4273-96c0-592e487b8650"),new Guid("a3b42c97-9f04-4672-b87e-cee9c483257f")};
        public static readonly string[] LayerNames={"出站IPv4","出站IPv6","入站IPv4","入站IPv6"};
        public const ulong Weight=0x1000000000000000;
        public const string Marker="WinForms-WFP-v1";
        public static byte[] Hash(byte[] data){using(var sha=SHA256.Create())return sha.ComputeHash(data);}
        public static string Hex(byte[] data){return BitConverter.ToString(data).Replace("-","");}
        public static bool Same(byte[] a,byte[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        public static Guid Key(string path,int layer)
        {
            byte[] hash=Hash(Encoding.UTF8.GetBytes(Marker+"|"+path.ToUpperInvariant()+"|"+Layers[layer].ToString("D")));byte[] id=new byte[16];Array.Copy(hash,id,16);id[7]=(byte)((id[7]&15)|0x50);id[8]=(byte)((id[8]&63)|0x80);return new Guid(id);
        }
        public static string PathValue(string input)
        {
            string path=(input??"").Trim().Replace('/','\\');
            if(path.Length>240||!Regex.IsMatch(path,@"^[A-Za-z]:\\.+\.exe$",RegexOptions.IgnoreCase)||path.IndexOfAny(new[]{'*','?','%','[',']','"','<','>','|','\0','\r','\n'})>=0||path.Substring(2).Contains(":"))throw new ArgumentException("请选择本地盘符下的完整EXE路径，不支持通配符/UNC/环境变量。");
            foreach(char c in path)if(Char.IsControl(c))throw new ArgumentException("路径包含控制字符。");
            return Environment.OSVersion.Platform==PlatformID.Win32NT?Path.GetFullPath(path):path;
        }
        public static WfpRule Create(string path,int layer,byte[] appId)
        {
            if(appId==null||appId.Length<4||appId.Length>65536)throw new InvalidDataException("WFP应用标识长度异常。");
            bool nonzero=false;foreach(byte value in appId)if(value!=0){nonzero=true;break;}if(!nonzero)throw new InvalidDataException("WFP应用标识为空，未创建过滤器。");
            // FwpmGetAppIdFromFileName0 owns this opaque blob format; match bytes exactly, do not reconstruct it.
            string digest=Hex(Hash(appId));return new WfpRule{Key=Key(path,layer),Layer=Layers[layer],Provider=Provider,SubLayer=SubLayer,Flags=1,Action=0x1001,ActionKey=Guid.Empty,ConditionCount=1,ConditionKey=AppCondition,MatchType=0,ValueType=12,Weight=Weight,PlainContext=true,AppId=(byte[])appId.Clone(),Data=Encoding.UTF8.GetBytes(Marker+"|"+path.ToUpperInvariant()+"|"+digest),Name=Marker+" "+LayerNames[layer],Description=Marker+"|AppIdSHA256="+digest};
        }
        public static string Describe(WfpRule rule)
        {
            if(rule==null)return "filter=null";
            return "Key="+rule.Key+";Layer="+rule.Layer+";Provider="+rule.Provider+";SubLayer="+rule.SubLayer+";Flags=0x"+rule.Flags.ToString("X8")+";Action=0x"+rule.Action.ToString("X8")+";Conditions="+rule.ConditionCount+";ConditionKey="+rule.ConditionKey+";Match="+rule.MatchType+";ValueType="+rule.ValueType+";Weight=0x"+rule.Weight.ToString("X16")+";AppIdSHA256="+(rule.AppId==null?"null":Hex(Hash(rule.AppId)))+";DataSHA256="+(rule.Data==null?"null":Hex(Hash(rule.Data)))+";Name="+rule.Name+";Description="+rule.Description;
        }
        public static void Validate(WfpRule rule,string path,int layer,byte[] currentId,bool requireEnabled=false)
        {
            if(rule==null)throw new InvalidDataException("未读取到WFP过滤器："+LayerNames[layer]);
            WfpRule expected;
            try{expected=Create(path,layer,rule.AppId);}catch(Exception ex){throw new InvalidDataException("WFP应用标识回读异常："+ex.Message+"；"+Describe(rule),ex);}
            var differences=new System.Collections.Generic.List<string>();
            if(rule.Key!=expected.Key)differences.Add("过滤器键不符");
            if(rule.Layer!=expected.Layer)differences.Add("层键不符");
            if(rule.Provider!=Provider)differences.Add("Provider归属不符");
            if(rule.SubLayer!=SubLayer)differences.Add("SubLayer归属不符");
            // INDEXED is an engine lookup hint; DISABLED is a returned state, not a new matching condition.
            if((rule.Flags&1)==0||(rule.Flags&~0x61U)!=0)differences.Add("过滤器标志不受支持：0x"+rule.Flags.ToString("X8"));
            if(requireEnabled&&(rule.Flags&0x20)!=0)differences.Add("过滤器被系统停用，不能宣称阻止生效");
            if(rule.Action!=0x1001)differences.Add("动作不是BLOCK：0x"+rule.Action.ToString("X8"));
            // filterType is reserved for system use; rawContext/reserved have no matching role for BLOCK.
            // Ownership is established by stable keys, sublayer, marker data and exact application condition.
            if(rule.ConditionCount!=1)differences.Add("匹配条件数量不是1："+rule.ConditionCount);
            if(rule.ConditionKey!=AppCondition)differences.Add("匹配字段不是ALE_APP_ID");
            if(rule.MatchType!=0)differences.Add("匹配方式不是EQUAL："+rule.MatchType);
            if(rule.ValueType!=12)differences.Add("应用标识类型不是BYTE_BLOB："+rule.ValueType);
            if(rule.Weight!=Weight)differences.Add("显式权重不符：0x"+rule.Weight.ToString("X16"));
            if(rule.Name!=expected.Name)differences.Add("名称标识不符");
            if(rule.Description!=expected.Description)differences.Add("描述/应用标识摘要不符");
            if(!Same(rule.Data,expected.Data))differences.Add("ProviderData归属标记不符");
            if(currentId!=null&&!Same(rule.AppId,currentId))differences.Add("该路径的系统应用标识已改变，请先恢复旧WFP规则后重新设置");
            if(differences.Count>0)throw new InvalidDataException("WFP核验失败（"+LayerNames[layer]+"）："+String.Join("；",differences.ToArray())+"。拒绝覆盖/删除。实际回读："+Describe(rule));
        }
        public static string Apply(string input,bool remove,IWfpBackend backend)
        {
            string path=PathValue(input);byte[] appId=remove?null:backend.ApplicationId(path);bool began=false,committed=false;int changed=0;
            try{
                backend.Begin();began=true;
                var found=new WfpRule[4];bool any=false;
                for(int i=0;i<4;i++){found[i]=backend.Find(Key(path,i));if(found[i]!=null){any=true;Validate(found[i],path,i,appId,!remove);}}
                bool namespaced=backend.EnsureNamespace(!remove);if(any&&!namespaced)throw new InvalidDataException("WFP命名空间不完整，拒绝更改。");
                for(int i=0;i<4;i++){if(remove){if(found[i]!=null){backend.Delete(found[i].Key);changed++;}}else if(found[i]==null){backend.Add(Create(path,i,appId));changed++;}}
                // Read within the transaction before commit: malformed/partial additions abort atomically.
                for(int i=0;i<4;i++){var check=backend.Find(Key(path,i));if(remove){if(check!=null)throw new InvalidDataException("WFP删除核验仍有残留。");}else Validate(check,path,i,appId,true);}
                backend.Commit();committed=true;
                // A commit acknowledgement alone is not a readback guarantee.
                for(int i=0;i<4;i++){var check=backend.Find(Key(path,i));if(remove){if(check!=null)throw new InvalidDataException("WFP提交后仍有残留。");}else Validate(check,path,i,appId,true);}
                return remove?"本工具该EXE的四层WFP禁网过滤器已移除/原本不存在；未改其他过滤器，不保证其他安全策略已放行。":"WFP四层应用阻止过滤器已提交并回读核对（入站/出站、IPv4/IPv6）；持久保存，无需开启Windows防火墙。未实测流量，建议重启应用后检查；其他EXE需分别设置。";
            }catch(Exception ex){
                string state=committed?"已提交但后续核验失败，当前状态未确认；请检测，不要重复提交。":"未确认完成。";
                if(began&&!committed){try{backend.Abort();state="事务已回退，未提交本次更改。";}catch(Exception rollback){state="事务回退未确认："+rollback.Message;}}
                throw new InvalidOperationException(state+" "+ex.Message,ex);
            }
        }
        public static string Inspect(string input,IWfpBackend backend)
        {
            string path=PathValue(input);int count=0;var text=new StringBuilder("仅查询WFP过滤器，不证明实际流量拦截。\r\n");bool ns=backend.EnsureNamespace(false);
            for(int i=0;i<4;i++){var rule=backend.Find(Key(path,i));if(rule==null){text.AppendLine(LayerNames[i]+"：无本工具过滤器");continue;}Validate(rule,path,i,null);count++;text.AppendLine(LayerNames[i]+"：本工具持久阻止过滤器 "+rule.Key.ToString("D")+"；状态="+(((rule.Flags&0x20)!=0)?"被系统停用":"未标记停用（未实测流量）")+"；Flags=0x"+rule.Flags.ToString("X8"));}
            if(count>0&&!ns)throw new InvalidDataException("存在过滤器但命名空间不完整。");text.AppendLine("本工具该路径过滤器："+count+"/4"+(count>0&&count<4?"（不完整，请检查/恢复后重设）":""));return text.ToString();
        }
        public static System.Collections.Generic.List<WfpInventoryItem> Inventory(System.Collections.Generic.IEnumerable<WfpRule> filters)
        {
            var groups=new System.Collections.Generic.Dictionary<string,WfpInventoryItem>(StringComparer.OrdinalIgnoreCase);
            var keys=new System.Collections.Generic.HashSet<Guid>();
            foreach(var rule in filters){
                if(rule==null||rule.SubLayer!=SubLayer)continue;
                if(rule.Data==null)throw new InvalidDataException("本工具子层过滤器没有归属数据，列表未确认。");
                string[] parts=new UTF8Encoding(false,true).GetString(rule.Data).Split('|');
                if(parts.Length!=3||parts[0]!=Marker)throw new InvalidDataException("本工具子层存在归属异常过滤器，拒绝批量操作。");
                string path=PathValue(parts[1]);int layer=Array.IndexOf(Layers,rule.Layer);
                if(layer<0)throw new InvalidDataException("本工具子层存在未知层，拒绝批量操作。");
                Validate(rule,path,layer,null);
                if(!keys.Add(rule.Key))throw new InvalidDataException("WFP枚举返回重复过滤器，列表未确认。");
                WfpInventoryItem item;if(!groups.TryGetValue(path,out item)){item=new WfpInventoryItem{Path=path};groups.Add(path,item);}
                item.Count++;if((rule.Flags&0x20)==0)item.Enabled++;
            }
            return new System.Collections.Generic.List<WfpInventoryItem>(groups.Values);
        }
    }
    public static class WfpNativeApi
    {
        public static System.Collections.Generic.List<WfpInventoryItem> Inventory()
        {Platform();using(var backend=new NativeWfpBackend()){backend.EnsureNamespace(false);return WfpPolicy.Inventory(backend.EnumerateOwned());}}
        private static void Platform()
        {if(Environment.OSVersion.Platform!=PlatformID.Win32NT)throw new PlatformNotSupportedException("WFP需要Windows原生组件。");using(var bfe=new ServiceController("BFE")){if(bfe.Status!=ServiceControllerStatus.Running)throw new InvalidOperationException("BFE未运行；未自动开启服务，WFP不可用。");}}
        public static string Apply(string path,bool remove)
        {
            Platform();path=WfpPolicy.PathValue(path);using(var identity=WindowsIdentity.GetCurrent())if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))throw new InvalidOperationException("修改WFP过滤器需要管理员权限，未自动提权。");
            if(!remove&&!File.Exists(path))throw new FileNotFoundException("目标EXE不存在，未创建WFP过滤器。",path);
            string mutexName="Global\\WinForms.WFP.v1."+WfpPolicy.Hex(WfpPolicy.Hash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
            using(var mutex=new System.Threading.Mutex(false,mutexName)){bool held=false;try{try{held=mutex.WaitOne(0);}catch(System.Threading.AbandonedMutexException){held=true;}if(!held)throw new InvalidOperationException("同一EXE正在修改WFP规则，请稍后重试。");using(var backend=new NativeWfpBackend())return WfpPolicy.Apply(path,remove,backend);}finally{if(held)mutex.ReleaseMutex();}}
        }
        public static string Inspect(string path)
        {
            try{Platform();using(var backend=new NativeWfpBackend()){if(String.IsNullOrWhiteSpace(path)){backend.EnsureNamespace(false);return "BFE正在运行，WFP本地引擎可查询；不依赖MpsSvc或Windows防火墙开关。选择EXE后可检查本工具过滤器；不等于已拦截流量。";}string normalized=WfpPolicy.PathValue(path);string report=WfpPolicy.Inspect(normalized,backend);if(File.Exists(normalized)){byte[] current=backend.ApplicationId(normalized);for(int i=0;i<4;i++){var rule=backend.Find(WfpPolicy.Key(normalized,i));if(rule!=null)WfpPolicy.Validate(rule,normalized,i,current);}report+="当前EXE系统标识已核对；仍需实测流量。";}else report+="当前EXE不存在，未核对当前应用标识；仍可按原路径恢复已存过滤器。";return report;}}catch(Exception ex){return "WFP不可用或未能核对："+ex.Message;}
        }
    }
    public sealed class NativeWfpBackend:IWfpBackend
    {
        private IntPtr engine;private bool transaction;
        private const string NamespaceDescription="WinForms application WFP blocks v1; no provider service, driver or callout";
        // No provider association: avoids persistent filters being disabled when no provider service exists.
        private static readonly byte[] NamespaceData=Encoding.UTF8.GetBytes(WfpPolicy.Marker+"|Namespace-v1");
        public NativeWfpBackend(){uint error=Native.FwpmEngineOpen0(null,10,IntPtr.Zero,IntPtr.Zero,out engine);if(error!=0&&engine!=IntPtr.Zero){Native.FwpmEngineClose0(engine);engine=IntPtr.Zero;}Check(error,"连接本地WFP引擎");}
        private static void Check(uint error,string action){if(error!=0)throw new InvalidOperationException(action+"失败：0x"+error.ToString("X8")+"（"+new Win32Exception(unchecked((int)error)).Message+"）；未更改防火墙/服务权限。");}
        public void Begin(){Check(Native.FwpmTransactionBegin0(engine,0),"开始WFP事务");transaction=true;}
        public void Commit(){Check(Native.FwpmTransactionCommit0(engine),"提交WFP事务");transaction=false;}
        public void Abort(){if(transaction){Check(Native.FwpmTransactionAbort0(engine),"回退WFP事务");transaction=false;}}
        public byte[] ApplicationId(string path)
        {IntPtr pointer=IntPtr.Zero;try{Check(Native.FwpmGetAppIdFromFileName0(path,out pointer),"读取EXE系统标识");return ReadBlob(Read<Blob>(pointer));}finally{Free(ref pointer);}}
        public bool EnsureNamespace(bool create)
        {
            bool layer=false;IntPtr pointer=IntPtr.Zero;Guid key=WfpPolicy.SubLayer;
            try{
                uint status=Native.FwpmSubLayerGetByKey0(engine,ref key,out pointer);
                if(status==0){var value=Read<SubLayerNative>(pointer);if(value.key!=key||value.flags!=1||!DisplayMatches(value.display)||value.provider!=IntPtr.Zero||value.weight!=0x6000||!WfpPolicy.Same(ReadBlob(value.data),NamespaceData))throw new InvalidDataException("同名WFP SubLayer归属异常，未覆盖。");layer=true;}
                else if(status!=0x80320007)Check(status,"读取WFP SubLayer");
            }finally{Free(ref pointer);}
            if(create){using(var arena=new Arena()){
                if(!layer){var value=new SubLayerNative{key=WfpPolicy.SubLayer,display=arena.Display(),flags=1,provider=IntPtr.Zero,data=arena.Blob(NamespaceData),weight=0x6000};Check(Native.FwpmSubLayerAdd0(engine,ref value,IntPtr.Zero),"创建专用WFP SubLayer");layer=true;}
            }}
            return layer;
        }
        private static bool DisplayMatches(Display value){return Marshal.PtrToStringUni(value.name)==WfpPolicy.Marker&&Marshal.PtrToStringUni(value.description)==NamespaceDescription;}
        public WfpRule Find(Guid key)
        {
            IntPtr pointer=IntPtr.Zero;try{
                uint status=Native.FwpmFilterGetByKey0(engine,ref key,out pointer);if(status==0x80320003)return null;Check(status,"读取指定WFP过滤器");var filter=Read<FilterNative>(pointer);
                return ReadRule(filter);
            }finally{Free(ref pointer);}
        }
        private static WfpRule ReadRule(FilterNative filter)
        {
            var rule=new WfpRule{Key=filter.key,Layer=filter.layer,Provider=filter.provider==IntPtr.Zero?Guid.Empty:Read<Guid>(filter.provider),SubLayer=filter.subLayer,Flags=filter.flags,Action=filter.action.type,ActionKey=filter.action.key,ConditionCount=filter.count,Weight=filter.weight.type==4&&filter.weight.value!=IntPtr.Zero?unchecked((ulong)Marshal.ReadInt64(filter.weight.value)):0,PlainContext=filter.context.raw==0&&filter.reserved==IntPtr.Zero,Name=Marshal.PtrToStringUni(filter.display.name),Description=Marshal.PtrToStringUni(filter.display.description),Data=ReadBlob(filter.data)};
            if(filter.count==1&&filter.conditions!=IntPtr.Zero){var condition=Read<ConditionNative>(filter.conditions);rule.ConditionKey=condition.key;rule.MatchType=condition.match;rule.ValueType=condition.value.type;if(condition.value.type==12&&condition.value.value!=IntPtr.Zero)rule.AppId=ReadBlob(Read<Blob>(condition.value.value));}
            return rule;
        }
        public System.Collections.Generic.List<WfpRule> EnumerateOwned()
        {
            var result=new System.Collections.Generic.List<WfpRule>();IntPtr handle=IntPtr.Zero;
            Check(Native.FwpmFilterCreateEnumHandle0(engine,IntPtr.Zero,out handle),"创建WFP只读枚举");
            try{uint total=0;while(true){IntPtr entries=IntPtr.Zero;uint count=0;
                try{Check(Native.FwpmFilterEnum0(engine,handle,256,out entries,out count),"枚举WFP过滤器");
                    if(count>256||count>0&&entries==IntPtr.Zero)throw new InvalidDataException("WFP枚举长度/指针异常。");
                    total+=count;if(total>100000)throw new InvalidDataException("WFP规则过多，列表未确认，未执行批量操作。");
                    for(int i=0;i<(int)count;i++){var filter=Read<FilterNative>(Marshal.ReadIntPtr(entries,i*IntPtr.Size));if(filter.subLayer==WfpPolicy.SubLayer){var rule=ReadRule(filter);WfpPolicy.Inventory(new[]{rule});result.Add(rule);if(result.Count>20000)throw new InvalidDataException("本工具WFP规则过多，列表未确认。");}}
                    if(count==0)break;
                }finally{Free(ref entries);}
            }}finally{if(handle!=IntPtr.Zero)Native.FwpmFilterDestroyEnumHandle0(engine,handle);}
            return result;
        }
        public void Add(WfpRule rule)
        {
            using(var arena=new Arena()){
                var condition=new ConditionNative{key=rule.ConditionKey,match=rule.MatchType,value=new ValueNative{type=12,value=arena.Struct(arena.Blob(rule.AppId))}};
                var value=new FilterNative{key=rule.Key,display=new Display{name=arena.Text(rule.Name),description=arena.Text(rule.Description)},flags=rule.Flags,provider=IntPtr.Zero,data=arena.Blob(rule.Data),layer=rule.Layer,subLayer=rule.SubLayer,weight=new ValueNative{type=4,value=arena.Struct(rule.Weight)},count=1,conditions=arena.Struct(condition),action=new ActionNative{type=0x1001,key=Guid.Empty}};
                ulong id;Check(Native.FwpmFilterAdd0(engine,ref value,IntPtr.Zero,out id),"创建指定EXE的WFP过滤器");
            }
        }
        public void Delete(Guid key){Check(Native.FwpmFilterDeleteByKey0(engine,ref key),"移除本工具指定WFP过滤器");}
        public void Dispose(){if(engine!=IntPtr.Zero){if(transaction){Native.FwpmTransactionAbort0(engine);transaction=false;}Native.FwpmEngineClose0(engine);engine=IntPtr.Zero;}}
        private static T Read<T>(IntPtr pointer){if(pointer==IntPtr.Zero)throw new InvalidDataException("WFP返回空指针。");return (T)Marshal.PtrToStructure(pointer,typeof(T));}
        private static byte[] ReadBlob(Blob blob){if(blob.size>65536||blob.size>0&&blob.data==IntPtr.Zero)throw new InvalidDataException("WFP返回的数据长度/指针异常。");byte[] data=new byte[blob.size];if(data.Length>0)Marshal.Copy(blob.data,data,0,data.Length);return data;}
        private static void Free(ref IntPtr pointer){if(pointer!=IntPtr.Zero)Native.FwpmFreeMemory0(ref pointer);}
        private sealed class Arena:IDisposable
        {
            private readonly System.Collections.Generic.List<IntPtr> allocated=new System.Collections.Generic.List<IntPtr>();
            public IntPtr Text(string value){IntPtr pointer=Marshal.StringToHGlobalUni(value);allocated.Add(pointer);return pointer;}
            public IntPtr Struct<T>(T value){IntPtr pointer=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(T)));allocated.Add(pointer);Marshal.StructureToPtr(value,pointer,false);return pointer;}
            public Blob Blob(byte[] data){if(data.Length==0)return new Blob();IntPtr pointer=Marshal.AllocHGlobal(data.Length);allocated.Add(pointer);Marshal.Copy(data,0,pointer,data.Length);return new Blob{size=(uint)data.Length,data=pointer};}
            public Display Display(){return new Display{name=Text(WfpPolicy.Marker),description=Text(NamespaceDescription)};}
            public void Dispose(){for(int i=allocated.Count-1;i>=0;i--)Marshal.FreeHGlobal(allocated[i]);allocated.Clear();}
        }
        [StructLayout(LayoutKind.Sequential)] public struct Blob{public uint size;public IntPtr data;}
        [StructLayout(LayoutKind.Sequential)] public struct Display{public IntPtr name,description;}
        [StructLayout(LayoutKind.Sequential)] public struct ValueNative{public uint type;public IntPtr value;}
        [StructLayout(LayoutKind.Sequential)] public struct SubLayerNative{public Guid key;public Display display;public uint flags;public IntPtr provider;public Blob data;public ushort weight;}
        [StructLayout(LayoutKind.Sequential)] public struct ConditionNative{public Guid key;public uint match;public ValueNative value;}
        [StructLayout(LayoutKind.Sequential)] public struct ActionNative{public uint type;public Guid key;}
        [StructLayout(LayoutKind.Explicit,Size=16)] public struct ContextNative{[FieldOffset(0)]public ulong raw;[FieldOffset(0)]public Guid key;}
        // SDK context union is 8-aligned; CLR explicit Guid union otherwise aligns to 4.
        [StructLayout(LayoutKind.Sequential)] public struct FilterNative{public Guid key;public Display display;public uint flags;public IntPtr provider;public Blob data;public Guid layer,subLayer;public ValueNative weight;public uint count;public IntPtr conditions;public ActionNative action;public uint contextAlignmentPadding;public ContextNative context;public IntPtr reserved;public ulong id;public ValueNative effectiveWeight;}
        private static class Native
        {
            private const string Dll="fwpuclnt.dll";
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterCreateEnumHandle0(IntPtr handle,IntPtr template,out IntPtr enumeration);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterEnum0(IntPtr handle,IntPtr enumeration,uint requested,out IntPtr entries,out uint count);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterDestroyEnumHandle0(IntPtr handle,IntPtr enumeration);
            [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmEngineOpen0(string server,uint auth,IntPtr identity,IntPtr session,out IntPtr handle);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmEngineClose0(IntPtr handle);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmTransactionBegin0(IntPtr handle,uint flags);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmTransactionCommit0(IntPtr handle);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmTransactionAbort0(IntPtr handle);
            [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmGetAppIdFromFileName0(string file,out IntPtr id);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern void FwpmFreeMemory0(ref IntPtr memory);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmSubLayerGetByKey0(IntPtr handle,ref Guid key,out IntPtr value);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmSubLayerAdd0(IntPtr handle,ref SubLayerNative value,IntPtr security);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterGetByKey0(IntPtr handle,ref Guid key,out IntPtr value);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterAdd0(IntPtr handle,ref FilterNative value,IntPtr security,out ulong id);
            [DllImport(Dll,ExactSpelling=true)][DefaultDllImportSearchPaths(DllImportSearchPath.System32)]internal static extern uint FwpmFilterDeleteByKey0(IntPtr handle,ref Guid key);
        }
    }
}
