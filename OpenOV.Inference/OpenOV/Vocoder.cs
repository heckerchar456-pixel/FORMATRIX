using System;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;

namespace OpenOV;

public sealed class Vocoder
{
	private sealed class Block
	{
		public required float[] Gamma;

		public required float[] Dw;

		public required float[] LnW;

		public required float[] LnB;

		public required float[] W1;

		public required float[] B1;

		public required float[] W2;

		public required float[] B2;
	}

	private sealed class Mt19937
	{
		private readonly uint[] mt = new uint[624];

		private int index = 624;

		public Mt19937(uint seed)
		{
			mt[0] = seed;
			for (uint num = 1u; num < 624; num++)
			{
				mt[num] = 1812433253 * (mt[num - 1] ^ (mt[num - 1] >> 30)) + num;
			}
		}

		public uint Next()
		{
			if (index == 624)
			{
				for (int i = 0; i < 624; i++)
				{
					uint num = (mt[i] & 0x80000000u) | (mt[(i + 1) % 624] & 0x7FFFFFFF);
					mt[i] = mt[(i + 397) % 624] ^ (num >> 1) ^ (uint)(((num & 1) != 0) ? (-1727483681) : 0);
				}
				index = 0;
			}
			uint num2 = mt[index++];
			uint num3 = num2 ^ (num2 >> 11);
			uint num4 = num3 ^ ((num3 << 7) & 0x9D2C5680u);
			uint num5 = num4 ^ ((num4 << 15) & 0xEFC60000u);
			return num5 ^ (num5 >> 18);
		}
	}

	private sealed class Run
	{
		private readonly Vocoder v;

		private readonly float[] theta;

		private readonly float[] midTheta;

		private readonly float[] midHz;

		private readonly float[] vuvs;

		private readonly float[] noise;

		private readonly float[][][] history = new float[8][][];

		private readonly int[] slot = new int[8];

		private readonly double[][] frames = new double[4][];

		private readonly Mt19937 rng = new Mt19937(12345u);

		private readonly double[] re = new double[1024];

		private readonly double[] im = new double[1024];

		private readonly float[][] exRe = new float[4][];

		private readonly float[][] exIm = new float[4][];

		private readonly float[][] hh = new float[4][];

		private readonly float[][] mask = new float[4][];

		private readonly float[][] cosPhi = new float[4][];

		private readonly float[][] sinPhi = new float[4][];

		private readonly float[] nzRe = new float[513];

		private readonly float[] nzIm = new float[513];

		private readonly float[] planes = new float[5643];

		private readonly float[] heads = new float[5200];

		private readonly float[] projected = new float[513];

		private readonly float[] stem = new float[16416];

		private readonly float[] theta0 = new float[320];

		private float phase;

		private float lastHz;

		private float spare;

		private bool hasSpare;

		public Run(Vocoder v, int calls)
		{
			this.v = v;
			theta = new float[calls * 320];
			noise = new float[calls * 320];
			float[] array = new float[calls];
			float[] array2 = new float[calls];
			float[] array3 = new float[calls];
			midTheta = array;
			midHz = array2;
			vuvs = array3;
			for (int i = 0; i < 8; i++)
			{
				history[i] = new float[7][];
				for (int j = 0; j < 7; j++)
				{
					history[i][j] = new float[32 * (Widths[i / 2] + 6)];
				}
			}
			for (int k = 0; k < 4; k++)
			{
				frames[k] = new double[1024];
			}
			for (int l = 0; l < 4; l++)
			{
				float[][] array4 = exRe;
				int num = l;
				float[][] array5 = exIm;
				int num2 = l;
				float[][] array6 = hh;
				int num3 = l;
				float[][] array7 = mask;
				int num4 = l;
				float[][] array8 = cosPhi;
				int num5 = l;
				float[][] array9 = sinPhi;
				int num6 = l;
				array3 = new float[513];
				array2 = new float[513];
				array = new float[513];
				float[] array10 = new float[513];
				float[] array11 = new float[513];
				float[] array12 = new float[513];
				array4[num] = array3;
				array5[num2] = array2;
				array6[num3] = array;
				array7[num4] = array10;
				array8[num5] = array11;
				array9[num6] = array12;
			}
			phase = (float)((double)(new Mt19937(48879u).Next() >> 8) * 5.9604645E-08 * 6.2831855);
		}

