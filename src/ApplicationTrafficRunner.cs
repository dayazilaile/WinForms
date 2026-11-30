using System;
using System.Diagnostics;
using System.IO;
using System.Text;
namespace WinForms
{
    internal static class ApplicationTrafficRunner
    {
        internal static string Execute(string operation,string path,string rate)
        {
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)throw new PlatformNotSupportedException("此功能仅支持Windows原生接口。");
            if(operation!=ApplicationTrafficService.Status&&operation!=ApplicationTrafficService.WfpStatus&&!CommandService.IsAdministrator())throw new InvalidOperationException("请手动以管理员运行工具箱后设置规则；未自动提权。");
            if(operation==ApplicationTrafficService.WfpStatus){using(var audit=OperationAudit.Begin(operation,"EXE="+path)){string result=WfpNativeApi.Inspect(path);audit.End("查询已返回，未实测流量",result);return result+"\r\n设备身份/操作日志："+OperationAudit.LogPath;}}
            if(ApplicationTrafficService.IsWfp(operation)){
                using(var audit=OperationAudit.Begin(operation,"EXE="+path+"；原生WFP，不改MpsSvc/防火墙开关")){
                    try{string result=WfpNativeApi.Apply(path,operation==ApplicationTrafficService.WfpUnblock);audit.End("过滤器已提交并回读，未实测流量",result);return result+"\r\n设备身份/操作日志："+OperationAudit.LogPath;}
                    catch(Exception ex){audit.End("失败或未确认",ex.Message);throw;}
                }
            }
            string wfpStatus=operation==ApplicationTrafficService.Status?WfpNativeApi.Inspect(path)+"\r\n\r\n":"";
            string folder=Path.Combine(Paths.BaseDir,"Logs","ApplicationTraffic");Directory.CreateDirectory(folder);
            string report=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".txt");
            string script=AutomationService.ApplicationTrafficExecutionScript(operation,path,rate,Paths.BaseDir,report);
            string arguments=PowerShellService.Arguments(script);
            using(var reserved=new FileStream(report,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){}
            using(var audit=OperationAudit.Begin(operation,"应用="+path+"；上传上限Mb/s="+rate)){
                var info=new ProcessStartInfo(SystemCommandPath.Resolve("powershell.exe"),arguments){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal,WorkingDirectory=Paths.BaseDir};
                CommandService.NotifyProcess(info.FileName);
                using(var process=Process.Start(info)){
                    if(process==null)throw new InvalidOperationException("系统未返回命令进程，未确认执行。");
                    if(!process.WaitForExit(120000)){audit.End("超时，结果未确认",report);return "命令超过120秒，未强行中断可能正在修改的规则。请查看可见PowerShell窗口及结果文件，勿重复执行。\r\n"+report;}
                    string text=File.Exists(report)&&new FileInfo(report).Length>0?File.ReadAllText(report,Encoding.UTF8):"没有收到结果报告，不能确认完成。";
                    audit.End(process.ExitCode==0?"已返回，详见规则配置结果":"失败或未确认",text);
                    return wfpStatus+"返回代码："+process.ExitCode+"\r\n"+text+"\r\n详细结果："+report+"\r\n设备身份及操作日志："+OperationAudit.LogPath;
                }
            }
        }
    }
}
