using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NAudio.Midi;

namespace OtmTimeline {
    internal sealed class Note {
        public double Start, End;
        public int Key, Track;
    }

    // Positions are seconds at the ruler tempo at import. The RIFF extension
    // travels with the media, including after Save As with "copy media".
    internal sealed class Score {
        public readonly List<Note> Notes = new List<Note>();
        public double Bpm, Duration;
        public string PathName;
        public string Title {
            get { return System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(PathName),
                @"_[0-9A-F]{20}_\d+_-?\d+\.otm\.wav$", "") + " · " + Bpm.ToString("0.##") + " BPM"; }
        }
        const int Rate = 8000;
        const int MaxSeconds = 7200;
        public const string Suffix = ".otm.wav";

        public static Score Import(string path, double bpm, int track = -1) {
            var bytes = File.ReadAllBytes(path);
            return Decode(bytes,bpm,track).Save(Path.GetFileNameWithoutExtension(path),track,bytes);
        }
        public static Score Decode(byte[] bytes,double bpm,int track) {
            var midi = new MidiFile(new MemoryStream(bytes), false);
            int ppq = midi.DeltaTicksPerQuarterNote;
            if (ppq <= 0 || ppq >= 32768 || midi.FileFormat > 1 || !(bpm > 0))
                throw new InvalidDataException("请使用按拍计时的标准 MIDI 0 或 1 文件。");
            double tick = 60 / (bpm * ppq);
            var result = new Score { Bpm = bpm };
            for (int t = 0; t < midi.Tracks; ++t) {
                foreach (var evt in midi.Events[t]) {
                    result.Duration = Math.Max(result.Duration, evt.AbsoluteTime * tick);
                    var on = evt as NoteOnEvent;
                    if (on == null || on.Velocity == 0 || (track >= 0 && track != t)) continue;
                    long end = on.OffEvent == null ? on.AbsoluteTime + ppq / 4 : on.OffEvent.AbsoluteTime;
                    result.Notes.Add(new Note { Key = on.NoteNumber, Track = t,
                        Start = on.AbsoluteTime * tick, End = Math.Max(end, on.AbsoluteTime + 1) * tick });
                }
            }
            if (result.Notes.Count == 0) throw new InvalidDataException("没有可用的音符。");
            result.Notes.Sort((a,b) => a.Start.CompareTo(b.Start));
            result.Duration = Math.Max(result.Duration, result.Notes.Max(n => n.End));
            if (result.Duration > MaxSeconds || result.Notes.Count > 1000000)
                throw new InvalidDataException("单个参考块最多支持 2 小时、100 万音符。");
            return result;
        }

        internal Score Save(string name,int track=-1,byte[] bytes=null) {
            if(bytes==null)using(var mem=new MemoryStream())using(var w=new BinaryWriter(mem)) {
                w.Write("OTM REAPER 1");w.Write(Duration);
                foreach(var n in Notes){w.Write(n.Start);w.Write(n.End);w.Write(n.Key);w.Write(n.Track);}
                bytes=mem.ToArray();
            }
            var result=this;
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                             "OtmHelper", "MidiMedia");
            Directory.CreateDirectory(dir);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(bytes),0,10).Replace("-","");
            foreach(char bad in Path.GetInvalidFileNameChars()) name=name.Replace(bad,'_');
            if (name.Length > 50) name = name.Substring(0,50);
            result.PathName = System.IO.Path.Combine(dir, name + "_" + hash + "_" +
                BitConverter.DoubleToInt64Bits(Bpm) + "_" + track + Suffix);
            if (!File.Exists(result.PathName)) {
                string temp = result.PathName + "." + Guid.NewGuid().ToString("N");
                try {
                    result.WriteWave(temp);
                    try { File.Move(temp, result.PathName); }
                    catch (IOException) { if (!File.Exists(result.PathName)) throw; }
                } finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            return result;
        }

        // Native audio peaks provide a zoomable pitch trace. Use the highest
        // held pitch in chords. Keep every attack in the separate timing table.
        void WriteWave(string path) {
            int samples = (int)Math.Ceiling(Duration * Rate);
            int meta = 20 + 24 * Notes.Count;
            using (var writer = new BinaryWriter(File.Create(path))) {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples * 2 + 8 + meta);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(Rate); writer.Write(Rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples * 2);
                int lo = Notes.Min(n => n.Key), hi = Math.Max(lo + 1, Notes.Max(n => n.Key));
                int[] ends = new int[128];
                int next = 0, pitch = -1, gap = 0;
                for (int i = 0; i < samples; i++) {
                    while (next < Notes.Count && Notes[next].Start * Rate <= i) {
                        var n = Notes[next++];
                        ends[n.Key] = Math.Max(ends[n.Key], (int)Math.Ceiling(n.End * Rate));
                        pitch = Math.Max(pitch,n.Key);
                        gap = Math.Min(24,(ends[n.Key]-i)/6);
                    }
                    while (pitch >= 0 && ends[pitch] <= i) pitch--;
                    int value = 0;
                    if (pitch >= 0 && gap <= 0) {
                        int level = -24500 + 49000 * (pitch - lo) / (hi - lo);
                        value = level + (level >= 0 ? 2200 : -2200) + (i % 2 == 0 ? 900 : -900);
                    }
                    if (gap > 0) gap--;
                    writer.Write((short)value);
                }
                writer.Write(Encoding.ASCII.GetBytes("otm1")); writer.Write(meta);
                writer.Write(Bpm); writer.Write(Duration); writer.Write(Notes.Count);
                foreach (var n in Notes) {
                    writer.Write(n.Start); writer.Write(n.End); writer.Write(n.Key); writer.Write(n.Track);
                }
            }
        }

        public static Score Read(string path) {
            using (var r = new BinaryReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) {
                r.BaseStream.Position = 40;
                int bytes = r.ReadInt32();
                if (bytes < 0 || bytes > MaxSeconds * Rate * 2) throw new InvalidDataException();
                r.BaseStream.Position = 44L + bytes;
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "otm1")
                    throw new InvalidDataException("找不到音符数据，请重新导入原 MIDI。");
                int size = r.ReadInt32();
                var score = new Score { PathName = path, Bpm = r.ReadDouble(), Duration = r.ReadDouble() };
                int count = r.ReadInt32();
                if (count < 1 || count > 1000000 || size != 20 + count * 24 || !(score.Duration > 0))
                    throw new InvalidDataException();
                for (int i = 0; i < count; ++i) {
                    var n = new Note { Start = r.ReadDouble(), End = r.ReadDouble(), Key = r.ReadInt32(), Track = r.ReadInt32() };
                    if (!(n.Start >= 0 && n.End >= n.Start && n.End <= score.Duration)) throw new InvalidDataException();
                    score.Notes.Add(n);
                }
                return score;
            }
        }

        public IEnumerable<double> Attacks(double offset, double length, double speed, bool loop, int track) {
            if (!(speed > 0 && length > 0)) yield break;
            double first = loop ? Math.Floor(offset / Duration) * Duration : 0;
            double limit = offset + length * speed;
            if (loop && (limit-first)/Duration > 100000) throw new InvalidOperationException("循环过多，请缩短选区。");
            for (double origin = first; origin < limit; origin += Duration) {
                foreach (var note in Notes) {
                    double time = origin + note.Start;
                    if (time >= limit) break;
                    if (time >= offset && (track < 0 || note.Track == track)) yield return (time-offset)/speed;
                }
                if (!loop) break;
            }
        }
    }
}
