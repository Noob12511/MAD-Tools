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
        readonly Label reference, sample, status;
        readonly ComboBox effect, part, mode;
        readonly CheckBox absolute, fill, rate, audio;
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
            Text = "Otomad Helper   /   MIDI 与 REAPER 对轨";
            Font = new Font("Microsoft YaHei UI",9);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Px(422),Px(616));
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
            var generate = ButtonAt("生成连续视频块",18,308,386,Generate);
            generate.BackColor = Color.FromArgb(70,202,181);
            generate.ForeColor = Color.FromArgb(14,36,34);
            var title = AddLabel(18,357,386,24);
            title.Text = "REAPER 剪贴板     ·     Ctrl + Alt + Shift + V";
            title.ForeColor = Color.FromArgb(95,224,195);
            mode = ListAt(18,389,234);
            mode.Items.AddRange(new[]{"自动 · 有视频选区就对轨","仅粘贴参考轨","原工程 · 音视频分轨"});
            absolute = CheckAt(261,388,143,"原工程位置",false);
            fill = CheckAt(18,425,126,"连续铺满",false);
            rate = CheckAt(150,425,121,"继承速度",true);
            audio = CheckAt(286,425,118,"含音频",true);
            var hint=AddLabel(18,425,386,28);
            hint.ForeColor=Color.FromArgb(190,201,214);
            mode.SelectedIndexChanged += delegate {
                bool original = mode.SelectedIndex==2;
                fill.Visible=rate.Visible=audio.Visible=original;
                hint.Visible=!original;
                hint.Text=mode.SelectedIndex==0?"选一个视频套用节奏，未选视频时仅插入参考轨。":"先粘贴并对齐参考块，再选视频生成。";
                Status(original?"可复制混合物件或一个 RPP 文件。铺满只改画面，取消含音频可只贴画面。":
                    "复制 MIDI 或音频物件。默认将第一块左端放在 VEGAS 光标。");
            };
            var paste=ButtonAt("粘贴 REAPER 物件",18,461,386,Paste);
            paste.BackColor=Color.FromArgb(59,100,136);
            status = AddLabel(18,501,386,57);
            mode.SelectedIndex=0;
            RestoreOptions();
            status.ForeColor = Color.FromArgb(190,201,214);
            ButtonAt("原版 Otomad Helper · 选文件与采样位置",18,565,386,Original);
            DragEnter += delegate(object sender,DragEventArgs e) {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effect = paths != null && paths.Length == 1 && TimelineDrop.IsMidi(paths[0])
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender,DragEventArgs e) {
                Run(delegate { Import(((string[])e.Data.GetData(DataFormats.FileDrop))[0]); });
            };
            refresh.Tick += delegate {
                if (Visible && dirty && !host.Transport.IsPlaying) Run(CaptureSelection);
            };
            host.TrackEventStateChanged += Changed;
            host.TrackEventTimeChanged += Changed;
            host.TrackEventCountChanged += Changed;
            host.ProjectClosed += ResetSelection;
            FormClosed += delegate {
                refresh.Dispose();
                host.TrackEventStateChanged -= Changed;
                host.TrackEventTimeChanged -= Changed;
                host.TrackEventCountChanged -= Changed;
                host.ProjectClosed -= ResetSelection;
            };
            refresh.Start();
            if(mode.SelectedIndex==0)Status("将 MIDI 拖到时间轴空白处，或拖到这里插入光标位置。");
        }
        void Changed(object sender,EventArgs args) { dirty = true; }
        void ResetSelection(object sender,EventArgs args) {
            clips.Clear(); scores.Clear(); source = null; dirty = true;
            notes.Invalidate();
        }
        void Place(Control item,int x,int y,int w,int h) {
            item.SetBounds(Px(x),Px(y),Px(w),Px(h));
            Controls.Add(item);
        }
        CheckBox CheckAt(int x,int y,int w,string text,bool value) {
            var item=new CheckBox { Text=text, Checked=value, ForeColor=ForeColor };
            Place(item,x,y,w,28);
            return item;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys) {
            if(keys==(Keys.Control|Keys.Shift|Keys.Alt|Keys.V)){PasteClipboard();return true;}
            return base.ProcessCmdKey(ref msg,keys);
        }
        public void PasteClipboard(){Run(Paste);}
        static readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OtmHelper","ReaperPaste.txt");
        void RestoreOptions(){
            try {
                int mask;
                if(!File.Exists(settings)||!int.TryParse(File.ReadAllText(settings),out mask)||mask<0||mask>63||(mask&3)>2)return;
                absolute.Checked=(mask&4)!=0;fill.Checked=(mask&8)!=0;
                rate.Checked=(mask&16)!=0;audio.Checked=(mask&32)!=0;
                mode.SelectedIndex=mask&3;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void RememberOptions(){
            try {
                int mask=mode.SelectedIndex|(absolute.Checked?4:0)|(fill.Checked?8:0)|(rate.Checked?16:0)|(audio.Checked?32:0);
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllText(settings,mask.ToString());
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Paste(){
            PasteFrom(Clipboard.GetDataObject());
        }
        internal void PasteFrom(IDataObject data){
            if(host.Transport.IsPlaying)throw new InvalidOperationException("请暂停播放后粘贴。");
            var project=host.Project;
            var cursor=host.Transport.CursorPosition;
            var copy=ReaperCopy.Read(data,project.Ruler.BeatsPerMinute);
            if(copy.ProjectFile)mode.SelectedIndex=2;
            var selected=Timeline.Events(project).OfType<VideoEvent>().Where(v=>v.Selected).Take(2).ToList();
            if(mode.SelectedIndex==0 && selected.Count>1)
                throw new InvalidOperationException("自动对轨请只选一个视频模板，或切换为「仅粘贴参考轨」。");
            var options=new ReaperPaste{
                Absolute=absolute.Checked, Original=mode.SelectedIndex==2, ReferenceOnly=mode.SelectedIndex==1,
                Fill=fill.Checked, Rate=rate.Checked, Audio=audio.Checked, Stretch=stretch.Value,
                Flip=effect.SelectedIndex==2?0:effect.SelectedIndex+1
            };
            var message=options.Apply(project,copy,cursor,selected.FirstOrDefault());
            RememberOptions();
            host.UpdateUI();
            CaptureSelection();
            Status(message);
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
        void Run(Action fn) {
            try { fn(); } catch (Exception e) { Status(e.Message); }
        }
        public void Status(string text) { status.Text = text; }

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
                if (refs.Count > 0) Status("保留当前 MIDI 选区。请在时间轴点选一个视频事件，再生成。");
            }
            clips.Clear();
            clips.AddRange(refs);
            var videos = selected.OfType<VideoEvent>().ToList();
            source = videos.Count == 1 ? videos[0] : null;
            reference.Text = clips.Count == 0 ? "请选中 MIDI 参考块" : clips.Count == 1 ?
                clips[0].ActiveTake.Name : clips.Count+" 个 MIDI 参考块";
            sample.Text = source == null || source.ActiveTake == null ? "采样  ·  在时间轴上点选一个视频事件" :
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
            CaptureSelection();
            int count = 0, limited = 0;
            var p = host.Project;
            Timeline.Edit(p,"OTM · 连续视频",delegate {
                count = Timeline.Generate(p,clips,source,effect.SelectedIndex == 2 ? 0 : effect.SelectedIndex+1,
                                          Part,stretch.Value,out limited);
            });
            host.UpdateUI();
            Status("已生成 "+count+" 个连续视频事件。" + (limited > 0
                ? "其中 "+limited+" 个达到 VEGAS 速度上限，画面范围有偏差。"
                : "对轨拉伸 "+stretch.Value+"%。Ctrl+Z 可整体撤销。"));
        }
        void Original() {
            Hide();
            try {
                var file=Path.Combine(host.InstallationDirectory,"Script Menu","Otomad Helper.cs");
                if(!File.Exists(file))file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Vegas Script Menu","Otomad Helper.cs");
                if(!File.Exists(file))throw new FileNotFoundException("此按钮需要另装原版 Otomad Helper.cs。可继续使用时间轴模板。");
                host.RunScriptFile(file);
            } catch(Exception ex){MessageBox.Show(host.MainWindow,ex.Message,"Otomad Helper");}
            finally { Show(host.MainWindow); }
        }
    }
}
