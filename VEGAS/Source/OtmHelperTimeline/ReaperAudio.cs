using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OtmTimeline {
    // An .aac file can be either elementary AAC or an MP4 audio container.
    // Probe the container instead of inferring it from the filename.
    internal static class ReaperAudio {
        static string GetFFmpeg(){
            var pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var saved=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools","QuickRoto","ffmpeg.exe.txt");
            string choice=null;
            try{if(File.Exists(saved))choice=File.ReadAllText(saved).Trim();}catch{}
            foreach(var file in new[]{Environment.GetEnvironmentVariable("MAD_FFMPEG"),choice,Path.Combine(pf,"FFmpeg","ffmpeg.exe"),Path.Combine(pf,"FFmpeg","bin","ffmpeg.exe")})
                if(File.Exists(file))return file;
            foreach(string part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
                string partDir=part.Trim().Trim('"');
                if(partDir.Length<3 || partDir[1]!=':')continue;
                try { string file=Path.Combine(partDir,"ffmpeg.exe"); if(File.Exists(file))return file; }catch(ArgumentException){}
            }
            return null;
        }
        public static bool RawAAC(string file) {
            return String.Equals(Path.GetExtension(file),".aac",StringComparison.OrdinalIgnoreCase);
        }
        public static string Decode(string path) {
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
            string exe=GetFFmpeg();
            if(!File.Exists(exe))throw new IOException("读取 AAC 需要 ffmpeg.exe，请配置 PATH 或 MAD_FFMPEG 后重启 VEGAS。");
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
