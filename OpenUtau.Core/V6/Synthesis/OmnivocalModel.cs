using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace OpenUtau.Core.V6.Synthesis;

public sealed class OmnivocalModel
{
	private sealed class XorShift128
	{
		private uint x = 123456789u;

		private uint y = 362436069u;

		private uint z = 521288629u;

		private uint w;

		public XorShift128(int seed)
		{
			w = (uint)(0x5491333 ^ seed);
		}

		private uint Next()
		{
			uint num = x ^ (x << 11);
			uint num2 = y;
			uint num3 = z;
			uint num4 = w;
			x = num2;
			y = num3;
			z = num4;
			return w = w ^ (w >> 19) ^ num ^ (num >> 8);
		}

		public float Gaussian()
		{
			double num = 0.0;
			for (int i = 0; i < 12; i++)
			{
				num += (double)Next();
			}
			return (float)(num / 4294967295.0 - 6.0);
		}
	}

	private sealed class Dense
	{
		private readonly PackedMatrix w;

		private readonly float[] b;

		public readonly int Rows;

		public readonly int Cols;

		public Dense(JsonElement node, int rows, int cols)
			: this(V6ModelFile.Floats(node.GetProperty("30c16498ff30815c43d58f610a91f938")), V6ModelFile.Floats(node.GetProperty("c169d8ef47cc23f097ff312d08a6f829")), rows, cols)
		{
		}

		public Dense(float[] weight, float[] bias, int rows, int cols)
		{
			w = new PackedMatrix(weight, rows, cols);
			b = bias;
			Rows = rows;
			Cols = cols;
		}

		public void Apply(ReadOnlySpan<float> x, Span<float> y)
		{
			b.CopyTo(y);
			w.MulAdd(x, y);
		}

		public float[] Apply(float[] x, int frames)
		{
			float[] y = new float[frames * Rows];
			Parallel.For(0, frames, (int t) =>
			{
				Apply(x.AsSpan(t * Cols, Cols), y.AsSpan(t * Rows, Rows));
			});
			return y;
		}
	}

	private sealed class WaveNet
	{
		private const string Pre = "c0bed1538c8ef70693414f0686cf5895";

		private const string Layers = "bbee70ae199728effffe9c6c617fb003";

		private const string Conv = "0a08c6f41140a73c33dd906627e0ba22";

		private const string ResSkip = "1385acebbf59f6b88dfc81a8119e4831";

		private const string Cond = "9447d7ed2eb03043221219338a67b87a";

		private const string Post = "6a581d53c99681a4eb8b78693eb67a69";

		private const string In = "c1ae30c6c9eb0e4246a26be169bd4729";

		private const string Out = "72532d14ac25a381cf97995a78ef8304";

		private const string CondWidth = "d31a34cf5e8888d62df2d9b4e32b80f1";

		private const string HiddenWidth = "ce33aebaef96c23088b9d1ea34505fe2";

		private const string LayerCount = "a11961a4eebc08bc883c81116f5e2874";

		public const string Cycle = "db669c7ac96a733f20b7530c7e346bc0";

		private const string Causal = "8a2837b8c713bf735fb979e7c10c832a";

		private readonly int hidden;

		private readonly bool causal;

		private readonly int[] dilations;

		private readonly Dense pre;

		private readonly Dense post;

		private readonly Dense final;

		private readonly Dense[] conv;

		private readonly Dense[] resSkip;

		private readonly Dense[]? cond;

		public int Inputs { get; }

		public int Outputs { get; }

