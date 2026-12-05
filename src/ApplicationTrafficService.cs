using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace WinForms
{
    public static class ApplicationTrafficService
    {
        public const string Status="检测应用网络组件",Block="禁止应用联网",Unblock="恢复应用联网",Limit="限制应用上传",Unlimit="取消应用上传限速";
        public const string WfpStatus="检测WFP组件与过滤器";
        public const string WfpBlock="WFP禁止应用联网",WfpUnblock="WFP恢复应用联网";
        public static readonly string[] Actions={WfpBlock,WfpUnblock,Block,Unblock,Limit,Unlimit};
        private const string WfpSourceHash="1d865b385b26680687a5cb4aaae39049cb314aef5b966fd5ef25a7464e221836";
        public static bool IsWfp(string action){return action==WfpBlock||action==WfpUnblock;}
        private const string TemplateHash="98b1e63f650eb266527fbcdeb4acd6a11f94c9b82d6d9f95c7bc6c05342d201e";
        public static bool IsAction(string type){return Array.IndexOf(Actions,type)>=0;}
        public static string PathValue(string input)
        {
            string path=(input??"").Trim().Replace('/','\\');
            if(path.Length>240||!Regex.IsMatch(path,@"^[A-Za-z]:\\.+\.exe$",RegexOptions.IgnoreCase)||path.IndexOfAny(new[]{'*','?','%','[',']','"','<','>','|','\r','\n','\0'})>=0||path.Substring(2).IndexOf(':')>=0)throw new ArgumentException("请选择本地盘符下完整EXE路径，不使用通配符、环境变量、UNC或快捷方式。");
            foreach(char c in path)if(Char.IsControl(c))throw new ArgumentException("EXE路径含控制字符。");return path;
        }
        public static long RateBits(string value)
        {
            decimal rate;if(!Decimal.TryParse((value??"").Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out rate)||rate<0.01M||rate>100000M||Decimal.Round(rate,2)!=rate)throw new ArgumentException("上传上限须为0.01–100000 Mb/s，最多两位小数；1 Mb/s=1000000 bit/s。");return (long)(rate*1000000M);
        }
        public static void Check(AutoStep step)
        {
            if(!IsAction(step.Type))return;PathValue(step.A);if(step.Type==Limit)RateBits(step.B);else if(!String.IsNullOrWhiteSpace(step.B))throw new ArgumentException("此动作只填写EXE路径，参数2留空。");if(!String.IsNullOrWhiteSpace(step.C))throw new ArgumentException("应用网络动作参数3留空；系统不支持下载/双向限速。");
        }
        public static string LoadWfpSource()
        {
            string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Scripts","ApplicationWfp.cs");byte[] data=File.ReadAllBytes(path);
            using(var hash=SHA256.Create())if(data.Length>100000||BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant()!=WfpSourceHash)throw new InvalidDataException("WFP源码模板与当前程序不匹配，请完整解压同版软件。");
            return System.Text.Encoding.UTF8.GetString(data).TrimStart('\ufeff');
        }
        public static string LoadHelper(){return LoadHelper(false);}
        public static string LoadHelper(bool includeWfp)
        {
            string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Scripts","ApplicationTraffic.ps1");
            byte[] data=File.ReadAllBytes(path);if(data.Length>65000)throw new InvalidDataException("应用网络脚本文件过大。");
            using(var hash=SHA256.Create())if(BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant()!=TemplateHash)throw new InvalidDataException("应用网络脚本与当前版本不一致，请完整解压同版软件。");
            string helper=System.Text.Encoding.UTF8.GetString(data).TrimStart('\ufeff');
            if(includeWfp)helper+="\r\nfunction Initialize-ITWfp { if(-not ('WinForms.WfpNativeApi' -as [type])) { Add-Type -TypeDefinition @'\r\n"+LoadWfpSource()+"\r\n'@ -ReferencedAssemblies @('System.dll','System.Core.dll','System.ServiceProcess.dll') -ErrorAction Stop } }\r\n";
            return helper;
        }
        public static string Call(string operation,string path,string rate)
        {
            if(operation!=Status&&!IsAction(operation))throw new ArgumentException("未知应用网络操作。");
            string value=operation==Status&&String.IsNullOrWhiteSpace(path)?"":PathValue(path);
            return "Invoke-ITAppTraffic "+PowerShellService.Quote(operation)+" "+PowerShellService.Quote(value)+" "+(operation==Limit?RateBits(rate):0).ToString(CultureInfo.InvariantCulture);
        }
    }
    public static partial class AutomationService
    {
        public static string ApplicationTrafficExecutionScript(string operation,string path,string rate,string root,string resultFile)
        {
            string call=ApplicationTrafficService.Call(operation,path,rate);
            string qroot=PowerShellService.Quote(System.IO.Path.Combine(root,"WinForms-traffic-command")),qresult=PowerShellService.Quote(resultFile),qop=PowerShellService.Quote(operation);
            return "$ErrorActionPreference='Stop'\r\n$env:IT_TOOLKIT_BAT="+qroot+"\r\n"+NetworkAuditHelper+"\r\n"+ApplicationTrafficService.LoadHelper(ApplicationTrafficService.IsWfp(operation))+
                "\r\n$script:itNetworkLogOperation="+qop+"; $script:itNetworkLogId=[guid]::NewGuid().ToString('N'); $script:itNetworkClock=[Diagnostics.Stopwatch]::StartNew(); $exitCode=1; $report='未确认操作结果'; try { Write-ITNetworkAudit '开始' '执行中' "+PowerShellService.Quote("应用="+path+"；上传上限Mb/s="+rate)+"; $report=("+call+"); Write-ITNetworkAudit '结束' '查询/规则配置已返回' $report; $report='[查询/规则配置已返回，不代表流量实测] '+$report; $exitCode=0 } catch { $report='[失败或未确认] '+$_.Exception.Message; try {Write-ITNetworkAudit '结束' '失败或未完成' $report} catch {$report+='；日志写入失败：'+$_.Exception.Message} }; try {[IO.File]::WriteAllText("+qresult+",[string]$report,(New-Object Text.UTF8Encoding($false)))} catch {Write-Error $_;exit 1}; Write-Host $report; exit $exitCode";
        }
        public static string ApplicationTrafficScript(string operation,string path,string rate)
        {
            return "$ErrorActionPreference='Stop'\r\n"+ApplicationTrafficService.LoadHelper(ApplicationTrafficService.IsWfp(operation))+"\r\n"+ApplicationTrafficService.Call(operation,path,rate);
        }
    }
}
