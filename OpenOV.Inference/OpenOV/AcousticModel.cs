using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace OpenOV;

public sealed class AcousticModel
{
	private sealed class Dense
	{
		private readonly PackedMatrix w;

		private readonly float[] b;

		public readonly int Rows;

		public readonly int Cols;

		public Dense(JsonElement node, int rows, int cols)
			: this(ModelFile.Floats(node.GetProperty("30c16498ff30815c43d58f610a91f938")), ModelFile.Floats(node.GetProperty("c169d8ef47cc23f097ff312d08a6f829")), rows, cols)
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

	private sealed class Conv
	{
		private readonly Dense dense;

		private readonly int inputs;

		private readonly int kernel;

		private readonly int dilation;

		private readonly bool causal;

		public int Outputs => dense.Rows;

		public Conv(JsonElement node, int outputs, int inputs, int kernel, int dilation, bool causal)
		{
			float[] array = ModelFile.Floats(node.GetProperty("30c16498ff30815c43d58f610a91f938"));
			float[] array2 = new float[array.Length];
			for (int i = 0; i < outputs; i++)
			{
				for (int j = 0; j < kernel; j++)
				{
					for (int k = 0; k < inputs; k++)
					{
						array2[(i * kernel + j) * inputs + k] = array[(i * inputs + k) * kernel + j];
					}
				}
			}
			dense = new Dense(array2, ModelFile.Floats(node.GetProperty("c169d8ef47cc23f097ff312d08a6f829")), outputs, kernel * inputs);
			this.inputs = inputs;
			this.kernel = kernel;
			this.dilation = dilation;
			this.causal = causal;
		}

		public void Apply(float[] x, int frames, int t, Span<float> taps, Span<float> y)
		{
			int num = (causal ? (t - (kernel - 1) * dilation) : (t - kernel / 2 * dilation));
			for (int i = 0; i < kernel; i++)
			{
				int num2 = num + i * dilation;
				Span<float> destination = taps.Slice(i * inputs, inputs);
				if (num2 < 0 || num2 >= frames)
				{
					destination.Clear();
				}
				else
				{
					x.AsSpan(num2 * inputs, inputs).CopyTo(destination);
				}
			}
			dense.Apply(taps, y);
		}
	}

	private sealed class WaveNet
	{
		private const string Pre = "c0bed1538c8ef70693414f0686cf5895";

		private const string Layers = "bbee70ae199728effffe9c6c617fb003";

		private const string ConvKey = "0a08c6f41140a73c33dd906627e0ba22";

		private const string ResSkip = "1385acebbf59f6b88dfc81a8119e4831";

		private const string Cond = "9447d7ed2eb03043221219338a67b87a";

		private const string Post = "6a581d53c99681a4eb8b78693eb67a69";

		private readonly int hidden;

		private readonly Dense pre;

		private readonly Dense post;

		private readonly Dense final;

		private readonly Conv[] conv;

		private readonly Dense[] resSkip;

		private readonly Dense[] cond;

		public WaveNet(JsonElement section, int inputs, int hidden, int outputs, int layers, int cycle, int conditions)
		{
			this.hidden = hidden;
			pre = new Dense(section.GetProperty("c0bed1538c8ef70693414f0686cf5895"), hidden, inputs);
			JsonElement[] source = section.GetProperty("bbee70ae199728effffe9c6c617fb003").EnumerateArray().ToArray();
			conv = source.Select((JsonElement e, int i) => new Conv(e.GetProperty("0a08c6f41140a73c33dd906627e0ba22"), 2 * hidden, hidden, 3, 1 << i % cycle, causal: false)).ToArray();
			resSkip = source.Select((JsonElement e) => new Dense(e.GetProperty("1385acebbf59f6b88dfc81a8119e4831"), 2 * hidden, hidden)).ToArray();
			cond = source.Select((JsonElement e) => new Dense(e.GetProperty("9447d7ed2eb03043221219338a67b87a"), 2 * hidden, conditions)).ToArray();
			post = new Dense(section.GetProperty("6a581d53c99681a4eb8b78693eb67a69"), hidden, hidden);
			final = new Dense(section.GetProperty("1385acebbf59f6b88dfc81a8119e4831"), outputs, hidden);
		}

