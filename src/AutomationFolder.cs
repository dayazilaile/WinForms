using System;
using System.Text.RegularExpressions;

namespace WinForms
{
    public static partial class AutomationService
    {
        public const string OpenFolder="打开指定文件夹";

        public static string CheckOpenFolder(string value)
        {
            string path=(value??"").Trim().Replace('/','\\');
            if(Regex.IsMatch(path,@"^[A-Za-z]:\\$")) return path;
            path=path.TrimEnd('\\');
            bool local=Regex.IsMatch(path,@"^[A-Za-z]:\\");
            string[] parts=path.Substring(local?3:path.StartsWith(@"\\",StringComparison.Ordinal)?2:0).Split('\\');
            if(!local && (!path.StartsWith(@"\\",StringComparison.Ordinal) || parts.Length<2))
                throw new ArgumentException("请选择带盘符的完整文件夹路径，或输入 UNC 共享路径。");
            foreach(string part in parts) CheckRenameName(part);
            return path;
        }

        private static void CheckOpenFolderAction(AutoStep step)
        {
            if(step.Type!=OpenFolder) return;
            CheckOpenFolder(step.A);
            if(!String.IsNullOrWhiteSpace(step.B)||!String.IsNullOrWhiteSpace(step.C))
                throw new ArgumentException("打开文件夹只需要完整路径。");
        }
    }
}
