using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WinForms;
class ApplicationRestrictionTests
{
    static int passed;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);passed++;Console.WriteLine("PASS "+label);}
    static void Reject(Action action,string label){try{action();}catch{Check(true,label);return;}throw new Exception("Expected refusal: "+label);}
    static string Row(params string[] fields){return "ITRESTRICT|"+String.Join("|",fields.Select(x=>Convert.ToBase64String(Encoding.UTF8.GetBytes(x))));}
    static string Status(string kind,bool ok){return Row("Status",kind,"",ok?"ok":"error",ok?"":"fixture unavailable");}
    static int Main(){try{
        var live=new RestrictionSnapshot();live.ReadKinds.Add("WFP");live.ReadKinds.Add("Firewall");
        live.Rows.Add(new ApplicationRestriction{Kind="WFP",Path=@"C:\Apps\A.exe",Known=true,Present=true,Enabled=true,Complete=true});
        var stored=new[]{new ApplicationRestriction{Kind="WFP",Path=@"c:\apps\a.exe"},new ApplicationRestriction{Kind="Firewall",Path=@"C:\Apps\B.exe"},new ApplicationRestriction{Kind="Upload",Path=@"C:\Apps\C.exe",Rate="1.25"}};
        var merged=ApplicationRestrictionService.Merge(live,stored);
        Check(merged.Count==3&&merged.Single(x=>x.Kind=="WFP").Enabled,"Live WFP status overrides path-case-equivalent saved settings");
        Check(merged.Single(x=>x.Kind=="Firewall").Known&&!merged.Single(x=>x.Kind=="Firewall").Present,"Successfully read absence is displayed as off, with re-enable settings retained");
        Check(!merged.Single(x=>x.Kind=="Upload").Known,"Unavailable engine is unknown rather than falsely off");
        var parsed=new RestrictionSnapshot();string raw="返回代码：0\n"+Row("Firewall",@"C:\Apps\A.exe","","partial","one rule")+"\n"+Status("Firewall",true)+"\n"+Row("Upload",@"C:\Apps\B.exe","1.25","on","fixture")+"\n"+Status("Upload",true);
        ApplicationRestrictionService.ParseLegacy(raw,parsed);Check(parsed.Rows.Count==2&&parsed.Rows.First().Enabled&&!parsed.Rows.First().Complete&&parsed.Rows.First().State.Contains("部分"),"Partially enabled rules stay visibly restrictive and can be unchecked");
        Check(parsed.ReadKinds.Count==2&&parsed.Rows.Last().Rate=="1.25","Legacy inventory retains rate and independent completion markers");
        Reject(()=>ApplicationRestrictionService.ParseLegacy(raw.Replace("返回代码：0","返回代码：1"),new RestrictionSnapshot()),"Failed command is never an empty successful inventory");
        Reject(()=>ApplicationRestrictionService.ParseLegacy(raw.Substring(0,raw.LastIndexOf('\n')),new RestrictionSnapshot()),"Truncated status markers are refused");
        Reject(()=>ApplicationRestrictionService.ParseLegacy(raw+"\n"+Status("Firewall",true),new RestrictionSnapshot()),"Duplicate completion markers are refused");
        parsed=new RestrictionSnapshot();ApplicationRestrictionService.ParseLegacy(raw.Replace(Status("Upload",true),Status("Upload",false)),parsed);Check(parsed.Rows.Count==1&&!parsed.ReadKinds.Contains("Upload")&&parsed.Warnings.Count==1,"Failed engine discards its tentative rows while preserving other engine inventory");
        Reject(()=>ApplicationRestrictionService.Validate(new ApplicationRestriction{Kind="Global",Path=@"C:\Apps\A.exe"}),"No global or third-party mutation kind can enter the manager");
        Reject(()=>ApplicationRestrictionService.Validate(new ApplicationRestriction{Kind="WFP",Path=@"C:\Apps\*.exe"}),"Wildcard targets are refused");
        Reject(()=>ApplicationRestrictionService.Validate(new ApplicationRestriction{Kind="Upload",Path=@"C:\Apps\A.exe",Rate="0"}),"Saved upload limit must be re-creatable");
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"restriction-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{string file=Path.Combine(dir,"settings.tsv");ApplicationRestrictionService.Save(file,merged);var loaded=ApplicationRestrictionService.Load(file);Check(loaded.Count==3&&loaded.All(x=>!x.Present&&!x.Enabled&&!x.Known),"Portable catalog stores configuration only, never stale enabled status or operation logs");Check(loaded.Single(x=>x.Kind=="Upload").Rate=="1.25","Off upload settings survive save/load");File.AppendAllText(file,"bad\n");Reject(()=>ApplicationRestrictionService.Load(file),"Malformed setting rows cannot silently replace the catalog");}finally{Directory.Delete(dir,true);}
        var calls=new List<string>();Func<string,string,string,string> execute=(action,path,rate)=>{calls.Add(action+"|"+path+"|"+rate);return "返回代码：0\nowned rules verified";};
        var wfp=merged.Single(x=>x.Kind=="WFP");ApplicationRestrictionService.Change(wfp,false,execute,p=>false);Check(calls.Count==1&&calls[0].StartsWith(ApplicationTrafficService.WfpUnblock+"|"),"Uncheck invokes exact owned WFP restore even when EXE is missing");
        calls.Clear();ApplicationRestrictionService.Change(wfp,true,execute,p=>true);Check(calls.Count==0,"Already active restrictions are not rebuilt");
        var off=new ApplicationRestriction{Kind="Upload",Path=@"C:\Apps\C.exe",Rate="1.25",Known=true};ApplicationRestrictionService.Change(off,true,execute,p=>true);Check(calls.Count==1&&calls[0].EndsWith("|1.25"),"Re-enable creates only the saved exact per-EXE upload limit");
        calls.Clear();Reject(()=>ApplicationRestrictionService.Change(off,true,execute,p=>false),"Missing target cannot be enabled");Check(calls.Count==0,"Existence preflight precedes any removal or creation");
        off.Known=false;Reject(()=>ApplicationRestrictionService.Change(off,false,execute,p=>true),"Unknown current engine state cannot be toggled from old catalog alone");
        off.Known=true;Reject(()=>ApplicationRestrictionService.Change(off,false,(a,p,r)=>"返回代码：1\n拒绝",p=>true),"Nonzero executor outcome cannot be presented as successful clear");
        off.Kind="Firewall";off.Rate="";off.Present=true;off.Enabled=false;calls.Clear();ApplicationRestrictionService.Change(off,true,execute,p=>true);Check(calls.Count==2&&calls[0].StartsWith(ApplicationTrafficService.Unblock+"|")&&calls[1].StartsWith(ApplicationTrafficService.Block+"|"),"Re-enable a retained disabled rule uses owned removal then verified creation");
        Console.WriteLine("APPLICATION RESTRICTION TOTAL PASS "+passed);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
