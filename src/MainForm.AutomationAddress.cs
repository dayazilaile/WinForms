using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinForms
{
    public sealed partial class MainForm
    {
        private Func<List<AddressRosterEntry>> readAddressRoster=null;

        private AutoStep EditProvisioning(AutoStep current,bool byMac,IList<AddressRosterEntry> selected,IList<AddressRosterEntry> known)
        {
            selected=selected??new List<AddressRosterEntry>();
            if(known==null && readAddressRoster!=null && (current==null||byMac)) {
                try{known=readAddressRoster();}
                catch(Exception ex){MessageBox.Show(this,"读取机房清单失败，无法核对已知分配。\r\n"+ex.Message,"主机名与 IPv4");return null;}
            }
            known=known??new List<AddressRosterEntry>();
            AddressNetwork previous=current==null?null:AddressNetwork.Decode(current.B);
            var saved=current!=null && byMac?AddressProvisioning.Mapping(current.C):new List<AddressAssignment>();
            using(var form=NewDialog((byMac?AddressProvisioning.ByMac:AddressProvisioning.ByHostname)+" · 待试用",930,650)){
                form.MinimumSize=form.Size;
                var fields=new FlowLayoutPanel { Dock=DockStyle.Top,Height=byMac?96:62,Padding=new Padding(10,6,6,0),WrapContents=true };
                Func<string,string,int,TextBox> field=delegate(string title,string value,int width){
                    var panel=new Panel{Width=width,Height=45,Margin=new Padding(0,0,10,0)};
                    panel.Controls.Add(new Label{Text=title,Left=0,Top=0,AutoSize=true,ForeColor=Navy});
                    var box=new TextBox{Text=value,Width=width,Top=19,AccessibleName=title};
                    panel.Controls.Add(box);fields.Controls.Add(panel);return box;
                };
                string originalPrefix=previous==null?"192.168.30":previous.Prefix;
                var prefix=field("IPv4 前三段",originalPrefix,140);
                var mask=field("子网掩码",previous==null?"255.255.255.0":previous.Mask,140);
                var gateway=field("默认网关（可空）",previous==null?originalPrefix+".254":previous.Gateway,140);
                var adapter=byMac?null:field("网卡名称",current==null?"自动有线":current.A,139);
                var host=byMac?null:field("预览用主机名",Environment.MachineName,146);
                string oldName=saved.Count==0?"PC-021":saved[0].NewName;
                var namePrefix=byMac?field("主机名前缀",oldName.Substring(0,oldName.Length-3),134):null;
                var start=byMac?field("起始编号",oldName.Substring(oldName.Length-3),97):null;
                var listPanel=new Panel{Dock=DockStyle.Top,Height=124,Padding=new Padding(10,0,10,8)};
                var notes=new Label{Dock=DockStyle.Top,Height=31,ForeColor=Navy,AutoEllipsis=true};
                var input=new TextBox { Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true };
                if(byMac){
                    notes.Text=selected.Count>0?"已载入选中的 "+selected.Count+" 台电脑。原主机名取自清单，留空表示未登记。":"每行一个 MAC，可用 Tab 接着填写原主机名和原 IPv4。";
                    input.AccessibleName="MAC 清单";
                    input.Text=selected.Count>0?String.Join("\r\n",selected.Select(x=>x.Mac+"\t"+x.Name+"\t"+x.Address)):
                        String.Join("\r\n",saved.Select(x=>x.Mac));
                    input.ReadOnly=selected.Count>0;
                }else{
                    notes.Text="可保留已知地址。每行填写 IPv4，或填写 IPv4=MAC 以允许原网卡保留自己的地址。";
                    input.AccessibleName="已知分配和保留地址";
                    input.Text=current==null?String.Join("\r\n",known.Where(x=>!String.IsNullOrWhiteSpace(x.Address)).Select(x=>x.Address+"="+x.Mac)):
                        (current.C??"").Replace(";","\r\n");
                }
                listPanel.Controls.Add(input);listPanel.Controls.Add(notes);
                var grid=Grid();grid.Name="addressAssignmentPreview";
                if(byMac){
                    AddColumn(grid,"mac","MAC",186,false);AddColumn(grid,"old","原主机名",190,false);
                    AddColumn(grid,"new","新主机名",184,false);AddColumn(grid,"ip","目标 IP",180,true);
                }else{AddColumn(grid,"host","预览主机名",265,false);AddColumn(grid,"ip","目标 IP",260,true);}
                var table=new Panel{Dock=DockStyle.Fill,Padding=new Padding(10,0,10,8)};
                table.Controls.Add(grid);
                var bottom=new Panel{Dock=DockStyle.Bottom,Height=92,Padding=new Padding(10,0,10,8)};
                var message=new Label{Dock=DockStyle.Top,Height=44,ForeColor=AutomationInk,AutoEllipsis=true,
                    Text=byMac?"检查原主机名与目标分配后再加入工作流。改名将在手动重启后生效。":"预览用于核对格式。BAT 运行时读取目标电脑的实际主机名和网卡。"};
                var buttons=AutomationToolbar();buttons.Dock=DockStyle.Bottom;buttons.Padding=new Padding(0,3,0,0);
                bottom.Controls.Add(message);bottom.Controls.Add(buttons);
                AutoStep previewed=null;
                    var preview=AutomationButton(buttons,"预览分配",AutomationIcon.None,delegate {
                    previewed=null;
                    grid.Rows.Clear();
                    try {
                        var network=new AddressNetwork(prefix.Text,mask.Text,gateway.Text);
                        if(byMac){
                            int number;
                            if(!Int32.TryParse(start.Text.Trim(),out number)) throw new ArgumentException("请填写三位起始编号，例如 021。");
                            var devices=selected.Count>0?selected:ReadAddressRoster(input.Lines);
                            var allKnown=new List<AddressRosterEntry>(known);
                            allKnown.AddRange(devices);
                            var plan=AddressProvisioning.Plan(network,namePrefix.Text,number,devices,allKnown);
                            foreach(var x in plan) grid.Rows.Add(FormatMac(x.Mac),x.OldName,x.NewName,x.Address);
                            previewed=AddressProvisioning.MacStep(network,plan);
                            message.Text="共 "+plan.Count+" 台。请确认 MAC、原主机名、新主机名和目标 IP。";
                        }else{
                            string ip=network.AddressFor(AddressNetwork.HostNumber(host.Text.Trim()));
                            var reserved=AddressProvisioning.Reservations(input.Text);
                            string owner;
                            if(reserved.TryGetValue(ip,out owner)) {
                                if(owner.Length==0) throw new ArgumentException(ip+" 是保留地址。");
                                message.Text=ip+" 已登记。运行时只有该地址登记的网卡可以使用它。";
                            } else message.Text="预览已生成。实际应用前会核对保留地址和在线冲突。";
                            previewed=AddressProvisioning.HostStep(network,adapter.Text.Trim(),EncodeReservations(reserved));
                            AddressProvisioning.Validate(previewed);
                            grid.Rows.Add(host.Text.Trim(),ip);
                        }
                    } catch(Exception ex){previewed=null;message.Text=ex.Message;}
                },false);
                AutoStep result=null;
                var accept=AutomationButton(buttons,current==null?"加入工作流":"保存配置",AutomationIcon.None,delegate {
                    try {
                        if(byMac){
                            if(previewed==null) throw new ArgumentException("请先预览并核对分配表。");
                            result=previewed;
                        }else{
                            var network=new AddressNetwork(prefix.Text,mask.Text,gateway.Text);
                            result=AddressProvisioning.HostStep(network,adapter.Text.Trim(),EncodeReservations(AddressProvisioning.Reservations(input.Text)));
                            AddressProvisioning.Validate(result);
                        }
                        form.DialogResult=DialogResult.OK;
                    }catch(Exception ex){result=null;message.Text=ex.Message;}
                },true);
                var cancel=AutomationButton(buttons,"取消",AutomationIcon.None,delegate{form.DialogResult=DialogResult.Cancel;},false);
                form.CancelButton=cancel;form.AcceptButton=byMac?preview:accept;
                accept.Enabled=!byMac;
                preview.Click+=delegate{accept.Enabled=previewed!=null||!byMac;};
                foreach(var source in new[]{prefix,mask,gateway,adapter,host,namePrefix,start,input})
                    if(source!=null) source.TextChanged+=delegate{
                        previewed=null;grid.Rows.Clear();accept.Enabled=!byMac;
                        message.Text=byMac?"参数已调整。请重新预览。":"可点击“预览分配”核对例子。";
                    };
                form.Controls.Add(table);form.Controls.Add(listPanel);form.Controls.Add(bottom);form.Controls.Add(fields);
                return form.ShowDialog(this)==DialogResult.OK?result:null;
            }
        }

        private static List<AddressRosterEntry> ReadAddressRoster(string[] lines)
        {
            var result=new List<AddressRosterEntry>();
            foreach(string line in lines) {
                if(String.IsNullOrWhiteSpace(line)) continue;
                string[] fields=line.Split('\t');
                if(fields.Length>3) throw new ArgumentException("MAC 清单每行最多三列：MAC、原主机名、原 IPv4。");
                result.Add(new AddressRosterEntry {
                    Mac=fields[0].Trim(),Name=fields.Length>=2?fields[1].Trim():"",
                    Address=fields.Length==3?fields[2].Trim():""
                });
            }
            return result;
        }

        private static string EncodeReservations(Dictionary<string,string> entries)
        {
            return String.Join(";",entries.Select(x=>x.Value.Length==0?x.Key:x.Key+"="+x.Value));
        }

        private static string FormatMac(string input)
        {
            var mac=AddressProvisioning.NormalizeMac(input);
            return String.Join("-",Enumerable.Range(0,6).Select(i=>mac.Substring(i*2,2)));
        }
    }
}
