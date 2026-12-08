using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using WinForms;
class DirectoryDeleteTests
{
    static int passed;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);passed++;Console.WriteLine("PASS "+name);}
    static void Reject(Action action,string name){try{action();}catch(ArgumentException){Check(true,name);return;}throw new Exception("Expected rejection: "+name);}
    static int Main(){try{
        Check(AutomationService.Types.Contains(AutomationService.ClearDirectoryContents)&&AutomationService.Types.Contains(AutomationService.DeleteDirectory),"Both precise directory action names are available");
        foreach(string path in new[]{@"D:\Cache\中文 [1] O'Reilly &100%!",@"\\server\share\ordinary-folder"})Check(AutomationService.CheckDirectoryDeletePath(path)==path,"Exact local/UNC directory accepted without wildcard expansion: "+path);
        foreach(string path in new[]{"",@"D:\",@"\\server\share\",@"relative\folder",@"D:\a\*",@"D:\a\..\b",@"D:\a\dot.",@"D:\a\space ",@"D:\a\NUL.txt",@"D:\PROGRA~1\App",@"D:\a:stream",@"\\?\D:\folder",@"D:\Windows\Temp",@"D:\EFI\Boot",@"C:\Users\Student"})Reject(()=>AutomationService.CheckDirectoryDeletePath(path),"Unsafe/ambiguous directory refused: "+path);
        foreach(string type in new[]{AutomationService.ClearDirectoryContents,AutomationService.DeleteDirectory}){
            var item=new AutoStep{Type=type,A=@"D:\Cache\folder [1]"};AutomationService.ValidateFlow(new List<AutoStep>{item});Check(true,"Normal action validates: "+type);
            Reject(()=>AutomationService.ValidateFlow(new List<AutoStep>{new AutoStep{Type="重试开始",A="2"},item,new AutoStep{Type="重试结束"}}),"Irreversible directory action cannot enter retry blocks: "+type);
            Reject(()=>AutomationService.CheckDirectoryDeleteAction(new AutoStep{Type=type,A=item.A,B="unexpected"}),"Unused parameters are not silently accepted: "+type);
            foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){
                string script=AutomationService.MakeScript(new List<AutoStep>{item},engine,0,false);
                Check(script.Contains("Invoke-ITDirectoryDelete 'D:\\Cache\\folder [1]' "+(type==AutomationService.DeleteDirectory?"$true":"$false"))&&!script.Contains("Write-ITNetworkAudit")&&!script.Contains("Start-Transcript")&&!script.Contains("network-operations-v1.tsv"),"Exact target/mode and no runtime logs: "+type+" / "+engine);
                Check(script.Contains("[IO.Directory]::Delete($item.FullName,$false)")&&!script.Contains("-Recurse"),"Folders use nonrecursive final removal after explicit descendant checks: "+engine);
            }
        }
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated-directory-delete");Directory.CreateDirectory(dir);string workflow=Path.Combine(dir,"directory.workflow.txt");var items=new List<AutoStep>{new AutoStep{Type=AutomationService.ClearDirectoryContents,A=@"D:\普通目录"},new AutoStep{Type=AutomationService.DeleteDirectory,A=@"D:\另一个目录"}};AutomationService.Save(workflow,items);var loaded=AutomationService.Load(workflow);Check(loaded.Count==2&&loaded[0].A==items[0].A&&loaded[1].Type==AutomationService.DeleteDirectory,"Directory actions round-trip workflow save/load");
        string helper=(string)typeof(AutomationService).GetField("DirectoryDeleteHelper",BindingFlags.Static|BindingFlags.NonPublic).GetRawConstantValue();File.WriteAllText(Path.Combine(dir,"helper.ps1"),helper,new UTF8Encoding(true));
        foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){string bat=Path.Combine(dir,engine+".bat");AutomationService.ExportBat(bat,items,new AutoWorkflowSettings{Engine=engine,DiagnosticMode=false,DeleteOnSuccess=false,RunAsAdministrator=false,StartupDelaySeconds=0});string text=File.ReadAllText(bat),marker=":__ITTOOLKIT_PAYLOAD_V1__";string payload=Encoding.Unicode.GetString(Convert.FromBase64String(text.Substring(text.LastIndexOf(marker,StringComparison.Ordinal)+marker.Length).Trim()));Check(payload.Contains(helper)&&!payload.Contains("AppendAllText")&&!payload.Contains("Write-ITNetworkAudit"),"Single-BAT export includes canonical deletion helper and no logs: "+engine);File.WriteAllText(Path.Combine(dir,engine+".ps1"),payload,new UTF8Encoding(true));}
        Console.WriteLine("DIRECTORY DELETE TOTAL PASS "+passed);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
