using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace WinForms
{
    public sealed partial class MainForm
    {
        private Func<string,string,string,string> applicationTrafficExecutor=ApplicationTrafficRunner.Execute;
        private Func<string,string,bool> applicationTrafficConfirmation=null;
        private Func<bool> applicationTrafficAdministrator=CommandService.IsAdministrator;
        private Action<AutoStep> applicationTrafficExporter=null;
        private void BuildApplicationTraffic()
        {
            FlowLayoutPanel bar;Label state;
            var root=Workspace("应用联网与上传限速 · 待试用","v0.6.10 · 默认WFP原生禁网（无需开启Windows防火墙）；禁网可拦入站/出站，限速仅上传，不提供下载/双向限速",out bar,out state);
            var path=WorkspaceInput(bar,"应用EXE完整路径（运行电脑上的实际路径）","",430);path.Name="applicationTrafficPath";
            var choose=WorkspaceButton(bar,"选择应用EXE",false);choose.Name="chooseApplicationTrafficExe";
            var operation=new ComboBox{Width=180,DropDownStyle=ComboBoxStyle.DropDownList,Margin=new Padding(0,23,12,0),Name="applicationTrafficOperation"};operation.Items.AddRange(ApplicationTrafficService.Actions);operation.SelectedIndex=0;bar.Controls.Add(operation);
            var rate=WorkspaceInput(bar,"上传上限（Mb/s，仅上传）","10",200);rate.Name="applicationTrafficRate";rate.Enabled=false;
            var inspect=WorkspaceButton(bar,"检测防火墙/QoS",false);inspect.Name="inspectApplicationTraffic";
            var wfpInspect=WorkspaceButton(bar,"检测WFP",false);wfpInspect.Name="inspectWfp";
            var apply=WorkspaceButton(bar,"执行选中操作",true);apply.Name="applyApplicationTraffic";
            var export=WorkspaceButton(bar,"生成此操作BAT",false);export.Name="exportApplicationTrafficBat";
            operation.SelectedIndexChanged+=delegate{rate.Enabled=operation.Text==ApplicationTrafficService.Limit;};
            var grid=Table(new[]{"时间","操作","应用完整路径","结果"});grid.Name="applicationTrafficResults";grid.MultiSelect=false;SetColumnWidths(grid,new[]{150,145,320,250});grid.Columns[2].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
            var detail=new RichTextBox{Dock=DockStyle.Bottom,Height=155,ReadOnly=true,BorderStyle=BorderStyle.FixedSingle,BackColor=Color.White,Name="applicationTrafficDetails",Text="进入页面不会启动命令或修改网络。选择普通应用EXE，然后先检测组件。"};
            var hint=new Label{Dock=DockStyle.Bottom,Height=108,Padding=new Padding(8),ForeColor=Color.FromArgb(100,116,139),Text="WFP禁网：只需BFE/WFP与管理员，不开启Windows防火墙、不安装驱动；旧方式需MpsSvc及当前活动网络的防火墙启用。\r\n限速：需要NetQos/Psched及QoS网卡绑定，仅临时上传上限，重启后失效；Win7通常不支持。1 Mb/s=1000000 bit/s。\r\n规则按完整EXE路径；其他进程/子程序需分别设置。恢复只移除本工具规则，不能保证其他安全策略也放行。"};
            var body=root.Controls["pageBody"];body.Controls.Add(grid);body.Controls.Add(detail);body.Controls.Add(hint);detail.BringToFront();hint.BringToFront();grid.SelectionChanged+=delegate{if(grid.CurrentRow!=null&&grid.CurrentRow.Tag is string)detail.Text=(string)grid.CurrentRow.Tag;};
            bool running=false;
            Action<string> append=delegate(string text){if(root.IsDisposed)return;bool failed=text.Contains("失败或未确认")||System.Text.RegularExpressions.Regex.IsMatch(text,@"返回代码：[ ]*(?!0(?:\D|$))-?\d+");string outcome=failed?"失败或未确认":text.Contains("WFP不可用或未能核对")?"检测异常/不可用":"已返回（未测流量）";int i=grid.Rows.Add(DateTime.Now.ToString("MM-dd HH:mm:ss"),operation.Text,path.Text,outcome);if(failed||outcome=="检测异常/不可用")grid.Rows[i].DefaultCellStyle.ForeColor=Color.Firebrick;grid.Rows[i].Tag=text;grid.Rows[i].Cells[2].ToolTipText=path.Text;grid.CurrentCell=grid.Rows[i].Cells[0];detail.Text=text;};
            choose.Click+=delegate{try{string file=PickAutomationTrafficFile(this);if(file!=null)path.Text=ApplicationTrafficService.PathValue(file);}catch(Exception ex){state.Text=ex.Message;}};
            Func<string,Task> run=async delegate(string action){
                if(running)return;bool readOnly=action==ApplicationTrafficService.Status||action==ApplicationTrafficService.WfpStatus;string selectedPath,selectedRate=rate.Text.Trim();
                try{selectedPath=readOnly&&String.IsNullOrWhiteSpace(path.Text)?"":ApplicationTrafficService.PathValue(path.Text);if(action==ApplicationTrafficService.Limit)ApplicationTrafficService.RateBits(selectedRate);
                    if(!readOnly){if(!applicationTrafficAdministrator())throw new InvalidOperationException("请手动以管理员运行工具箱后设置；未自动提权。");bool ok=applicationTrafficConfirmation!=null?applicationTrafficConfirmation(action,selectedPath):MessageBox.Show(this,"操作："+action+"\r\nEXE："+selectedPath+(action==ApplicationTrafficService.Limit?"\r\n临时上传上限："+selectedRate+" Mb/s，重启失效；不限制下载":"")+"\r\n\r\n仅修改本工具对应应用规则；"+(ApplicationTrafficService.IsWfp(action)?"直接调用Windows WFP接口，不启动PowerShell；也可能影响该软件的局域网/本机回环连接。":"将打开可见PowerShell窗口。")+"确认执行？","确认应用网络操作",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;if(!ok){state.Text="已取消，没有执行。";return;}}
                }catch(Exception ex){state.Text="未执行："+ex.Message;return;}
                running=true;var enabled=new Dictionary<Control,bool>();foreach(Control control in bar.Controls){enabled[control]=control.Enabled;control.Enabled=false;}state.Text="正在执行明确选择的操作；WFP直接调用系统接口，其他操作使用可见命令窗口…";
                try{string result=await Task.Run(delegate{return applicationTrafficExecutor(action,selectedPath,selectedRate);});if(!root.IsDisposed){append("操作："+action+"\r\nEXE："+selectedPath+"\r\n"+result);grid.CurrentRow.Cells[1].Value=action;state.Text="命令已返回，请查看详情；配置查询不能替代实际流量测试。";}}
                catch(Exception ex){if(!root.IsDisposed){append("失败或未确认："+ex.Message);state.Text="失败或未确认："+ex.Message;}}
                finally{running=false;if(!root.IsDisposed)foreach(var item in enabled)if(!item.Key.IsDisposed)item.Key.Enabled=item.Value;}
            };
            inspect.Click+=async delegate{await run(ApplicationTrafficService.Status);};wfpInspect.Click+=async delegate{await run(ApplicationTrafficService.WfpStatus);};apply.Click+=async delegate{await run(operation.Text);};
            export.Click+=delegate{try{var step=new AutoStep{Type=operation.Text,A=ApplicationTrafficService.PathValue(path.Text),B=operation.Text==ApplicationTrafficService.Limit?rate.Text.Trim():"",C=""};ApplicationTrafficService.Check(step);if(applicationTrafficExporter!=null){applicationTrafficExporter(step);state.Text="已交给BAT导出处理，没有执行规则修改。";return;}using(var file=new SaveFileDialog{InitialDirectory=Paths.BaseDir,Filter="BAT脚本|*.bat",FileName=step.Type+".bat",OverwritePrompt=true})if(file.ShowDialog(this)==DialogResult.OK){AutomationService.ExportBat(file.FileName,new List<AutoStep>{step},new AutoWorkflowSettings{RunAsAdministrator=true,DeleteOnSuccess=false,HideConsole=false,StartupDelaySeconds=0,DiagnosticMode=false});state.Text="已生成单个BAT；运行时核对目标路径/权限/组件，日志在BAT目录的Logs。没有在当前电脑执行。";}}catch(Exception ex){state.Text="导出未完成："+ex.Message;}};
            state.Text="v0.6.10 待试用；尚未检测组件、未修改设置。系统原生方案不提供双向限速。";
        }
    }
}
