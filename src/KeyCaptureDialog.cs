using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WinForms
{
    // Captures a single key or chord only while this dialog's capture field has focus.
    // No global keyboard hook, key logging or background monitoring is installed.
    internal sealed class HotkeyCaptureTextBox : TextBox
    {
        internal Func<Keys,bool> CaptureKey;
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            return CaptureKey!=null && CaptureKey(keyData) || base.ProcessCmdKey(ref msg,keyData);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            // Tab/arrows are normally treated as dialog navigation, not key input.
            // Here we need to capture them as actual automation steps.
            return true;
        }
    }

    internal static class KeyCaptureDialog
    {
        public static string Capture(IWin32Window owner)
        {
            string result = null;
            using (Form f = new Form())
            {
                f.Text = "录入键盘按键 / 组合键";
                f.ClientSize = new Size(560, 318);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                f.BackColor = Color.FromArgb(246, 248, 252);
                f.Font = new Font("DengXian", 10F);
                f.AutoScaleMode = AutoScaleMode.Font;

                Label instructions = new Label {
                    Left = 20, Top = 17, Width = 525, Height = 46,
                    Text = "单击下方输入框，然后直接按键：例如 Enter、Tab、Space、Ctrl+C。\r\n录入成功后会自动填写参数 1，无需手动输入按键名称。"
                };
                HotkeyCaptureTextBox box = new HotkeyCaptureTextBox {
                    Left = 20, Top = 72, Width = 520, Height = 33,
                    ReadOnly = true, ShortcutsEnabled = false,
                    Text = "请在这里按下按键或组合键…",
                    BackColor = Color.White, ForeColor = Color.FromArgb(27, 55, 100)
                };
                Label message = new Label {
                    Left = 20, Top = 113, Width = 520, Height = 32,
                    Text = "仅在本窗口录入，不会监控其他软件的键盘操作。",
                    ForeColor = Color.FromArgb(91, 103, 120)
                };
                f.Controls.Add(instructions);
                f.Controls.Add(box);
                f.Controls.Add(message);

                box.CaptureKey=delegate(Keys data)
                {
                    Keys key=data & Keys.KeyCode;
                    string name=AutomationKeyboard.NameFor((int)key);
                    if(IsModifier(key) || name==null) {
                        message.Text=IsModifier(key)?"请按住修饰键，再按一个其他按键。":"此键无法直接录入，可用下方快捷键或从列表选择。";
                        return true;
                    }
                    result=Chord(name,(data & Keys.Control)!=0,(data & Keys.Alt)!=0,(data & Keys.Shift)!=0,false);
                    f.DialogResult=DialogResult.OK;
                    return true;
                };
                box.KeyDown+=delegate(object sender,KeyEventArgs e) {
                    e.Handled=box.CaptureKey(e.KeyData);
                    e.SuppressKeyPress=e.Handled;
                };

                Label quick = new Label {
                    Left = 20, Top = 149, Width = 510, Height = 23,
                    Text = "常用按键和系统截获的快捷键（点一下直接录入）："
                };
                f.Controls.Add(quick);
                string[] shortcuts = { "ENTER", "TAB", "SPACE", "ESC", "CTRL+A", "CTRL+C", "CTRL+V", "ALT+TAB", "WIN+R" };
                for (int i = 0; i < shortcuts.Length; i++)
                {
                    string value = shortcuts[i];
                    int col = i % 4;
                    int row = i / 4;
                    Button button = new Button {
                        Text = value, Left = 20 + col * 131, Top = 179 + row * 36,
                        Width = 122, Height = 30,
                        FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                        ForeColor = Color.FromArgb(23, 35, 54)
                    };
                    button.FlatAppearance.BorderColor = Color.FromArgb(204, 216, 231);
                    button.Click += delegate {
                        result = value;
                        f.DialogResult = DialogResult.OK;
                        f.Close();
                    };
                    f.Controls.Add(button);
                }
                Button cancel = new Button {
                    Text = "取消", Left = 445, Top = 287, Width = 95, Height = 27
                };
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                f.Controls.Add(cancel);
                f.Shown += delegate { box.Focus(); box.Select(0, 0); };
                return f.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }

        private static bool IsModifier(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
                key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
                key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu ||
                key == Keys.LWin || key == Keys.RWin;
        }

        private static string Chord(string key,bool control,bool alt,bool shift,bool win)
        {
            var parts=new List<string>();
            if(control) parts.Add("CTRL");
            if(alt) parts.Add("ALT");
            if(shift) parts.Add("SHIFT");
            if(win) parts.Add("WIN");
            parts.Add(key);
            return String.Join("+",parts.ToArray());
        }

        public static string Choose(IWin32Window owner)
        {
            using(var form=new Form {
                Text="从列表选择按键", ClientSize=new Size(435,180), Font=SystemFonts.MessageBoxFont,
                StartPosition=FormStartPosition.CenterParent, FormBorderStyle=FormBorderStyle.FixedDialog,
                MinimizeBox=false, MaximizeBox=false, AutoScaleMode=AutoScaleMode.Font
            }) {
                var label=new Label{Text="主键",Left=18,Top=20,Width=70};
                var keys=new ComboBox{Left=90,Top=17,Width=322,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="主键"};
                keys.Items.AddRange(AutomationKeyboard.KeyNames);
                keys.SelectedItem="A";
                string[] names={"Ctrl","Alt","Shift","Win"};
                var modifiers=new CheckBox[names.Length];
                for(int i=0;i<names.Length;i++) {
                    modifiers[i]=new CheckBox{Text=names[i],Left=18+i*100,Top=62,Width=92};
                    form.Controls.Add(modifiers[i]);
                }
                var ok=new Button{Text="确定",Left=220,Top=121,Width=90,DialogResult=DialogResult.OK};
                var cancel=new Button{Text="取消",Left=322,Top=121,Width=90,DialogResult=DialogResult.Cancel};
                form.Controls.AddRange(new Control[]{label,keys,ok,cancel});
                form.AcceptButton=ok;
                form.CancelButton=cancel;
                if(form.ShowDialog(owner)!=DialogResult.OK) return null;
                return Chord(keys.Text,modifiers[0].Checked,modifiers[1].Checked,modifiers[2].Checked,modifiers[3].Checked);
            }
        }
    }
}
