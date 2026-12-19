using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WinForms;

class ProvisioningTests
{
    private static int passed;

    private static void Check(bool condition,string message)
    {
        if(!condition) throw new Exception(message);
        Console.WriteLine("PASS "+message);
        passed++;
    }

    private static void Reject(Action action,string message)
    {
        try { action(); }
        catch(ArgumentException) { Check(true,message); return; }
        throw new Exception("Expected rejection: "+message);
    }

    private static int Main()
    {
        try {
            var network=new AddressNetwork("192.168.30","255.255.255.0","192.168.30.254");
            Check(network.AddressFor(AddressNetwork.HostNumber("PC-023"))=="192.168.30.23","Hostname suffix uses decimal 023 and all three configured IPv4 octets");
            foreach(string name in new[]{"PC-00","PC-０２３","PC-023X","PC-023\n"}) Reject(()=>AddressNetwork.HostNumber(name),"Missing ASCII three-digit suffix rejected");
            foreach(int number in new[]{0,254,255,999}) Reject(()=>network.AddressFor(number),"Invalid or gateway suffix rejected: "+number);
            var smaller=new AddressNetwork("192.168.30","255.255.255.192","192.168.30.1");
            Reject(()=>smaller.AddressFor(63),"Broadcast in smaller subnet refused");
            Reject(()=>smaller.AddressFor(65),"Different subnet than the gateway refused");
            Reject(()=>new AddressNetwork("192.168.30","255.255.254.255",""),"Noncontiguous mask refused");
            var devices=new[]{
                new AddressRosterEntry{Mac="02:00:00:00:00:FF",Name="ORIGINAL-9",Address="192.168.30.100"},
                new AddressRosterEntry{Mac="02-00-00-00-00-0a",Name="ORIGINAL-2",Address="192.168.30.101"}
            };
            var plan=AddressProvisioning.Plan(network,"PC-",21,devices,devices);
            Check(plan[0].Mac=="02000000000A"&&plan[0].OldName=="ORIGINAL-2"&&plan[0].NewName=="PC-021"&&plan[0].Address=="192.168.30.21"&&plan[1].NewName=="PC-022","Selected devices sort by numeric MAC and retain original names in preview");
            var outsider=new AddressRosterEntry{Mac="02:00:00:00:00:01",Name="Other",Address="192.168.30.21"};
            Reject(()=>AddressProvisioning.Plan(network,"PC-",21,devices,new[]{outsider}),"Roster blocks IP already assigned to another adapter");
            outsider.Address="192.168.30.200"; outsider.Name="pc-022";
            Reject(()=>AddressProvisioning.Plan(network,"PC-",21,devices,new[]{outsider}),"Roster blocks duplicate computer name ignoring case");
            Reject(()=>AddressProvisioning.Plan(network,"PC-",21,new[]{devices[0],devices[0]},devices),"Duplicate MAC rejected");
            Reject(()=>AddressProvisioning.Plan(network,"PC-",254,devices,devices),"Exhaustion never silently wraps");
            Reject(()=>AddressProvisioning.NormalizeMac("01:00:5E:00:00:01"),"Multicast MAC refused");
            var map=AddressProvisioning.MacStep(network,plan);
            var host=AddressProvisioning.HostStep(network,"自动有线","192.168.30.99;192.168.30.100=02:00:00:00:00:FF");
            Check(AddressProvisioning.Reservations(host.C)["192.168.30.100"]=="0200000000FF","Reserved IP can be bound to its known owner");
            Reject(()=>AddressProvisioning.Reservations("192.168.30.100;192.168.30.100=0200000000FF"),"Contradictory reservation is refused");
            Check(AutomationKeyboard.Parse("Ctrl+A").SequenceEqual(new ushort[]{17,65})&&AutomationKeyboard.NameFor(135)=="F24","Ctrl+A and F24 share canonical key codes");
            foreach(string key in AutomationKeyboard.KeyNames){
                var code=AutomationKeyboard.Parse(key).Single();
                Check(AutomationKeyboard.NameFor(code)==key,"Manual/captured key round trip: "+key);
            }
            Check(AutomationKeyboard.Parse("WIN+NUMPADDIVIDE+PLUS+MEDIA_PLAY_PAUSE").SequenceEqual(new ushort[]{91,111,187,179}),"Extended numpad, punctuation and media constants");
            Reject(()=>AutomationKeyboard.Parse("CTRL+"),"Missing key validation");
            Reject(()=>AutomationService.ValidateFlow(new List<AutoStep>{new AutoStep{Type="按键/组合键",A="not a key"}}),"Invalid key refused before workflow persistence");
            var folder=new AutoStep{Type=AutomationService.OpenFolder,A=@"\\server\share\中文 [1] O'Reilly"};
            Check(AutomationService.CheckOpenFolder(@"D:\")==@"D:\"&&AutomationService.CheckOpenFolder(folder.A)==folder.A,"Local roots and literal UNC folders supported");
            foreach(string path in new[]{@"D:relative",@"C:\root\..",@"\\?\C:\folder",@"\\server",@"D:\tmp\*.exe",@"D:\tmp\file:stream"})
                Reject(()=>AutomationService.CheckOpenFolder(path),"Ambiguous open-folder path rejected: "+path);
            var steps=new List<AutoStep>{folder,new AutoStep{Type="按键/组合键",A="CTRL+A"},host,map};
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated-provisioning");
            Directory.CreateDirectory(dir);
            string workflow=Path.Combine(dir,"flow.workflow.txt");
            AutomationService.Save(workflow,steps);
            Check(AutomationService.Load(workflow).Select(x=>x.C).SequenceEqual(steps.Select(x=>x.C??"")),"Host reservations and MAC assignments survive save/load");
            foreach(var engine in new[]{BatInputEngine.SendInput,BatInputEngine.Legacy}){
                string bat=Path.Combine(dir,engine+".bat");
                AutomationService.ExportBat(bat,steps,new AutoWorkflowSettings {Engine=engine,RunAsAdministrator=true,DiagnosticMode=false});
                string raw=File.ReadAllText(bat),marker=":__ITTOOLKIT_PAYLOAD_V1__";
                string script=Encoding.Unicode.GetString(Convert.FromBase64String(raw.Substring(raw.LastIndexOf(marker,StringComparison.Ordinal)+marker.Length).Trim()));
                Check(script.Contains("Invoke-Item -LiteralPath $folder")&&script.Contains("O''Reilly")&&script.Contains("::Hotkey([System.UInt16[]]@(17,65))"),"Both engines produce literal folder and Ctrl+A commands: "+engine);
                Check(script.Contains("'02000000000A'='PC-021'")&&script.Contains("'192.168.30.100'='0200000000FF'")&&!script.Contains("AppendAllText"),"One BAT contains allocation and no runtime logging: "+engine);
                File.WriteAllText(Path.Combine(dir,engine+".ps1"),script,new UTF8Encoding(true));
            }
            Console.WriteLine("PROVISIONING TOTAL PASS "+passed);
            return 0;
        } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