		private float Normal()
		{
			if (hasSpare)
			{
				hasSpare = false;
				return spare;
			}
			float num;
			float num2;
			float num3;
			do
			{
				num = (float)(rng.Next() >> 8) * 5.9604645E-08f * 2f - 1f;
				num2 = (float)(rng.Next() >> 8) * 5.9604645E-08f * 2f - 1f;
				num3 = num * num + num2 * num2;
			}
			while (num3 >= 1f || num == 0f || num2 == 0f);
			float num4 = (float)Math.Sqrt(-2.0 * (double)(float)Math.Log(num3) / (double)num3);
			float num5 = num4 * num2;
			spare = num5;
			hasSpare = true;
			return num4 * num;
		}

		private void Spectrum(double[] seg, float[] outRe, float[] outIm, double scale)
		{
			for (int i = 0; i < 1024; i++)
			{
				ref double reference = ref re[i];
				ref double reference2 = ref im[i];
				double num = seg[i] * v.window[i];
				reference = num;
				reference2 = 0.0;
			}
			Transform(re, im);
			for (int j = 0; j < 513; j++)
			{
				double num2 = (((j & 1) != 0) ? (0.0 - scale) : scale);
				ref float reference3 = ref outRe[j];
				ref float reference4 = ref outIm[j];
				float num3 = (float)(re[j] * num2);
				float num4 = (float)(im[j] * num2);
				reference3 = num3;
				reference4 = num4;
			}
		}

		private double[] Frame(float[] hist, int start, int total)
		{
			double[] array = new double[1024];
			for (int i = 0; i < 1024; i++)
			{
				if (start + i >= 0 && start + i < total)
				{
					array[i] = hist[start + i];
				}
			}
			return array;
		}

		private void Harmonic(int c, double f0, int start, int total, double gate)
		{
			int num = ((c < 3) ? (c + 1) : 4);
			int num2 = start + 512;
			double num3 = ((num2 >= 0 && num2 < total) ? theta[num2] : 0f);
			double num4 = Math.Max(f0, 1E-05);
			double num5 = Math.Floor(16000.0 / num4);
			double num6 = Math.Sqrt(2.0 / Math.Max(num5, 1.0)) * 0.1 * (double)((f0 > 0.0) ? 1 : 0);
			double num7 = Math.Floor((num5 - (double)num) / 4.0) + 1.0;
			double[] array = new double[1024];
			if (num7 > 0.0)
			{
				for (int i = 0; i < 1024; i++)
				{
					if (start + i >= 0 && start + i < total)
					{
						double num8 = (double)theta[start + i] - num3;
						double num9 = Math.Sin(2.0 * num8);
						array[i] = num6 * ((Math.Abs(num9) <= 1E-06) ? (Math.Sin(num8 * (double)num) * num7) : (Math.Sin(((num7 - 1.0) * 2.0 + (double)num) * num8) * Math.Sin(2.0 * num8 * num7) / num9));
					}
				}
			}
			double num10 = 0.0;
			double num11 = 0.0;
			for (int j = 0; j < 1024; j++)
			{
				num11 = (array[j] + num10) * v.lowpassB + num11 * v.lowpassA;
				num10 = array[j];
				array[j] = num11;
			}
			Spectrum(array, exRe[c], exIm[c], gate);
		}

		private void Classify(double f0, double thc)
		{
			double num = Math.Max(f0, 1E-05);
			double[] array = new double[4];
			for (int i = 0; i < 513; i++)
			{
				double num2 = (double)i * 31.25 / num;
				for (int j = 0; j < 4; j++)
				{
					int num3 = ((j < 3) ? (j + 1) : 4);
					double num4 = Math.Max(Math.Round((num2 - (double)num3) / 4.0, MidpointRounding.AwayFromZero) * 4.0 + (double)num3, num3);
					array[j] = Math.Abs(num2 - num4) * num;
					hh[j][i] = (float)num4;
					mask[j][i] = 1f;
					double num5 = 0.0;
					if (f0 > 0.0)
					{
						num5 = ((thc * num4 - Math.PI / 2.0) % (Math.PI * 2.0) + Math.PI * 2.0) % (Math.PI * 2.0);
					}
					ref float reference = ref cosPhi[j][i];
					ref float reference2 = ref sinPhi[j][i];
					float num6 = (float)Math.Cos(num5);
					float num7 = (float)Math.Sin(num5);
					reference = num6;
					reference2 = num7;
				}
				if (!(f0 > 0.0))
				{
					continue;
				}
				for (int k = 0; k < 4; k++)
				{
					double num8 = double.MaxValue;
					for (int l = 0; l < 4; l++)
					{
						if (l != k)
						{
							num8 = Math.Min(num8, array[l]);
						}
					}
					mask[k][i] = ((!(158.33999633789062 < array[k]) || array[k] <= num8) ? 1 : 0);
				}
			}
		}

