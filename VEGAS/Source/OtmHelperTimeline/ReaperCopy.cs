using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Globalization;
using System.Windows.Forms;

// REAPER clipboard and event mapping reference: UltraPaste! by zzzzzz9125.
// https://github.com/zzzzzz9125/UltraPaste (see ThirdParty.md for revisions)
namespace OtmTimeline {
    // Read only explicitly requested REAPER clipboard formats. All positions
    // and lengths in this model are seconds; MIDI deltas are source ticks.
    internal sealed class ReaperClip {
        public double Position, Length, Offset, Speed = 1, Tempo, PPQ, Period;
        public double FadeIn, FadeOut, Gain=1, Pitch;
        public bool PreservePitch=true;
        public bool Loop, Muted, HasMarkers, ComplexSource;
        public string LinkedMedia="";
        readonly List<double[]> markers=new List<double[]>();
        bool nonlinear;
        public void Stretch(string[] tokens) {
            HasMarkers=true;
            for(int i=1;i<tokens.Length;){
                if(i+1>=tokens.Length){nonlinear=true;break;}
                double x=ReaperCopy.Number(tokens,i++),y=ReaperCopy.Number(tokens,i++);
                if(i<tokens.Length && tokens[i]!="+")nonlinear|=ReaperCopy.Number(tokens,i++)!=0;
                if(i<tokens.Length && tokens[i++]!="+"){nonlinear=true;break;}
                markers.Add(new[]{x,y});
            }
        }
        // SM coordinates use take seconds (before playrate), and absolute
        // source seconds. RapGrid writes anchors at both edges of each item.
        public List<ReaperClip> Segments() {
            var parts=new List<ReaperClip>();
            if(nonlinear || markers.Count<2 || markers.Count>8192 ||
               markers[0][0]>1e-6 || markers.Last()[0]<Length*Speed-1e-6)return null;
            for(int k=1;k<markers.Count;k++){
                var a=markers[k-1];var b=markers[k];
                if(b[0]<=a[0] || b[1]<=a[1])return null;
                double start=Math.Max(0,a[0]/Speed),end=Math.Min(Length,b[0]/Speed);
                if(end-start<1e-9)continue;
                var x=(ReaperClip)MemberwiseClone();
                x.Speed=Speed*(b[1]-a[1])/(b[0]-a[0]);
                x.Offset=a[1]+(start-a[0]/Speed)*x.Speed;
                if(x.Offset< -1e-6 || x.Speed>10000)return null;
                x.Offset=Math.Max(0,x.Offset);
                x.Position+=start;x.Length=end-start;
                if(start>1e-7)x.FadeIn=0;
                if(end<Length-1e-7)x.FadeOut=0;
                x.HasMarkers=false;parts.Add(x);
            }
            return parts.Count>0?parts:null;
        }
        public string Name="", Path="", Type="", Pool="";
        public int Lane;
        public List<Note> Raw = new List<Note>();
        readonly Dictionary<int,Queue<Note>> playing = new Dictionary<int,Queue<Note>>();
        public bool Midi { get { return Type=="MIDI"; } }

        public void Message(string[] v) {
            Period += ReaperCopy.Number(v,1);
            if(Period<0 || Period>1e12) throw new InvalidDataException("MIDI 时间超出范围。");
            if(v[0]=="X" || v[0]=="x" || v[0]=="M" || v[0]=="m" || v.Length<5) return;
            int status = Convert.ToByte(v[2],16);
            if((status&240)!=128 && (status&240)!=144)return;
            int key=Convert.ToByte(v[3],16), slot=(status&15)*128+key;
            if(key>127)throw new InvalidDataException("MIDI 音高超出范围。");
            Queue<Note> q;
            if(!playing.TryGetValue(slot,out q))playing[slot]=q=new Queue<Note>();
            if((status&240)==144 && Convert.ToByte(v[4],16)>0) {
                var n=new Note{Start=Period,Key=key};
                q.Enqueue(n); Raw.Add(n);
            } else if(q.Count>0) q.Dequeue().End=Period;
        }
    }

    internal sealed class ReaperCopy {
        public readonly List<ReaperClip> Items = new List<ReaperClip>();
        public readonly Dictionary<int,string> Names=new Dictionary<int,string>();
        public readonly HashSet<int> MutedTracks=new HashSet<int>();
        public double ProjectTempo;
        public bool ProjectFile;
        public Score Smf;
        public double First { get {return Items.Count==0 ? 0 : Items.Min(i=>i.Position);} }
        public double Span { get {return Smf!=null ? Smf.Duration : Items.Max(i=>i.Position+i.Length)-First;} }
        public static double Number(string[] v,int i) {
            double x;
            if(v.Length<=i || !double.TryParse(v[i],NumberStyles.Float,CultureInfo.InvariantCulture,out x)
                || ! (Math.Abs(x)<1e12))throw new InvalidDataException("REAPER 数据含无效数值。");
            return x;
        }
        static string Value(string line) {
            int pos=line.IndexOfAny(new[]{' ','\t'});
            if(pos<0)return "";
            string rest=line.Substring(pos).Trim();
            if(rest.Length>1 && (rest[0]=='"' || rest[0]=='\'' || rest[0]==(char)96)) {
                int end=rest.IndexOf(rest[0],1);
                if(end>0)return rest.Substring(1,end-1);
            }
            return rest;
        }

