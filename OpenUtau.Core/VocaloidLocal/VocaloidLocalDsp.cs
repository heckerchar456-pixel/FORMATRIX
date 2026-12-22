// VocaloidLocalDsp.cs - pitch analysis and TD-PSOLA used by the local VOCALOID renderer.
// Port of the Python reference that was run on real CV_MIKU diphones: pitch retargeting hit the requested
// frequency (261.63 Hz requested -> 261.62 Hz measured). Not compiled here; not auditioned by a human.

using System;
using System.Collections.Generic;

namespace OpenUtau.Core.VocaloidLocal {

    public sealed class VocaloidLocalPrep {
        public float[] X = Array.Empty<float>();
        public double[] F0 = Array.Empty<double>();  // Hz per hop, 0 = unvoiced
        public int[] Marks = Array.Empty<int>();
        public double[] Periods = Array.Empty<double>();
        public bool[] Voiced = Array.Empty<bool>();
        public int Boundary;                        // sample index of the L->R transition (snapped to a mark)
        public double UnitHz;
    }

    public static class VocaloidLocalDsp {
        public const int Fs = VocaloidLocalBank.SampleRate;
        public const int Hop = 220;

        public static VocaloidLocalPrep Analyze(float[] x) {
            var pr = new VocaloidLocalPrep { X = x };
            pr.F0 = F0Track(x, 0, x.Length);
            PitchMarks(x, pr.F0, out pr.Marks, out pr.Periods, out pr.Voiced);
            int b = Boundary(x);
            if (pr.Marks.Length > 0) {
                int best = 0; int bd = int.MaxValue;
                for (int i = 0; i < pr.Marks.Length; i++) { int d = Math.Abs(pr.Marks[i] - b); if (d < bd) { bd = d; best = i; } }
                b = pr.Marks[best];
            }
            pr.Boundary = b;
            pr.UnitHz = MedianVoiced(F0Track(x, 0, Math.Min(x.Length, 8820)));
            return pr;
        }

        public static double MedianVoiced(double[] f0) {
            var v = new List<double>();
            foreach (double f in f0) if (f > 0) v.Add(f);
            if (v.Count == 0) return 200.0;
            v.Sort();
            return v[v.Count / 2];
        }

        /// <summary>Median f0 of the first 0.2 s, used to choose the pitch variant without a full analysis.</summary>
        public static double QuickHz(float[] x) => MedianVoiced(F0Track(x, 0, Math.Min(x.Length, 8820)));

        // ---- f0: normalized autocorrelation -----------------------------------------------------------------

        public static double[] F0Track(float[] x, int start, int end) {
            const int win = 882; const double fmin = 70.0, fmax = 800.0;
            int lo = (int)(Fs / fmax), hi = (int)(Fs / fmin);
            int n = end - start; int nf = n / Hop + 1;
            var f0 = new double[nf];
            var rs = new double[hi - lo + 1];
            for (int i = 0; i < nf; i++) {
                int c = start + i * Hop;
                int a = Math.Max(start, c - win / 2), b = Math.Min(end, c + win / 2);
                int len = b - a;
                if (len < hi + lo) continue;
                int m = len - hi;
                double e0 = 0; for (int k = 0; k < m; k++) e0 += x[a + k] * x[a + k];
                double all = e0; for (int k = m; k < len; k++) all += x[a + k] * x[a + k];
                if (all < 1e-5 * len) continue;
                double mx = -1;
                for (int L = lo; L <= hi; L++) {
                    double dot = 0, e1 = 0;
                    for (int k = 0; k < m; k++) { float u = x[a + L + k]; dot += x[a + k] * u; e1 += u * u; }
                    double r = dot / (Math.Sqrt(e0 * e1) + 1e-12);
                    rs[L - lo] = r; if (r > mx) mx = r;
                }
                if (mx < 0.55) continue;
                int pick = -1;
                for (int j = 1; j < rs.Length - 1; j++)
                    if (rs[j] >= rs[j - 1] && rs[j] >= rs[j + 1] && rs[j] >= 0.9 * mx) { pick = j; break; }
                if (pick < 0) { pick = 0; for (int j = 1; j < rs.Length; j++) if (rs[j] > rs[pick]) pick = j; }
                double off = 0;
                if (pick > 0 && pick < rs.Length - 1) {
                    double dd = rs[pick - 1] - 2 * rs[pick] + rs[pick + 1];
                    if (dd != 0) off = 0.5 * (rs[pick - 1] - rs[pick + 1]) / dd;
                }
                f0[i] = Fs / (lo + pick + off);
            }
            return f0;
        }

