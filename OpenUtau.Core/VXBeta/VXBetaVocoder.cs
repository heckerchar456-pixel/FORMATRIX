using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using NAudio.Dsp;
using NumSharp;
using OpenUtau.Core.Render;
using OpenUtau.Core.Util;
using OpenUtau.Core.V6;

namespace OpenUtau.Core.VXBeta;

public sealed class VXBetaVocoder
{
	private sealed record Layer(float[] Weight, float[] Bias, int In, int Out, int Kernel);

	public const string ModelFile = "3c42c3cdd40e6d27b41f8c0804728d76";

	private const int SampleRate = 32000;

	private const int Hop = 160;

	private const int FftSize = 2048;

	private const int Features = 41;

	private static readonly int[] Upsample = new int[4] { 5, 4, 4, 2 };

	private static readonly int[] UpsampleKernel = new int[4] { 10, 8, 8, 4 };

	private static readonly int[] Dilations = new int[3] { 1, 3, 5 };

	private static readonly int[] DownStride = new int[3] { 2, 4, 4 };

	private static readonly int[] Channels = new int[5] { 256, 128, 64, 32, 16 };

	private static readonly float[,] Unmeasured = new float[5, 37]
	{
		{
			0.00726399f, -0.0108785f, 0.0339214f, -0.0586318f, 0.0421148f, -0.00899859f, -0.00841745f, -0.00144243f, 0.0127403f, -0.0113327f,
			0.00279182f, 0.00650724f, -0.00756966f, 0.00688138f, -0.00249002f, -0.00164768f, 0.00319574f, -0.00294169f, 0.000254557f, -6.55717E-05f,
			-0.00311852f, 0.00143506f, -3.26902E-05f, 0.001982f, -0.00117236f, 0.00230537f, -4.98593E-05f, -0.00033712f, 0.000156972f, -0.000290113f,
			-0.00133735f, -0.000393915f, -0.0124269f, -0.00204244f, -0.00284068f, -0.00667971f, 0.0339049f
		},
		{
			0.00181025f, 0.00720472f, -0.0221227f, 0.0227351f, -0.020143f, 0.026091f, -0.0329115f, 0.0340367f, -0.0185778f, -0.00393543f,
			0.0178915f, -0.0189043f, 0.0146661f, -0.0100549f, 0.0038539f, -6.64641E-05f, -0.000873558f, 0.000686698f, -0.000429372f, -0.000616821f,
			0.00149796f, -0.000891648f, -0.00066555f, 0.000725535f, -0.000461963f, -0.000264489f, 2.67494E-05f, 0.000662931f, 0.00136574f, -0.00295385f,
			0.00224735f, -0.00113332f, 0.00289422f, -0.00146014f, 0.0013405f, -0.00796223f, 0.156355f
		},
		{
			-0.00970959f, 0.0266854f, -0.0388333f, 0.0287822f, -0.0030482f, -0.00731906f, -0.0172799f, 0.0564689f, -0.0619796f, 0.0241114f,
			0.0119147f, -0.0213198f, 0.0196032f, -0.0132766f, 0.00360242f, 0.000727109f, -0.00192042f, 0.00177229f, -0.00183034f, 0.00182175f,
			-0.00114336f, 0.0018047f, -0.000266315f, 0.000102793f, 0.000975764f, 0.000134898f, 0.000165918f, 0.000397772f, 0.00107266f, -0.00236916f,
			0.000853251f, -0.00127541f, 0.000520676f, 0.000613338f, 0.000733373f, -0.00238565f, 0.218478f
		},
		{
			-0.00860221f, -0.0100001f, 0.0452984f, -0.0356364f, 7.94215E-05f, 0.0140534f, -0.00180575f, -0.0203417f, 0.0318235f, -0.0189245f,
			0.000120225f, 0.00747125f, -0.00907378f, 0.00658569f, -0.00225654f, 0.000808432f, -0.000413687f, 0.00160618f, 0.000374283f, -0.000306943f,
			0.000178406f, 0.000291972f, -0.000933133f, -0.00100813f, -0.000755694f, -0.000370999f, -0.00023211f, 0.000190708f, -0.00232841f, 0.00239506f,
			-0.000664075f, 0.00203936f, 0.00498095f, -0.00254442f, 0.0028893f, 0.00909681f, 0.290657f
		},
		{
			0.00918307f, -0.0139821f, -0.0165543f, 0.0411263f, -0.0172548f, -0.0256027f, 0.060907f, -0.0670434f, 0.0329627f, 0.0122029f,
			-0.0333466f, 0.0259956f, -0.0170917f, 0.00950107f, -0.00266149f, 0.000331681f, -7.9013E-05f, -0.00109882f, 0.00146832f, -0.000689701f,
			0.00287275f, -0.00282915f, 0.00216003f, -0.00199748f, 0.00162584f, -0.00200873f, 0.00029895f, -0.00126491f, -0.000330963f, 0.00334906f,
			-0.00106576f, 0.000823988f, 0.00398348f, 0.00582078f, -0.00267695f, 0.00819032f, 0.307903f
		}
	};

