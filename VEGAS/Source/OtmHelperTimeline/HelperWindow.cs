using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using ScriptPortal.Vegas;

namespace OtmTimeline {
    internal sealed class HelperWindow : Form {
        readonly Vegas host;
        SeasonLink season;
        bool waiting;
        void EndDesk(){waiting=false;if(season!=null)season.Dispose();season=null;}
        void ChooseDeskFile(){
            waiting=false;CaptureSelection();
            if(clips.Count==0){Status("请先选择 MIDI 参考块。");return;}
            using(var pick=new OpenFileDialog{Title="打开文件",Filter="视频或图片|*.mp4;*.mkv;*.mov;*.m4v;*.avi;*.webm;*.wmv;*.mpg;*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff|全部文件|*.*"}){
                if(pick.ShowDialog(this)!=DialogResult.OK)return;
                Run(delegate{
                    EndDesk();
                    if(!DeskArchive.Available){
                        sampleFile=pick.FileName;
                        sample.Text=Path.GetFileName(sampleFile);
                        return;
                    }
                    season=new SeasonLink(host,this,clips,null,Part,effect.SelectedIndex,stretch.Value,pick.FileName);
                    season.Launch();
                });
            }
        }
        public void ConnectDesk(){
            if(!DeskArchive.Available)return;
            waiting=false;CaptureSelection();
            if(clips.Count==0){Status("请先选择 MIDI 参考块。");return;}
            if(source==null){waiting=true;Status("");sample.Text="请选择视频事件";return;}
            Run(delegate{
                EndDesk();
                season=new SeasonLink(host,this,clips,source,Part,effect.SelectedIndex,stretch.Value);
                season.Launch();
            });
        }
        readonly Label reference, sample, status;
        readonly Button openFile;
        string sampleFile;
        readonly ComboBox effect, part;
        readonly TrackBar stretch;
        readonly List<int> trackIds = new List<int>();
        readonly Timer refresh = new Timer { Interval = 220 };
        readonly List<TrackEvent> clips = new List<TrackEvent>();
        readonly Dictionary<string,Score> scores = new Dictionary<string,Score>();
        readonly PictureBox notes;
        VideoEvent source;
        bool dirty = true;
        int Px(int value) { return host.UIScale(value); }

