using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OtmTimeline {
    // An .aac file can be either elementary AAC or an MP4 audio container.
    // Probe the container instead of inferring it from the filename.
    internal sealed class ReaperAudio {
        bool asked;
        string decoder;
        internal static string GetFFmpeg(){
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools");
            string record=Path.Combine(dir,"ffmpeg-path.txt");
            string tool=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"OtmHelper","Tools","MAD-Media.exe");
            try{
                string choice=Environment.GetEnvironmentVariable("MAD_FFMPEG");
                if(File.Exists(choice) && String.Equals(Path.GetFileName(choice),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return choice;
                if(File.Exists(record)){
                    string path=File.ReadAllText(record).Trim();
                    if(File.Exists(path) && String.Equals(Path.GetFileName(path),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return path;
                }
                if(!File.Exists(tool))throw new FileNotFoundException("请重新安装 VEGAS 组件，缺少 "+tool);
                using(var p=Process.Start(new ProcessStartInfo(tool,"--single"){UseShellExecute=false})){
                    p.WaitForExit();
                    if(p.ExitCode!=0)return null;
                }
                string found=File.ReadAllText(record).Trim();
                return File.Exists(found) && String.Equals(Path.GetFileName(found),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase)?found:null;
            }catch(Exception ex){System.Windows.Forms.MessageBox.Show(ex.Message,"MAD Tools · FFmpeg");return null;}
        }
        public static bool RawAAC(string file) {
            return String.Equals(Path.GetExtension(file),".aac",StringComparison.OrdinalIgnoreCase);
        }
        public string Decode(string path) {
            var info=new FileInfo(path);
            string key="pcm24-v2\n"+info.FullName+"\n"+info.Length+"\n"+info.LastWriteTimeUtc.Ticks;
            string id;
            using(var h=SHA256.Create())id=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(key)),0,16).Replace("-","");
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"OtmHelper","AudioCache");
            Directory.CreateDirectory(folder);
            string name=Path.GetFileNameWithoutExtension(path);
            if(name.Length>42)name=name.Substring(0,42);
            string result=Path.Combine(folder,name+"_"+id+".wav");
            if(File.Exists(result) && new FileInfo(result).Length>80)return result;
            if(!asked){asked=true;decoder=GetFFmpeg();}
            string exe=decoder;
            if(!File.Exists(exe))throw new IOException("读取 AAC 需要 ffmpeg.exe，请配置完成后重试。");
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp.wav");
            try {
                var start=new ProcessStartInfo(exe,"-hide_banner -loglevel error -nostdin -n -xerror -protocol_whitelist file -format_whitelist aac,mov,mp4,m4a,3gp,3g2,mj2,loas -i \""+
                    path+"\" -map 0:a:0 -vn -sn -dn -map_metadata -1 -c:a pcm_s24le -rf64 auto \""+temp+"\"");
                start.UseShellExecute=false;
                start.CreateNoWindow=true;
                start.WindowStyle=ProcessWindowStyle.Hidden;
                using(var proc=Process.Start(start)){
                    if(!proc.WaitForExit(120000)){
                        proc.Kill();proc.WaitForExit();
                        throw new IOException("AAC 解码超时。");
                    }
                    if(proc.ExitCode!=0 || !File.Exists(temp) || new FileInfo(temp).Length<=80)
                        throw new IOException("AAC 转 WAV 失败，请检查文件和缓存磁盘。");
                }
                try {File.Move(temp,result);} catch(IOException){if(!File.Exists(result))throw;}
                return result;
            } finally {if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
