// VocaloidLocalVoice.cs - diphone selection and phrase assembly on top of VocaloidLocalBank + VocaloidLocalDsp.
// Port of render.py (Python reference, run on CV_MIKU diphones: pitch contour followed 261.6/329.6/392 Hz targets
// within 1 Hz and the assembled phrase had no clicks). NOT compiled here, NOT auditioned.
// Known gaps: stationary (STA) samples are indexed but not used yet; vowels are sustained by PSOLA stretching
// of the 60 ms either side of the diphone junction.

using System;
using System.Collections.Generic;

namespace OpenUtau.Core.VocaloidLocal {

    public readonly struct VocaloidLocalSegment {
        public readonly int Id; public readonly double Ms;
        public VocaloidLocalSegment(int id, double ms) { Id = id; Ms = ms; }
    }

    public sealed class VocaloidLocalVoice {
        private const int JoinSamples = (int)(0.008 * VocaloidLocalBank.SampleRate);
        private const int Fs = VocaloidLocalBank.SampleRate;

        public VocaloidLocalBank Bank { get; }
        private readonly Dictionary<VocaloidLocalUnit, VocaloidLocalPrep> preps = new Dictionary<VocaloidLocalUnit, VocaloidLocalPrep>();
        private readonly object gate = new object();

        public VocaloidLocalVoice(VocaloidLocalBank bank) { Bank = bank; }

        public bool IsSustainable(int id) => Bank.Sta.ContainsKey(id);

        private VocaloidLocalPrep? Pick(int l, int r, double hz) {
            if (!Bank.Art.TryGetValue((l, r), out var list)) return null;
            VocaloidLocalUnit? best = null; double bestD = double.MaxValue;
            foreach (var u in list) {
                if (!Bank.Resolve(u)) continue;
                if (u.MedianHz <= 0) {
                    float[]? a = Bank.ReadAudio(u);
                    u.MedianHz = a == null ? 0 : VocaloidLocalDsp.QuickHz(a);
                    if (u.MedianHz <= 0) continue;
                }
                double d = Math.Abs(12 * Math.Log2(Math.Max(hz, 1) / u.MedianHz));
                if (d < bestD) { bestD = d; best = u; }
            }
            if (best == null) return null;
            lock (gate) {
                if (preps.TryGetValue(best, out var cached)) return cached;
                float[]? audio = Bank.ReadAudio(best);
                if (audio == null) return null;
                var prep = VocaloidLocalDsp.Analyze(audio);
                if (preps.Count > 600) preps.Clear();
                preps[best] = prep;
                return prep;
            }
        }

        private VocaloidLocalPrep? PickRight(int left, int id, double hz) => Pick(left, id, hz) ?? Pick(Bank.SilId, id, hz);
        private VocaloidLocalPrep? PickLeft(int id, int right, double hz) => Pick(id, right, hz) ?? Pick(id, Bank.SilId, hz);

        private sealed class Body {
            public VocaloidLocalPrep? R, L; public float[] Rp = Array.Empty<float>(), Lp = Array.Empty<float>();
            public double ActMs, T0Ms; public bool Sus, Silent;
        }