        public static ReaperCopy ProjectData(string path) {
            if(!Path.GetExtension(path).Equals(".rpp",StringComparison.OrdinalIgnoreCase) ||
               new FileInfo(path).Length>64*1024*1024)
                throw new InvalidDataException("请复制单个 64 MB 以内的 RPP 文件，或在 REAPER 中分段复制。");
            var result=Parse(File.ReadAllBytes(path));
            if(!result.ProjectFile)throw new InvalidDataException("没有找到 REAPER 工程头。");
            var root=Path.GetDirectoryName(path);
            foreach(var item in result.Items)
                if(item.Path!="" && !Path.IsPathRooted(item.Path))
                    item.Path=Path.GetFullPath(Path.Combine(root,item.Path));
            return result;
        }
        public static ReaperCopy Read(IDataObject data,double bpm) {
            if(data!=null && data.GetDataPresent(DataFormats.FileDrop,false)){
                var files=data.GetData(DataFormats.FileDrop,false) as string[];
                if(files!=null && files.Length==1 && string.Equals(Path.GetExtension(files[0]),".rpp",StringComparison.OrdinalIgnoreCase))
                    return ProjectData(files[0]);
            }
            if(data!=null)foreach(string format in new[]{"REAPERMedia","Standard MIDI File"}) {
                if(!data.GetDataPresent(format,false))continue;
                var value=data.GetData(format,false);
                var stream=value as MemoryStream;
                if(stream!=null && stream.Length>32*1024*1024)throw new InvalidDataException("复制内容过大，请分段。");
                byte[] bytes=stream==null ? value as byte[] : stream.ToArray();
                if(bytes==null || bytes.Length==0)continue;
                if(bytes.Length>32*1024*1024)throw new InvalidDataException("复制内容过大，请分段。");
                if(format=="REAPERMedia")return Parse(bytes);
                return new ReaperCopy{Smf=Score.Decode(bytes,bpm,-1)};
            }
            throw new InvalidOperationException("未读到 REAPER 物件。请在编曲窗口选中物件后按 Ctrl+C。");
        }
        public static ReaperCopy Parse(byte[] bytes) {
            var copy=new ReaperCopy();
            var pools=new Dictionary<string,ReaperClip>();
            int depth=0, itemDepth=-1, sourceDepth=-1, lane=0, lines=0, trackDepth=-1;
            bool active=true,haveTrack=false;
            ReaperClip c=null;
            using(var reader=new StringReader(Encoding.UTF8.GetString(bytes).Replace('\0','\n'))) {
                string line;
                while((line=reader.ReadLine())!=null){
                    line=line.Trim().TrimStart('\uFEFF');
                    if(line.Length==0)continue;
                    if(++lines>1500000)throw new InvalidDataException("剪贴板内容过长，请分段。");
                    if(line==">"){
                        if(depth==trackDepth)trackDepth=-1;
                        if(depth==sourceDepth)sourceDepth=-1;
                        if(depth==itemDepth) {
                            if(!(c.Length>0 && c.Speed>0 && c.Speed<=10000))throw new InvalidDataException("无效的物件长度或播放速率。");
                            if(c.Midi && c.Pool!="" && c.Raw.Count>0)pools[c.Pool]=c;
                            if(!c.Muted || copy.ProjectFile)copy.Items.Add(c);
                            if(copy.Items.Count>50000)throw new InvalidDataException("物件过多，请分段。");
                            c=null;itemDepth=-1;
                        }
                        depth=Math.Max(0,depth-1);
                        continue;
                    }
                    bool block=line[0]=='<';
                    if(block)line=line.Substring(1);
                    string[] v=line.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                    if(v.Length==0)continue;
                    var tag=v[0];
                    if(c==null) {
                        if(block && tag=="REAPER_PROJECT" && depth==0)copy.ProjectFile=true;
                        else if(depth==1 && copy.ProjectFile && tag=="TEMPO")copy.ProjectTempo=Number(v,1);
                        else if(block && tag=="ITEM"){
                            c=new ReaperClip{Lane=lane};itemDepth=depth+1;active=true;
                        }else if(block && tag=="TRACK"){
                            if(haveTrack)lane++;haveTrack=true;trackDepth=depth+1;
                        }else if(depth==trackDepth && tag=="NAME")copy.Names[lane]=Value(line);
                        else if(depth==trackDepth && tag=="MUTESOLO" && Number(v,1)!=0)copy.MutedTracks.Add(lane);
                        else if(tag=="TRACKSKIP" && copy.Items.Count!=0)lane++;
                    }else if(depth==itemDepth) {
                        if(tag=="TAKE" && !block){
                            active=v.Contains("SEL");
                            if(active)c=new ReaperClip{Lane=lane,Position=c.Position,Length=c.Length,Loop=c.Loop,Muted=c.Muted,FadeIn=c.FadeIn,FadeOut=c.FadeOut};
                        }else if(active)switch(tag){
                            case "POSITION":c.Position=Number(v,1);break;
                            case "LENGTH":c.Length=Number(v,1);break;
                            case "MUTE":c.Muted=Number(v,1)!=0;break;
                            case "LOOP":c.Loop=Number(v,1)!=0;break;
                            case "NAME":c.Name=Value(line);break;
                            case "PLAYRATE":
                                c.Speed=Number(v,1);
                                if(v.Length>2)c.PreservePitch=Number(v,2)!=0;
                                if(v.Length>3)c.Pitch=Number(v,3);
                                break;
                            case "VOLPAN":c.Gain=Math.Abs(Number(v,1));break;
                            case "FADEIN":c.FadeIn=Math.Max(0,Number(v,2));break;
                            case "FADEOUT":c.FadeOut=Math.Max(0,Number(v,2));break;
                            case "SOFFS":c.Offset=Number(v,1);break;
                            case "SM":c.Stretch(v);break;
                            case "SOURCE":
                                c.Type=v.Length>1?v[1]:"";
                                sourceDepth=depth+1;
                                c.ComplexSource=c.Type=="SECTION";
                                break;
                        }
                    }else if(depth==itemDepth+1 && active && tag=="MSST_LINK"){
                        c.LinkedMedia=Value(line);
                    }else if(depth==sourceDepth && active) {
                        if(tag=="FILE")c.Path=Value(line);
                        else if(c.Midi)switch(tag){
                            case "HASDATA":
                                if(v.Length>3 && v[3]!="QN")throw new InvalidDataException("请在 REAPER 中将时间制 MIDI 粘合为按拍计时的物件。");
                                if(v.Length>=3)c.PPQ=Number(v,2);
                                break;
                            case "POOLEDEVTS":c.Pool=Value(line);break;
                            case "IGNTEMPO":if(Number(v,1)>0)c.Tempo=Number(v,2);break;
                            case "E":case "e":case "M":case "m":case "X":case "x":c.Message(v);break;
                        }
                    }
                    if(block && ++depth>128)throw new InvalidDataException("REAPER 数据嵌套异常。");
                }
            }
            if(c!=null)throw new InvalidDataException("REAPER 物件数据不完整，请重新复制。");
            if(copy.Items.Count==0)throw new InvalidDataException("没有可用的物件，请检查静音和选择范围。");
            foreach(var item in copy.Items.Where(i=>i.Midi && i.Raw.Count==0)){
                ReaperClip pool;
                if(pools.TryGetValue(item.Pool,out pool)){
                    item.Raw=pool.Raw;item.PPQ=pool.PPQ;item.Period=pool.Period;
                }
            }
            copy.Items.Sort((a,b)=>a.Position.CompareTo(b.Position));
            return copy;
        }

