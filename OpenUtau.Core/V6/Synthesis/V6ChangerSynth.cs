using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using FftFlat;
using OpenUtau.Core.VXBeta;

namespace OpenUtau.Core.V6.Synthesis;

public sealed class V6ChangerSynth
{
	private const int Rate = 32000;

	private const int Hop = 160;

	private const int TrackDelay = 736;

	private const int Interpolation = 160;

	private const int PitchDelay = 5472;

	private const int OscillatorAhead = 160;

	private const int LoudnessDelay = 31;

	private const int ContentWarmup = 63;

	private const int Latency = 6752;

	private const int History = 2048;

	private const int OmnivocalLatency = 5760;

	private const float InitialPitchHz = 220f;

	private const float MaxGain = 15.848932f;

	private const float TrackerLowCents = -4800f;

	private const float TrackerHighCents = 3000f;

	private const string ContentKey = "a0e48b3fc89b71b109aa70bddfbe73c3";

	private const string InputRangeKey = "663e372821be27854f129e3e270c807d";

	private const string TrackerKey = "5ec490efa0f1012f39e7f5b278355561";

	private const string TrackerAnalysesKey = "efac4f196b7d128073708568c197e1ea";

	private const string TrackerRangeKey = "32ab53aed4335591e7c0a9e356af85b8";

	private const string FftKey = "fe5a87305ad531ba48bd8af9add4af17";

	private const string FallKey = "2698bb71b06ed3650f3559c11a34059d";

	private static readonly (float hz, float db)[] aWeighting = new (float, float)[34]
	{
		(10f, -70.4f),
		(12.5f, -63.4f),
		(16f, -56.7f),
		(20f, -50.5f),
		(25f, -44.7f),
		(31.5f, -39.4f),
		(40f, -34.6f),
		(50f, -30.2f),
		(63f, -26.2f),
		(80f, -22.5f),
		(100f, -19.1f),
		(125f, -16.1f),
		(160f, -13.4f),
		(200f, -10.9f),
		(250f, -8.6f),
		(315f, -6.6f),
		(400f, -4.8f),
		(500f, -3.2f),
		(630f, -1.9f),
		(800f, -0.8f),
		(1000f, 0f),
		(1250f, 0.6f),
		(1600f, 1f),
		(2000f, 1.2f),
		(2500f, 1.3f),
		(3150f, 1.2f),
		(4000f, 1f),
		(5000f, 0.5f),
		(6300f, -0.1f),
		(8000f, -1.1f),
		(10000f, -2.5f),
		(12500f, -4.3f),
		(16000f, -6.6f),
		(20000f, -9.3f)
	};

	private static readonly float[] inputEdges = FrameSynth.Edges(80, 50f, 15000f, null);

	private static readonly float[] inputWindow = Hann(1024, 0, 2f);

	private static readonly float[] loudnessWindow = Hann(1024, 0, 0f);

	private static readonly float[] loudnessWeights = AWeights(1024);

	private readonly JsonElement timbre;

	private readonly OmnivocalModel? omnivocal;

	private readonly VXBetaVocoder? vocoder;

	private readonly int speaker;

	private readonly GatedStack content;

	private readonly GatedStack tracker;

	private readonly float[] inputMax;

	private readonly (int fft, float[] edges, float[] window, float[] max)[] trackerAnalyses;

