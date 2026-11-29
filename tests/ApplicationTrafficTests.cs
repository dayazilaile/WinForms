using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WinForms;
class ApplicationTrafficTests
{
    static int passed;
    static void Check(bool value,string message){if(!value)throw new Exception(message);passed++;Console.WriteLine("PASS "+message);}
    static void Reject(Action action,string message){try{action();}catch(ArgumentException){Check(true,message);return;}throw new Exception("Expected rejection: "+message);}
    static AutoStep Step(string type,string a="D:\\Programs\\Demo.exe",string b="",string c=""){return new AutoStep{Type=type,A=a,B=b,C=c};}
    static int Main(){try{
        Check(ApplicationTrafficService.Actions.Length==4&&ApplicationTrafficService.Actions.All(x=>AutomationService.Types.Contains(x)),"All four native application traffic actions are exposed in both engines");
        foreach(string path in new[]{"demo.exe",@"\\server\share\Demo.exe",@"D:\foo*.exe",@"D:\demo[1].exe",@"%ProgramFiles%\demo.exe",@"D:\demo.exe:stream.exe","D:\\demo.exe\n"}){
            if(path.EndsWith("\n")){Reject(()=>ApplicationTrafficService.PathValue(path+"bad"),"Control character cannot enter application path");continue;}Reject(()=>ApplicationTrafficService.PathValue(path),"Ambiguous/wildcard/nonlocal application path rejected: "+path);
        }
        Check(ApplicationTrafficService.PathValue(" D:/Program Files/Demo's App.exe ")==@"D:\Program Files\Demo's App.exe","Full local EXE selection preserves path and apostrophe without reducing to process name");
        Check(ApplicationTrafficService.RateBits("0.01")==10000&&ApplicationTrafficService.RateBits("1.25")==1250000&&ApplicationTrafficService.RateBits("100000")==100000000000,"Upload Mb/s converts exactly to bits per second with explicit bounds");
        foreach(string rate in new[]{"0","0.001","100001","1,5","-1","1e2","NaN"})Reject(()=>ApplicationTrafficService.RateBits(rate),"Invalid upload rate rejected: "+rate);
        Reject(()=>ApplicationTrafficService.Check(Step(ApplicationTrafficService.Block,b:"10")),"Only upload-limit action accepts rate parameter");
        Reject(()=>ApplicationTrafficService.Check(Step(ApplicationTrafficService.Limit,b:"1",c:"download")),"Unused third parameter cannot pretend download control");
        foreach(string type in ApplicationTrafficService.Actions)Reject(()=>AutomationService.ValidateFlow(new List<AutoStep>{Step("重试开始",b:""),Step(type,b:type==ApplicationTrafficService.Limit?"2":""),Step("重试结束")}),"Native application rule mutations cannot be automatically retried: "+type);
        Reject(()=>AutomationService.ValidateFlow(new List<AutoStep>{Step("双向限速")}),"Imported unsupported bidirectional action cannot silently become a no-op");
        string helper=ApplicationTrafficService.LoadHelper();Check(helper.Contains("definitions only")&&helper.Contains("HNetCfg.FwPolicy2")&&helper.Contains("-PolicyStore ActiveStore"),"Same-version reviewable script includes Windows firewall and explicitly temporary native QoS");
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated-app-traffic");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"helper.ps1"),helper,new UTF8Encoding(true));
        foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){
            var steps=new List<AutoStep>{Step(ApplicationTrafficService.Block,@"D:\Demo's App.exe"),Step(ApplicationTrafficService.Limit,b:"1.25"),Step(ApplicationTrafficService.Unlimit),Step(ApplicationTrafficService.Unblock)};
            string script=AutomationService.MakeScript(steps,engine,0,false);Check(script.Contains("Invoke-ITAppTraffic '禁止应用联网' 'D:\\Demo''s App.exe' 0")&&script.Contains("'限制应用上传' 'D:\\Programs\\Demo.exe' 1250000"),"Exact quoted EXE paths and upload bits emitted: "+engine);
            Check(script.Contains("function Write-ITNetworkAudit")&&script.Contains("Write-ITNetworkAudit '开始'")&&!script.Contains("Requires Windows 8/Server 2012"),"New network actions audit to script directory without unrelated NetTCPIP preflight: "+engine);
            Check(!script.Contains("Set-NetFirewallProfile")&&!script.Contains("ExecutionPolicy")&&!script.Contains("Add-MpPreference")&&!script.Contains("Set-Service"),"Application commands do not turn off global protection or change script policy: "+engine);
            File.WriteAllText(Path.Combine(folder,engine+".ps1"),script,new UTF8Encoding(true));AutomationService.ExportBat(Path.Combine(folder,engine+".bat"),steps,new AutoWorkflowSettings{Engine=engine,StartupDelaySeconds=0,RunAsAdministrator=false,DeleteOnSuccess=false,HideConsole=false,DiagnosticMode=false});Check(new FileInfo(Path.Combine(folder,engine+".bat")).Length>100,"Complete single BAT exported for native network actions: "+engine);
        }
        Check(!AutomationService.MakeScript(new List<AutoStep>{Step("等待毫秒","1")},BatInputEngine.SendInput,0,false).Contains("function Invoke-ITAppTraffic"),"Unrelated automation does not load the new script");
        string flow=Path.Combine(folder,"traffic.workflow.txt");var original=new List<AutoStep>{Step(ApplicationTrafficService.Limit,b:"3.14")};AutomationService.Save(flow,original);var loaded=AutomationService.Load(flow);Check(loaded.Count==1&&loaded[0].A==original[0].A&&loaded[0].B=="3.14","Application path and upload limit survive workflow save/load");
        string visible=AutomationService.ApplicationTrafficExecutionScript(ApplicationTrafficService.Limit,@"D:\Demo's App.exe","1.25",@"E:\Tool's folder",@"E:\Tool's folder\Logs\result.txt");File.WriteAllText(Path.Combine(folder,"visible.ps1"),visible,new UTF8Encoding(true));Check(visible.Length<25000&&!visible.Contains("FromBase64String")&&!visible.Contains("ScriptBlock]::Create")&&visible.Contains("WriteAllText")&&visible.Contains("WinForms-traffic-command"),"Direct UI command is bounded plain text and records results only under explicit software root");
        string template=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Scripts","ApplicationTraffic.ps1");byte[] old=File.ReadAllBytes(template);try{File.AppendAllText(template,"\n# modified\n");bool failed=false;try{ApplicationTrafficService.LoadHelper();}catch(InvalidDataException){failed=true;}Check(failed,"Modified helper is rejected before a command can run");}finally{File.WriteAllBytes(template,old);}
        Console.WriteLine("APPLICATION TRAFFIC TOTAL PASS "+passed);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