		public float[] Run(float[] x, float[] g, int frames)
		{
			int H = hidden;
			float[] array = pre.Apply(x, frames);
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = MathF.Max(array[i], 0f);
			}
			float[] skip = new float[frames * H];
			for (int j = 0; j < conv.Length; j++)
			{
				float[] next = new float[frames * H];
				float[] source = array;
				int layer = j;
				Parallel.For(0, frames, () => (taps: new float[3 * H], a: new float[2 * H], c: new float[2 * H], z: new float[H], r: new float[2 * H]), (int t, ParallelLoopState _, (float[] taps, float[] a, float[] c, float[] z, float[] r) s) =>
				{
					conv[layer].Apply(source, frames, t, s.taps, s.a);
					cond[layer].Apply(g.AsSpan(t * cond[layer].Cols, cond[layer].Cols), s.c);
					for (int k = 0; k < 2 * H; k++)
					{
						s.a[k] = Math.Clamp(s.a[k] + s.c[k], -8f, 8f);
					}
					for (int l = 0; l < H; l++)
					{
						s.z[l] = NativeMath.Sigmoid(s.a[l]) * NativeMath.Tanh(s.a[H + l]);
					}
					resSkip[layer].Apply(s.z, s.r);
					for (int m = 0; m < H; m++)
					{
						next[t * H + m] = (source[t * H + m] + s.r[m]) * 0.70710677f;
						skip[t * H + m] += s.r[H + m];
					}
					return s;
				}, ((float[] taps, float[] a, float[] c, float[] z, float[] r) _) =>
				{
				});
				array = next;
			}
			float num = 1f / MathF.Sqrt(conv.Length);
			for (int num2 = 0; num2 < skip.Length; num2++)
			{
				skip[num2] *= num;
			}
			float[] array2 = post.Apply(skip, frames);
			for (int num3 = 0; num3 < array2.Length; num3++)
			{
				array2[num3] = MathF.Max(array2[num3], 0f);
			}
			return final.Apply(array2, frames);
		}
	}

	private sealed class Coupling
	{
		private const string Pre = "eedbb0e6fd15547ef093d893e7cf42f8";

		private const string Net = "9e4170a67e795e687b0df130d8086421";

		private const string LayerList = "987646cc1b7b3d17fdb85ccaeaed092e";

		private const string In = "4fd7be386f8043b7cdcf1e69d16579c8";

		private const string ResSkip = "830bb9b50d0881b9373eb1baa7bf7313";

		private const string Cond = "6eaa6d5161e42effbaa006bb0cd3f587";

		private const string Post = "dcef88c51681aa4ed5dee8a40b692534";

		private const int Half = 96;

		private const int H = 96;

		private readonly Dense pre;

		private readonly Dense cond;

		private readonly Dense post;

		private readonly Conv[] input;

		private readonly Dense[] resSkip;

		public Coupling(JsonElement section)
		{
			pre = new Dense(section.GetProperty("eedbb0e6fd15547ef093d893e7cf42f8"), 96, 96);
			JsonElement property = section.GetProperty("9e4170a67e795e687b0df130d8086421");
			JsonElement[] layers = property.GetProperty("987646cc1b7b3d17fdb85ccaeaed092e").EnumerateArray().ToArray();
			input = layers.Select((JsonElement l) => new Conv(l.GetProperty("4fd7be386f8043b7cdcf1e69d16579c8"), 192, 96, 5, 1, causal: true)).ToArray();
			resSkip = layers.Select((JsonElement l, int i) => new Dense(l.GetProperty("830bb9b50d0881b9373eb1baa7bf7313"), (i < layers.Length - 1) ? 192 : 96, 96)).ToArray();
			cond = new Dense(property.GetProperty("6eaa6d5161e42effbaa006bb0cd3f587"), 192 * layers.Length, 16);
			post = new Dense(section.GetProperty("dcef88c51681aa4ed5dee8a40b692534"), 96, 96);
		}

