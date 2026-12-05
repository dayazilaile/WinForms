using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using WinForms;
class ApplicationWfpTests
{
    static int passed;
    static void Check(bool value,string name){if(!value)throw new Exception(name);passed++;Console.WriteLine("PASS "+name);}
    static void Reject(Action action,string name,string fragment=""){try{action();}catch(Exception e){if(fragment.Length>0&&!e.Message.Contains(fragment))throw;Check(true,name);return;}throw new Exception("Expected failure: "+name);}
    static WfpRule Clone(WfpRule r){return new WfpRule{Key=r.Key,Layer=r.Layer,Provider=r.Provider,SubLayer=r.SubLayer,ConditionKey=r.ConditionKey,ActionKey=r.ActionKey,Flags=r.Flags,Action=r.Action,ConditionCount=r.ConditionCount,MatchType=r.MatchType,ValueType=r.ValueType,Weight=r.Weight,PlainContext=r.PlainContext,AppId=(byte[])r.AppId.Clone(),Data=(byte[])r.Data.Clone(),Name=r.Name,Description=r.Description};}
    sealed class Mock:IWfpBackend
    {
        public Dictionary<Guid,WfpRule> Rows=new Dictionary<Guid,WfpRule>();Dictionary<Guid,WfpRule> snapshot;bool snapshotNs;
        public bool Namespace,Collision,FailCommit,AmbiguousCommit,FailAbort,BadReadback;
        public int Adds,Deletes,Aborts,Commits,AppIds,FailAddAt,FailDeleteAt;
        public byte[] Id=Encoding.Unicode.GetBytes("\\device\\harddiskvolume2\\programs\\demo.exe\0");
        public byte[] ApplicationId(string path){AppIds++;return (byte[])Id.Clone();}
        public void Begin(){snapshot=new Dictionary<Guid,WfpRule>();foreach(var item in Rows)snapshot.Add(item.Key,Clone(item.Value));snapshotNs=Namespace;}
        public bool EnsureNamespace(bool create){if(Collision)throw new Exception("namespace collision");if(create)Namespace=true;return Namespace;}
        public WfpRule Find(Guid key){WfpRule rule;if(!Rows.TryGetValue(key,out rule))return null;var result=Clone(rule);if(BadReadback&&Commits>0)result.Action=0;return result;}
        public void Add(WfpRule rule){Adds++;if(Adds==FailAddAt)throw new Exception("mock add denied");Rows.Add(rule.Key,Clone(rule));}
        public void Delete(Guid key){Deletes++;if(Deletes==FailDeleteAt)throw new Exception("mock delete denied");Rows.Remove(key);}
        public void Commit(){if(FailCommit)throw new Exception("mock commit denied");Commits++;snapshot=null;if(AmbiguousCommit)throw new Exception("mock commit response lost");}
        public void Abort(){Aborts++;if(FailAbort||snapshot==null)throw new Exception("mock abort unconfirmed");Rows=snapshot;Namespace=snapshotNs;snapshot=null;}
        public void Dispose(){}
    }
    static void Layouts()
    {
        bool x64=IntPtr.Size==8;Type t=typeof(NativeWfpBackend);string[] types={"Blob","ValueNative","SubLayerNative","ConditionNative","ActionNative","ContextNative","FilterNative"};int[] sizes=x64?new[]{16,16,72,40,20,16,200}:new[]{8,8,44,28,20,16,152};
        for(int i=0;i<types.Length;i++)Check(Marshal.SizeOf(t.GetNestedType(types[i]))==sizes[i],"Windows SDK size "+types[i]+" / pointer "+IntPtr.Size);
        string[] fields={"provider","data","layer","weight","count","conditions","action","context","reserved","id","effectiveWeight"};int[] offsets=x64?new[]{40,48,64,96,112,120,128,152,168,176,184}:new[]{28,32,40,72,80,84,88,112,128,136,144};
        for(int i=0;i<fields.Length;i++)Check(Marshal.OffsetOf(typeof(NativeWfpBackend.FilterNative),fields[i]).ToInt32()==offsets[i],"Windows SDK filter field offset "+fields[i]);
        var native=t.GetNestedType("Native",BindingFlags.NonPublic);foreach(var method in native.GetMethods(BindingFlags.Static|BindingFlags.NonPublic)){
            var dll=(DllImportAttribute)Attribute.GetCustomAttribute(method,typeof(DllImportAttribute));if(dll==null)continue;var search=(DefaultDllImportSearchPathsAttribute)Attribute.GetCustomAttribute(method,typeof(DefaultDllImportSearchPathsAttribute));Check(dll.Value=="fwpuclnt.dll"&&search!=null&&search.Paths==DllImportSearchPath.System32,"WFP import restricted to System32: "+method.Name);
        }
    }
    static int Main(){try{
        Layouts();const string path=@"D:\Programs\Demo.exe";
        Check(WfpPolicy.Key(path,0)==WfpPolicy.Key(path.ToLowerInvariant(),0)&&WfpPolicy.Key(path,0)!=WfpPolicy.Key(path,1),"Filter keys are path-case stable and layer-specific");
        Reject(()=>WfpPolicy.Create(path,0,new byte[]{0,0}),"Empty application blob cannot create a broad filter");
        Reject(()=>WfpPolicy.Create(path,0,new byte[]{0,0,0,0}),"All-zero application identity is rejected");
        var api=new Mock();string report=WfpPolicy.Apply(path,false,api);
        Check(api.Rows.Count==4&&api.Adds==4&&api.Commits==1&&api.Namespace&&report.Contains("未实测"),"Atomic application block creates exactly four persistent layers and limits its claim");
        foreach(var row in api.Rows.Values)Check(row.ConditionCount==1&&row.ConditionKey==WfpPolicy.AppCondition&&row.MatchType==0&&row.ValueType==12&&row.Action==0x1001&&row.Flags==1&&row.Provider==Guid.Empty,"Each filter matches only exact ALE application blob and blocks without override/callout flags");
        WfpPolicy.Apply(path.ToLowerInvariant(),false,api);Check(api.Adds==4,"Repeated block with different DOS path casing adds no filters");
        foreach(var row in api.Rows.Values){row.Flags|=0x40;row.ActionKey=Guid.NewGuid();row.PlainContext=false;}
        WfpPolicy.Apply(path,false,api);Check(api.Adds==4,"Engine INDEXED flag and reserved BLOCK fields do not invalidate exact ownership");
        api.Rows[WfpPolicy.Key(path,0)].Flags|=0x20;
        Reject(()=>WfpPolicy.Apply(path,false,api),"Disabled returned filter never claims active block","停用");
        WfpPolicy.Apply(path,true,api);Check(api.Rows.Count==0,"Disabled/indexed exact owned filters remain restorable");
        api=new Mock();WfpPolicy.Apply(path,false,api);
        var foreign=Clone(api.Rows[WfpPolicy.Key(path,0)]);foreign.Key=Guid.NewGuid();api.Rows.Add(foreign.Key,foreign);int appIds=api.AppIds;
        WfpPolicy.Apply(path,true,api);Check(api.Rows.Count==1&&api.Rows.ContainsKey(foreign.Key)&&api.AppIds==appIds&&api.Namespace,"Restore touches only its four known keys, needs no surviving EXE/AppId and keeps shared namespace");
        WfpPolicy.Apply(path,true,api);Check(api.Deletes==4,"Repeated restore is idempotent");
        api=new Mock{FailAddAt=3};Reject(()=>WfpPolicy.Apply(path,false,api),"Third-layer failure is reported as transaction rollback","事务已回退");Check(api.Rows.Count==0&&!api.Namespace&&api.Aborts==1,"Failed creation also rolls back newly-created namespace");
        api=new Mock{Collision=true};Reject(()=>WfpPolicy.Apply(path,false,api),"Foreign namespace collision cannot be adopted");Check(api.Adds==0,"Namespace collision precedes all filter writes");
        api=new Mock();WfpPolicy.Apply(path,false,api);api.FailDeleteAt=3;Reject(()=>WfpPolicy.Apply(path,true,api),"Partial deletion fails atomically");Check(api.Rows.Count==4&&api.Aborts==1,"Failed restore leaves all original filters present");
        api=new Mock();WfpPolicy.Apply(path,false,api);api.Rows[WfpPolicy.Key(path,2)].ConditionCount=0;Reject(()=>WfpPolicy.Apply(path,true,api),"Modified/broadened same-key filter cannot be deleted");Check(api.Deletes==0,"All four ownership records checked before any deletion");
        foreach(uint unsafeFlag in new uint[]{2,4,8,16,0x1000}){api=new Mock();WfpPolicy.Apply(path,false,api);api.Rows[WfpPolicy.Key(path,0)].Flags|=unsafeFlag;Reject(()=>WfpPolicy.Apply(path,true,api),"Unsafe flags still reject scope/override changes: "+unsafeFlag,"标志");Check(api.Deletes==0,"Unsafe flag refusal precedes all deletion");}
        api=new Mock();WfpPolicy.Apply(path,false,api);api.Rows[WfpPolicy.Key(path,0)].Weight=99;Reject(()=>WfpPolicy.Apply(path,true,api),"Unrecognized explicit weight is not blindly accepted","Weight=0x");
        api=new Mock();WfpPolicy.Apply(path,false,api);api.Id=Encoding.Unicode.GetBytes("different-device\0");Reject(()=>WfpPolicy.Apply(path,false,api),"Changed native AppId at same DOS path requires explicit old-rule restore");Check(api.Adds==4,"Changed identity never silently retargets filters");WfpPolicy.Apply(path,true,api);Check(api.Rows.Count==0,"Old bound rules can still be restored after native identity changes");
        api=new Mock{FailCommit=true};Reject(()=>WfpPolicy.Apply(path,false,api),"Rejected commit rolls back");Check(api.Rows.Count==0&&api.Aborts==1,"Rejected commit leaves no committed application filters");
        api=new Mock{AmbiguousCommit=true};Reject(()=>WfpPolicy.Apply(path,false,api),"Lost commit acknowledgement reports uncertainty","回退未确认");Check(api.Rows.Count==4,"Uncertain commit does not falsely promise no filters remain");
        api=new Mock{BadReadback=true};Reject(()=>WfpPolicy.Apply(path,false,api),"Post-commit readback failure reports already-committed uncertainty","已提交");Check(api.Rows.Count==4&&api.Aborts==0,"Readback uncertainty does not blindly delete committed filters");
        api=new Mock();WfpPolicy.Apply(path,false,api);api.Rows.Remove(WfpPolicy.Key(path,1));report=WfpPolicy.Inspect(path,api);Check(report.Contains("3/4")&&report.Contains("不完整")&&api.Adds==4,"Inspection shows partial count without repairing or claiming traffic effect");WfpPolicy.Apply(path,false,api);Check(api.Rows.Count==4&&api.Adds==5,"Known owned incomplete filter set can be completed transactionally");
        foreach(string bad in new[]{"a.exe",@"\\host\share\a.exe",@"C:\a*.exe",@"C:\a.exe:other.exe"})Reject(()=>WfpPolicy.PathValue(bad),"WFP public path rejects nonlocal/wildcard/ADS target: "+bad);
        var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated-wfp");Directory.CreateDirectory(folder);
        foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){
            var steps=new List<AutoStep>{new AutoStep{Type=ApplicationTrafficService.WfpBlock,A=path},new AutoStep{Type=ApplicationTrafficService.WfpUnblock,A=path}};string script=AutomationService.MakeScript(steps,engine,0,false);
            Check(script.Contains("function Initialize-ITWfp")&&script.Contains("class NativeWfpBackend")&&script.Contains("'WFP禁止应用联网'")&&!script.Contains("Write-ITNetworkAudit"),"Both engines embed canonical native WFP source without BAT audit logs: "+engine);
            File.WriteAllText(Path.Combine(folder,engine+".ps1"),script,new UTF8Encoding(true));AutomationService.ExportBat(Path.Combine(folder,engine+".bat"),steps,new AutoWorkflowSettings{Engine=engine,StartupDelaySeconds=0,RunAsAdministrator=false,DeleteOnSuccess=false,HideConsole=false});Check(File.Exists(Path.Combine(folder,engine+".bat")),"WFP exports as one BAT without a companion executable: "+engine);
        }
        File.WriteAllText(Path.Combine(folder,"loader.ps1"),ApplicationTrafficService.LoadHelper(true),new UTF8Encoding(true));
        Check(!ApplicationTrafficService.LoadHelper(false).Contains("class NativeWfpBackend"),"Unrelated old operations do not embed WFP native source");
        string source=ApplicationTrafficService.LoadWfpSource();Check(!source.Contains("Process.Start")&&!source.Contains(".StartType")&&!source.Contains("Set-NetFirewall")&&!source.Contains("StartService"),"Native WFP layer contains no child-process launch, service-start or global-firewall toggles");
        string sourcePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Scripts","ApplicationWfp.cs");byte[] old=File.ReadAllBytes(sourcePath);try{File.AppendAllText(sourcePath,"\n// tamper\n");Reject(()=>ApplicationTrafficService.LoadWfpSource(),"Canonical WFP source integrity checked before export");}finally{File.WriteAllBytes(sourcePath,old);}
        var inventoryRules=new System.Collections.Generic.List<WfpRule>();for(int layer=0;layer<4;layer++)inventoryRules.Add(WfpPolicy.Create(path,layer,new byte[]{1,2,3,4}));
        var listing=WfpPolicy.Inventory(inventoryRules);Check(listing.Count==1&&listing[0].Count==4&&listing[0].Enabled==4,"Read-only inventory groups exact owned four-layer filters by EXE");
        inventoryRules[0].Flags|=0x20;listing=WfpPolicy.Inventory(inventoryRules);Check(listing[0].Enabled==3,"Inventory distinguishes disabled filters without claiming complete block");
        var alien=Clone(inventoryRules[0]);alien.SubLayer=Guid.NewGuid();listing=WfpPolicy.Inventory(new[]{alien});Check(listing.Count==0,"Other WFP sublayers are never management targets");
        var altered=Clone(inventoryRules[1]);altered.Action=0;Reject(()=>WfpPolicy.Inventory(new[]{altered}),"Modified owned-namespace rule refuses bulk inventory");
        Reject(()=>WfpPolicy.Inventory(new[]{inventoryRules[1],inventoryRules[1]}),"Duplicate filter keys never produce a trusted list");
        altered=Clone(inventoryRules[1]);altered.Data=Encoding.UTF8.GetBytes("foreign|"+path+"|fake");Reject(()=>WfpPolicy.Inventory(new[]{altered}),"Foreign provider data in private sublayer is not adopted");
        Console.WriteLine("APPLICATION WFP TOTAL PASS "+passed);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