	private static readonly ConcurrentDictionary<string, VXBetaVocoder> cache = new ConcurrentDictionary<string, VXBetaVocoder>();

	private readonly Layer pre;

	private readonly Layer source;

	private readonly Layer post;

	private readonly Layer[] ups;

	private readonly Layer[] downs;

	private readonly Layer[][] resblocks;

	private readonly float[] mean;

	private readonly float[] std;

	private static readonly float[][] melFilters = MelFilters(32, 50.0, 15000.0);

	private VXBetaVocoder(JsonElement net, JsonElement stats)
	{
		pre = Read(net.GetProperty("e9c3e7172e5c75b9b0660874b2a3b363"), 41, Channels[0], 7);
		source = Read(net.GetProperty("4875182d79c66d3092d0cc259e4b4d32"), 1, Channels[4], 7);
		post = Read(net.GetProperty("5f4e096d1c339b3a4ee40f6eda925881"), Channels[4], 1, 7);
		JsonElement upList = net.GetProperty("ec37319391f5132feeb42ebdde466462");
		ups = (from i in Enumerable.Range(0, 4)
			select Read(upList[i], Channels[i], Channels[i + 1], UpsampleKernel[i])).ToArray();
		JsonElement downList = net.GetProperty("1ed147218a5c24f490b138a59eeb1ef5");
		downs = (from i in Enumerable.Range(0, 3)
			select Read(downList[i], Channels[4 - i], Channels[3 - i], 2 * DownStride[i])).ToArray();
		JsonElement resList = net.GetProperty("afe076598aa36f61cfe90c0494e8c027");
		resblocks = (from s in Enumerable.Range(0, 4)
			select (from j in Enumerable.Range(0, 3)
				select Read(resList[s][j].GetProperty("207b53c29ce284de7a637e3222e9b029"), Channels[s + 1], Channels[s + 1], 7)).ToArray()).ToArray();
		mean = Tensor(stats.GetProperty("82ca8a9fe215b24030b0fd90f7be8726"));
		std = Tensor(stats.GetProperty("eacc21e168a980ec3cd4227005015bbe"));
		static Layer Read(JsonElement node, int input, int output, int kernel)
		{
			return new Layer(Tensor(node.GetProperty("b6d223d4d7a936f079ac65cfc63a564e")), Tensor(node.GetProperty("cc79fc1a5352851f047bea79c4d54606")), input, output, kernel);
		}
	}

