using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using WinForms;
public static class ApplicationTrafficUiTests
{
    static int passed;
    static void Check(bool value,string message){if(!value)throw new Exception(message);passed++;Console.WriteLine("PASS "+message);}
    static IEnumerable<Control> All(Control root){foreach(Control c in root.Controls){yield return c;foreach(Control child in All(c))yield return child;}}
    static T[] Find<T>(Control root)where T:Control{return All(root).OfType<T>().ToArray();}
    static FieldInfo Field(string name){return typeof(MainForm).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);}
    static void Screenshot(Form main,string name){main.Refresh();Application.DoEvents();using(var bitmap=new Bitmap(main.ClientSize.Width,main.ClientSize.Height)){using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(main.PointToScreen(Point.Empty),Point.Empty,main.ClientSize);bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name));}}
    static void Pump(Func<bool> done){var clock=System.Diagnostics.Stopwatch.StartNew();while(!done()){Application.DoEvents();System.Threading.Thread.Sleep(10);if(clock.ElapsedMilliseconds>8000)throw new Exception("Traffic UI did not complete");}}
    public static int RunEditors(MainForm main)
    {
        passed=0;var field=Field("automationTrafficFilePicker");object old=field.GetValue(main);int picks=0;
        try{field.SetValue(main,new Func<IWin32Window,string>(delegate{picks++;return @"D:\Programs\Demo App.exe";}));
            foreach(string action in ApplicationTrafficService.Actions){Exception problem=null;bool handled=false;List<AutoStep> steps=null;
                using(var timer=new Timer{Interval=40}){timer.Tick+=delegate{
                    var f=Application.OpenForms.Cast<Form>().FirstOrDefault(x=>x.Text=="添加自动化动作");if(f==null||handled)return;handled=true;
                    try{Find<ComboBox>(f).First().SelectedItem=action;Find<Button>(f).Single(b=>b.Text=="选择应用EXE（完整路径）").PerformClick();Check(Find<TextBox>(f).Single(t=>t.AccessibleName=="应用EXE完整路径").Text==@"D:\Programs\Demo App.exe","Traffic EXE picker keeps exact full path: "+action);
                        if(action==ApplicationTrafficService.Limit){var rate=Find<TextBox>(f).Single(t=>t.AccessibleName=="上传上限（Mb/s）");Check(rate.Visible&&rate.Text=="10"&&Find<Label>(f).Any(l=>l.Text.Contains("不限制下载")),"Upload editor clearly labels native limit and its download boundary");rate.Text="0";Find<Button>(f).Single(b=>b.Text=="确定添加 / 保存").PerformClick();Check(f.Visible&&Find<Label>(f).Single(l=>l.Name=="conditionError").Text.Length>0,"Invalid upload rate stays editable without saving");rate.Text="1.25";Screenshot(f,"traffic-bat-editor-v068.png");}
                        if(action==ApplicationTrafficService.WfpBlock)Screenshot(f,"wfp-bat-editor-v069.png");
                        Find<Button>(f).Single(b=>b.Text=="确定添加 / 保存").PerformClick();
                    }catch(Exception ex){problem=ex;f.Close();}
                };timer.Start();steps=(List<AutoStep>)typeof(MainForm).GetMethod("EditStep",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(main,new object[]{null});timer.Stop();}
                if(problem!=null)throw problem;Check(steps.Count==1&&steps[0].Type==action&&steps[0].A==@"D:\Programs\Demo App.exe"&&steps[0].B==(action==ApplicationTrafficService.Limit?"1.25":"")&&steps[0].C=="","Traffic editor saves only applicable parameters: "+action);
            }
            Check(picks==6,"All traffic actions use file selection without enumeration or mutation");
        }finally{field.SetValue(main,old);}return passed;
    }
    public static int RunPage(MainForm main)
    {
        passed=0;string[] names={"applicationTrafficExecutor","applicationTrafficConfirmation","applicationTrafficAdministrator","applicationTrafficExporter","automationTrafficFilePicker"};object[] old=names.Select(x=>Field(x).GetValue(main)).ToArray();int calls=0,exports=0,confirms=0;bool admin=true,approve=false,failedResult=false;
        try{
            Field(names[0]).SetValue(main,new Func<string,string,string,string>(delegate(string action,string selectedFile,string uploadValue){calls++;return failedResult?"返回代码：1\r\n[失败或未确认] 当前公用防火墙未启用":"模拟组件/策略结果；并非真实Windows限速";}));
            Field(names[1]).SetValue(main,new Func<string,string,bool>(delegate{confirms++;return approve;}));Field(names[2]).SetValue(main,new Func<bool>(delegate{return admin;}));
            Field(names[3]).SetValue(main,new Action<AutoStep>(delegate(AutoStep step){exports++;Check(step.Type==ApplicationTrafficService.Limit&&step.A==@"D:\Programs\Demo App.exe"&&step.B=="1.25","Dedicated page exports the same validated BAT action without applying it");}));
            Field(names[4]).SetValue(main,new Func<IWin32Window,string>(delegate{return @"D:\Programs\Demo App.exe";}));
            var navigation=Find<TreeView>(main).Single();var leaf=navigation.Nodes.Cast<TreeNode>().SelectMany(g=>g.Nodes.Cast<TreeNode>()).Single(n=>(string)n.Tag=="应用联网与上传限速");leaf.Parent.Expand();navigation.SelectedNode=leaf;leaf.EnsureVisible();Application.DoEvents();
            var body=(Panel)Field("content").GetValue(main);var inspect=Find<Button>(body).Single(b=>b.Name=="inspectApplicationTraffic");var apply=Find<Button>(body).Single(b=>b.Name=="applyApplicationTraffic");var path=Find<TextBox>(body).Single(t=>t.Name=="applicationTrafficPath");var rate=Find<TextBox>(body).Single(t=>t.Name=="applicationTrafficRate");var op=Find<ComboBox>(body).Single(t=>t.Name=="applicationTrafficOperation");
            Check(op.Text==ApplicationTrafficService.WfpBlock,"New native WFP is the explicit default without replacing legacy action names");
            Check(calls==0&&!rate.Enabled&&Find<Label>(body).Any(l=>l.Text.Contains("不提供下载/双向限速")),"Trial page opens idle, declares the native limit and starts no command");
            inspect.PerformClick();Pump(()=>inspect.Enabled);Check(calls==1&&confirms==0&&apply.Enabled&&Find<Button>(body).Single(b=>b.Name=="chooseApplicationTrafficExe").Enabled,"Read-only component inspection needs no application selection or privilege confirmation and restores toolbar controls");
            Find<Button>(body).Single(b=>b.Name=="chooseApplicationTrafficExe").PerformClick();Check(path.Text==@"D:\Programs\Demo App.exe","Dedicated page selects full EXE path without running the program");
            apply.PerformClick();Check(confirms==1&&calls==1,"Cancelling application rule confirmation sends no command; confirms="+confirms+"; calls="+calls+"; enabled="+apply.Enabled+"; visible="+apply.Visible+"; labels="+String.Join(" / ",Find<Label>(body).Select(l=>l.Text.Replace("\r\n"," ; "))));
            admin=false;apply.PerformClick();Check(calls==1&&confirms==1&&Find<Label>(body).Any(l=>l.Text.Contains("管理员")),"Non-admin apply is rejected before confirmation or command launch");admin=true;approve=true;apply.PerformClick();Pump(()=>apply.Enabled);Check(calls==2,"Only explicit confirmed application operation reaches executor");
            op.SelectedItem=ApplicationTrafficService.Limit;Check(rate.Enabled,"Selecting upload operation enables the rate field");rate.Text="0";apply.PerformClick();Check(calls==2,"Invalid page rate cannot launch a command");rate.Text="1.25";Find<Button>(body).Single(b=>b.Name=="exportApplicationTrafficBat").PerformClick();Check(exports==1&&calls==2,"Generating BAT leaves actual application/network state untouched");
            int previousConfirm=confirms;var nativeInspect=Find<Button>(body).Single(b=>b.Name=="inspectWfp");nativeInspect.PerformClick();Pump(()=>nativeInspect.Enabled);Check(calls==3&&confirms==previousConfirm,"Dedicated WFP inspection is read-only and needs no privilege confirmation");
            failedResult=true;apply.PerformClick();Pump(()=>apply.Enabled);Check(Convert.ToString(Find<DataGridView>(body).Single().CurrentRow.Cells[3].Value)=="失败或未确认","Nonzero returned command is visibly failed rather than a generic returned row");
            Screenshot(main,"application-traffic-v0610.png");
        }finally{for(int i=0;i<names.Length;i++)Field(names[i]).SetValue(main,old[i]);}return passed;
    }
}