		public WaveNet(JsonElement section, JsonElement config)
		{
			Inputs = config.GetProperty("c1ae30c6c9eb0e4246a26be169bd4729").GetInt32();
			Outputs = config.GetProperty("72532d14ac25a381cf97995a78ef8304").GetInt32();
			hidden = config.GetProperty("ce33aebaef96c23088b9d1ea34505fe2").GetInt32();
			causal = config.GetProperty("8a2837b8c713bf735fb979e7c10c832a").GetBoolean();
			int cycle = config.GetProperty("db669c7ac96a733f20b7530c7e346bc0").GetInt32();
			dilations = (from i in Enumerable.Range(0, config.GetProperty("a11961a4eebc08bc883c81116f5e2874").GetInt32())
				select 1 << i % cycle).ToArray();
			JsonElement property = config.GetProperty("d31a34cf5e8888d62df2d9b4e32b80f1");
			int condWidth = ((property.ValueKind == JsonValueKind.Number) ? property.GetInt32() : 0);
			pre = new Dense(section.GetProperty("c0bed1538c8ef70693414f0686cf5895"), hidden, Inputs);
			JsonElement[] source = section.GetProperty("bbee70ae199728effffe9c6c617fb003").EnumerateArray().ToArray();
			conv = source.Select((JsonElement l) => new Dense(GatedStack.KernelMajor(V6ModelFile.Floats(l.GetProperty("0a08c6f41140a73c33dd906627e0ba22").GetProperty("30c16498ff30815c43d58f610a91f938")), hidden), V6ModelFile.Floats(l.GetProperty("0a08c6f41140a73c33dd906627e0ba22").GetProperty("c169d8ef47cc23f097ff312d08a6f829")), 2 * hidden, 3 * hidden)).ToArray();
			resSkip = source.Select((JsonElement l) => new Dense(l.GetProperty("1385acebbf59f6b88dfc81a8119e4831"), 2 * hidden, hidden)).ToArray();
			cond = ((condWidth > 0) ? source.Select((JsonElement l) => new Dense(l.GetProperty("9447d7ed2eb03043221219338a67b87a"), 2 * hidden, condWidth)).ToArray() : null);
			post = new Dense(section.GetProperty("6a581d53c99681a4eb8b78693eb67a69"), hidden, hidden);
			final = new Dense(section.GetProperty("1385acebbf59f6b88dfc81a8119e4831"), Outputs, hidden);
		}

		public float[] Run(float[] x, float[]? g, int frames)
		{
			int H = hidden;
			float[] h = pre.Apply(x, frames);
			for (int i = 0; i < h.Length; i++)
			{
				h[i] = MathF.Max(h[i], 0f);
			}
			float[] skip = new float[frames * H];
			for (int l = 0; l < dilations.Length; l++)
			{
				float[] next = new float[frames * H];
				int d = dilations[l];
				Parallel.For(0, frames, () => (taps: new float[3 * H], a: new float[2 * H], c: new float[2 * H], z: new float[H], r: new float[2 * H]), (int t, ParallelLoopState _, (float[] taps, float[] a, float[] c, float[] z, float[] r) s) =>
				{
					Taps(h, frames, H, t, d, causal, s.taps);
					conv[l].Apply(s.taps, s.a);
					if (cond != null && g != null)
					{
						cond[l].Apply(g.AsSpan(t * cond[l].Cols, cond[l].Cols), s.c);
						for (int j = 0; j < 2 * H; j++)
						{
							s.a[j] += s.c[j];
						}
					}
					for (int k = 0; k < H; k++)
					{
						float num4 = Math.Clamp(s.a[k], -8f, 8f);
						float x2 = Math.Clamp(s.a[H + k], -8f, 8f);
						s.z[k] = 1f / (1f + MathF.Exp(0f - num4)) * MathF.Tanh(x2);
					}
					resSkip[l].Apply(s.z, s.r);
					for (int m = 0; m < H; m++)
					{
						next[t * H + m] = (h[t * H + m] + s.r[m]) * 0.70710677f;
						skip[t * H + m] += s.r[H + m];
					}
					return s;
				}, ((float[] taps, float[] a, float[] c, float[] z, float[] r) _) =>
				{
				});
				h = next;
			}
			float num = 1f / MathF.Sqrt(dilations.Length);
			for (int num2 = 0; num2 < skip.Length; num2++)
			{
				skip[num2] *= num;
			}
			float[] array = post.Apply(skip, frames);
			for (int num3 = 0; num3 < array.Length; num3++)
			{
				array[num3] = MathF.Max(array[num3], 0f);
			}
			return final.Apply(array, frames);
		}
	}