	public static VXBetaVocoder Load(string path)
	{
		return cache.GetOrAdd(Path.GetFullPath(path), (string full) =>
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(Decrypt(File.ReadAllBytes(full)));
			JsonElement rootElement = jsonDocument.RootElement;
			return new VXBetaVocoder(rootElement.GetProperty("825a0624322adf16b4a1d881411e6833"), rootElement.GetProperty("b57f8a2e051081b33fa95d2c2b71a923"));
		});
	}

	public static string FindModel(string? configured, string packageDirectory)
	{
		if (!string.IsNullOrWhiteSpace(configured))
		{
			return Path.GetFullPath(V6Host.ExpandHome(configured), packageDirectory);
		}
		string[] second = new string[5] { "Yamaha", "vx_beta", "VoiceBanks", "model", "3c42c3cdd40e6d27b41f8c0804728d76" };
		return Enumerable.Empty<string>().Prepend(Path.Combine(new string[1] { Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) }.Concat(second).ToArray())).Prepend(Path.Combine(SingletonBase<PathManager>.Inst.RootPath, "V6", "vocoder", "3c42c3cdd40e6d27b41f8c0804728d76"))
			.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("VOCALOID6 EXP 2 needs VX-β 2.0's vocoder. Install VX-β 2.0 and a VX-β voice package that points at it, or set vxbeta_vocoder in v6.yaml.");
	}

	private static byte[] Decrypt(byte[] data)
	{
		if (data.Length < 16 || data[0] != 86 || data[2] != 78 || data[3] != 86)
		{
			throw new InvalidDataException("Not a VX-β vocoder model.");
		}
		uint num = BitConverter.ToUInt32(data, 12);
		uint num2 = 88675123u;
		uint num3 = 362436069u;
		uint num4 = 521288629u;
		int num5 = data.Length - 16;
		byte[] array = new byte[num5];
		int num6 = num5 / 4;
		for (int i = 0; i < num6; i++)
		{
			uint num7 = num2;
			uint num8 = num3;
			uint num9 = num4;
			uint num10 = (num << 11) ^ num;
			num2 = num7 ^ num10 ^ (((num7 >> 11) ^ num10) >> 8);
			BitConverter.TryWriteBytes(array.AsSpan(i * 4), BitConverter.ToUInt32(data, 16 + i * 4) ^ num2);
			num = num8;
			num3 = num9;
			num4 = num7;
		}
		int num11 = num5 - num6 * 4;
		if (num11 > 0)
		{
			uint num12 = 0u;
			for (int j = 0; j < num11; j++)
			{
				num12 |= (uint)(data[16 + num6 * 4 + j] << 8 * j);
			}
			uint num13 = (num << 11) ^ num;
			uint num14 = (((num2 >> 11) ^ num13) >> 8) ^ num13 ^ num2 ^ num12;
			for (int k = 0; k < num11; k++)
			{
				array[num6 * 4 + k] = (byte)(num14 >> 8 * k);
			}
		}
		return array;
	}

	private static float[] Tensor(JsonElement element)
	{
		string? text = element.GetString();
		if (!text.StartsWith("*F32"))
		{
			throw new InvalidDataException("Unexpected VX-β vocoder tensor type.");
		}
		byte[] array = Convert.FromBase64String(text.Substring(4));
		float[] array2 = new float[array.Length / 4];
		Buffer.BlockCopy(array, 0, array2, 0, array.Length);
		return array2;
	}

	public float[] Resynthesize(float[] samples, int sampleRate)
	{
		float[] audio = Resample(samples, sampleRate, 32000);
		(float[][] features, double[] f0) tuple = Analyse(audio);
		float[][] item = tuple.features;
		double[] item2 = tuple.f0;
		float[] array = Resample(Synthesize(item, item2), 32000, sampleRate);
		Array.Resize(ref array, samples.Length);
		return array;
	}

	internal static float[] Resample(float[] samples, int from, int to)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		if (from == to)
		{
			return samples;
		}
		WdlResampler val = new WdlResampler();
		val.SetMode(true, 0, true, 64, 32);
		val.SetFeedMode(true);
		val.SetRates((double)from, (double)to);
		int num = samples.Length + from / 10;
		float[] array = default;
		int num3 = default;
		int num2 = val.ResamplePrepare(num, 1, ref array, ref num3);
		Array.Clear(array, num3, num2);
		Array.Copy(samples, 0, array, num3, samples.Length);
		float[] array2 = new float[(int)Math.Ceiling((double)num * (double)to / (double)from)];
		int val2 = val.ResampleOut(array2, 0, num2, array2.Length, 1);
		Array.Resize(ref array2, Math.Min(val2, (int)Math.Round((double)samples.Length * (double)to / (double)from)));
		return array2;
	}

	private (float[][] features, double[] f0) Analyse(float[] audio)
	{
		double[] array = Worldline.F0(audio, 32000, 5.0, 1);
		Worldline.AnalysisConfig config = Worldline.InitAnalysisConfig(32000, 160, 2048);
		Worldline.WorldAnalysisF0In(ref config, audio, array, out NDArray spEnv, out NDArray ap);
		double[,] sp = (spEnv.ToMuliDimArray<double>() as double[,]) ?? throw new InvalidDataException("Unexpected WORLD output.");
		double[,] ap2 = (ap.ToMuliDimArray<double>() as double[,]) ?? throw new InvalidDataException("Unexpected WORLD output.");
		int num = array.Length;
		int bins = 1025;
		float[][] features = new float[num][];
		Parallel.For(0, num, (int t) =>
		{
			float[] array2 = new float[41];
			for (int i = 0; i < melFilters.Length; i++)
			{
				double num2 = 0.0;
				for (int j = 0; j < bins; j++)
				{
					num2 += sp[t, j] * (double)melFilters[i][j];
				}
				array2[i] = (float)(10.0 * Math.Log10(num2 + 1E-14) - 2.6);
			}
			for (int k = 0; k < 4; k++)
			{
				double num3 = 3000.0 * (double)(k + 1) * 2048.0 / 32000.0;
				int num4 = (int)num3;
				double num5 = 20.0 * Math.Log10(ap2[t, num4]);
				double num6 = 20.0 * Math.Log10(ap2[t, num4 + 1]);
				array2[32 + k] = (float)(num5 + (num6 - num5) * (num3 - (double)num4));
			}
			for (int l = 0; l < 5; l++)
			{
				float num7 = Unmeasured[l, 36];
				for (int m = 0; m < 36; m++)
				{
					num7 += Unmeasured[l, m] * array2[m];
				}
				array2[36 + l] = num7;
			}
			features[t] = array2;
		});
		return (features: features, f0: Continuous(array));
	}

	internal static double[] Continuous(double[] f0)
	{
		int[] array = (from i in Enumerable.Range(0, f0.Length)
			where f0[i] > 0.0
			select i).ToArray();
		if (array.Length == 0)
		{
			return Enumerable.Repeat(220.0, f0.Length).ToArray();
		}
		double[] array2 = new double[f0.Length];
		int num = 0;
		int num2 = 0;
		for (; num < f0.Length; num++)
		{
			for (; num2 + 1 < array.Length && array[num2 + 1] <= num; num2++)
			{
			}
			if (num <= array[0])
			{
				array2[num] = f0[array[0]];
				continue;
			}
			if (num2 + 1 >= array.Length)
			{
				array2[num] = f0[array[^1]];
				continue;
			}
			int num3 = array[num2];
			int num4 = array[num2 + 1];
			array2[num] = f0[num3] + (f0[num4] - f0[num3]) * (double)(num - num3) / (double)(num4 - num3);
		}
		return array2;
	}

	internal float[] Synthesize(float[][] features, double[] f0)
	{
		int num = features.Length;
		float[][] array = new float[41][];
		for (int i = 0; i < 41; i++)
		{
			array[i] = new float[num];
			for (int j = 1; j < num; j++)
			{
				array[i][j] = (features[j - 1][i] - mean[i]) / std[i];
			}
		}
		float[] array2 = Excitation(f0);
		float[][] array3 = Conv(array, pre, 1, 1, 3);
		float[][][] array4 = new float[4][][]
		{
			null,
			null,
			null,
			Conv(new float[1][] { array2 }, source, 1, 1, 3)
		};
		for (int k = 0; k < 3; k++)
		{
			array4[2 - k] = LeakyRelu(Conv(array4[3 - k], downs[k], 1, DownStride[k], DownStride[k] / 2), 0.1f, inPlace: true);
		}
		for (int l = 0; l < 4; l++)
		{
			array3 = ConvTranspose(LeakyRelu(array3, 0.1f), ups[l], Upsample[l]);
			Add(array3, array4[l]);
			foreach (var (layer, num2) in resblocks[l].Zip(Dilations))
			{
				Add(array3, Conv(LeakyRelu(array3, 0.1f), layer, num2, 1, 3 * num2));
			}
		}
		float[] array5 = Conv(LeakyRelu(array3, 0.01f), post, 1, 1, 3)[0];
		for (int m = 0; m < array5.Length; m++)
		{
			array5[m] = MathF.Tanh(array5[m]);
			if (!float.IsFinite(array5[m]))
			{
				array5[m] = 0f;
			}
		}
		return HighPass(array5);
	}

	private static float[] Excitation(double[] f0)
	{
		float[] array = new float[f0.Length * 160];
		Random random = new Random(0);
		double num = 220.0;
		double num2 = 0.0;
		for (int i = 0; i < f0.Length; i++)
		{
			double num3 = Math.Clamp(f0[i], 20.0, 8000.0);
			for (int j = 0; j < 160; j++)
			{
				double num4 = num + (num3 - num) * (double)j / 160.0;
				int num5 = Math.Min((int)(16000.0 / num4), 192);
				double d = Math.PI * 2.0 * num2;
				double num6 = 2.0 * Math.Cos(d);
				double num7 = 1.0;
				double num8 = Math.Cos(d);
				double num9 = 0.0;
				for (int k = 1; k <= num5; k++)
				{
					num9 += num8;
					double num10 = num6 * num8 - num7;
					num7 = num8;
					num8 = num10;
				}
				array[i * 160 + j] = (float)(num9 / 256.0 + Gaussian(random) * 0.003);
				num2 += num4 / 32000.0;
				if (num2 > 1.0)
				{
					num2--;
				}
			}
			num = num3;
		}
		return array;
	}

	private static double Gaussian(Random random)
	{
		return Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(Math.PI * 2.0 * random.NextDouble());
	}

	private static float[][] Conv(float[][] input, Layer layer, int dilation, int stride, int padding)
	{
		int length = input[0].Length;
		int outLength = (length + 2 * padding - dilation * (layer.Kernel - 1) - 1) / stride + 1;
		float[][] output = new float[layer.Out][];
		Parallel.For(0, layer.Out, (int o) =>
		{
			float[] array = new float[outLength];
			Array.Fill(array, layer.Bias[o]);
			for (int i = 0; i < layer.In; i++)
			{
				float[] array2 = input[i];
				for (int j = 0; j < layer.Kernel; j++)
				{
					float num = layer.Weight[(o * layer.In + i) * layer.Kernel + j];
					int num2 = j * dilation - padding;
					int num3 = Math.Max(0, (-num2 + stride - 1) / stride);
					int num4 = Math.Min(outLength, (length - 1 - num2) / stride + 1);
					if (stride == 1)
					{
						Axpy(num, array2.AsSpan(num3 + num2, num4 - num3), array.AsSpan(num3, num4 - num3));
					}
					else
					{
						for (int k = num3; k < num4; k++)
						{
							array[k] += num * array2[k * stride + num2];
						}
					}
				}
			}
			output[o] = array;
		});
		return output;
	}

	private static float[][] ConvTranspose(float[][] input, Layer layer, int stride)
	{
		int length = input[0].Length;
		int outLength = length * stride;
		int crop = (layer.Kernel - stride) / 2;
		float[][] output = new float[layer.Out][];
		Parallel.For(0, layer.Out, (int o) =>
		{
			float[] array = new float[outLength];
			Array.Fill(array, layer.Bias[o]);
			for (int i = 0; i < layer.In; i++)
			{
				float[] array2 = input[i];
				for (int j = 0; j < layer.Kernel; j++)
				{
					float num = layer.Weight[(i * layer.Out + o) * layer.Kernel + j];
					int num2 = j - crop;
					for (int k = 0; k < length; k++)
					{
						int num3 = k * stride + num2;
						if ((uint)num3 < (uint)outLength)
						{
							array[num3] += num * array2[k];
						}
					}
				}
			}
			output[o] = array;
		});
		return output;
	}

	private static void Axpy(float w, ReadOnlySpan<float> x, Span<float> y)
	{
		int i = 0;
		if (Vector.IsHardwareAccelerated)
		{
			Vector<float> vector = new Vector<float>(w);
			for (; i <= x.Length - Vector<float>.Count; i += Vector<float>.Count)
			{
				(new Vector<float>((ReadOnlySpan<float>)y.Slice(i)) + vector * new Vector<float>(x.Slice(i))).CopyTo(y.Slice(i));
			}
		}
		for (; i < x.Length; i++)
		{
			y[i] += w * x[i];
		}
	}

	private static float[][] LeakyRelu(float[][] input, float slope, bool inPlace = false)
	{
		float[][] array = (inPlace ? input : new float[input.Length][]);
		for (int i = 0; i < input.Length; i++)
		{
			float[] array2 = input[i];
			float[] array3 = (inPlace ? array2 : new float[array2.Length]);
			for (int j = 0; j < array2.Length; j++)
			{
				array3[j] = ((array2[j] < 0f) ? (array2[j] * slope) : array2[j]);
			}
			array[i] = array3;
		}
		return array;
	}

	private static void Add(float[][] target, float[][] addend)
	{
		for (int i = 0; i < target.Length; i++)
		{
			int num = Math.Min(target[i].Length, addend[i].Length);
			for (int j = 0; j < num; j++)
			{
				target[i][j] += addend[i][j];
			}
		}
	}

	private static float[] HighPass(float[] input)
	{
		double num = Math.Tan(0.001963495408493621);
		double num2 = Math.Sqrt(2.0);
		double num3 = 1.0 / (1.0 + num * num2 + num * num);
		double num4 = 2.0 * (num * num - 1.0) * num3;
		double num5 = (1.0 - num * num2 + num * num) * num3;
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double num9 = 0.0;
		float[] array = new float[input.Length];
		for (int i = 0; i < input.Length; i++)
		{
			double num10 = input[i];
			double num11 = num3 * (num10 - 2.0 * num6 + num7) - num4 * num8 - num5 * num9;
			num7 = num6;
			num6 = num10;
			num9 = num8;
			num8 = num11;
			array[i] = (float)num11;
		}
		return array;
	}

	private static float[][] MelFilters(int count, double fmin, double fmax)
	{
		double low = ToMel(fmin);
		double high = ToMel(fmax);
		double[] array = (from i in Enumerable.Range(0, count + 2)
			select ToHz(low + (high - low) * (double)i / (double)(count + 1))).ToArray();
		int num = 1025;
		float[][] array2 = new float[count][];
		for (int num2 = 0; num2 < count; num2++)
		{
			array2[num2] = new float[num];
			double num3 = 2.0 / (array[num2 + 2] - array[num2]);
			for (int num4 = 0; num4 < num; num4++)
			{
				double num5 = (double)num4 * 32000.0 / 2048.0;
				double val = (num5 - array[num2]) / (array[num2 + 1] - array[num2]);
				double val2 = (array[num2 + 2] - num5) / (array[num2 + 2] - array[num2 + 1]);
				array2[num2][num4] = (float)(Math.Max(0.0, Math.Min(val, val2)) * num3);
			}
		}
		return array2;
		static double ToHz(double mel)
		{
			if (!(mel < 15.0))
			{
				return 1000.0 * Math.Exp((mel - 15.0) * Math.Log(6.4) / 27.0);
			}
			return mel * 200.0 / 3.0;
		}
		static double ToMel(double hz)
		{
			if (!(hz < 1000.0))
			{
				return 15.0 + Math.Log(hz / 1000.0) * 27.0 / Math.Log(6.4);
			}
			return hz * 3.0 / 200.0;
		}
	}
}