        /// <summary>Renders consecutive phonemes. durations are requested lengths; hzAt(ms from start) gives the target pitch.</summary>
        public float[] Render(IReadOnlyList<VocaloidLocalSegment> segs, Func<double, double> hzAt, System.Threading.CancellationToken token) {
            var bodies = new List<Body>(); double carry = 0, t = 0;
            for (int i = 0; i < segs.Count; i++) {
                token.ThrowIfCancellationRequested();
                var seg = segs[i];
                var b = new Body { T0Ms = t };
                if (seg.Id == Bank.SilId) { b.Silent = true; b.ActMs = seg.Ms + carry; carry = 0; bodies.Add(b); t += b.ActMs; continue; }
                double hz = hzAt(t);
                int left = i > 0 ? segs[i - 1].Id : Bank.SilId;
                int right = i + 1 < segs.Count ? segs[i + 1].Id : Bank.SilId;
                b.R = PickRight(left, seg.Id, hz); b.L = PickLeft(seg.Id, right, hz);
                if (b.R != null) b.Rp = Slice(b.R.X, b.R.Boundary, b.R.X.Length);
                if (b.L != null) b.Lp = Slice(b.L.X, 0, b.L.Boundary);
                double nat = (b.Rp.Length + b.Lp.Length) * 1000.0 / Fs;
                double want = seg.Ms + carry;
                b.Sus = IsSustainable(seg.Id);
                if (b.Sus) { b.ActMs = Math.Max(want, 0.5 * nat); carry = 0; }
                else if (nat > 0) { b.ActMs = Math.Min(Math.Max(want, 0.6 * nat), 1.6 * nat); carry = want - b.ActMs; }
                else { b.ActMs = want; carry = 0; }
                bodies.Add(b); t += b.ActMs;
            }
            float[] res = Array.Empty<float>();
            for (int i = 0; i < bodies.Count; i++) {
                token.ThrowIfCancellationRequested();
                var b = bodies[i];
                int alen = (int)(b.ActMs / 1000 * Fs) + (i < bodies.Count - 1 ? JoinSamples : 0);
                float[] part = b.Silent ? new float[Math.Max(alen, 0)] : BuildBody(b, alen, hzAt);
                res = i == 0 ? part : VocaloidLocalDsp.Join(res, part, JoinSamples);
            }
            return res;
        }

        private static float[] Slice(float[] x, int a, int b) {
            a = Math.Clamp(a, 0, x.Length); b = Math.Clamp(b, a, x.Length);
            var r = new float[b - a]; Array.Copy(x, a, r, 0, b - a); return r;
        }

        private float[] BuildBody(Body b, int alen, Func<double, double> hzAt) {
            int lr = b.Rp.Length, ll = b.Lp.Length, nl = lr + ll;
            if (nl == 0 || alen <= 0) return new float[Math.Max(alen, 0)];
            Func<double, double> tmap;
            if (b.Sus && alen > nl) {
                int k1 = lr - Math.Min(lr, (int)(0.06 * Fs)), k2 = lr + Math.Min(ll, (int)(0.06 * Fs));
                int span = Math.Max(k2 - k1, 1);
                double S = alen - (nl - span); double s = S / span;
                tmap = tt => tt < k1 ? tt : (tt < k1 + S ? k1 + (tt - k1) / s : k2 + (tt - k1 - S));
            } else {
                double sc = (double)alen / nl;
                tmap = tt => tt / sc;
            }
            var marks = new List<int>(); var per = new List<double>(); var voi = new List<bool>(); var xs = new float[nl];
            if (b.R != null) {
                Array.Copy(b.Rp, 0, xs, 0, lr);
                for (int i = 0; i < b.R.Marks.Length; i++) if (b.R.Marks[i] >= b.R.Boundary) {
                    marks.Add(b.R.Marks[i] - b.R.Boundary); per.Add(b.R.Periods[i]); voi.Add(b.R.Voiced[i]);
                }
            }
            if (b.L != null) {
                Array.Copy(b.Lp, 0, xs, lr, ll);
                for (int i = 0; i < b.L.Marks.Length; i++) if (b.L.Marks[i] < b.L.Boundary) {
                    marks.Add(b.L.Marks[i] + lr); per.Add(b.L.Periods[i]); voi.Add(b.L.Voiced[i]);
                }
            }
            if (marks.Count < 2) return new float[alen];
            double t0 = b.T0Ms;
            return VocaloidLocalDsp.Psola(xs, marks.ToArray(), per.ToArray(), voi.ToArray(), alen, tmap,
                s => hzAt(t0 + s * 1000.0 / Fs));
        }
    }
}
