using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WinForms
{
    public sealed partial class MainForm
    {
        private static readonly Color AutomationInk=Color.FromArgb(32,49,78);
        private static readonly Color AutomationBlue=Color.FromArgb(57,78,166);
        private static readonly Color AutomationCanvas=Color.FromArgb(233,238,247);
        private static readonly Color AutomationBorder=Color.FromArgb(186,198,217);

        private enum AutomationIcon { None, Add, Folder, Save, Play, Terminal, Monitor, Wifi, People, Flask, Search }

        private Panel BuildAutomationLayout(out FlowLayoutPanel toolbar,out Label count)
        {
            var page=new Panel { Name="automationPage", Dock=DockStyle.Fill, BackColor=AutomationCanvas };
            var header=new AutomationBanner { Name="automationBanner", Dock=DockStyle.Top, Height=100, BackColor=Color.FromArgb(198,214,238) };
            var title=new Label {
                Text="BAT 自动化", AutoSize=true, Location=new Point(19,28), ForeColor=AutomationInk,
                BackColor=Color.Transparent, Font=new Font(Ui.FontFamily,24F,FontStyle.Bold)
            };
            using(var stream=typeof(MainForm).Assembly.GetManifestResourceStream("WinForms.AutomationBanner.jpg")) {
                if(stream!=null) {
                    using(var source=Image.FromStream(stream)) header.BackgroundImage=new Bitmap(source);
                    header.Disposed+=delegate { header.BackgroundImage.Dispose(); };
                }
            }
            header.Controls.Add(title);
            title.Disposed+=delegate { title.Font.Dispose(); };
            toolbar=AutomationToolbar();
            toolbar.Name="automationToolbar";
            toolbar.Height=50;
            toolbar.Padding=new Padding(13,8,6,0);
            var body=new Panel { Dock=DockStyle.Fill, Padding=new Padding(14,2,14,0), BackColor=AutomationCanvas };
            count=new Label {
                Name="automationActionCount", Dock=DockStyle.Bottom, Height=32, Padding=new Padding(15,0,0,0),
                BackColor=AutomationCanvas, ForeColor=AutomationInk, TextAlign=ContentAlignment.MiddleLeft,
                AccessibleName="流程动作数"
            };
            page.Controls.Add(body);
            page.Controls.Add(count);
            page.Controls.Add(toolbar);
            page.Controls.Add(header);
            content.Controls.Add(page);
            return body;
        }

        private static FlowLayoutPanel AutomationToolbar()
        {
            return new FlowLayoutPanel {
                Dock=DockStyle.Top, Height=42, BackColor=AutomationCanvas, Padding=new Padding(0,3,0,0),
                WrapContents=false, AutoScroll=false, FlowDirection=FlowDirection.LeftToRight
            };
        }

        private Button AutomationButton(FlowLayoutPanel bar,string text,AutomationIcon icon,EventHandler handler,bool primary)
        {
            Button button=Action(bar,text,handler,primary);
            button.Width=icon==AutomationIcon.None?99:119;
            button.Height=34;
            button.Margin=new Padding(0,0,8,4);
            button.BackColor=primary?AutomationBlue:Color.FromArgb(248,250,254);
            button.ForeColor=primary?Color.White:AutomationInk;
            button.FlatAppearance.BorderColor=AutomationBorder;
            button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(45,64,144):Color.FromArgb(218,228,245);
            if(icon!=AutomationIcon.None) {
                button.Padding=new Padding(18,0,0,0);
                button.Paint+=delegate(object sender,PaintEventArgs e) {
                    int textWidth=TextRenderer.MeasureText(button.Text,button.Font,Size.Empty,TextFormatFlags.NoPadding).Width;
                    float scale=e.Graphics.DpiX/96F;
                    float x=(button.ClientSize.Width-textWidth)/2F-13*scale;
                    DrawStudioIcon(e.Graphics,icon,button.ForeColor,x,button.ClientSize.Height/2F-8*scale,scale);
                };
            }
            return button;
        }

        private void ConfigureAutomationGrid(DataGridView grid)
        {
            grid.BackgroundColor=Color.FromArgb(245,247,251);
            grid.BorderStyle=BorderStyle.FixedSingle;
            grid.GridColor=AutomationBorder;
            grid.CellBorderStyle=DataGridViewCellBorderStyle.Single;
            grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.Single;
            grid.ColumnHeadersHeight=31;
            grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(200,211,229);
            grid.ColumnHeadersDefaultCellStyle.ForeColor=AutomationInk;
            grid.ColumnHeadersDefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
            grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(6,0,6,0);
            grid.RowTemplate.Height=30;
            grid.DefaultCellStyle.BackColor=Color.FromArgb(246,248,252);
            grid.DefaultCellStyle.ForeColor=AutomationInk;
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(237,242,249);
            AddColumn(grid,"no","序号",71,false);
            AddColumn(grid,"action","动作",208,false);
            AddColumn(grid,"parameters","参数",160,true);
            grid.Columns["no"].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
            grid.Columns["no"].ToolTipText="按住序号拖动，可调整动作顺序";
            grid.ShowCellToolTips=true;
            foreach(DataGridViewColumn column in grid.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
        }

        private static string AutomationParameterText(AutoStep step)
        {
            if(step.Type==AddressProvisioning.ByMac)
                return step.B.Replace("|"," / ")+" · "+(step.C??"").Split(';').Length+" 台";
            if(step.Type==AddressProvisioning.ByHostname)
                return step.A+" · "+step.B.Replace("|"," / ")+" · 末段取主机名";
            var values=new System.Collections.Generic.List<string>(3);
            foreach(string value in new[]{step.A,step.B,step.C})
                if(!String.IsNullOrWhiteSpace(value)) values.Add(value);
            return String.Join("  |  ",values.ToArray());
        }

        private static void DrawStudioIcon(Graphics graphics,AutomationIcon icon,Color color,float x,float y,float scale)
        {
            var saved=graphics.Save();
            try {
                graphics.TranslateTransform(x,y);
                graphics.ScaleTransform(scale,scale);
                graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(color,1.45F)) {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    pen.LineJoin=LineJoin.Round;
                    switch(icon) {
                        case AutomationIcon.Add:
                            graphics.DrawLine(pen,3,8,13,8);
                            graphics.DrawLine(pen,8,3,8,13);
                            break;
                        case AutomationIcon.Folder:
                            graphics.DrawPolygon(pen,new[]{new Point(1,4),new Point(6,4),new Point(8,6),new Point(15,6),new Point(15,13),new Point(1,13)});
                            break;
                        case AutomationIcon.Save:
                            graphics.DrawPolygon(pen,new[]{new Point(2,2),new Point(12,2),new Point(14,4),new Point(14,14),new Point(2,14)});
                            graphics.DrawRectangle(pen,5,2,5,4);
                            graphics.DrawRectangle(pen,5,9,6,5);
                            break;
                        case AutomationIcon.Play:
                            using(var brush=new SolidBrush(color))
                                graphics.FillPolygon(brush,new[]{new Point(4,2),new Point(13,8),new Point(4,14)});
                            break;
                        case AutomationIcon.Terminal:
                            graphics.DrawLines(pen,new[]{new Point(2,4),new Point(6,8),new Point(2,12)});
                            graphics.DrawLine(pen,8,12,14,12);
                            break;
                        case AutomationIcon.Monitor:
                            graphics.DrawRectangle(pen,1,2,14,9);
                            graphics.DrawLine(pen,8,11,8,14);
                            graphics.DrawLine(pen,5,14,11,14);
                            break;
                        case AutomationIcon.Wifi:
                            graphics.DrawArc(pen,0,4,16,13,220,100);
                            graphics.DrawArc(pen,3,7,10,8,220,100);
                            graphics.DrawArc(pen,6,10,4,4,220,100);
                            using(var brush=new SolidBrush(color)) graphics.FillEllipse(brush,7,13,2,2);
                            break;
                        case AutomationIcon.People:
                            graphics.DrawEllipse(pen,5,1,5,5);
                            graphics.DrawArc(pen,3,8,9,9,180,180);
                            graphics.DrawArc(pen,10,3,4,4,265,180);
                            graphics.DrawArc(pen,11,8,4,8,270,90);
                            break;
                        case AutomationIcon.Flask:
                            graphics.DrawPolygon(pen,new[]{new Point(6,2),new Point(10,2),new Point(10,6),new Point(14,13),new Point(13,14),new Point(3,14),new Point(2,13),new Point(6,6)});
                            graphics.DrawLine(pen,5,10,11,10);
                            break;
                        case AutomationIcon.Search:
                            graphics.DrawEllipse(pen,2,2,8,8);
                            graphics.DrawLine(pen,9,9,13,13);
                            break;
                    }
                }
            } finally { graphics.Restore(saved); }
        }

        private sealed class AutomationBanner : Panel
        {
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                Rectangle area=ClientRectangle;
                if(area.Width<=0 || area.Height<=0) return;
                using(var fill=new LinearGradientBrush(area,Color.FromArgb(198,214,238),Color.FromArgb(231,237,247),0F))
                    e.Graphics.FillRectangle(fill,area);
                if(BackgroundImage==null || area.Width<8) return;
                int width=Math.Min(area.Width*3/4,area.Height*5);
                var art=new Rectangle(area.Right-width,0,width,area.Height);
                e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                // Keep the screen and robot centered vertically as the window width changes.
                int cropHeight=Math.Min(BackgroundImage.Height,BackgroundImage.Width*art.Height/art.Width);
                int cropWidth=Math.Min(BackgroundImage.Width,BackgroundImage.Height*art.Width/art.Height);
                var crop=new Rectangle(BackgroundImage.Width-cropWidth,(BackgroundImage.Height-cropHeight)/2,cropWidth,cropHeight);
                e.Graphics.DrawImage(BackgroundImage,art,crop,GraphicsUnit.Pixel);
                var blend=new Rectangle(art.Left,0,Math.Max(1,art.Width/3),art.Height);
                Color edge=Color.FromArgb(211,223,241);
                using(var fade=new LinearGradientBrush(blend,edge,Color.FromArgb(0,edge),0F))
                    e.Graphics.FillRectangle(fade,blend);
            }
        }
    }
}