		public float[] Step(int m, ReadOnlySpan<float> cond, float f0, float vuv)
		{
			float num = (float)Math.PI * 2f;
			float num2 = (f0 - lastHz) / 320f;
			float num3 = phase;
			for (int i = 0; i < 320; i++)
			{
				num3 += ((float)i * num2 + lastHz) * num / 32000f;
				theta0[i] = num3;
			}
			for (int j = 0; j < 320; j++)
			{
				theta[m * 320 + j] = theta0[j] % num;
			}
			float num4 = theta[m * 320 + 320 - 1];
			float num5 = f0;
			phase = num4;
			lastHz = num5;
			ref float reference = ref midTheta[m];
			ref float reference2 = ref midHz[m];
			ref float reference3 = ref vuvs[m];
			num5 = theta[m * 320 + 160];
			num4 = f0;
			float num6 = vuv;
			reference = num5;
			reference2 = num4;
			reference3 = num6;
			double f1 = ((m >= 5) ? midHz[m - 5] : 0f);
			double thc = ((m >= 4) ? midTheta[m - 5 + 1] : 0f);
			double num7 = 0.0;
			for (int k = m - 7; k < m - 2; k++)
			{
				num7 += (double)((k >= 0) ? vuvs[k] : 0f);
			}
			num7 = num7 / 5.0 * 0.8999999761581421 + 0.10000000149011612;
			int total = (m + 1) * 320;
			for (int l = 0; l < 4; l++)
			{
				Harmonic(l, f1, (m - 5 + 1) * 320 - 352, total, num7);
			}
			for (int n = 0; n < 320; n++)
			{
				noise[m * 320 + n] = Normal();
			}
			Spectrum(Frame(noise, (m - 5) * 320 - 352, total), nzRe, nzIm, 0.009999999776482582);
			Classify(f1, thc);
			for (int num8 = 0; num8 < 4; num8++)
			{
				exRe[num8].CopyTo(planes, 2 * num8 * 513);
				exIm[num8].CopyTo(planes, (2 * num8 + 1) * 513);
			}
			for (int num9 = 0; num9 < 513; num9++)
			{
				float num10 = 0f;
				float num11 = 0f;
				for (int num12 = 0; num12 < 4; num12++)
				{
					num10 += mask[num12][num9] * (nzRe[num9] * cosPhi[num12][num9] + nzIm[num9] * sinPhi[num12][num9]);
					num11 += mask[num12][num9] * (nzIm[num9] * cosPhi[num12][num9] - nzRe[num9] * sinPhi[num12][num9]);
				}
				reference2 = ref planes[4104 + num9];
				ref float reference4 = ref planes[4617 + num9];
				num6 = num10;
				num4 = num11;
				reference2 = num6;
				reference4 = num4;
			}
			Array.Copy(v.projectionBias, projected, 513);
			v.projection.MulAdd(cond, projected);
			for (int num13 = 0; num13 < 513; num13++)
			{
				planes[5130 + num13] = MathF.Tanh(projected[num13]);
			}
			Network();
			float[] array = new float[1026];
			for (int num14 = 0; num14 < 513; num14++)
			{
				float num15 = heads[4160 + num14];
				float num16 = heads[4680 + num14];
				float num17 = num15 * nzRe[num14] - num16 * nzIm[num14];
				float num18 = num16 * nzRe[num14] + num15 * nzIm[num14];
				for (int num19 = 0; num19 < 4; num19++)
				{
					float num20 = heads[2 * num19 * 520 + num14] * mask[num19][num14];
					float num21 = heads[(2 * num19 + 1) * 520 + num14] * mask[num19][num14];
					num17 += num20 * cosPhi[num19][num14] - num21 * sinPhi[num19][num14];
					num18 += num21 * cosPhi[num19][num14] + num20 * sinPhi[num19][num14];
				}
				reference2 = ref array[2 * num14];
				ref float reference5 = ref array[2 * num14 + 1];
				num4 = num17;
				num6 = num18;
				reference2 = num4;
				reference5 = num6;
			}
			return Overlap(m, array);
		}