        public Score Rhythm(double bpm) {
            if(Smf!=null)return Smf;
            double first=First;
            var s=new Score{Bpm=bpm,Duration=Span};
            if(!(s.Duration>0 && s.Duration<=7200 && bpm>0))throw new InvalidDataException("请复制两小时内的片段并设置有效 BPM。");
            foreach(var i in Items) {
                double origin=i.Position-first;
                if(!i.Midi) {
                    s.Notes.Add(new Note{Start=origin,End=Math.Min(s.Duration,origin+i.Length),Key=60+i.Lane%12,Track=i.Lane});
                    continue;
                }
                if(i.PPQ<=0 || i.Raw.Count==0)
                    throw new InvalidDataException("未读到内嵌 MIDI 音符。请先在 REAPER 粘合该块，或使用 Num 1 导出。");
                double unit=60/((i.Tempo>0?i.Tempo:bpm)*i.PPQ);
                double period=i.Period*unit, limit=i.Offset+i.Length*i.Speed;
                bool loop=i.Loop && period>1e-8;
                double begin=loop?Math.Floor((i.Offset+1e-9)/period)*period:0;
                double cycles=loop?Math.Ceiling((limit-begin-1e-9)/period):1;
                if(!(cycles>=0 && cycles*i.Raw.Count<=2000000))throw new InvalidDataException("MIDI 循环过多，请缩短片段。");
                for(int j=0;j<cycles;j++) {
                    double baseTime=begin+j*period-i.Offset;
                    foreach(var n in i.Raw) {
                        double start=Math.Max(0,(baseTime+n.Start*unit)/i.Speed);
                        double end=Math.Min(i.Length,(baseTime+(n.End>n.Start?n.End:Math.Max(n.Start+1,i.Period))*unit)/i.Speed);
                        if(end-start<1e-7)continue;
                        s.Notes.Add(new Note{Key=n.Key,Track=i.Lane,Start=origin+start,End=Math.Min(s.Duration,origin+end)});
                        if(s.Notes.Count>1000000)throw new InvalidDataException("音符过多，请分段粘贴。");
                    }
                }
            }
            if(s.Notes.Count==0)throw new InvalidDataException("可见范围内没有起音。");
            s.Notes.Sort((a,b)=>a.Start.CompareTo(b.Start));
            return s;
        }
    }
}