        public static double F0At(double[] f0, double sample) {
            double i = sample / Hop; int i0 = (int)Math.Floor(i);
            if (i0 < 0 || i0 >= f0.Length - 1) return 0;
            double a = f0[i0], b = f0[i0 + 1], t = i - i0;
            if (a <= 0 || b <= 0) return a > 0 && t < 0.5 ? a : (b > 0 && t >= 0.5 ? b : 0);
            return a + (b - a) * t;
        }

        // ---- pitch marks -------------------------------------------------------------------------------------

        public static void PitchMarks(float[] x, double[] f0, out int[] marks, out double[] periods, out bool[] voiced) {
            var m = new List<int>(); var p = new List<double>(); var v = new List<bool>();
            double pos = 0; int n = x.Length;
            while (pos < n) {
                double f = F0At(f0, pos);
                int mark; double per; bool vo;
                if (f > 0) {
                    per = Fs / f; vo = true;
                    int a = (int)Math.Max(0, pos - 0.3 * per), b = (int)Math.Min(n, pos + 0.3 * per + 1);
                    mark = (int)pos;
                    if (b > a) {
                        int imax = a, imin = a;
                        for (int k = a; k < b; k++) { if (x[k] > x[imax]) imax = k; if (x[k] < x[imin]) imin = k; }
                        mark = Math.Abs(x[imax]) >= Math.Abs(x[imin]) ? imax : imin;
                    }
                    pos = mark + per;
                } else { per = 441.0; vo = false; mark = (int)pos; pos += per; }
                if (m.Count > 0 && mark <= m[m.Count - 1]) continue;
                m.Add(mark); p.Add(per); v.Add(vo);
            }
            marks = m.ToArray(); periods = p.ToArray(); voiced = v.ToArray();
        }

        // ---- diphone boundary: best 2-segment split of (log energy, zero crossings, brightness) -------------

        public static int Boundary(float[] x) {
            const int win = 441;
            int nf = x.Length / Hop + 1;
            if (nf < 6) return x.Length / 2;
            var F = new double[nf, 3];
            for (int i = 0; i < nf; i++) {
                int c = i * Hop; int a = Math.Max(0, c - win / 2), b = Math.Min(x.Length, c + win / 2);
                if (b - a < 8) continue;
                double e = 0, h = 1e-12; int zc = 0;
                for (int k = a; k < b; k++) e += x[k] * x[k];
                e = e / (b - a) + 1e-10;
                for (int k = a + 1; k < b; k++) {
                    if ((x[k] >= 0) != (x[k - 1] >= 0)) zc++;
                    double d = x[k] - x[k - 1]; h += d * d;
                }
                h /= (b - a - 1);
                F[i, 0] = Math.Log10(e);
                F[i, 1] = 4.0 * zc / (b - a - 1);
                F[i, 2] = 0.5 * Math.Log10(h / e);
            }
            var cs = new double[nf, 3]; var cs2 = new double[nf, 3];
            for (int d = 0; d < 3; d++) {
                double s = 0, s2 = 0;
                for (int i = 0; i < nf; i++) { s += F[i, d]; s2 += F[i, d] * F[i, d]; cs[i, d] = s; cs2[i, d] = s2; }
            }
            int kLo = Math.Max(2, (int)(0.2 * nf)), kHi = Math.Min(nf - 2, (int)(0.8 * nf) + 1);
            double best = double.MaxValue; int bestK = nf / 2;
            for (int k = kLo; k < kHi; k++) {
                double sse = 0;
                for (int d = 0; d < 3; d++) {
                    double l = cs[k - 1, d], l2 = cs2[k - 1, d];
                    double r = cs[nf - 1, d] - l, r2 = cs2[nf - 1, d] - l2;
                    sse += (l2 - l * l / k) + (r2 - r * r / (nf - k));
                }
                if (sse < best) { best = sse; bestK = k; }
            }
            return bestK * Hop;
        }

