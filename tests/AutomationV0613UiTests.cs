using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using WinForms;

public static class AutomationV0613UiTests
{
    private static IEnumerable<Control> Children(Control root)
    {
        foreach(Control child in root.Controls) {
            yield return child;
            foreach(var descendant in Children(child)) yield return descendant;
        }
    }

    private static void Check(bool value,string message)
    {
        if(!value) throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }

    public static int Run(MainForm owner)
    {
        var textboxType=typeof(MainForm).Assembly.GetType("WinForms.HotkeyCaptureTextBox",true);
        using(var box=(TextBox)Activator.CreateInstance(textboxType,true)){
            Keys seen=Keys.None;
            textboxType.GetField("CaptureKey",BindingFlags.NonPublic|BindingFlags.Instance)
                .SetValue(box,new Func<Keys,bool>(key=>{seen=key;return true;}));
            var message=Message.Create(box.Handle,0x0100,(IntPtr)Keys.A,IntPtr.Zero);
            bool handled=(bool)textboxType.GetMethod("ProcessCmdKey",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(box,new object[]{message,Keys.Control|Keys.A});
            Check(handled&&seen==(Keys.Control|Keys.A),"Ctrl+A is intercepted in ProcessCmdKey before the native textbox shortcut");
        }

        object saved=null;
        Exception failure=null;
        var noRoster=new List<AddressRosterEntry>();
        using(var timer=new Timer{Interval=60}){
            timer.Tick+=delegate{
                var dialog=Application.OpenForms.Cast<Form>().SingleOrDefault(x=>x.Text=="按 MAC 分配主机名和 IPv4 · 待试用");
                if(dialog==null) return;
                timer.Stop();
                try{
                    var all=Children(dialog).ToList();
                    var create=all.OfType<Button>().Single(x=>x.Text=="加入工作流");
                    Check(!create.Enabled,"MAC provisioning cannot skip preview");
                    all.OfType<TextBox>().Single(x=>x.AccessibleName=="MAC 清单").Text="02:00:00:00:00:FF\tLAB-OLD9\r\n02:00:00:00:00:01\tLAB-OLD1";
                    var preview=all.OfType<Button>().Single(x=>x.Text=="预览分配");
                    preview.PerformClick();
                    var grid=all.OfType<DataGridView>().Single();
                    Check(grid.Rows.Count==2&&(string)grid.Rows[0].Cells["old"].Value=="LAB-OLD1"&&(string)grid.Rows[0].Cells["new"].Value=="PC-021"&&(string)grid.Rows[0].Cells["ip"].Value=="192.168.30.21","MAC preview shows actual sorted selection and all target columns");
                    all.OfType<TextBox>().Single(x=>x.AccessibleName=="起始编号").Text="024";
                    Check(!create.Enabled&&grid.Rows.Count==0,"Changing the allocation invalidates the preview");
                    preview.PerformClick();
                    create.PerformClick();
                }catch(Exception ex){failure=ex;dialog.Close();}
            };
            timer.Start();
            saved=owner.GetType().GetMethod("EditProvisioning",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(owner,new object[]{null,true,noRoster,noRoster});
        }
        if(failure!=null) throw failure;
        var step=saved as AutoStep;
        Check(step!=null&&step.C.Contains("020000000001=PC-024"),"MAC preview confirmation saves the reviewed assignment");
        return 5;
    }
}
