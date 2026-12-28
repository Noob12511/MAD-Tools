using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScriptPortal.Vegas;

namespace OtmTimeline {
    internal static class Timeline {
        public static bool IsReference(TrackEvent item) {
            return item is AudioEvent && item.ActiveTake != null &&
                (item.ActiveTake.MediaPath ?? "").EndsWith(Score.Suffix,StringComparison.OrdinalIgnoreCase);
        }
        public static IEnumerable<TrackEvent> Events(Project project) {
            return project.Tracks.Cast<Track>().SelectMany(t => t.Events.Cast<TrackEvent>());
        }
        public static void Edit(Project project,string title,Action action) {
            using (var undo = new UndoBlock(project,title)) {
                try { action(); }
                catch { undo.Cancel = true; throw; }
            }
        }
        public static AudioEvent Insert(Project project, Score score, Timecode start, int index) {
            var media = Media.CreateInstance(project,score.PathName);
            var track = new AudioTrack(project,index,"MIDI · " + score.Bpm.ToString("0.##") + " BPM");
            project.Tracks.Add(track);
            track.Mute = true;
            var clip = new AudioEvent(project,start,ProjectTimecode.FromMilliseconds(project,score.Duration * 1000),"MIDI");
            track.Events.Add(clip);
            clip.AddTake(media.GetAudioStreamByIndex(0),true,score.Title);
            clip.Loop = false;
            clip.Mute = true;
            clip.Selected = true;
            return clip;
        }

        static long Frame(Project project, Timecode time) {
            return (long)Math.Round(time.ToMilliseconds() * project.Video.FrameRate / 1000,
                                    MidpointRounding.AwayFromZero);
        }

        // At 0% the copy plays in the source event's own time. At 100% it
        // traverses exactly one source event, regardless of the MIDI interval.
        internal static bool FitSample(VideoEvent source, VideoEvent item, Timecode duration, int stretch,double? overrideFactor=null) {
            double factor = 1 + (source.Length.Nanos / (double)duration.Nanos - 1) * (stretch / 100.0);
            if(overrideFactor.HasValue)factor=overrideFactor.Value;
            double requested = source.PlaybackRate * factor;
            if (Math.Abs(requested - item.PlaybackRate) > 1e-9)
                item.AdjustPlaybackRate(requested, true); // VEGAS rescales take offsets to keep the same in-frame.
            item.Length = duration;
            if (Math.Abs(factor - 1) < 1e-9) return true;

            // VEGAS clamps PlaybackRate. Let velocity carry any excess and
            // retime the original curve so that its changes follow the footage.
            double residual = requested / item.PlaybackRate;
            if (Math.Abs(residual - 1) < 1e-6) residual = 1;
            var original = source.Envelopes.FindByType(EnvelopeType.Velocity);
            if (original == null && residual == 1) return true;
            var velocity = item.Envelopes.FindByType(EnvelopeType.Velocity);
            if (velocity == null) {
                velocity = new Envelope(EnvelopeType.Velocity);
                item.Envelopes.Add(velocity);
            }
            velocity.Points.Clear();
            bool exact = true;
            int count = original == null ? 1 : original.Points.Count;
            for (int i = 0; i < count; i++) {
                var point = original == null ? null : original.Points[i];
                double value = (point == null ? 1 : point.Y) * residual;
                double limited = Math.Max(velocity.Min, Math.Min(velocity.Max, value));
                if (Math.Abs(limited - value) > 1e-6) exact = false;
                if (i == 0) {
                    velocity.Points[0].Y = limited;
                    if (point != null) velocity.Points[0].Curve = point.Curve;
                } else {
                    var position = ProjectTimecode.FromNanos(item.Project, (long)Math.Round(point.X.Nanos / factor));
                    velocity.Points.Add(new EnvelopePoint(position, limited, point.Curve));
                }
            }
            return exact;
        }

        public static int Generate(Project project, IList<TrackEvent> references, VideoEvent source,
                                   int flip, int part, int stretch, out int limited) {
            limited = 0;
            if (source == null || !source.IsValid() || source.ActiveTake == null)
                throw new InvalidOperationException("请在时间轴选中一个有素材的视频事件。");
            if (references.Count == 0 || references.Any(r=>!r.IsValid() || !IsReference(r)))
                throw new InvalidOperationException("请重新选中 MIDI 参考块。");
            var track = references[0].Track;
            if (references.Any(r=>r.Track != track))
                throw new InvalidOperationException("每次请选择同一条轨道上的 MIDI 块。");
            var cache = new Dictionary<string,Score>(StringComparer.OrdinalIgnoreCase);
            var frames = new SortedSet<long>();
            int attacks = 0;
            foreach (var clip in references) {
                var take = clip.ActiveTake;
                Score score;
                if (!cache.TryGetValue(take.MediaPath,out score))
                    cache[take.MediaPath] = score = Score.Read(take.MediaPath);
                frames.Add(Frame(project, clip.Start));
                foreach (double pos in score.Attacks(take.Offset.ToMilliseconds()/1000,
                    clip.Length.ToMilliseconds()/1000,clip.PlaybackRate,clip.Loop,part)) {
                    var time = clip.Start + ProjectTimecode.FromMilliseconds(project,pos * 1000);
                    frames.Add(Frame(project,time));
                    attacks++;
                    if (frames.Count > 50000) throw new InvalidOperationException("切点超过 5 万，请分段生成。");
                }
            }
            frames.Add(references.Max(r=>Frame(project,r.End)));
            if (attacks == 0 && part >= 0) throw new InvalidOperationException("选定声部在范围内没有起音。");
            if (frames.Count < 2) throw new InvalidOperationException("选区不足一帧。");
            var output = new VideoTrack(project,track.Index + 1,"OTM · " + source.ActiveTake.Name);
            project.Tracks.Add(output);
            long previous = frames.Min;
            int count = 0;
            foreach (long frame in frames.Skip(1)) {
                var start = ProjectTimecode.FromFrames(project,previous);
                var end = ProjectTimecode.FromFrames(project,frame);
                // Same event-level copy as Otomad Helper. Keep take, offset, OFX,
                // keyframes and Pan/Crop. Apply the extra flip relative to the source.
                var item = (VideoEvent)source.Copy(output,start);
                if (item.Effects.Count != source.Effects.Count)
                    throw new InvalidOperationException("VEGAS 未能复制全部事件特效，已取消生成。");
                item.Locked = false;
                item.Selected = false;
                if (!FitSample(source, item, end - start, stretch)) limited++;
                if (flip != 0 && count % 2 == 1) {
                    foreach (VideoMotionKeyframe key in item.VideoMotion.Keyframes)
                        key.ScaleBy(new VideoMotionVertex(flip == 1 ? -1 : 1,flip == 2 ? -1 : 1));
                }
                previous = frame;
                count++;
            }
            return count;
        }
    }
}
