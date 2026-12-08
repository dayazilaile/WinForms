using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WinForms;
class NoLogBatTests
{
    static int passed;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);passed++;Console.WriteLine("PASS "+label);}
    static int Main(){try{
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated-no-log");Directory.CreateDirectory(folder);
        var cases=new List<AutoStep>{new AutoStep{Type="等待毫秒",A="1"},new AutoStep{Type="随机设置 IPv4",A="自动有线",B="192.0.2",C="192.0.2.254|结束脚本"},new AutoStep{Type="设置静态 IPv4",A="自动有线",B="192.0.2.9",C="255.255.255.0|192.0.2.1"},new AutoStep{Type="设置 DNS",A="自动有线",B="1.1.1.1",C="8.8.8.8"},new AutoStep{Type="设置默认网关",A="自动有线",B="192.0.2.1"},new AutoStep{Type="IP及DNS切换 DHCP",A="自动有线"}};
        cases.Add(new AutoStep{Type=AutomationService.ClearDirectoryContents,A=@"D:\Cache\one"});cases.Add(new AutoStep{Type=AutomationService.DeleteDirectory,A=@"D:\Cache\two"});
        foreach(string action in ApplicationTrafficService.Actions)cases.Add(new AutoStep{Type=action,A=@"C:\Programs\Demo.exe",B=action==ApplicationTrafficService.Limit?"1.25":""});
        foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy})foreach(bool diagnostic in new[]{false,true})foreach(var step in cases){
            string script=AutomationService.MakeScript(new List<AutoStep>{step},engine,0,diagnostic);
            Check(!script.Contains("Write-ITNetworkAudit")&&!script.Contains("network-operations-v1.tsv")&&!script.Contains("Start-Transcript")&&!script.Contains("AppendAllText")&&!script.Contains("Join-Path $root 'Logs'"),"No runtime log writer: "+engine+" / diagnostic="+diagnostic+" / "+step.Type);
        }
        foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){
            var step=new AutoStep{Type=ApplicationTrafficService.Block,A=@"C:\Programs\Demo.exe"};string bat=Path.Combine(folder,engine+".bat");
            AutomationService.ExportBat(bat,new List<AutoStep>{step},new AutoWorkflowSettings{Engine=engine,DiagnosticMode=false,HideConsole=false,RunAsAdministrator=false,DeleteOnSuccess=false,StartupDelaySeconds=0});
            string text=File.ReadAllText(bat),marker=":__ITTOOLKIT_PAYLOAD_V1__";string payload=Encoding.Unicode.GetString(Convert.FromBase64String(text.Substring(text.LastIndexOf(marker,StringComparison.Ordinal)+marker.Length).Trim()));
            Check(!payload.Contains("Write-ITNetworkAudit")&&!payload.Contains("Logs")&&!text.Contains("Start-Transcript"),"Exact single-BAT exported payload contains no log path: "+engine);
            string helper=ApplicationTrafficService.LoadHelper(false);string mocked=payload.Replace(helper,"function Invoke-ITAppTraffic {param($action,$path,$rate) if($action -ne '禁止应用联网'){throw 'unexpected action'}; 'mock owned rule verified'}");
            if(mocked==payload)throw new Exception("Failed to substitute system boundary");
            string fixture=@"$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot ('no-log-runtime-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
 $env:IT_TOOLKIT_BAT=Join-Path $root 'test script.bat'
 [IO.File]::WriteAllText((Join-Path $root 'Logs'),'blocked log path fixture')
 function Write-ITNetworkAudit {throw 'BAT must never invoke a log writer'}
 function Get-ITNetworkIdentity {throw 'BAT must never collect audit identity'}
 & {
__SCRIPT__
 }
 $files=@([IO.Directory]::GetFileSystemEntries($root))
 if($files.Count -ne 1 -or [IO.File]::ReadAllText((Join-Path $root 'Logs')) -ne 'blocked log path fixture'){throw 'Runtime created or modified files'}
 'PASS no-log BAT runtime'
}finally{[IO.Directory]::Delete($root,$true)}
".Replace("__SCRIPT__",mocked);File.WriteAllText(Path.Combine(folder,engine+".ps1"),fixture,new UTF8Encoding(true));
        }
        Console.WriteLine("NO LOG BAT TOTAL PASS "+passed);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