	private sealed class Coupling
	{
		private const string Pre = "eedbb0e6fd15547ef093d893e7cf42f8";

		private const string Net = "9e4170a67e795e687b0df130d8086421";

		private const string In = "4fd7be386f8043b7cdcf1e69d16579c8";

		private const string ResSkip = "830bb9b50d0881b9373eb1baa7bf7313";

		private const string Cond = "6eaa6d5161e42effbaa006bb0cd3f587";

		private const string Post = "dcef88c51681aa4ed5dee8a40b692534";

		private const int Half = 16;

		private const int H = 96;

		private readonly Dense pre;

		private readonly Dense cond;

		private readonly Dense post;

		private readonly Dense[] input;

		private readonly Dense[] resSkip;

		public Coupling(JsonElement section)
		{
			pre = new Dense(section.GetProperty("eedbb0e6fd15547ef093d893e7cf42f8"), 96, 16);
			JsonElement property = section.GetProperty("9e4170a67e795e687b0df130d8086421");
			JsonElement[] layers = property.GetProperty("987646cc1b7b3d17fdb85ccaeaed092e").EnumerateArray().ToArray();
			input = layers.Select((JsonElement l) => new Dense(l.GetProperty("4fd7be386f8043b7cdcf1e69d16579c8"), 192, 96)).ToArray();
			resSkip = layers.Select((JsonElement l, int i) => new Dense(l.GetProperty("830bb9b50d0881b9373eb1baa7bf7313"), (i < layers.Length - 1) ? 192 : 96, 96)).ToArray();
			cond = new Dense(property.GetProperty("6eaa6d5161e42effbaa006bb0cd3f587"), 192 * layers.Length, 2);
			post = new Dense(section.GetProperty("dcef88c51681aa4ed5dee8a40b692534"), 16, 96);
		}

		public void Reverse(float[] z, float[] g, int frames)
		{
			float[] gc = new float[cond.Rows];
			cond.Apply(g, gc);
			Parallel.For(0, frames, (int t) =>
			{
				Span<float> span = z.AsSpan(t * 32, 32);
				float[] array = new float[96];
				float[] array2 = new float[192];
				float[] array3 = new float[192];
				float[] array4 = new float[96];
				float[] array5 = new float[96];
				pre.Apply(span.Slice(0, 16), array);
				for (int i = 0; i < input.Length; i++)
				{
					input[i].Apply(array, array2);
					for (int j = 0; j < 192; j++)
					{
						array2[j] = Math.Clamp(array2[j] + gc[i * 2 * 96 + j], -8f, 8f);
					}
					for (int k = 0; k < 96; k++)
					{
						array4[k] = MathF.Tanh(array2[k]) / (1f + MathF.Exp(0f - array2[96 + k]));
					}
					Span<float> y = array3.AsSpan(0, resSkip[i].Rows);
					resSkip[i].Apply(array4, y);
					if (i < input.Length - 1)
					{
						for (int l = 0; l < 96; l++)
						{
							array[l] += y[l];
							array5[l] += y[96 + l];
						}
					}
					else
					{
						for (int m = 0; m < 96; m++)
						{
							array5[m] += y[m];
						}
					}
				}
				float[] array6 = new float[16];
				post.Apply(array5, array6);
				for (int n = 0; n < 16; n++)
				{
					span[16 + n] -= array6[n];
				}
			});
		}
	}

	private sealed class Control
	{
		private readonly Dense pre;

		private readonly Dense final;

		private readonly Dense[] layers;

		private readonly int[] dilations;

