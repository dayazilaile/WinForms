// Windows development/CI only: unused EXE fixture, one rollback-only WFP transaction; never commit or execute fixture.
using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using WinForms;
class ApplicationWfpNativeSmoke
{
    static int Main()
    {
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wfp-native-"+Guid.NewGuid().ToString("N"));string reportFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wfp-native-smoke.txt");var report=new StringBuilder();string nativeReturn="";int code=1;
        try{
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT){Console.WriteLine("SKIP native WFP: Windows required");return 0;}
            using(var user=WindowsIdentity.GetCurrent())if(!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)){Console.WriteLine("SKIP native WFP: administrator required; no native pass claimed");return 0;}
            Directory.CreateDirectory(root);string fixture=Path.Combine(root,"UnusedTarget.exe");File.Copy(Assembly.GetExecutingAssembly().Location,fixture);
            report.AppendLine("Fixture EXE is a unique unused copy, never executed. No transaction commit is performed.");report.AppendLine("OS="+Environment.OSVersion+";pointer="+IntPtr.Size);
            using(var backend=new NativeWfpBackend()){
                byte[] appId=backend.ApplicationId(fixture);report.AppendLine("NativeAppIdSHA256="+WfpPolicy.Hex(WfpPolicy.Hash(appId)));bool begun=false;
                try{
                    backend.Begin();begun=true;
                    for(int i=0;i<4;i++)if(backend.Find(WfpPolicy.Key(fixture,i))!=null)throw new Exception("Unexpected pre-existing fixture key; refusing test");
                    backend.EnsureNamespace(true);
                    for(int i=0;i<4;i++){
                        var requested=WfpPolicy.Create(fixture,i,appId);backend.Add(requested);var actual=backend.Find(requested.Key);
                        if(i==0)nativeReturn=actual==null?"filter=null":"Flags=0x"+actual.Flags.ToString("X8")+";ActionKey="+actual.ActionKey+";PlainContext="+actual.PlainContext;report.AppendLine("Requested: "+WfpPolicy.Describe(requested));report.AppendLine("Actual: "+WfpPolicy.Describe(actual));WfpPolicy.Validate(actual,fixture,i,appId,true);
                    }
                    var inventory=WfpPolicy.Inventory(backend.EnumerateOwned());bool located=false;
                    foreach(var item in inventory)if(String.Equals(item.Path,fixture,StringComparison.OrdinalIgnoreCase)&&item.Count==4&&item.Enabled==4)located=true;
                    if(!located)throw new Exception("Native inventory did not return the exact four-layer fixture");
                    report.AppendLine("PASS actual Windows four-layer add/readback and read-only inventory inside rollback-only transaction");
                }finally{if(begun){backend.Abort();report.AppendLine("Rollback requested successfully");}}
                for(int i=0;i<4;i++)if(backend.Find(WfpPolicy.Key(fixture,i))!=null)throw new Exception("Fixture filter remains after rollback; inspect exact fixture keys in report");
                report.AppendLine("PASS rollback leaves all four fixture keys absent");
            }
            code=0;
        }catch(Exception ex){report.AppendLine("NATIVE WFP CHECK FAILED: "+ex);}
        finally{try{if(Directory.Exists(root))Directory.Delete(root,true);}catch(Exception ex){report.AppendLine("Fixture cleanup: "+ex.Message);}File.WriteAllText(reportFile,report.ToString(),Encoding.UTF8);Console.WriteLine(report);}
        if(code==0)Console.WriteLine("::notice title=Native WFP roundtrip::PASS actual Windows add/readback, inventory and rollback; "+nativeReturn);else Console.WriteLine("::error title=Native WFP roundtrip::"+report.ToString().Replace("%","%25").Replace("\r","").Replace("\n","%0A"));
        return code;
    }
}