		private float[] Overlap(int m, float[] spec)
		{
			for (int i = 0; i < 513; i++)
			{
				double num = (((i & 1) == 0) ? 1 : (-1));
				double num2 = (double)spec[2 * i] * num;
				double num3 = ((i == 0 || i == 512) ? 0.0 : ((double)spec[2 * i + 1] * num));
				ref double reference = ref re[i];
				ref double reference2 = ref im[i];
				double num4 = num2;
				double num5 = 0.0 - num3;
				reference = num4;
				reference2 = num5;
				if (i > 0 && i < 512)
				{
					reference = ref re[1024 - i];
					ref double reference3 = ref im[1024 - i];
					num5 = num2;
					num4 = num3;
					reference = num5;
					reference3 = num4;
				}
			}
			Transform(re, im);
			double[] array = frames[m & 3];
			for (int j = 0; j < 1024; j++)
			{
				array[j] = re[j] / 1024.0 * v.synthesis[j];
			}
			float[] array2 = new float[320];
			double[] array3 = new double[320];
			for (int k = 0; k < 4 && m - k >= 0; k++)
			{
				(int src, int count, int dst) tuple = v.overlaps[k];
				int item = tuple.src;
				int item2 = tuple.count;
				int item3 = tuple.dst;
				double[] array4 = frames[(m - k) & 3];
				for (int l = 0; l < item2; l++)
				{
					array3[item3 + l] += array4[item + l];
				}
			}
			for (int n = 0; n < 320; n++)
			{
				array2[n] = (float)(array3[n] * v.norm[n]);
			}
			return array2;
		}

		private void Network()
		{
			Gemm(v.stemW, 0, 32, 11, planes, 0, 513, stem, 0, 513, add: false);
			Normalize(stem, 513, v.stemLnW, v.stemLnB);
			float[][] array = new float[4][]
			{
				new float[16640],
				null,
				null,
				null
			};
			for (int i = 0; i < 32; i++)
			{
				Array.Copy(stem, i * 513, array[0], i * 520, 513);
				for (int j = 0; j < 7; j++)
				{
					array[0][i * 520 + 513 + j] = stem[i * 513 + 511 - j];
				}
			}
			for (int k = 0; k < 3; k++)
			{
				array[k + 1] = Down(k, array[k], Widths[k]);
			}
			float[] array2 = array[3];
			for (int num = 3; num >= 0; num--)
			{
				if (num < 3)
				{
					array2 = Up(2 - num, array2, Widths[num + 1]);
				}
				for (int l = 0; l < 2; l++)
				{
					array2 = Convnext(num, l, array2);
				}
			}
			Normalize(array2, 520, v.finalLnW, v.finalLnB);
			Gemm(v.headA, 0, 8, 32, array2, 0, 520, heads, 0, 520, add: false);
			Gemm(v.headB, 0, 2, 32, array2, 0, 520, heads, 4160, 520, add: false);
			for (int m = 0; m < 8; m++)
			{
				for (int n = 0; n < 520; n++)
				{
					heads[m * 520 + n] += v.headABias[m];
				}
			}
			for (int num2 = 0; num2 < 2; num2++)
			{
				for (int num3 = 0; num3 < 520; num3++)
				{
					heads[(8 + num2) * 520 + num3] += v.headBBias[num2];
				}
			}
		}

		private float[] Down(int s, float[] x, int w)
		{
			int num = w / 2;
			float[] array = new float[32 * num];
			float[] array2 = new float[32 * num];
			for (int i = 0; i < 3; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					for (int k = 0; k < num; k++)
					{
						int num2 = 2 * k + i - 1;
						array2[j * num + k] = ((num2 < 0 || num2 >= w) ? 0f : x[j * w + num2]);
					}
				}
				Gemm(v.downW[s], i * 32 * 32, 32, 32, array2, 0, num, array, 0, num, i > 0);
			}
			AddBias(array, v.downB[s], num);
			return array;
		}