		private readonly float[] speakers;

		private const int H = 64;

		public Control(JsonElement weights, JsonElement config)
		{
			pre = new Dense(weights.GetProperty("6c7ae0d43872af976a10197789ea1a4f"), 64, 35);
			layers = weights.GetProperty("987646cc1b7b3d17fdb85ccaeaed092e").EnumerateArray().Select((JsonElement l) =>
			{
				JsonElement jsonElement = l;
				float[] weight = GatedStack.KernelMajor(V6ModelFile.Floats(jsonElement.GetProperty("30c16498ff30815c43d58f610a91f938")), 64);
				jsonElement = l;
				return new Dense(weight, V6ModelFile.Floats(jsonElement.GetProperty("c169d8ef47cc23f097ff312d08a6f829")), 64, 192);
			})
				.ToArray();
			int cycle = config.GetProperty("db669c7ac96a733f20b7530c7e346bc0").GetInt32();
			dilations = (from i in Enumerable.Range(0, layers.Length)
				select 1 << i % cycle).ToArray();
			final = new Dense(weights.GetProperty("eab00536122b0de72350abcff81148a3"), 1, 64);
			speakers = V6ModelFile.Floats(weights.GetProperty("0008a48131e25653652fa2cf9068b033").GetProperty("30c16498ff30815c43d58f610a91f938"));
		}

		public float[] Speaker(int row)
		{
			return speakers.AsSpan(row * 2, 2).ToArray();
		}

		public float[] Run(float[] content, float[] pitch, float[] speaker, int frames)
		{
			float[] array = new float[frames * 35];
			for (int i = 0; i < frames; i++)
			{
				Array.Copy(content, i * 32, array, i * 35, 32);
				array[i * 35 + 32] = pitch[i];
				array[i * 35 + 32 + 1] = speaker[0];
				array[i * 35 + 32 + 2] = speaker[1];
			}
			float[] array2 = pre.Apply(array, frames);
			foreach (var item in layers.Zip(dilations))
			{
				Dense layer = item.First;
				int d = item.Second;
				float[] next = new float[frames * 64];
				float[] source = array2;
				Parallel.For(0, frames, (int t) =>
				{
					float[] array3 = new float[192];
					Taps(source, frames, 64, t, d, causal: true, array3);
					Span<float> y = next.AsSpan(t * 64, 64);
					layer.Apply(array3, y);
					for (int j = 0; j < 64; j++)
					{
						if (y[j] < 0f)
						{
							y[j] *= 0.2f;
						}
					}
				});
				array2 = next;
			}
			return final.Apply(array2, frames);
		}
	}

	private const string Core = "5be3f5d6495f68286523e230e2d0d9a4";

	private const string ControlSection = "3b4c84865651c9d431c9ee873790add3";

	private const string Config = "a4ba655a061e6151f80574e6088492a0";

	private const string FrontendSection = "6dbe9f75292d82b3cc6c57bd65089b20";

	private const string Prior = "b4a5a1d9f51f573d714597f1e5e64f17";

	private const string PriorIn = "4e413d16b05c7ba59548be3cc297e532";

	private const string PriorStats = "06c2415bac68d57801fa282fd7f3e4cb";

	private const string Flow = "e0e43db818c66ddb9b1279d34cda58bf";

	private const string Flows = "0c985aabc10c01b43408d0ff53115804";

	private const string Decoder = "62d8432d63fb18165e8b01845cdd5b9b";

	private const string Refiner = "ed1ddcd1897c36d42d973cc1abc09775";

	private const string SpeakerTable = "0008a48131e25653652fa2cf9068b033";

	private const string ControlWeights = "bf8f726db227c3948fa85a567d9f2151";

	private const string ControlPre = "6c7ae0d43872af976a10197789ea1a4f";

	private const string LayerList = "987646cc1b7b3d17fdb85ccaeaed092e";

	private const string ControlFinal = "eab00536122b0de72350abcff81148a3";