	public V6ChangerSynth(V6ModelFile timbre, V6ModelFile vpn2, int npIdx, VXBetaVocoder? vocoder = null)
	{
		this.timbre = timbre.Root;
		if (OmnivocalModel.Is(timbre))
		{
			omnivocal = new OmnivocalModel(timbre);
			this.vocoder = vocoder ?? throw new ArgumentNullException("vocoder", "omnivocal voices need the VHNV vocoder.");
		}
		JsonElement jsonElement = omnivocal?.Frontend ?? timbre.Root;
		speaker = npIdx & 0xFF;
		content = new GatedStack(jsonElement.GetProperty("a0e48b3fc89b71b109aa70bddfbe73c3"), 84, 64, 40);
		inputMax = V6ModelFile.Floats(jsonElement.GetProperty("663e372821be27854f129e3e270c807d")[1]);
		tracker = new GatedStack(vpn2.Root.GetProperty("5ec490efa0f1012f39e7f5b278355561"), 192, 128, 2);
		float[][] maxima = vpn2.Root.GetProperty("32ab53aed4335591e7c0a9e356af85b8")[1].EnumerateArray().Select(V6ModelFile.Floats).ToArray();
		trackerAnalyses = vpn2.Root.GetProperty("efac4f196b7d128073708568c197e1ea").EnumerateArray().Select((JsonElement config, int i) =>
		{
			int @int = config.GetProperty("fe5a87305ad531ba48bd8af9add4af17").GetInt32();
			int fall = (config.TryGetProperty("2698bb71b06ed3650f3559c11a34059d", out var value) ? value.GetInt32() : 0);
			return (fft: @int, FrameSynth.Edges(config), Hann(@int, fall, 2f), maxima[i]);
		})
			.ToArray();
	}

