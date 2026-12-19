using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
internal static class StartMSST {
    static string Q(string s){
        if(s.IndexOfAny(new char[]{'"','\r','\n'})!=-1)throw new ArgumentException("路径含不支持的字符。");
        return "\""+s.TrimEnd('\\','/')+"\"";
    }
    [STAThread] static void Main(string[] args){
        if(args.Length!=5){MessageBox.Show("请从 REAPER 中运行 MSST.lua。","快速 MSST");return;}
        string py=args[0],job=args[1],root=args[2],ff=args[3],assets=args[4];
        string status=Path.Combine(job,"status"),worker=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"worker.py");
        try{
            if(!File.Exists(Path.Combine(job,"request"))&&!File.Exists(Path.Combine(job,"relink")))return;
            if(!Path.IsPathRooted(py)||!String.Equals(Path.GetFileName(py),"python.exe",StringComparison.OrdinalIgnoreCase)||
               !File.Exists(py)||!File.Exists(worker))throw new IOException("找不到 Python 或 worker.py。");
            var si=new ProcessStartInfo(py,"-E "+Q(worker)+" "+Q(job)+" "+Q(root)+" "+Q(ff)+" "+Q(assets));
            si.WorkingDirectory=root;si.UseShellExecute=false;si.CreateNoWindow=true;
            using(var proc=Process.Start(si)){
                proc.WaitForExit();
                if(!File.Exists(status))throw new IOException("MSST 未返回结果，请检查配套的 Python 环境和依赖。退出码 "+proc.ExitCode);
            }
        }catch(Exception e){
            try{
                string tmp=Path.Combine(job,"startup.tmp");
                File.WriteAllText(tmp,e.Message,new UTF8Encoding(false));
                if(!File.Exists(status))File.Move(tmp,status);
            }catch{MessageBox.Show(e.Message,"快速 MSST");}
        }
    }
}
