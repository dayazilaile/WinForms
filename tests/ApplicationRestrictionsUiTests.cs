using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using WinForms;
public static class ApplicationRestrictionsUiTests
{
    static FieldInfo Field(string name){return typeof(MainForm).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);}
    static IEnumerable<Control> All(Control root){foreach(Control c in root.Controls){yield return c;foreach(Control child in All(c))yield return child;}}
    static void Pump(Func<bool> done){var watch=System.Diagnostics.Stopwatch.StartNew();while(!done()){Application.DoEvents();System.Threading.Thread.Sleep(10);if(watch.ElapsedMilliseconds>10000)throw new Exception("Restriction UI timeout");}Application.DoEvents();}
    public static int Run(MainForm main)
    {
        int checks=0;Action<bool,string> check=delegate(bool ok,string label){if(!ok)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);};
        string[] names={"applicationRestrictionReader","applicationRestrictionExecutor","applicationRestrictionRemember","applicationRestrictionAdmin","applicationRestrictionConfirm","applicationRestrictionExists"};object[] old=names.Select(x=>Field(x).GetValue(main)).ToArray();
        var rows=new[]{new ApplicationRestriction{Kind="WFP",Path=@"C:\Apps\A.exe",Known=true,Present=true,Enabled=true,Complete=true},new ApplicationRestriction{Kind="Firewall",Path=@"C:\Apps\B.exe",Known=true,Present=true,Enabled=true,Complete=true},new ApplicationRestriction{Kind="Upload",Path=@"C:\Apps\C.exe",Rate="1.25",Known=true,Present=true,Enabled=true,Complete=true}};
        int reads=0,calls=0,saves=0,confirms=0;bool approve=false,admin=true,failSave=false,failExecute=false;
        try{
            Field(names[0]).SetValue(main,new Func<RestrictionSnapshot>(delegate{reads++;var s=new RestrictionSnapshot();foreach(var r in rows){s.Rows.Add(r.Copy());s.ReadKinds.Add(r.Kind);}return s;}));
            Field(names[1]).SetValue(main,new Func<string,string,string,string>(delegate(string action,string path,string rate){calls++;if(failExecute)throw new InvalidOperationException("fixture ownership refused");var r=rows.Single(x=>x.Path==path);bool enabled=action==ApplicationTrafficService.WfpBlock||action==ApplicationTrafficService.Block||action==ApplicationTrafficService.Limit;r.Present=r.Enabled=enabled;return "返回代码：0\r\nfixture owned rule verified";}));
            Field(names[2]).SetValue(main,new Action<RestrictionSnapshot>(delegate{saves++;if(failSave)throw new IOException("fixture readonly settings");}));Field(names[3]).SetValue(main,new Func<bool>(delegate{return admin;}));Field(names[4]).SetValue(main,new Func<string,bool>(delegate{confirms++;return approve;}));Field(names[5]).SetValue(main,new Func<string,bool>(delegate{return true;}));
            var tree=All(main).OfType<TreeView>().Single();var node=tree.Nodes.Cast<TreeNode>().SelectMany(g=>g.Nodes.Cast<TreeNode>()).Single(n=>(string)n.Tag=="应用限网管理");node.Parent.Expand();tree.SelectedNode=node;Application.DoEvents();
            var body=(Panel)Field("content").GetValue(main);var refresh=All(body).OfType<Button>().Single(b=>b.Name=="refreshApplicationRestrictions");var clear=All(body).OfType<Button>().Single(b=>b.Name=="clearApplicationRestrictions");var grid=All(body).OfType<DataGridView>().Single(g=>g.Name=="applicationRestrictionsGrid");
            check(reads==0&&calls==0&&grid.Rows.Count==0,"Restriction manager opens idle without process, enumeration or mutation");
            refresh.PerformClick();Pump(()=>refresh.Enabled);check(grid.Rows.Count==3&&grid.Columns[0] is DataGridViewCheckBoxColumn&&grid.Columns[5].AutoSizeMode==DataGridViewAutoSizeColumnMode.Fill,"Full-width restriction table lists WFP, firewall and saved upload speed with checkbox controls");
            using(var bitmap=new System.Drawing.Bitmap(main.ClientSize.Width,main.ClientSize.Height)){main.DrawToBitmap(bitmap,new System.Drawing.Rectangle(System.Drawing.Point.Empty,main.ClientSize));bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"application-restrictions-v0611.png"));}
            bool opened=false;using(var timer=new Timer{Interval=30}){timer.Tick+=delegate{var f=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text=="应用限制详情");if(f==null)return;opened=All(f).OfType<RichTextBox>().Any(t=>t.ReadOnly&&t.Text.Contains(@"C:\Apps\A.exe"));f.Close();};timer.Start();typeof(DataGridView).GetMethod("OnCellDoubleClick",BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(DataGridViewCellEventArgs)},null).Invoke(grid,new object[]{new DataGridViewCellEventArgs(1,0)});timer.Stop();}check(opened&&calls==0,"Restriction detail shows the exact path without toggling or mutating a rule");
            var first=grid.Rows.Cast<DataGridViewRow>().Single(r=>((ApplicationRestriction)r.Tag).Kind=="WFP");first.Cells[0].Value=false;check(calls==0&&Convert.ToBoolean(first.Cells[0].Value)&&confirms==1,"Cancelling an unchecked restriction restores its visual state and sends no operation");
            admin=false;first.Cells[0].Value=false;check(calls==0&&confirms==1,"Non-admin checkbox changes are rejected before confirmation or execution");admin=true;approve=true;failExecute=true;first.Cells[0].Value=false;Pump(()=>refresh.Enabled);
            check(calls==1&&rows[0].Enabled&&grid.Rows.Cast<DataGridViewRow>().Single(r=>((ApplicationRestriction)r.Tag).Kind=="WFP").Cells[6].Value.ToString().Contains("失败"),"Rejected executor mutation is visibly failed and refreshed enabled state is retained");
            failExecute=false;first=grid.Rows.Cast<DataGridViewRow>().Single(r=>((ApplicationRestriction)r.Tag).Kind=="WFP");first.Cells[0].Value=false;Pump(()=>refresh.Enabled);check(calls==2&&!rows[0].Enabled&&grid.Rows.Count==3,"Uncheck removes only the chosen owned rule and retains its row for re-enable");
            first=grid.Rows.Cast<DataGridViewRow>().Single(r=>((ApplicationRestriction)r.Tag).Kind=="WFP");first.Cells[0].Value=true;Pump(()=>refresh.Enabled);check(calls==3&&rows[0].Enabled,"Checking a disabled row recreates the exact saved restriction");
            approve=false;clear.PerformClick();Pump(()=>clear.Enabled);check(calls==3,"Cancelling one-click clear performs no rule mutation");
            approve=true;failSave=true;clear.PerformClick();Pump(()=>clear.Enabled);check(calls==6&&rows.All(r=>!r.Present)&&grid.Rows.Count==3,"One-click clear removes all three owned restriction types even if settings cannot be saved");
            check(grid.Rows.Cast<DataGridViewRow>().All(r=>!Convert.ToBoolean(r.Cells[0].Value))&&saves>0,"Freshly read disabled rows stay available and no stale enabled state is persisted");
        }finally{for(int i=0;i<names.Length;i++)Field(names[i]).SetValue(main,old[i]);}
        return checks;
    }
}