        // ---- TD-PSOLA ----------------------------------------------------------------------------------------

        /// <summary>Overlap-add synthesis. tmap: output sample -> input sample. targetHz: output sample -> Hz (0 keeps the analysis period).</summary>
        public static float[] Psola(float[] x, int[] marks, double[] periods, bool[] voiced, int outLen,
                Func<double, double> tmap, Func<double, double> targetHz) {
            var outp = new double[outLen]; var w = new double[outLen];
            if (marks.Length == 0 || outLen <= 0) return new float[Math.Max(outLen, 0)];
            double t = 0; long guard = 0;
            while (t < outLen && guard++ < 50_000_000) {
                double a = tmap(t);
                int j = NearestMark(marks, a);
                double pa = periods[j];
                double fo = targetHz(t);
                double po = fo > 0 && voiced[j] ? Fs / fo : pa;
                int L = Math.Max(2, (int)Math.Round(pa));
                int c = marks[j]; int s0 = c - L;
                int o0 = (int)Math.Round(t) - L;
                for (int k = 0; k <= 2 * L; k++) {
                    int src = s0 + k, dst = o0 + k;
                    if (src < 0 || src >= x.Length || dst < 0 || dst >= outLen) continue;
                    double win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * k / (2 * L));
                    outp[dst] += x[src] * win; w[dst] += win;
                }
                t += Math.Max(po, 20);
            }
            var res = new float[outLen];
            for (int i = 0; i < outLen; i++) res[i] = (float)(outp[i] / (w[i] < 1e-3 ? 1.0 : w[i]));
            return res;
        }

        private static int NearestMark(int[] marks, double a) {
            int lo = 0, hi = marks.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (marks[mid] < a) lo = mid + 1; else hi = mid; }
            if (lo > 0 && Math.Abs(marks[lo - 1] - a) <= Math.Abs(marks[lo] - a)) lo--;
            return lo;
        }

        /// <summary>Appends b to a with a short cross-correlation-aligned crossfade.</summary>
        public static float[] Join(float[] a, float[] b, int n) {
            if (a.Length == 0) return b;
            if (b.Length == 0) return a;
            n = Math.Min(n, Math.Min(a.Length, b.Length));
            if (n < 8) { var cat = new float[a.Length + b.Length]; a.CopyTo(cat, 0); b.CopyTo(cat, a.Length); return cat; }
            int best = 0; double bs = double.MinValue;
            for (int sh = -n / 2; sh <= n / 2; sh += 2) {
                int i0 = a.Length - n + sh;
                if (i0 < 0) continue;
                int len = Math.Min(n, a.Length - i0); len = Math.Min(len, b.Length);
                double dot = 0, ea = 0, eb = 0;
                for (int k = 0; k < len; k++) { dot += a[i0 + k] * b[k]; ea += a[i0 + k] * a[i0 + k]; eb += b[k] * b[k]; }
                double sc = dot / (Math.Sqrt(ea * eb) + 1e-9);
                if (sc > bs) { bs = sc; best = sh; }
            }
            int ov = Math.Max(0, a.Length - n + best);
            int kk = Math.Min(n, Math.Min(a.Length - ov, b.Length));
            var o = new float[Math.Max(a.Length, ov + b.Length)];
            Array.Copy(a, o, a.Length);
            for (int i = 0; i < kk; i++) { float f = kk > 1 ? i / (float)(kk - 1) : 1f; o[ov + i] = a[ov + i] * (1 - f) + b[i] * f; }
            for (int i = kk; i < b.Length; i++) o[ov + i] = b[i];
            return o;
        }
    }
}