	public float[] Convert(float[] samples, int sampleRate, float shiftCents)
	{
		float[] array = VXBetaVocoder.Resample(samples, sampleRate, 32000);
		float[] stream = new float[2208 + array.Length + 6752 + 160];
		array.CopyTo(stream, 2208);
		int num = (stream.Length - 2048) / 160;
		(float[] f0, float[] periodicity) tuple = Track(stream, num);
		float[] item = tuple.f0;
		float[] item2 = tuple.periodicity;
		float[] bands = new float[(63 + num) * 84];
		for (int i = 0; i < 63; i++)
		{
			Array.Fill(bands, -1f, i * 84, 80);
		}
		float[] loudness = new float[num];
		Parallel.For(0, num, () =>
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_0019: Expected Obj, but got Unknown
			return (fft: new RealFourierTransform(1024), buffer: new double[1026]);
		}, (int k, ParallelLoopState _, (RealFourierTransform fft, double[] buffer) s) =>
		{
			int end = 2048 + k * 160;
			float[] array7 = FrameDecoder.BandAnalysis(Magnitudes(s.fft, s.buffer, stream, end, inputWindow), inputEdges, 1024, addFloor: false);
			for (int j = 0; j < 80; j++)
			{
				float num7 = (float.IsFinite(array7[j]) ? array7[j] : (-140f));
				bands[(63 + k) * 84 + j] = 2f * (num7 + 140f) / (inputMax[j] + 140f) - 1f;
			}
			loudness[k] = Loudness(s.fft, s.buffer, stream, end);
			return s;
		}, ((RealFourierTransform fft, double[] buffer) _) =>
		{
		});
		float[] encoded = content.Run(bands, 63 + num);
		float[] warmFeatures = encoded.AsSpan(2480, 40).ToArray();
		float[][] features = (from k in Enumerable.Range(0, num)
			select encoded.AsSpan((63 + k) * 40, 40).ToArray()).ToArray();
		(float[] cents, float[] oscillatorHz) tuple2 = Pitch(item, item2, num, shiftCents);
		float[] item3 = tuple2.cents;
		float[] item4 = tuple2.oscillatorHz;
		float[] array2 = new float[num];
		float[] array3 = Enumerable.Repeat(-1f, 32).ToArray();
		for (int num2 = 0; num2 < num; num2++)
		{
			array2[num2] = ((num2 == 0) ? 0f : array3[(num2 - 31 + 31 + 1) % 32]);
			array3[num2 % 32] = loudness[num2];
		}
		float[] array4 = new float[array.Length];
		if (omnivocal != null)
		{
			float[] array5 = Omnivocal(features, item3);
			for (int num3 = 0; num3 < array4.Length; num3++)
			{
				array4[num3] = array5[num3 + 5760];
			}
		}
		else
		{
			(float[] harmonic, float[] noise) tuple3 = new FrameSynth(timbre, speaker).RunChanger(warmFeatures, features, item3, array2, item4);
			float[] item5 = tuple3.harmonic;
			float[] item6 = tuple3.noise;
			for (int num4 = 0; num4 < array4.Length; num4++)
			{
				array4[num4] = item5[num4 + 6752] + item6[num4 + 6752];
			}
		}
		float[] array6 = VXBetaVocoder.Resample(array4, 32000, sampleRate);
		Array.Resize(ref array6, samples.Length);
		float num5 = MathF.Min(15.848932f, Rms(samples) / MathF.Max(Rms(array6), float.Epsilon));
		for (int num6 = 0; num6 < array6.Length; num6++)
		{
			array6[num6] = Math.Clamp(array6[num6] * num5, -1f, 1f);
		}
		return array6;
	}

	private float[] Omnivocal(float[][] features, float[] cents)
	{
		int num = features.Length;
		float[] array = new float[num * 40];
		for (int i = 0; i < num; i++)
		{
			features[i].CopyTo(array, i * 40);
		}
		double[] f = cents.Select((float c) => 440.0 * Math.Pow(2.0, (double)c / 1200.0)).ToArray();
		return vocoder.Synthesize(omnivocal.Run(array, num, cents, speaker), f);
	}

	private (float[] f0, float[] periodicity) Track(float[] stream, int frames)
	{
		float[] x = new float[frames * 192];
		Parallel.For(0, frames, () => trackerAnalyses.Select(((int fft, float[] edges, float[] window, float[] max) a) =>
		{
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Expected Obj, but got Unknown
			return (fft: new RealFourierTransform(a.fft), buffer: new double[a.fft + 2]);
		}).ToArray(), (int k, ParallelLoopState _, (RealFourierTransform fft, double[] buffer)[] s) =>
		{
			int num3 = k * 192;
			for (int i = 0; i < trackerAnalyses.Length; i++)
			{
				(int fft, float[] edges, float[] window, float[] max) tuple = trackerAnalyses[i];
				int item = tuple.fft;
				float[] item2 = tuple.edges;
				float[] item3 = tuple.window;
				float[] item4 = tuple.max;
				float[] array4 = FrameDecoder.BandAnalysis(Magnitudes(s[i].fft, s[i].buffer, stream, 2048 + k * 160, item3), item2, item, addFloor: false);
				for (int j = 0; j < array4.Length; j++)
				{
					x[num3++] = 2f * (array4[j] + 140f) / (item4[j] + 140f) - 1f;
				}
			}
			return s;
		}, ((RealFourierTransform fft, double[] buffer)[] _) =>
		{
		});
		float[] array = tracker.Run(x, frames);
		float[] array2 = new float[frames];
		float[] array3 = new float[frames];
		for (int num = 0; num < frames; num++)
		{
			float num2 = -4800f + 3900f * (array[num * 2] + 1f);
			array2[num] = MathF.Pow(2f, num2 / 1200f) * 440f;
			array3[num] = 1f / (1f + MathF.Exp(0f - array[num * 2 + 1]));
		}
		return (f0: array2, periodicity: array3);
	}

	private static (float[] cents, float[] oscillatorHz) Pitch(float[] f0, float[] periodicity, int frames, float shiftCents)
	{
		int num = frames * 160;
		int num2 = 5472;
		float[] array = new float[num + num2];
		float[] array2 = new float[num + num2];
		float num3 = MathF.Pow(2f, shiftCents / 1200f);
		float num4 = 220f;
		float[] array3 = new float[frames];
		float[] array4 = new float[num];
		for (int i = 0; i < frames; i++)
		{
			float num5 = ((i > 0 && periodicity[i] > 0f) ? f0[i] : 0f);
			for (int j = 0; j < 160; j++)
			{
				int num6 = i * 160 + j;
				int num7 = num2 + num6 - 736;
				array[num7] = num5;
				if (!(num5 <= 0.1f))
				{
					num4 = (array2[num7] = num5);
				}
				else
				{
					array2[num7] = num4;
				}
				if (j == 0)
				{
					float num8 = array2[num7 - 160];
					float num9 = array2[num7];
					for (int k = 0; k < 160; k++)
					{
						float num10 = (float)k / 160f * (num9 - num8) + num8;
						int num11 = num7 - 160 + k;
						array[num11] = ((array[num11] < 0f || MathF.Abs(array[num11]) < 1E-06f) ? 0f : num10);
						array2[num11] = num10;
					}
				}
				array4[num6] = num3 * array2[num2 + num6 - 5472 + 160];
			}
			float num12 = num3 * array2[i * 160];
			array3[i] = ((num12 >= 0.1f) ? (1200f * MathF.Log2(num12 / 440f)) : (-1200f));
		}
		return (cents: array3, oscillatorHz: array4);
	}

	private static float Loudness(RealFourierTransform fft, double[] buffer, float[] stream, int end)
	{
		for (int i = 0; i < 1024; i++)
		{
			buffer[i] = stream[end - 1024 + i] * loudnessWindow[i];
		}
		Span<Complex> span = fft.Forward((Span<double>)buffer);
		double num = 0.0;
		for (int j = 0; j <= 512; j++)
		{
			double num2 = span[j].Real * span[j].Real + span[j].Imaginary * span[j].Imaginary;
			num += (double)((j == 0 || j == 512) ? 1 : 2) * num2 * (double)loudnessWeights[j];
		}
		double num3 = 10.0 * Math.Log10(Math.Max(num / 1024.0, 1.1754944E-38)) + 54.0;
		return (float)Math.Clamp(2.0 * num3 / 60.0 - 1.0, -1.0, 1.0);
	}

	private static float[] Magnitudes(RealFourierTransform fft, double[] buffer, float[] stream, int end, float[] window)
	{
		int num = window.Length;
		for (int i = 0; i < num; i++)
		{
			buffer[i] = stream[end - num + i] * window[i];
		}
		Span<Complex> span = fft.Forward((Span<double>)buffer);
		float[] array = new float[num / 2 + 1];
		for (int j = 0; j < array.Length; j++)
		{
			array[j] = (float)span[j].Magnitude;
		}
		return array;
	}

	private static float[] Hann(int n, int fall, float sum)
	{
		float[] array = new float[n];
		int num = n - fall;
		for (int i = 0; i < n; i++)
		{
			array[i] = ((fall > 0) ? ((float)((i < num) ? (0.5 - 0.5 * Math.Cos(Math.PI * (double)i / (double)num)) : (0.5 + 0.5 * Math.Cos(Math.PI * (double)(i - num) / (double)fall)))) : ((float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / (double)n))));
		}
		float num2 = ((sum > 0f) ? (sum / array.Sum()) : (1f / MathF.Sqrt(array.Sum((float v) => v * v))));
		for (int num3 = 0; num3 < n; num3++)
		{
			array[num3] *= num2;
		}
		return array;
	}

	private static float[] AWeights(int fft)
	{
		float[] array = new float[fft / 2 + 1];
		for (int i = 0; i < array.Length; i++)
		{
			float f = (float)i * 32000f / (float)fft;
			int num = Array.FindIndex(aWeighting, ((float hz, float db) a) => a.hz >= f);
			float num2;
			if (num >= 0)
			{
				num2 = ((num == 0) ? aWeighting[0].db : (aWeighting[num - 1].db + (aWeighting[num].db - aWeighting[num - 1].db) * (f - aWeighting[num - 1].hz) / (aWeighting[num].hz - aWeighting[num - 1].hz)));
			}
			else
			{
				num2 = aWeighting[^1].db;
			}
			array[i] = MathF.Pow(10f, 1.6f * num2);
		}
		return array;
	}

	private static float Rms(float[] x)
	{
		return MathF.Sqrt((float)(x.Sum((float v) => (double)v * (double)v) / (double)Math.Max(x.Length, 1)));
	}
}
