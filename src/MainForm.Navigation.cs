using System;
using System.Drawing;
using System.Windows.Forms;

namespace WinForms
{
    public sealed partial class MainForm
    {
        private TreeView navigationTree;
        private TextBox navigationSearch;
        private bool rebuildingNavigation;
        private string expandedNavigationGroup="系统与硬件";
        private static readonly Color StudioSidebar=Color.FromArgb(58,73,96);
        private const string SearchPlaceholder="搜索功能";
        private void BuildNavigation(Panel sidebar)
        {
            var logo=new Label {
                Dock=DockStyle.Top,Height=58,Padding=new Padding(14,0,0,0),
                Text=ProductInfo.Name+"\r\nV"+ProductInfo.Version,ForeColor=Color.White,
                Font=UiActive,TextAlign=ContentAlignment.MiddleLeft
            };
            var searchPanel=new Panel{Dock=DockStyle.Top,Height=49,Padding=new Padding(10,6,10,9)};
            var searchFrame=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(224,231,243),Padding=new Padding(5,7,4,3),Name="navigationSearchFrame"};
            var searchIcon=new Panel{Dock=DockStyle.Left,Width=22};
            searchIcon.Paint+=delegate(object sender,PaintEventArgs e){DrawStudioIcon(e.Graphics,AutomationIcon.Search,StudioSidebar,2,1,e.Graphics.DpiX/96F);};
            navigationSearch=new TextBox{Dock=DockStyle.Fill,AccessibleName=SearchPlaceholder,BorderStyle=BorderStyle.None,BackColor=searchFrame.BackColor,ForeColor=Navy};
            var placeholder=new Label{Text=SearchPlaceholder,Left=27,Top=5,Height=24,Width=100,ForeColor=StudioSidebar,BackColor=searchFrame.BackColor};
            placeholder.Click+=delegate{navigationSearch.Focus();};
            var clear=new Button{Text="",Name="navigationClear",Dock=DockStyle.Right,Width=24,AccessibleName="清空搜索",TabStop=false,Visible=false,BackColor=searchFrame.BackColor,ForeColor=StudioSidebar,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
            clear.FlatAppearance.BorderSize=0;clear.FlatAppearance.MouseOverBackColor=Color.FromArgb(204,218,240);
            clear.Paint+=delegate(object sender,PaintEventArgs e){e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;float x=clear.ClientSize.Width/2F,y=clear.ClientSize.Height/2F;using(var pen=new Pen(clear.ForeColor,1.5F)){e.Graphics.DrawLine(pen,x-3.5F,y-3.5F,x+3.5F,y+3.5F);e.Graphics.DrawLine(pen,x+3.5F,y-3.5F,x-3.5F,y+3.5F);}};
            searchFrame.Controls.Add(navigationSearch);searchFrame.Controls.Add(searchIcon);searchFrame.Controls.Add(clear);searchFrame.Controls.Add(placeholder);placeholder.BringToFront();
            searchPanel.Controls.Add(searchFrame);
            navigationTree=new TreeView{Dock=DockStyle.Fill,BackColor=StudioSidebar,ForeColor=Color.White,BorderStyle=BorderStyle.None,ShowLines=false,ShowRootLines=false,ShowPlusMinus=false,FullRowSelect=true,HideSelection=false,Indent=18,ItemHeight=34,AccessibleName="功能分类与二级菜单"};
            navigationTree.DrawMode=TreeViewDrawMode.OwnerDrawAll;
            navigationTree.ShowNodeToolTips=true;
            navigationTree.DrawNode+=delegate(object sender,DrawTreeNodeEventArgs e){
                bool active=e.Node.Tag is string&&(string)e.Node.Tag==currentPage;
                Rectangle row=new Rectangle(7,e.Bounds.Top+2,Math.Max(0,navigationTree.ClientSize.Width-14),navigationTree.ItemHeight-4);
                using(var baseBrush=new SolidBrush(StudioSidebar))e.Graphics.FillRectangle(baseBrush,new Rectangle(0,e.Bounds.Top,navigationTree.ClientSize.Width,navigationTree.ItemHeight));
                if(active && row.Width>=10){using(var brush=new SolidBrush(Color.FromArgb(47,64,130)))using(var path=Rounded(row,5))e.Graphics.FillPath(brush,path);}
                bool group=e.Node.Tag==null;int textLeft=group?38:45;
                if(group) {
                    AutomationIcon icon=AutomationIcon.Monitor;
                    switch(e.Node.Text) {
                        case "网络诊断": case "无线与设备": icon=AutomationIcon.Wifi; break;
                        case "学生机管理": icon=AutomationIcon.People; break;
                        case "新增 · 待试用": icon=AutomationIcon.Flask; break;
                        case "自动化与工具": icon=AutomationIcon.Terminal; break;
                        case "共享与打印": icon=AutomationIcon.Folder; break;
                    }
                    float scale=e.Graphics.DpiX/96F;
                    if(e.Node.Nodes.Count>0) DrawStudioIcon(e.Graphics,icon,Color.FromArgb(214,225,243),16,row.Top+row.Height/2F-8*scale,scale);
                    if(e.Node.Nodes.Count>0) {
                        int x=row.Right-13,y=row.Top+row.Height/2;
                        Point[] points=e.Node.IsExpanded?new[]{new Point(x-3,y-1),new Point(x+3,y-1),new Point(x,y+3)}:new[]{new Point(x-1,y-3),new Point(x-1,y+3),new Point(x+3,y)};
                        using(var brush=new SolidBrush(Color.LightSteelBlue))e.Graphics.FillPolygon(brush,points);
                    }
                }
                TextRenderer.DrawText(e.Graphics,e.Node.Text,group?UiActive:Ui,new Rectangle(textLeft,row.Top,Math.Max(0,row.Right-textLeft-(group?24:6)),row.Height),active||group?Color.White:Color.FromArgb(216,225,240),TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
                if(navigationTree.Focused&&e.Node==navigationTree.SelectedNode)ControlPaint.DrawFocusRectangle(e.Graphics,row,Color.LightSteelBlue,StudioSidebar);
            };
            navigationSearch.GotFocus+=delegate{placeholder.Hide();};
            navigationSearch.LostFocus+=delegate{placeholder.Visible=navigationSearch.Text.Length==0;};
            sidebar.Controls.Add(navigationTree);sidebar.Controls.Add(searchPanel);sidebar.Controls.Add(logo);
            clear.Click+=delegate{navigationSearch.Clear();navigationSearch.Focus();};
            navigationSearch.TextChanged+=delegate{clear.Visible=navigationSearch.Text.Length>0;placeholder.Visible=!navigationSearch.Focused&&navigationSearch.Text.Length==0;PopulateNavigation();};
            navigationSearch.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){foreach(TreeNode group in navigationTree.Nodes)if(group.Nodes.Count>0){navigationTree.SelectedNode=group.Nodes[0];break;}e.Handled=true;e.SuppressKeyPress=true;}};
            navigationTree.AfterSelect+=delegate(object sender,TreeViewEventArgs e){if(rebuildingNavigation)return;if(e.Node.Tag is string){ShowPage((string)e.Node.Tag);}};
            navigationTree.NodeMouseClick+=delegate(object sender,TreeNodeMouseClickEventArgs e){if(e.Button==MouseButtons.Left&&e.Node.Tag==null&&e.Node.Nodes.Count>0){if(e.Node.IsExpanded)e.Node.Collapse();else e.Node.Expand();}};
            navigationTree.KeyDown+=delegate(object sender,KeyEventArgs e){TreeNode n=navigationTree.SelectedNode;if(n!=null&&n.Tag==null&&(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space)){if(n.IsExpanded)n.Collapse();else n.Expand();e.Handled=true;e.SuppressKeyPress=true;}};
            navigationTree.BeforeExpand+=delegate(object sender,TreeViewCancelEventArgs e){if(rebuildingNavigation||navigationSearch.Text.Trim().Length>0)return;foreach(TreeNode n in navigationTree.Nodes)if(n!=e.Node)n.Collapse();};
            navigationTree.AfterExpand+=delegate(object sender,TreeViewEventArgs e){if(!rebuildingNavigation&&navigationSearch.Text.Trim().Length==0){expandedNavigationGroup=e.Node.Text;}};
            navigationTree.AfterCollapse+=delegate(object sender,TreeViewEventArgs e){if(!rebuildingNavigation&&navigationSearch.Text.Trim().Length==0&&expandedNavigationGroup==e.Node.Text){expandedNavigationGroup="";}};
            if(expandedNavigationGroup=="安全与维护")expandedNavigationGroup="系统与硬件";
            PopulateNavigation();
            Shown+=async delegate {
                expandedNavigationGroup="系统与硬件";PopulateNavigation();SelectNavigationPage("系统概览");
                try{await ReadyDatabase();if(!IsDisposed)SetStatus("当前页面："+currentPage+"   |   数据库：硬件 "+db.HardwareRuleCount+" 条 / 蓝屏 "+db.BugcheckRuleCount+" 条");}
                catch(Exception ex){Paths.Log("Load DB: "+ex);if(!IsDisposed)SetStatus("数据库读取失败："+ex.Message);}
            };
        }
        private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r,int radius)
        {
            var path=new System.Drawing.Drawing2D.GraphicsPath();int d=radius*2;path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
        }
        private void PopulateNavigation()
        {
            rebuildingNavigation=true;navigationTree.BeginUpdate();
            try
            {
                navigationTree.Nodes.Clear();TreeNode group=null;string groupName=null;
                foreach(var entry in NavigationCatalog.Search(navigationSearch.Text))
                {
                    if(entry.Group!=groupName){groupName=entry.Group;group=new TreeNode(groupName);navigationTree.Nodes.Add(group);}
                    group.Nodes.Add(new TreeNode(entry.DisplayName){Tag=entry.Key,ToolTipText=(entry.Since.Length>0?"加入版本：v"+entry.Since+"\r\n":"")+entry.Note});
                }
                foreach(TreeNode n in navigationTree.Nodes)if(n.Text==expandedNavigationGroup||navigationSearch.Text.Trim().Length>0)n.Expand();
                if(navigationTree.Nodes.Count==0)navigationTree.Nodes.Add(new TreeNode("没有匹配的功能"));
                foreach(TreeNode n in navigationTree.Nodes)foreach(TreeNode child in n.Nodes)if(n.IsExpanded&&(string)child.Tag==currentPage)navigationTree.SelectedNode=child;
            }
            finally{navigationTree.EndUpdate();rebuildingNavigation=false;}
        }
        private void SelectNavigationPage(string key)
        {
            if(navigationSearch.Text.Length>0)navigationSearch.Clear();
            foreach(TreeNode group in navigationTree.Nodes)foreach(TreeNode child in group.Nodes)if((string)child.Tag==key){rebuildingNavigation=true;foreach(TreeNode other in navigationTree.Nodes)if(other!=group)other.Collapse();group.Expand();navigationTree.SelectedNode=child;expandedNavigationGroup=group.Text;rebuildingNavigation=false;ShowPage(key);child.EnsureVisible();return;}
            ShowPage("系统概览");
        }
    }
}
