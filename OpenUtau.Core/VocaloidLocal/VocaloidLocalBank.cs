// VocaloidLocalBank.cs - reads a VOCALOID2-4 style bank (.ddi index + .ddb data) in-process, no Windows needed.
// Layout (reverse engineered from CV_MIKU; every field below was checked against that one bank):
//   .ddi  "PHG25" phoneme table, then ART/ARTu/ARTp (diphones: left id in ART, right id in ARTu, pitch variants = ARTp)
//         and STAu/STAp (stationary vowels, 6 pitches). Each *p entry has "EpR" + [0xFFFFFFFF] + u32 count + count*u64 FRM2 offsets.
//   .ddb  chunks: FRM2 (spectral frames, size field = chunk length) ... then "SND " chunk (size field = chunk length incl. 8-byte
//         header, PCM int16 LE mono 44.1 kHz starts at chunk+18). The SND of an entry is the chunk right after its last FRM2.
// Not decoded: FRM2 contents and the exact diphone boundary (estimated in VocaloidLocalDsp.Boundary).
// STATUS: C# port of a Python reference that was run on the first 30 MB of CV_MIKU.ddb. Not compiled here.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace OpenUtau.Core.VocaloidLocal {

    public sealed class VocaloidLocalUnit {
        public int Left, Right;          // Left = -1 for stationary units
        public long LastFrame;           // offset of the last FRM2 chunk in the .ddb
        public long SndOffset = -2;      // -2 unresolved, -1 not available
        public long SndLength;
        public double MedianHz;          // filled lazily by the renderer
    }

    public sealed class VocaloidLocalBank : IDisposable {
        public const int SampleRate = 44100;
        public string DdiPath { get; }
        public string DdbPath { get; }
        public Dictionary<int, string> Names { get; } = new Dictionary<int, string>();
        public Dictionary<string, int> Ids { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<(int, int), List<VocaloidLocalUnit>> Art { get; } = new Dictionary<(int, int), List<VocaloidLocalUnit>>();
        public Dictionary<int, List<VocaloidLocalUnit>> Sta { get; } = new Dictionary<int, List<VocaloidLocalUnit>>();
        public int SilId { get; private set; } = -1;

        private readonly SafeFileHandle ddb;
        private readonly long ddbLength;
        private readonly object resolveLock = new object();

        private VocaloidLocalBank(string ddi, string ddbPath) {
            DdiPath = ddi; DdbPath = ddbPath;
            ddb = File.OpenHandle(ddbPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
            ddbLength = RandomAccess.GetLength(ddb);
        }

        public static VocaloidLocalBank Open(string ddiPath, string ddbPath) {
            var bank = new VocaloidLocalBank(ddiPath, ddbPath);
            try { bank.ParseDdi(File.ReadAllBytes(ddiPath)); } catch { bank.Dispose(); throw; }
            return bank;
        }

        public void Dispose() { ddb.Dispose(); }

        // ---- DDI ---------------------------------------------------------------------------------------------

        private static uint U32(byte[] d, int p) => BitConverter.ToUInt32(d, p);

        private void ParseDdi(byte[] d) {
            int phg = IndexOf(d, Encoding.ASCII.GetBytes("PHG25"), 0, d.Length);
            if (phg < 0) throw new InvalidDataException("Not a Vocaloid .ddi: no phoneme table (PHG25)");
            int p = phg + 5 + 3;
            uint groups = U32(d, p); p += 4;
            for (uint g = 0; g < groups; g++) {
                uint nameLen = U32(d, p); p += 4 + (int)nameLen;
                uint count = U32(d, p); p += 4;
                for (uint i = 0; i < count; i++) {
                    int id = (int)U32(d, p); int len = (int)U32(d, p + 4); p += 8;
                    string name = Encoding.Latin1.GetString(d, p, len); p += len;
                    Names[id] = name; Ids[name] = id;
                }
                p += 4; // u32 0 between groups
            }
            if (Ids.TryGetValue("Sil", out int sil)) SilId = sil;

            var tags = new List<(int Pos, int Kind)>(); // 0 ART, 1 ARTu, 2 ARTp, 3 STAu, 4 STAp
            for (int i = 0; i + 4 <= d.Length; i++) {
                if (d[i] == 'A' && d[i + 1] == 'R' && d[i + 2] == 'T') {
                    if (d[i + 3] == 'u') tags.Add((i, 1));
                    else if (d[i + 3] == 'p') tags.Add((i, 2));
                    else if (d[i + 3] == ' ' && i + 8 <= d.Length && d[i + 4] == 0 && d[i + 5] == 0 && d[i + 6] == 0 && d[i + 7] == 0) tags.Add((i, 0));
                } else if (d[i] == 'S' && d[i + 1] == 'T' && d[i + 2] == 'A') {
                    if (d[i + 3] == 'u') tags.Add((i, 3));
                    else if (d[i + 3] == 'p') tags.Add((i, 4));
                }
            }
            int left = -1; (bool Art, int Left, int Right)? cur = null;
            for (int k = 0; k < tags.Count; k++) {
                int pos = tags[k].Pos; int next = k + 1 < tags.Count ? tags[k + 1].Pos : d.Length;
                switch (tags[k].Kind) {
                    case 0: left = (int)U32(d, pos + 16); cur = null; break;
                    case 1: cur = (true, left, (int)U32(d, pos + 4 + 12)); break;
                    case 3: cur = (false, -1, (int)U32(d, pos + 4 + 12)); break;
                    default:
                        if (cur == null) break;
                        var unit = ParseEntry(d, pos, next);
                        if (unit == null) break;
                        unit.Left = cur.Value.Left; unit.Right = cur.Value.Right;
                        if (cur.Value.Art) {
                            var key = (unit.Left, unit.Right);
                            if (!Art.TryGetValue(key, out var list)) Art[key] = list = new List<VocaloidLocalUnit>();
                            list.Add(unit);
                        } else {
                            if (!Sta.TryGetValue(unit.Right, out var list)) Sta[unit.Right] = list = new List<VocaloidLocalUnit>();
                            list.Add(unit);
                        }
                        break;
                }
            }
            if (Art.Count == 0) throw new InvalidDataException("The .ddi has no diphone entries");
        }

        private static VocaloidLocalUnit? ParseEntry(byte[] d, int pos, int next) {
            int end = Math.Min(next, pos + 400);
            int j = IndexOf(d, new byte[] { (byte)'E', (byte)'p', (byte)'R' }, pos, end);
            if (j < 0) return null;
            int q = j + 3;
            if (q + 8 > d.Length) return null;
            if (U32(d, q) == 0xFFFFFFFFu) q += 4;
            uint n = U32(d, q); q += 4;
            if (n == 0 || n > 4000 || q + 8L * n > d.Length) return null;
            long last = BitConverter.ToInt64(d, q + 8 * (int)(n - 1));
            return new VocaloidLocalUnit { LastFrame = last };
        }

        private static int IndexOf(byte[] d, byte[] pat, int from, int to) {
            for (int i = from; i + pat.Length <= to; i++) {
                int k = 0;
                while (k < pat.Length && d[i + k] == pat[k]) k++;
                if (k == pat.Length) return i;
            }
            return -1;
        }

        // ---- DDB ---------------------------------------------------------------------------------------------

        /// <summary>Finds the SND chunk of a unit. False when the unit lies outside the (possibly truncated) .ddb.</summary>
        public bool Resolve(VocaloidLocalUnit u) {
            lock (resolveLock) {
                if (u.SndOffset != -2) return u.SndOffset >= 0;
                u.SndOffset = -1;
                Span<byte> h = stackalloc byte[8];
                if (u.LastFrame < 0 || u.LastFrame + 8 > ddbLength) return false;
                RandomAccess.Read(ddb, h, u.LastFrame);
                if (h[0] != 'F' || h[1] != 'R' || h[2] != 'M' || h[3] != '2') return false;
                long snd = u.LastFrame + BitConverter.ToUInt32(h.Slice(4));
                if (snd + 18 > ddbLength) return false;
                RandomAccess.Read(ddb, h, snd);
                if (h[0] != 'S' || h[1] != 'N' || h[2] != 'D') return false;
                long len = BitConverter.ToUInt32(h.Slice(4));
                if (len <= 18 || snd + len > ddbLength) return false;
                u.SndOffset = snd; u.SndLength = len;
                return true;
            }
        }

        public float[]? ReadAudio(VocaloidLocalUnit u) {
            if (!Resolve(u)) return null;
            int bytes = (int)(u.SndLength - 18) & ~1;
            var raw = new byte[bytes];
            int done = 0;
            while (done < bytes) {
                int n = RandomAccess.Read(ddb, raw.AsSpan(done), u.SndOffset + 18 + done);
                if (n <= 0) return null;
                done += n;
            }
            var pcm = new float[bytes / 2];
            for (int i = 0; i < pcm.Length; i++) pcm[i] = BitConverter.ToInt16(raw, i * 2) / 32768f;
            return pcm;
        }
    }
}