		public void Reverse(float[] z, float[] g, int frames)
		{
			float[] gc = new float[cond.Rows];
			cond.Apply(g, gc);
			float[] array = new float[frames * 96];
			for (int i = 0; i < frames; i++)
			{
				Array.Copy(z, i * 192, array, i * 96, 96);
			}
			float[] array2 = pre.Apply(array, frames);
			float[] output = new float[frames * 96];
			for (int j = 0; j < input.Length; j++)
			{
				float[] source = array2;
				float[] next = ((j < input.Length - 1) ? new float[frames * 96] : null);
				int layer = j;
				Parallel.For(0, frames, () => (taps: new float[480], a: new float[192], acts: new float[96], r: new float[192]), (int t, ParallelLoopState _, (float[] taps, float[] a, float[] acts, float[] r) s) =>
				{
					input[layer].Apply(source, frames, t, s.taps, s.a);
					for (int k = 0; k < 192; k++)
					{
						s.a[k] = Math.Clamp(s.a[k] + gc[layer * 2 * 96 + k], -8f, 8f);
					}
					for (int l = 0; l < 96; l++)
					{
						s.acts[l] = NativeMath.Tanh(s.a[l]) * NativeMath.Sigmoid(s.a[96 + l]);
					}
					Span<float> y = s.r.AsSpan(0, resSkip[layer].Rows);
					resSkip[layer].Apply(s.acts, y);
					if (next != null)
					{
						for (int m = 0; m < 96; m++)
						{
							next[t * 96 + m] = source[t * 96 + m] + y[m];
							output[t * 96 + m] += y[96 + m];
						}
					}
					else
					{
						for (int n = 0; n < 96; n++)
						{
							output[t * 96 + n] += y[n];
						}
					}
					return s;
				}, ((float[] taps, float[] a, float[] acts, float[] r) _) =>
				{
				});
				if (next != null)
				{
					array2 = next;
				}
			}
			float[] array3 = post.Apply(output, frames);
			for (int num = 0; num < frames; num++)
			{
				for (int num2 = 0; num2 < 96; num2++)
				{
					z[num * 192 + 96 + num2] -= array3[num * 96 + num2];
				}
			}
		}
	}

	private sealed class Control
	{
		private const string PreKey = "6c7ae0d43872af976a10197789ea1a4f";

		private const string LayerList = "987646cc1b7b3d17fdb85ccaeaed092e";

		private const string Final = "eab00536122b0de72350abcff81148a3";

		private const int H = 64;

		private readonly Dense pre;

		private readonly Dense final;

		private readonly Conv[] layers;

		private readonly float[] speaker;

		public Control(JsonElement weights)
		{
			pre = new Dense(weights.GetProperty("6c7ae0d43872af976a10197789ea1a4f"), 64, 35);
			layers = weights.GetProperty("987646cc1b7b3d17fdb85ccaeaed092e").EnumerateArray().Select((JsonElement l, int i) => new Conv(l, 64, 64, 3, 1 << i % 4, causal: true))
				.ToArray();
			final = new Dense(weights.GetProperty("eab00536122b0de72350abcff81148a3"), 1, 64);
			speaker = ModelFile.Floats(weights.GetProperty("0008a48131e25653652fa2cf9068b033").GetProperty("30c16498ff30815c43d58f610a91f938")).AsSpan(0, 2).ToArray();
		}

		public float[] Run(float[] content, float[] pitch, int frames)
		{
			float[] array = new float[frames * 35];
			for (int i = 0; i < frames; i++)
			{
				Array.Copy(content, i * 32, array, i * 35, 32);
				array[i * 35 + 32] = pitch[i];
				array[i * 35 + 33] = speaker[0];
				array[i * 35 + 34] = speaker[1];
			}
			float[] array2 = pre.Apply(array, frames);
			Conv[] array3 = layers;
			foreach (Conv layer in array3)
			{
				float[] next = new float[frames * 64];
				float[] source = array2;
				Parallel.For(0, frames, () => new float[192], (int t, ParallelLoopState _, float[] taps) =>
				{
					Span<float> y = next.AsSpan(t * 64, 64);
					layer.Apply(source, frames, t, taps, y);
					for (int k = 0; k < 64; k++)
					{
						if (y[k] < 0f)
						{
							y[k] *= 0.2f;
						}
					}
					return taps;
				}, (float[] _) =>
				{
				});
				array2 = next;
			}
			return final.Apply(array2, frames);
		}
	}

	private sealed class PolarGaussian
	{
		private readonly uint[] mt = new uint[624];

		private int index = 624;

		private float? spare;

		public PolarGaussian(uint seed)
		{
			mt[0] = seed;
			for (uint num = 1u; num < 624; num++)
			{
				mt[num] = 1812433253 * (mt[num - 1] ^ (mt[num - 1] >> 30)) + num;
			}
		}