		private float[] Up(int s, float[] x, int w)
		{
			int num = 2 * w;
			int num2 = num + 2;
			float[] array = new float[32 * num2];
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < w; j++)
				{
					float num3 = x[i * w + j];
					float num4 = x[i * w + Math.Max(j - 1, 0)];
					float num5 = x[i * w + Math.Min(j + 1, w - 1)];
					array[i * num2 + 1 + 2 * j] = 0.75f * num3 + 0.25f * num4;
					array[i * num2 + 2 + 2 * j] = 0.75f * num3 + 0.25f * num5;
				}
			}
			float[] array2 = new float[32 * num];
			for (int k = 0; k < 3; k++)
			{
				Gemm(v.upW[s], k * 32 * 32, 32, 32, array, k, num2, array2, 0, num, k > 0);
			}
			AddBias(array2, v.upB[s], num);
			return array2;
		}

		private float[] Convnext(int s, int j, float[] x)
		{
			Block b = v.blocks[s][j];
			int w = Widths[s];
			int pw = w + 6;
			int num = s * 2 + j;
			float[][] ring = history[num];
			int cur = slot[num];
			float[] array = ring[cur];
			for (int i = 0; i < 32; i++)
			{
				int num2 = i * pw;
				int num3 = i * w;
				for (int k = 0; k < 3; k++)
				{
					array[num2 + k] = x[num3 + 3 - k];
				}
				Array.Copy(x, num3, array, num2 + 3, w);
				for (int l = 0; l < 3; l++)
				{
					array[num2 + 3 + w + l] = x[num3 + w - 2 - l];
				}
			}
			float[] dw = new float[32 * w];
			Parallel.For(0, 32, (int c) =>
			{
				int count = Vector<float>.Count;
				for (int m = 0; m < 7; m++)
				{
					float[] array3 = ring[(cur + 1 + m) % 7];
					for (int n = 0; n < 7; n++)
					{
						float num6 = b.Dw[c * 49 + m * 7 + n];
						Vector<float> vector = new Vector<float>(num6);
						int num7 = 0;
						int num8 = c * pw + n;
						int num9 = c * w;
						for (; num7 + count <= w; num7 += count)
						{
							(new Vector<float>(dw, num9 + num7) + vector * new Vector<float>(array3, num8 + num7)).CopyTo(dw, num9 + num7);
						}
						for (; num7 < w; num7++)
						{
							dw[num9 + num7] += num6 * array3[num8 + num7];
						}
					}
				}
			});
			slot[num] = (cur + 1) % 7;
			Normalize(dw, w, b.LnW, b.LnB);
			float[] h = new float[64 * w];
			Gemm(b.W1, 0, 64, 32, dw, 0, w, h, 0, w, add: false);
			Parallel.For(0, 64, (int o) =>
			{
				for (int m = o * w; m < (o + 1) * w; m++)
				{
					float num6 = h[m] + b.B1[o];
					h[m] = num6 * 0.5f * (1f + Erf(num6 * 0.70710677f));
				}
			});
			float[] array2 = new float[32 * w];
			Gemm(b.W2, 0, 32, 64, h, 0, w, array2, 0, w, add: false);
			for (int num4 = 0; num4 < 32; num4++)
			{
				for (int num5 = num4 * w; num5 < (num4 + 1) * w; num5++)
				{
					array2[num5] = (array2[num5] + b.B2[num4]) * b.Gamma[num4] + x[num5];
				}
			}
			return array2;
		}
	}

	private const int Rate = 32000;

	private const int Fft = 1024;

	private const int Hop = 320;

	private const int Bins = 513;

	private const int Wide = 520;

	private const int Classes = 4;

	private const int Ch = 32;

	private const int Hidden = 64;

	private const int FrameSamples = 160;

	private const int Delay = 5;

	private const int Mute = 7;

	private const int CondLead = 10;

	private const int Offset = 2080;

	private const string Core = "5be3f5d6495f68286523e230e2d0d9a4";

	private const float LnEps = 1E-06f;

	private const float NoiseScale = 0.01f;

	private const float ThresholdHz = 158.34f;

	private const float GateFloor = 0.1f;

	private const double LowpassHz = 1000.0;

	private static readonly int[] Widths;

	private readonly PackedMatrix projection;

	private readonly float[] projectionBias;

	private readonly float[] stemW;

	private readonly float[] stemLnW;

	private readonly float[] stemLnB;

	private readonly float[] finalLnW;

	private readonly float[] finalLnB;

	private readonly float[] headA;

	private readonly float[] headABias;

	private readonly float[] headB;

	private readonly float[] headBBias;

	private readonly float[][] downW = new float[3][];

	private readonly float[][] upW = new float[3][];

	private readonly float[][] downB = new float[3][];

	private readonly float[][] upB = new float[3][];

	private readonly Block[][] blocks = new Block[4][];

	private readonly double[] window = new double[1024];

	private readonly double[] synthesis = new double[1024];

	private readonly double[] norm = new double[320];

	private readonly (int src, int count, int dst)[] overlaps;

	private readonly double lowpassB;

	private readonly double lowpassA;

	private static readonly double[] Cos;

	private static readonly double[] Sin;

	public Vocoder(ModelFile timbre)
	{
		JsonElement property = timbre.Root.GetProperty("5be3f5d6495f68286523e230e2d0d9a4");
		JsonElement tensors = Find(Find(property, "154c80"), "43726e");
		float[] array = T("ec11b3");
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (float)(Half)array[i];
		}
		projection = new PackedMatrix(array, 513, 217);
		projectionBias = T("f3ed57");
		stemW = T("dd8f65");
		stemLnW = T("6121c8");
		stemLnB = T("f860a3");
		string[] array2 = new string[3] { "df046a c3d133", "71e41c 2af1e6", "d11877 18376b" };
		string[] array3 = new string[3] { "ec08ca c421b5", "2a108b ec05f6", "7dde77 6adc7e" };
		float[] array7;
		float[] array8;
		for (int j = 0; j < 3; j++)
		{
			string[] array4 = array2[j].Split(' ');
			float[][] array5 = downW;
			int num = j;
			float[][] array6 = downB;
			int num2 = j;
			array7 = Taps(T(array4[0]));
			array8 = T(array4[1]);
			array5[num] = array7;
			array6[num2] = array8;
			string[] array9 = array3[j].Split(' ');
			array6 = upW;
			num2 = j;
			array5 = upB;
			num = j;
			array8 = Taps(T(array9[0]));
			array7 = T(array9[1]);
			array6[num2] = array8;
			array5[num] = array7;
		}
		string[][] array10 = new string[4][]
		{
			new string[2] { "64bd49 8abf41 36dd5b 778daa 2be3c6 135887 95163c 5fbd15", "618d58 fbaf01 4146a9 36be56 de282d 331bcb 6aea11 8f07de" },
			new string[2] { "8afa9a 78ab98 0e97b3 c4f5f1 b1465e 7674c8 673727 ae16d3", "2b773c 0f551c 751759 e39a3c a15cd1 bd81ba f0d028 3b47b1" },
			new string[2] { "13c037 771075 15b41b 5c25c8 207f55 3d4183 aec7b5 15270c", "42be18 0beaee 0c5abb 829091 633af4 7fef04 c8f5f8 6c7279" },
			new string[2] { "41d590 b63919 9b88ad 550ad2 763f26 b890f3 cc871b 018084", "21c0b1 3294d2 1e8f2a e2bb98 224d0c 664922 56fb99 51a35f" }
		};
		for (int k = 0; k < 4; k++)
		{
			blocks[k] = new Block[2];
			for (int l = 0; l < 2; l++)
			{
				string[] array11 = array10[k][l].Split(' ');
				float[] array12 = T(array11[1]);
				float[] array13 = new float[array12.Length];
				for (int m = 0; m < 32; m++)
				{
					for (int n = 0; n < 7; n++)
					{
						for (int num3 = 0; num3 < 7; num3++)
						{
							array13[m * 49 + num3 * 7 + n] = array12[m * 49 + n * 7 + num3];
						}
					}
				}
				blocks[k][l] = new Block
				{
					Gamma = T(array11[0]),
					Dw = array13,
					LnW = T(array11[2]),
					LnB = T(array11[3]),
					W1 = T(array11[4]),
					B1 = T(array11[5]),
					W2 = T(array11[6]),
					B2 = T(array11[7])
				};
			}
		}
		finalLnW = T("d55956");
		finalLnB = T("bf96a6");
		array7 = T("051fe4");
		array8 = T("3a9561");
		float[] array14 = T("61ef9b");
		float[] array15 = T("0128c1");
		headA = array7;
		headABias = array8;
		headB = array14;
		headBBias = array15;
		for (int num4 = 0; num4 < 1024; num4++)
		{
			int num5 = num4 - 32;
			double num6 = Math.PI * 2.0 * (double)num5 / 960.0;
			window[num4] = ((num5 < 0 || num5 >= 960) ? 0.0 : (287.0 / 800.0 - 0.48829 * Math.Cos(num6) + 0.14128 * Math.Cos(2.0 * num6) - 0.01168 * Math.Cos(3.0 * num6)));
		}
		double[] array16 = new double[1024];
		for (int num7 = 0; num7 < 1024; num7++)
		{
			double num8 = ((double)num7 - 512.0) / 320.0;
			array16[num7] = ((Math.Abs(num8) >= 1.0) ? 0.0 : ((Math.Cos(num8 * Math.PI) + 1.0) * 0.5));
			synthesis[num7] = array16[num7] / Math.Max(window[num7], 0.001);
		}
		overlaps = new (int, int, int)[4];
		for (int num9 = 0; num9 < 4; num9++)
		{
			int num10 = Math.Max(Math.Min((num9 - 2) * 320, 512) + 512, 0);
			int num11 = Math.Max(Math.Min((num9 - 1) * 320, 512) + 512, 0);
			overlaps[num9] = (src: num10, count: num11 - num10, dst: (num11 <= 320) ? (320 - num11) : 0);
			for (int num12 = 0; num12 < num11 - num10; num12++)
			{
				norm[overlaps[num9].dst + num12] += array16[num10 + num12];
			}
		}
		for (int num13 = 0; num13 < 320; num13++)
		{
			norm[num13] = 1.0 / Math.Max(norm[num13], 1E-08);
		}
		double num14 = Math.Tan(Math.PI / 32.0);
		double num15 = 1.0 / num14 + 1.0;
		double num16 = 1.0 / num15;
		double num17 = 0.0 - (1.0 - 1.0 / num14) / num15;
		lowpassB = num16;
		lowpassA = num17;
		float[] T(string key)
		{
			return ModelFile.Floats(Find(Find(tensors, key), "0ed3f4"));
		}
	}

	public float[] Synthesize(float[] cond, float[] hz, float[] vuv, int frames)
	{
		int num = (frames * 160 + 2080 + 320 - 1) / 320;
		Run run = new Run(this, num);
		float[] array = new float[num * 320];
		for (int i = 0; i < num; i++)
		{
			int num2 = Math.Min(2 * i - 10, frames - 1);
			int num3 = Math.Min(2 * i, frames - 1);
			float[] source = run.Step(i, (num2 < 0) ? ((Span<float>)new float[217]) : cond.AsSpan(num2 * 217, 217), hz[num3], vuv[num3]);
			if (i >= 7)
			{
				source.CopyTo(array.AsSpan(i * 320));
			}
		}
		float[] array2 = new float[frames * 160];
		Array.Copy(array, 2080, array2, 0, array2.Length);
		return array2;
	}

	private static JsonElement Find(JsonElement e, string prefix)
	{
		foreach (JsonProperty item in e.EnumerateObject())
		{
			if (item.Name.StartsWith(prefix))
			{
				return item.Value;
			}
		}
		throw new InvalidDataException(prefix);
	}

	private static float[] Taps(float[] w)
	{
		float[] array = new float[w.Length];
		for (int i = 0; i < 32; i++)
		{
			for (int j = 0; j < 32; j++)
			{
				for (int k = 0; k < 3; k++)
				{
					array[(k * 32 + i) * 32 + j] = w[(i * 32 + j) * 3 + k];
				}
			}
		}
		return array;
	}

	static Vocoder()
	{
		Widths = new int[4] { 520, 260, 130, 65 };
		Cos = new double[512];
		Sin = new double[512];
		for (int i = 0; i < 512; i++)
		{
			ref double reference = ref Cos[i];
			ref double reference2 = ref Sin[i];
			double num = Math.Cos(Math.PI * 2.0 * (double)i / 1024.0);
			double num2 = 0.0 - Math.Sin(Math.PI * 2.0 * (double)i / 1024.0);
			reference = num;
			reference2 = num2;
		}
	}

	private static void Transform(double[] re, double[] im)
	{
		int i = 1;
		int num = 0;
		for (; i < 1024; i++)
		{
			int num2 = 512;
			while ((num & num2) != 0)
			{
				num ^= num2;
				num2 >>= 1;
			}
			num ^= num2;
			if (i < num)
			{
				ref double reference = ref re[i];
				ref double reference2 = ref re[num];
				ref double reference3 = ref im[i];
				ref double reference4 = ref im[num];
				double num3 = re[num];
				double num4 = re[i];
				double num5 = im[num];
				double num6 = im[i];
				reference = num3;
				reference2 = num4;
				reference3 = num5;
				reference4 = num6;
			}
		}
		for (int num7 = 2; num7 <= 1024; num7 <<= 1)
		{
			int num8 = num7 / 2;
			int num9 = 1024 / num7;
			for (int j = 0; j < 1024; j += num7)
			{
				for (int k = 0; k < num8; k++)
				{
					double num10 = Cos[k * num9];
					double num11 = Sin[k * num9];
					int num12 = j + k;
					int num13 = num12 + num8;
					double num14 = re[num13] * num10 - im[num13] * num11;
					double num15 = re[num13] * num11 + im[num13] * num10;
					ref double reference3 = ref re[num13];
					ref double reference5 = ref im[num13];
					double num6 = re[num12] - num14;
					double num5 = im[num12] - num15;
					reference3 = num6;
					reference5 = num5;
					reference3 = ref re[num12];
					ref double reference6 = ref im[num12];
					num5 = re[num12] + num14;
					num6 = im[num12] + num15;
					reference3 = num5;
					reference6 = num6;
				}
			}
		}
	}

	private static float Erf(float x)
	{
		float num = MathF.Abs(x);
		if (num < 1.523f)
		{
			float num2 = x * x;
			return (num2 * (num2 * (num2 * 0.0002614094f + 0.03605237f) + 0.13132069f) + 1.1283792f) / (num2 * (num2 * (num2 * 0.0063628103f + 0.081852145f) + 0.44971365f) + 1f) * x;
		}
		float num3;
		if (num >= 3.82f)
		{
			num3 = 1f;
		}
		else
		{
			float num4 = num * (num * (num * -0.00019043297f + 0.003365143f) + 0.3904994f) + 0.8272613f;
			num3 = 1f - num4 / (num * (num * 0.7372748f + 1.2764108f) + 0.841951f) * MathF.Exp((0f - num) * num);
		}
		if (!(x < 0f))
		{
			return num3;
		}
		return 0f - num3;
	}

	private static void Gemm(float[] a, int aoff, int m, int k, float[] b, int boff, int ldb, float[] c, int coff, int n, bool add)
	{
		if (m * k * n > 300000)
		{
			Parallel.For(0, m, (int o) =>
			{
				Row(a, aoff + o * k, k, b, boff, ldb, c, coff + o * n, n, add);
			});
			return;
		}
		for (int num = 0; num < m; num++)
		{
			Row(a, aoff + num * k, k, b, boff, ldb, c, coff + num * n, n, add);
		}
	}

	private static void Row(float[] a, int ao, int k, float[] b, int boff, int ldb, float[] c, int co, int n, bool add)
	{
		int count = Vector<float>.Count;
		int i;
		for (i = 0; i + 4 * count <= n; i += 4 * count)
		{
			Vector<float> addend = default;
			Vector<float> addend2 = default;
			Vector<float> addend3 = default;
			Vector<float> addend4 = default;
			if (add)
			{
				Vector<float> vector = new Vector<float>(c, co + i);
				Vector<float> vector2 = new Vector<float>(c, co + i + count);
				Vector<float> vector3 = new Vector<float>(c, co + i + 2 * count);
				addend4 = new Vector<float>(c, co + i + 3 * count);
				addend3 = vector3;
				addend2 = vector2;
				addend = vector;
			}
			int num = 0;
			int num2 = boff + i;
			while (num < k)
			{
				Vector<float> left = new Vector<float>(a[ao + num]);
				addend = Vector.FusedMultiplyAdd(left, new Vector<float>(b, num2), addend);
				addend2 = Vector.FusedMultiplyAdd(left, new Vector<float>(b, num2 + count), addend2);
				addend3 = Vector.FusedMultiplyAdd(left, new Vector<float>(b, num2 + 2 * count), addend3);
				addend4 = Vector.FusedMultiplyAdd(left, new Vector<float>(b, num2 + 3 * count), addend4);
				num++;
				num2 += ldb;
			}
			addend.CopyTo(c, co + i);
			addend2.CopyTo(c, co + i + count);
			addend3.CopyTo(c, co + i + 2 * count);
			addend4.CopyTo(c, co + i + 3 * count);
		}
		for (; i + count <= n; i += count)
		{
			Vector<float> addend5 = (add ? new Vector<float>(c, co + i) : default(Vector<float>));
			int num3 = 0;
			int num4 = boff + i;
			while (num3 < k)
			{
				addend5 = Vector.FusedMultiplyAdd(new Vector<float>(a[ao + num3]), new Vector<float>(b, num4), addend5);
				num3++;
				num4 += ldb;
			}
			addend5.CopyTo(c, co + i);
		}
		for (; i < n; i++)
		{
			float num5 = (add ? c[co + i] : 0f);
			for (int j = 0; j < k; j++)
			{
				num5 += a[ao + j] * b[boff + j * ldb + i];
			}
			c[co + i] = num5;
		}
	}

	private static void AddBias(float[] x, float[] bias, int width)
	{
		for (int i = 0; i < bias.Length; i++)
		{
			Span<float> span = x.AsSpan(i * width, width);
			for (int j = 0; j < width; j++)
			{
				span[j] += bias[i];
			}
		}
	}

	private static void Normalize(float[] x, int width, float[] w, float[] b)
	{
		int num = 32 * width;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num4 = num2 + (double)x[i];
			num3 += (double)x[i] * (double)x[i];
			num2 = num4;
		}
		float num5 = (float)(num2 / (double)num);
		float num6 = Math.Max((float)(num3 / (double)num - (double)num5 * (double)num5), 0f);
		float num7 = (float)(1.0 / Math.Sqrt(num6 + 1E-06f));
		for (int j = 0; j < 32; j++)
		{
			float num8 = num7 * w[j];
			float num9 = b[j] - num5 * num8;
			int num10 = 0;
			int num11 = j * width;
			while (num10 < width)
			{
				x[num11] = x[num11] * num8 + num9;
				num10++;
				num11++;
			}
		}
	}
}