        public HelperWindow(Vegas vegas) {
            host = vegas;
            Text = "快速对轨";
            Font = new Font("Microsoft YaHei UI",9);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Px(422),Px(405));
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            var screen = Screen.FromHandle(host.MainWindow.Handle).WorkingArea;
            Location = new Point(screen.Right - Width - Px(32),Math.Max(screen.Top, Math.Min(screen.Top+Px(90),screen.Bottom-Height)));
            BackColor = Color.FromArgb(34,36,40);
            ForeColor = Color.WhiteSmoke;
            ShowInTaskbar = false;
            AllowDrop = true;
            reference = AddLabel(18,14,256,30);
            ButtonAt("导入 MIDI…",282,13,122,Choose);
            notes = new PictureBox { BackColor = Color.FromArgb(22,24,27) };
            Place(notes,18,58,386,75);
            notes.Paint += DrawNotes;
            AddLabel(18,146,58,28).Text = "声部";
            part = ListAt(72,146,130);
            part.SelectedIndexChanged += delegate { notes.Invalidate(); };
            part.Items.Add("全部音轨"); part.SelectedIndex = 0;
            effect = ListAt(220,146,184);
            effect.Items.AddRange(new[]{"交替左右翻转","交替上下翻转","保留原方向"});
            effect.SelectedIndex = 0;
            sample = AddLabel(18,184,386,30);
            stretch = new TrackBar {
                Minimum = 0, Maximum = 100, Value = 0, LargeChange = 10,
                AutoSize = false, TickStyle = TickStyle.None, BackColor = BackColor
            };
            ButtonAt("保持选中速度",18,222,120,delegate { stretch.Value = 0; });
            ButtonAt("完整选段",284,222,120,delegate { stretch.Value = 100; });
            var amount = AddLabel(138,222,146,36);
            amount.TextAlign = ContentAlignment.MiddleCenter;
            amount.Text = "对轨拉伸  0%";
            stretch.ValueChanged += delegate { amount.Text = "对轨拉伸  " + stretch.Value + "%"; };
            Place(stretch,10,266,402,32);
            var generate = ButtonAt("快速铺满",274,308,130,Generate);
            generate.BackColor = Color.FromArgb(70,202,181);
            generate.ForeColor = Color.FromArgb(14,36,34);
            var desk=ButtonAt("打开四季动效台",18,308,246,ConnectDesk);
            desk.BackColor=Color.FromArgb(200,238,130);desk.ForeColor=Color.FromArgb(22,38,24);
            desk.Enabled=DeskArchive.Available;
            if(!desk.Enabled)desk.BackColor=Color.FromArgb(72,76,82);
            openFile=ButtonAt("打开文件",18,354,386,ChooseDeskFile);
            status = AddLabel(18,395,386,50);
            status.Visible=false;
            status.ForeColor = Color.FromArgb(190,201,214);
            DragEnter += delegate(object sender,DragEventArgs e) {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effect = paths != null && paths.Length == 1 && TimelineDrop.IsMidi(paths[0])
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender,DragEventArgs e) {
                Run(delegate { Import(((string[])e.Data.GetData(DataFormats.FileDrop))[0]); });
            };
            refresh.Tick += delegate {
                if(Visible&&(dirty||waiting)&&!host.Transport.IsPlaying)Run(delegate{
                    CaptureSelection();if(waiting&&source!=null){waiting=false;ConnectDesk();}
                },false);
            };
            host.TrackEventStateChanged += Changed;
            host.TrackEventTimeChanged += Changed;
            host.TrackEventCountChanged += Changed;
            host.ProjectClosed += ResetSelection;
            FormClosed += delegate {
                EndDesk();refresh.Dispose();
                host.TrackEventStateChanged -= Changed;
                host.TrackEventTimeChanged -= Changed;
                host.TrackEventCountChanged -= Changed;
                host.ProjectClosed -= ResetSelection;
            };
            refresh.Start();
        }
        void Changed(object sender,EventArgs args) { dirty = true; }
        void ResetSelection(object sender,EventArgs args) {
            EndDesk();sampleFile=null;clips.Clear(); scores.Clear(); source = null; dirty = true;
            notes.Invalidate();
        }
        void Place(Control item,int x,int y,int w,int h) {
            item.SetBounds(Px(x),Px(y),Px(w),Px(h));
            Controls.Add(item);
        }
        Label AddLabel(int x,int y,int w,int h) {
            var item = new Label { TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
            Place(item,x,y,w,h);
            return item;
        }
        ComboBox ListAt(int x,int y,int w) {
            var item = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            Place(item,x,y,w,28);
            return item;
        }
        Button ButtonAt(string text,int x,int y,int w,Action action) {
            var button = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(61,65,72) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { Run(action); };
            Place(button,x,y,w,36);
            return button;
        }
        void Run(Action fn,bool clear=true) {
            try { if(clear)Status("");fn(); } catch (Exception e) { Status(e.Message); }
        }
        public void Status(string text) {
            if(IsDisposed)return;
            bool show=!String.IsNullOrWhiteSpace(text);
            status.Text=text;

            status.Visible=show;
            ClientSize=new Size(Px(422),Px(405+(show?50:0)));
        }

        public void CaptureSelection() {
            dirty = false;
            var selected = Timeline.Events(host.Project).Where(e=>e.Selected).ToList();
            var refs = selected.Where(Timeline.IsReference).ToList();
            if (refs.Count == 0) refs = clips.Where(e=>e.IsValid() && Timeline.IsReference(e)).ToList();
            if (refs.Count == 0) {
                var all = Timeline.Events(host.Project).Where(Timeline.IsReference).Take(2).ToArray();
                if (all.Length == 1) refs.Add(all[0]);
            }
            var paths = refs.Select(r=>r.ActiveTake.MediaPath).Distinct().ToList();
            if (!paths.SequenceEqual(scores.Keys)) {
                scores.Clear();
                foreach (var path in paths) scores.Add(path,Score.Read(path));
                trackIds.Clear();
                part.Items.Clear();
                part.Items.Add("全部音轨");
                foreach (var id in scores.Values.SelectMany(s=>s.Notes).Select(n=>n.Track).Distinct().OrderBy(i=>i)) {
                    trackIds.Add(id);
                    part.Items.Add("MIDI 轨 " + (id+1));
                }
                part.SelectedIndex = 0;
            }
            clips.Clear();
            clips.AddRange(refs);
            var videos = selected.OfType<VideoEvent>().ToList();
            source = videos.Count == 1 ? videos[0] : null;
            reference.Text = clips.Count == 0 ? "请选中 MIDI 参考块" : clips.Count == 1 ?
                clips[0].ActiveTake.Name : clips.Count+" 个 MIDI 参考块";
            if(sampleFile!=null){sample.Text=Path.GetFileName(sampleFile);notes.Invalidate();return;}
            sample.Text = source == null || source.ActiveTake == null ? (waiting?"请选择视频事件":"未选择视频") :
                string.Format("采样  ·  {0:0.###}×  ·  {1:0.###} 秒  ·  {2} 个事件特效  ·  {3}",
                    source.PlaybackRate, source.Length.ToMilliseconds()/1000, source.Effects.Count, source.ActiveTake.Name);
            notes.Invalidate();
        }
        int Part { get { return part.SelectedIndex <= 0 ? -1 : trackIds[part.SelectedIndex-1]; } }
        void DrawNotes(object sender,PaintEventArgs args) {
            if (clips.Count == 0) return;
            try {
                double start = clips.Min(c=>c.Start.ToMilliseconds());
                double span = clips.Max(c=>c.End.ToMilliseconds()) - start;
                if (span <= 0) return;
                int filter = Part;
                var visible = new List<Note>();
                foreach (var clip in clips) {
                    var take = clip.ActiveTake;
                    double offset = take.Offset.ToMilliseconds()/1000, speed = clip.PlaybackRate;
                    double length = clip.Length.ToMilliseconds()/1000;
                    double x = (clip.Start.ToMilliseconds()-start)/1000;
                    var score = scores[take.MediaPath];
                    double origin = clip.Loop ? Math.Floor(offset/score.Duration)*score.Duration : 0;
                    for (int repeat=0; repeat<2048 && origin<offset+length*speed; repeat++,origin+=score.Duration) {
                        foreach (var n in score.Notes) {
                            if (filter >= 0 && n.Track != filter) continue;
                            double a = Math.Max(0,(origin+n.Start-offset)/speed);
                            double b = Math.Min(length,(origin+n.End-offset)/speed);
                            if (b > a) visible.Add(new Note { Start=x+a,End=x+b,Key=n.Key });
                        }
                        if (!clip.Loop || visible.Count > 50000) break;
                    }
                }
                if (visible.Count == 0) return;
                int min = visible.Min(n=>n.Key), max = visible.Max(n=>n.Key);
                double scale = (notes.Width-Px(12))*1000/span;
                int height = Math.Max(1,Math.Min(Px(5),(notes.Height-Px(10))/(max-min+1)));
                using (var brush = new SolidBrush(Color.FromArgb(95,224,195))) {
                    foreach (var n in visible) {
                        int y = Px(5)+(max-n.Key)*(notes.Height-Px(10)-height)/Math.Max(1,max-min);
                        args.Graphics.FillRectangle(brush,Px(6)+(int)(n.Start*scale),y,
                            Math.Max(1,(int)((n.End-n.Start)*scale)-1),height);
                    }
                }
            } catch (Exception) { dirty = true; }
        }
        void Choose() {
            using (var dialog = new OpenFileDialog { Filter = "MIDI|*.mid;*.midi" }) {
                if (dialog.ShowDialog(this) == DialogResult.OK) Import(dialog.FileName);
            }
        }
        void Import(string file) {
            var p = host.Project;
            var score = Score.Import(file,p.Ruler.BeatsPerMinute);
            Timeline.Edit(p,"OTM · 导入 MIDI",delegate {
                foreach (var e in Timeline.Events(p).Where(e=>e.Selected && Timeline.IsReference(e))) e.Selected = false;
                var track = p.Tracks.Cast<Track>().FirstOrDefault(t=>t.Selected);
                Timeline.Insert(p,score,host.Transport.CursorPosition,track == null ? 0 : track.Index);
            });
            host.UpdateUI();
            CaptureSelection();
        }
        void Generate() {
            waiting=false;
            CaptureSelection();
            int limited = 0;
            var p = host.Project;
            Timeline.Edit(p,"OTM · 连续视频",delegate {
                var template=source;
                VideoTrack temp=null;
                if(sampleFile!=null){
                    var stream=Media.CreateInstance(p,sampleFile).GetVideoStreamByIndex(0);
                    if(stream==null)throw new Exception("文件中没有视频。");
                    temp=new VideoTrack(p,p.Tracks.Count,"取样");p.Tracks.Add(temp);
                    template=new VideoEvent(p,ProjectTimecode.FromFrames(p,0),stream.Length.Nanos>0?stream.Length:ProjectTimecode.FromFrames(p,1),"取样");
                    temp.Events.Add(template);template.AddTake(stream,true,Path.GetFileName(sampleFile));
                }
                Timeline.Generate(p,clips,template,effect.SelectedIndex == 2 ? 0 : effect.SelectedIndex+1,
                                          Part,stretch.Value,out limited);
                if(temp!=null)p.Tracks.Remove(temp);
            });
            host.UpdateUI();
            sampleFile=null;dirty=true;
            if(limited>0)Status(limited+" 个事件达到 VEGAS 速度上限。");
        }
    }
}