		private uint NextWord()
		{
			if (index >= 624)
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

		public float Next()
		{
			float? num = spare;
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				spare = null;
				return valueOrDefault;
			}
			float num2;
			float num3;
			float num4;
			do
			{
				num2 = (float)(NextWord() >> 8) * 5.9604645E-08f * 2f - 1f;
				num3 = (float)(NextWord() >> 8) * 5.9604645E-08f * 2f - 1f;
				num4 = num2 * num2 + num3 * num3;
			}
			while (num4 >= 1f || num2 == 0f || num3 == 0f);
			float num5 = MathF.Sqrt(-2f * MathF.Log(num4) / num4);
			spare = num3 * num5;
			return num2 * num5;
		}
	}

	public const int Features = 40;

	public const int Latent = 192;

	public const int Embedding = 16;

	public const int Conditions = 9;

	public const int Width = 217;

	private const string Core = "5be3f5d6495f68286523e230e2d0d9a4";

	private const string ControlSection = "3b4c84865651c9d431c9ee873790add3";

	private const string Prior = "b4a5a1d9f51f573d714597f1e5e64f17";

	private const string PriorIn = "4e413d16b05c7ba59548be3cc297e532";

	private const string PriorNet = "6dbe9f75292d82b3cc6c57bd65089b20";

	private const string PriorStats = "06c2415bac68d57801fa282fd7f3e4cb";

	private const string Flow = "e0e43db818c66ddb9b1279d34cda58bf";

	private const string Flows = "0c985aabc10c01b43408d0ff53115804";

	private const string SpeakerTable = "0008a48131e25653652fa2cf9068b033";

	private const string PowerTable = "cac4b5706bf45852e032b539d4f7c6ea";

	private const string Loudness = "a03da9dcf2cbd642fb8c70ef1abf1622";

	private const string Config = "a4ba655a061e6151f80574e6088492a0";

	private const string NoiseScale = "613c506530482141c881df8dd2539ba4";

	private const string PitchRange = "6b78ce9af1743762545fa180158733ea";

	private const string PitchRangeValues = "1982036396871edbf206dbde09710e55";

	private const string PitchFloor = "c141aee69982d610c6c43015916db111";

	private const string ControlWeights = "bf8f726db227c3948fa85a567d9f2151";

	private const float PitchCeiling = 1200f;

	private const float RestPowerOffset = -0.1f;

	private readonly Dense priorIn;

	private readonly Dense priorStats;

	private readonly WaveNet prior;

	private readonly Coupling[] flows;

	private readonly Control control;

	private readonly float[] speakers;

	private readonly float[] powerTable;

	private readonly float noiseScale;

	private readonly float pitchFloor;

	public int Speakers => speakers.Length / 16;

	public float[] LoudnessDb { get; }

