using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace WinForms
{
    public sealed partial class MainForm
    {
        private Func<RestrictionSnapshot> applicationRestrictionReader=ApplicationRestrictionService.Read;
        private Func<string,string,string,string> applicationRestrictionExecutor=ApplicationTrafficRunner.Execute;
        private Action<RestrictionSnapshot> applicationRestrictionRemember=ApplicationRestrictionService.Remember;
        private Func<string,bool> applicationRestrictionExists=File.Exists;
        private Func<bool> applicationRestrictionAdmin=CommandService.IsAdministrator;
        private Func<string,bool> applicationRestrictionConfirm=null;
        private void BuildApplicationRestrictions()
        {
            FlowLayoutPanel bar;Label state;var root=Workspace("应用限网管理 · 待试用","v0.6.11 · 列出本工具的WFP、防火墙禁网与临时上传限速；勾选开关或一键解除，不改变其他软件规则",out bar,out state);
            var refresh=WorkspaceButton(bar,"刷新本机限制列表",true);refresh.Name="refreshApplicationRestrictions";
            var clear=WorkspaceButton(bar,"一键解除本工具限制",false);clear.Name="clearApplicationRestrictions";
            var add=WorkspaceButton(bar,"新增 / 更改限制",false);add.Name="addApplicationRestriction";
            var grid=Table(new[]{"启用限制","程序","方式","上限 Mb","状态","程序路径","本次结果"});grid.Name="applicationRestrictionsGrid";grid.ReadOnly=false;grid.MultiSelect=false;
            grid.Columns.RemoveAt(0);grid.Columns.Insert(0,new DataGridViewCheckBoxColumn{Name="enabled",HeaderText="启用",Width=70});
            SetColumnWidths(grid,new[]{70,110,115,70,115,250,150});grid.Columns[5].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;grid.Columns[5].MinimumWidth=220;grid.Columns[6].MinimumWidth=150;grid.Columns[0].HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleCenter;
            for(int i=1;i<grid.Columns.Count;i++)grid.Columns[i].ReadOnly=true;
            root.Controls["pageBody"].Controls.Add(grid);grid.BringToFront();
            bool loading=false,busy=false;RestrictionSnapshot current=null;var outcomes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Action<RestrictionSnapshot> render=delegate(RestrictionSnapshot snapshot){
                if(root.IsDisposed)return;loading=true;try{grid.Rows.Clear();foreach(var row in snapshot.Rows){string result;outcomes.TryGetValue(row.Key,out result);row.Result=result??row.Detail;bool failed=result!=null&&result.Contains("失败或未确认");string summary=failed?"失败/未确认（详情）":result!=null?"操作已返回（详情）":!row.Known?"读取未确认（详情）":row.Present?"已读取规则（详情）":"保留参数，可再启用";int i=grid.Rows.Add(row.Enabled,Path.GetFileName(row.Path.Replace('\\','/')),row.Method,row.Kind=="Upload"?row.Rate:"—",row.State,row.Path,summary);grid.Rows[i].Tag=row;grid.Rows[i].Cells[0].ReadOnly=!row.Known;grid.Rows[i].Cells[5].ToolTipText=row.Path;grid.Rows[i].Cells[6].ToolTipText=result??row.Detail;if(!row.Known)grid.Rows[i].DefaultCellStyle.ForeColor=Color.DarkOrange;if(failed)grid.Rows[i].DefaultCellStyle.ForeColor=Color.Firebrick;}}
                finally{loading=false;}current=snapshot;
            };
            Action<RestrictionSnapshot> remember=delegate(RestrictionSnapshot snapshot){try{applicationRestrictionRemember(snapshot);}catch(Exception ex){snapshot.Warnings.Add("设置清单未保存；本次解除仍可执行，下次可能无法找回停用行："+ex.Message);}};
            Func<string,bool> confirm=delegate(string text){return applicationRestrictionConfirm!=null?applicationRestrictionConfirm(text):MessageBox.Show(this,text,"确认应用限制操作",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;};
            Func<Task<RestrictionSnapshot>> read=async delegate{var snapshot=await Task.Run(applicationRestrictionReader);if(current!=null){var merged=ApplicationRestrictionService.Merge(snapshot,current.Rows);snapshot.Rows.Clear();snapshot.Rows.AddRange(merged);}remember(snapshot);if(!root.IsDisposed)render(snapshot);return snapshot;};
            Action<RestrictionSnapshot,string> show=delegate(RestrictionSnapshot snapshot,string text){if(!root.IsDisposed)state.Text=text+(snapshot.Warnings.Count==0?"":"；未完全读取/保存："+String.Join("；",snapshot.Warnings.ToArray()));};
            refresh.Click+=async delegate{if(busy)return;busy=true;bar.Enabled=false;try{outcomes.Clear();var snapshot=await read();show(snapshot,"已读取 "+snapshot.Rows.Count+" 项；查询/规则状态不能代替实际流量测试");}catch(Exception ex){state.Text="列表读取失败，未修改任何规则："+ex.Message;}finally{busy=false;if(!bar.IsDisposed)bar.Enabled=true;}};
            add.Click+=delegate{SelectNavigationPage("应用联网与上传限速");};
            grid.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex<0||e.ColumnIndex==0)return;var item=grid.Rows[e.RowIndex].Tag as ApplicationRestriction;if(item==null)return;using(var form=NewDialog("应用限制详情",860,540)){var text=ReadBox();text.Text="程序："+item.Path+"\r\n方式："+item.Method+"\r\n状态："+item.State+(item.Kind=="Upload"?"\r\n上限："+item.Rate+" Mb":"")+"\r\n\r\n"+item.Result;form.Controls.Add(text);form.ShowDialog(this);}};
            grid.CurrentCellDirtyStateChanged+=delegate{if(grid.IsCurrentCellDirty)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            grid.CellValueChanged+=async delegate(object sender,DataGridViewCellEventArgs e){
                if(loading||busy||e.RowIndex<0||e.ColumnIndex!=0)return;
                var item=grid.Rows[e.RowIndex].Tag as ApplicationRestriction;if(item==null)return;bool desired=Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[0].Value);
                loading=true;grid.Rows[e.RowIndex].Cells[0].Value=item.Enabled;loading=false;if(desired==item.Enabled)return;
                if(!applicationRestrictionAdmin()){state.Text="未执行：请手动以管理员运行后更改限制。";return;}
                if(!confirm((desired?"启用":"解除")+"："+item.Method+"\r\n程序："+item.Path+(item.Kind=="Upload"?"\r\n上传上限："+item.Rate+" Mb":"")+"\r\n只更改本工具对应规则；勾选会重新创建限制，取消勾选会移除限制。确认？"))return;
                busy=true;bar.Enabled=false;grid.Enabled=false;string failure=null;
                try{
                    try{if(current!=null)remember(current);string result=await Task.Run(delegate{return ApplicationRestrictionService.Change(item,desired,applicationRestrictionExecutor,applicationRestrictionExists);});outcomes[item.Key]=result;}
                    catch(Exception ex){failure="失败或未确认："+ex.Message;outcomes[item.Key]=failure;}
                    try{var snapshot=await read();show(snapshot,failure??"操作已返回，请核对列表状态与实际流量");}
                    catch(Exception ex){if(!root.IsDisposed)state.Text=(failure??"操作已返回")+"；列表重读失败，请重新刷新："+ex.Message;}
                }finally{busy=false;if(!bar.IsDisposed)bar.Enabled=true;if(!grid.IsDisposed)grid.Enabled=true;}
            };
            clear.Click+=async delegate{
                if(busy)return;if(!applicationRestrictionAdmin()){state.Text="未执行：请手动以管理员运行后解除限制。";return;}
                busy=true;bar.Enabled=false;grid.Enabled=false;
                try{
                    var snapshot=await read();if(root.IsDisposed)return;var targets=snapshot.Rows.Where(r=>r.Known&&r.Present).ToArray();
                    if(targets.Length==0){show(snapshot,"已读取的方式未发现本工具限制；未读取的方式不能确认");return;}
                    string review="将解除本工具的 "+targets.Length+" 项限制：\r\n"+String.Join("\r\n",targets.Take(20).Select(r=>r.Method+" · "+r.Path).ToArray())+(targets.Length>20?"\r\n其余 "+(targets.Length-20)+" 项见表格。":"")+"\r\n不会关闭Windows防火墙或删除系统/其他软件的规则。\r\n"+String.Join("；",snapshot.Warnings.ToArray())+"\r\n确认解除？";
                    if(!confirm(review)){show(snapshot,"已取消，没有解除限制");return;}
                    int passed=0,failed=0;foreach(var item in targets){try{string result=await Task.Run(delegate{return ApplicationRestrictionService.Change(item,false,applicationRestrictionExecutor,applicationRestrictionExists);});outcomes[item.Key]=result;passed++;}catch(Exception ex){outcomes[item.Key]="失败或未确认："+ex.Message;failed++;}}
                    var after=await read();int remaining=after.Rows.Count(r=>r.Known&&r.Present);show(after,"解除已返回 "+passed+" 项，失败/未确认 "+failed+" 项；重读仍有 "+remaining+" 项本工具限制；不保证其他策略已放行");
                }catch(Exception ex){state.Text="解除未确认，请刷新核对："+ex.Message;}
                finally{busy=false;if(!bar.IsDisposed)bar.Enabled=true;if(!grid.IsDisposed)grid.Enabled=true;}
            };
            state.Text="v0.6.11 待试用；点击刷新读取本机规则。停用行的路径/方式/速率保存为软件目录Data中的设置清单，不会自动启用。";
        }
    }
}