	private const string Ranges = "7a90c360132d8ebf6f4d4a6f7a002ba6";

	private const string SpeakerNames = "1a314735bf3ab7b6a72db7427319eb09";

	private const int Latent = 32;

	private const int MelBands = 32;

	private const int Features = 41;

	private readonly Dense priorIn;

	private readonly Dense priorStats;

	private readonly WaveNet prior;

	private readonly WaveNet decoder;

	private readonly WaveNet refiner;

	private readonly Coupling[] flows;

	private readonly Control control;

	private readonly float[] speakers;

	private readonly float[] low;

	private readonly float[] high;

	public JsonElement Frontend { get; }

	public int Speakers => speakers.Length / 2;

	public IReadOnlyList<string> Names { get; }

	public static bool Is(V6ModelFile file)
	{
		JsonElement value;
		return file.Root.TryGetProperty("5be3f5d6495f68286523e230e2d0d9a4", out value);
	}

	public OmnivocalModel(V6ModelFile file)
	{
		JsonElement root = file.Root;
		JsonElement property = root.GetProperty("a4ba655a061e6151f80574e6088492a0");
		JsonElement property2 = root.GetProperty("5be3f5d6495f68286523e230e2d0d9a4");
		JsonElement property3 = property2.GetProperty("b4a5a1d9f51f573d714597f1e5e64f17");
		priorIn = new Dense(property3.GetProperty("4e413d16b05c7ba59548be3cc297e532"), 96, 32);
		prior = new WaveNet(property3.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20"), property.GetProperty("b4a5a1d9f51f573d714597f1e5e64f17").GetProperty("6dbe9f75292d82b3cc6c57bd65089b20"));
		priorStats = new Dense(property3.GetProperty("06c2415bac68d57801fa282fd7f3e4cb"), 64, 96);
		flows = (from s in property2.GetProperty("e0e43db818c66ddb9b1279d34cda58bf").GetProperty("0c985aabc10c01b43408d0ff53115804").EnumerateArray()
			select new Coupling(s)).ToArray();
		decoder = new WaveNet(property2.GetProperty("62d8432d63fb18165e8b01845cdd5b9b"), property.GetProperty("62d8432d63fb18165e8b01845cdd5b9b"));
		refiner = new WaveNet(property2.GetProperty("ed1ddcd1897c36d42d973cc1abc09775"), property.GetProperty("ed1ddcd1897c36d42d973cc1abc09775"));
		speakers = V6ModelFile.Floats(property2.GetProperty("0008a48131e25653652fa2cf9068b033").GetProperty("30c16498ff30815c43d58f610a91f938"));
		JsonElement property4 = root.GetProperty("3b4c84865651c9d431c9ee873790add3");
		control = new Control(property4.GetProperty("bf8f726db227c3948fa85a567d9f2151"), property4.GetProperty("a4ba655a061e6151f80574e6088492a0").GetProperty("62d8432d63fb18165e8b01845cdd5b9b"));
		Frontend = root.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20");
		JsonElement property5 = Frontend.GetProperty("7a90c360132d8ebf6f4d4a6f7a002ba6");
		low = property5[0].EnumerateArray().SelectMany(V6ModelFile.Floats).ToArray();
		high = property5[1].EnumerateArray().SelectMany(V6ModelFile.Floats).ToArray();
		Names = Frontend.GetProperty("1a314735bf3ab7b6a72db7427319eb09").EnumerateObject().OrderBy((JsonProperty p) =>
		{
			JsonProperty jsonProperty = p;
			return jsonProperty.Value.GetInt32();
		})
			.Select((JsonProperty p) =>
			{
				JsonProperty jsonProperty = p;
				return jsonProperty.Name;
			})
			.ToArray();
	}

	public float[][] Run(float[] encoded, int frames, float[] cents, int speaker, float knob = 0.3f, int seed = 0)
	{
		float[] array = speakers.AsSpan(speaker * 2, 2).ToArray();
		float[] array2 = cents.Select((float c) => Math.Clamp((c + 3600f) / 4800f, 0f, 1f)).ToArray();
		float[] array3 = new float[frames * 32];
		for (int num = 0; num < frames; num++)
		{
			Array.Copy(encoded, num * 40, array3, num * 32, 32);
		}
		float num2 = (knob + 1f) * 0.5f - 0.65f;
		num2 = ((num2 < 0f) ? (num2 * 0.12f / 0.65f) : (num2 * 0.06f / 0.35f));
		float[] array4 = control.Run(array3, array2, control.Speaker(speaker), frames);
		float[] array5 = priorIn.Apply(array3, frames);
		for (int num3 = 0; num3 < array5.Length; num3++)
		{
			float num4 = array5[num3] * MathF.Sqrt(96f);
			array5[num3] = ((num4 < 0f) ? (num4 * 0.1f) : num4);
		}
		float[] sourceArray = priorStats.Apply(prior.Run(array5, null, frames), frames);
		float[] array6 = new float[frames * 32];
		for (int num5 = 0; num5 < frames; num5++)
		{
			Array.Copy(sourceArray, num5 * 2 * 32, array6, num5 * 32, 32);
		}
		for (int num6 = flows.Length - 1; num6 >= 0; num6--)
		{
			for (int num7 = 0; num7 < frames; num7++)
			{
				array6.AsSpan(num7 * 32, 32).Reverse();
			}
			flows[num6].Reverse(array6, array, frames);
		}
		float[] array7 = new float[frames * 4];
		for (int num8 = 0; num8 < frames; num8++)
		{
			array7[num8 * 4] = array2[num8];
			array7[num8 * 4 + 1] = Math.Clamp(array4[num8] + num2, 0f, 1f);
			array7[num8 * 4 + 2] = array[0];
			array7[num8 * 4 + 3] = array[1];
		}
		int outputs = decoder.Outputs;
		float[] array8 = decoder.Run(array6, array7, frames);
		ScaleShift(array8, outputs, frames);
		XorShift128 xorShift = new XorShift128(seed);
		int inputs = refiner.Inputs;
		float[] array9 = new float[frames * inputs];
		for (int num9 = 0; num9 < frames; num9++)
		{
			Array.Copy(array8, num9 * outputs, array9, num9 * inputs, 41);
			for (int num10 = 0; num10 < 6; num10++)
			{
				array9[num9 * inputs + 41 + num10] = xorShift.Gaussian();
			}
		}
		array8 = refiner.Run(array9, null, frames);
		ScaleShift(array8, outputs, frames);
		float[][] array10 = new float[frames][];
		for (int num11 = 0; num11 < frames; num11++)
		{
			float[] array11 = (array10[num11] = new float[41]);
			for (int num12 = 0; num12 < 41; num12++)
			{
				array11[num12] = low[num12] + array8[num11 * outputs + num12] * (high[num12] - low[num12]);
			}
		}
		return array10;
	}

	private static void ScaleShift(float[] y, int outputs, int frames)
	{
		for (int i = 0; i < frames; i++)
		{
			Span<float> span = y.AsSpan(i * outputs, outputs);
			for (int j = 0; j < 32; j++)
			{
				span[j] = span[j] * span[41] + span[42];
			}
		}
	}

	private static void Taps(float[] x, int frames, int channels, int t, int d, bool causal, Span<float> taps)
	{
		int num = (causal ? (t - 2 * d) : (t - d));
		for (int i = 0; i < 3; i++)
		{
			int num2 = num + i * d;
			Span<float> destination = taps.Slice(i * channels, channels);
			if (num2 < 0 || num2 >= frames)
			{
				destination.Clear();
			}
			else
			{
				x.AsSpan(num2 * channels, channels).CopyTo(destination);
			}
		}
	}
}