	public AcousticModel(ModelFile file)
	{
		JsonElement root = file.Root;
		JsonElement property = root.GetProperty("5be3f5d6495f68286523e230e2d0d9a4");
		JsonElement property2 = property.GetProperty("b4a5a1d9f51f573d714597f1e5e64f17");
		priorIn = new Dense(property2.GetProperty("4e413d16b05c7ba59548be3cc297e532"), 96, 32);
		prior = new WaveNet(property2.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20"), 96, 128, 96, 6, 4, 9);
		priorStats = new Dense(property2.GetProperty("06c2415bac68d57801fa282fd7f3e4cb"), 384, 96);
		flows = (from s in property.GetProperty("e0e43db818c66ddb9b1279d34cda58bf").GetProperty("0c985aabc10c01b43408d0ff53115804").EnumerateArray()
			select new Coupling(s)).Reverse().ToArray();
		speakers = ModelFile.Floats(property.GetProperty("0008a48131e25653652fa2cf9068b033").GetProperty("30c16498ff30815c43d58f610a91f938"));
		powerTable = ModelFile.Floats(property.GetProperty("cac4b5706bf45852e032b539d4f7c6ea").GetProperty("30c16498ff30815c43d58f610a91f938"));
		LoudnessDb = ModelFile.Floats(property.GetProperty("a03da9dcf2cbd642fb8c70ef1abf1622"));
		control = new Control(root.GetProperty("3b4c84865651c9d431c9ee873790add3").GetProperty("bf8f726db227c3948fa85a567d9f2151"));
		noiseScale = root.GetProperty("a4ba655a061e6151f80574e6088492a0").GetProperty("613c506530482141c881df8dd2539ba4").GetSingle();
		pitchFloor = root.GetProperty("6b78ce9af1743762545fa180158733ea").GetProperty("1982036396871edbf206dbde09710e55").GetProperty("c141aee69982d610c6c43015916db111")
			.GetSingle();
	}

	public float[] SpeakerEmbedding(int speaker, int speakerB = -1, float blend = 0f)
	{
		float[] array = speakers.AsSpan(Math.Clamp(speaker, 0, Speakers - 1) * 16, 16).ToArray();
		if (speakerB < 0)
		{
			return array;
		}
		Span<float> span = speakers.AsSpan(Math.Min(speakerB, Speakers - 1) * 16, 16);
		for (int i = 0; i < 16; i++)
		{
			array[i] = blend * span[i] + (1f - blend) * array[i];
		}
		return array;
	}

	public float[] Run(float[] features, float[] cents, int[] phonemes, float[] control, float[] embedding, out float[] levelDb, bool noise = true, int pad = 64)
	{
		int frames = cents.Length;
		int num = frames + 2 * pad;
		float[] array = new float[num * 32];
		float[] array2 = new float[num];
		float[] array3 = new float[num];
		for (int i = 0; i < num; i++)
		{
			int num2 = Src(i);
			Array.Copy(features, num2 * 40, array, i * 32, 32);
			array2[i] = Math.Clamp((Math.Clamp(cents[num2], pitchFloor, 1200f) + 3600f) / 4800f, 0f, 1f);
		}
		float[] array4 = this.control.Run(array, array2, num);
		levelDb = new float[frames];
		for (int j = 0; j < num; j++)
		{
			int num3 = Src(j);
			float num4 = (control[num3] + 1f) * 0.5f - 0.65f;
			num4 = ((num4 < 0f) ? (num4 * 0.12f / 0.65f) : (num4 * 0.06f / 0.35f));
			if (j >= pad && j < pad + frames)
			{
				levelDb[j - pad] = -50f * (Math.Clamp(array4[j], 0f, 1f) - array4[j] + num4);
			}
			float num5 = Math.Clamp(array4[j] + num4, 0f, 1f);
			int num6 = phonemes[num3];
			if ((uint)num6 <= 1u)
			{
				num5 = Math.Clamp(num5 + -0.1f, 0f, 1f);
			}
			array3[j] = num5;
		}
		float[] array5 = new float[num * 9];
		for (int k = 0; k < num; k++)
		{
			array5[k * 9] = array2[k];
			int num7 = Math.Clamp((int)MathF.Floor(50f * array3[k]), 0, 49);
			Array.Copy(powerTable, num7 * 8, array5, k * 9 + 1, 8);
		}
		float[] array6 = priorIn.Apply(array, num);
		for (int l = 0; l < array6.Length; l++)
		{
			float num8 = array6[l] * MathF.Sqrt(96f);
			array6[l] = ((num8 < 0f) ? (num8 * 0.1f) : num8);
		}
		float[] array7 = priorStats.Apply(prior.Run(array6, array5, num), num);
		float[] array8 = new float[num * 192];
		PolarGaussian polarGaussian = ((noise && noiseScale > 0f) ? new PolarGaussian(1515852340u) : null);
		for (int m = 0; m < num; m++)
		{
			for (int n = 0; n < 192; n++)
			{
				float num9 = array7[m * 2 * 192 + n];
				array8[m * 192 + n] = ((polarGaussian == null || m < pad) ? num9 : (num9 + MathF.Exp(array7[m * 2 * 192 + 192 + n]) * noiseScale * polarGaussian.Next()));
			}
		}
		Coupling[] array9 = flows;
		foreach (Coupling coupling in array9)
		{
			for (int num10 = 0; num10 < num; num10++)
			{
				array8.AsSpan(num10 * 192, 192).Reverse();
			}
			coupling.Reverse(array8, embedding, num);
		}
		float[] array10 = new float[frames * 217];
		for (int num11 = 0; num11 < frames; num11++)
		{
			int num12 = num11 + pad;
			Array.Copy(array8, num12 * 192, array10, num11 * 217, 192);
			Array.Copy(array5, num12 * 9, array10, num11 * 217 + 192, 9);
			Array.Copy(embedding, 0, array10, num11 * 217 + 192 + 9, 16);
		}
		return array10;
		int Src(int t)
		{
			return Math.Clamp(t - pad, 0, frames - 1);
		}
	}
}
