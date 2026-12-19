using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using OpenUtau.Core.VXBeta;

namespace OpenUtau.Core.V6.Synthesis;

public sealed class V6Synthesizer
{
	public const int SampleRate = 44100;

	private const float PitchNoise = 0.1f;

	private readonly V6ModelFile timbre;

	private readonly V6ModelFile pitch;

	private readonly VtmgModel timing;

	private readonly OmnivocalModel? omnivocal;

	private readonly VXBetaVocoder? vocoder;

	private readonly JsonElement frontend;

	private readonly int timbreSpeaker;

	private readonly int pitchSpeaker;

	private readonly int expressionK;

	private readonly float dynamicsOffset;

	public V6Synthesizer(V6ModelFile timbre, V6ModelFile pitch, VtmgModel timing, int npIdx, int paramExp = 3000, int paramDyn = 3000, VXBetaVocoder? vocoder = null)
	{
		this.timbre = timbre;
		this.pitch = pitch;
		this.timing = timing;
		if (OmnivocalModel.Is(timbre))
		{
			omnivocal = new OmnivocalModel(timbre);
			this.vocoder = vocoder ?? throw new ArgumentNullException("vocoder", "omnivocal voices need the VHNV vocoder.");
		}
		frontend = omnivocal?.Frontend ?? timbre.Root;
		timbreSpeaker = npIdx & 0xFF;
		pitchSpeaker = (npIdx >> 8) & 0xFF;
		expressionK = paramExp - 3000;
		dynamicsOffset = (float)(paramDyn - 3000) / 100f;
	}

	public List<V6Phoneme> Time(IReadOnlyList<V6Note> notes, int condition, double tick)
	{
		return Timing.Edit(Timing.Run(timing, notes, condition), notes, tick);
	}

	public float[] FrameVectors(IReadOnlyList<V6Phoneme> timed, out int frames)
	{
		return FrameVectors(frontend, timed, out frames);
	}

	public static float[] FrameVectors(JsonElement frontend, IReadOnlyList<V6Phoneme> timed, out int frames)
	{
		List<V6Phoneme> phonemes = ScoreFeatures.MergeDashes(timed);
		float[] x = ScoreFeatures.FrameRows(frontend, phonemes, out frames, out var width);
		float[] sourceArray = new GatedStack(frontend.GetProperty("c688ac0ef614fc2004874245946c9580"), width, 64, 40).RunAligned(x, frames);
		float[] sourceArray2 = ScoreFeatures.FrameRecords(ScoreFeatures.Table(frontend), phonemes, notes: false);
		float[] array = new float[frames * 47];
		for (int i = 0; i < frames; i++)
		{
			Array.Copy(sourceArray2, i * 3 * 11, array, i * 47, 7);
			Array.Copy(sourceArray, i * 40, array, i * 47 + 7, 40);
		}
		return array;
	}

	public (float[] f0, float[] residual) PitchCurve(IReadOnlyList<V6Phoneme> phonemes)
	{
		float[] array = new VpitFeatures(pitch.Root).Rows(phonemes, out var frames);
		PitchModel pitchModel = new PitchModel(pitch.Root, array[..93], 0.1f, pitchSpeaker);
		float[] array2 = new float[frames];
		float[] array3 = new float[frames];
		for (int i = 0; i < frames; i++)
		{
			ref float reference = ref array2[i];
			ref float reference2 = ref array3[i];
			(float, float) tuple = pitchModel.Step(array[(i * 93)..((i + 1) * 93)]);
			reference = tuple.Item1;
			reference2 = tuple.Item2;
		}
		return (f0: array2, residual: array3);
	}

	public float[] F0(IReadOnlyList<V6Note> notes, IReadOnlyList<V6Phoneme> timed, V6PitchEdit? pitchEdit = null)
	{
		int num = (int)Math.Round(notes[notes.Count - 1].End * 200.0, MidpointRounding.AwayFromZero);
		float[] array = new float[num];
		float[] array2 = new float[num];
		Array.Fill(array, float.MinValue);
		Array.Fill(array2, float.MinValue);
		foreach (var item5 in (from s in Timing.Sections(timed).AsParallel().AsOrdered()
			select (origin: s.origin, curve: PitchCurve(s.phonemes))).ToList())
		{
			(float[], float[]) item = item5.curve;
			double item2 = item5.origin;
			float[] item3 = item.Item1;
			float[] item4 = item.Item2;
			int num2 = (int)Math.Round(item2 * 200.0, MidpointRounding.AwayFromZero);
			int length = Math.Min(item3.Length, num - num2);
			Array.Copy(item3, 0, array, num2, length);
			Array.Copy(item4, 0, array2, num2, length);
		}
		return VsmPitch.F0Curve(array, array2, VsmPitch.NoteRanges(notes, timed), num, pitchEdit);
	}

	public (float[] samples, float[] f0) Render(IReadOnlyList<V6Note> notes, IReadOnlyList<V6Phoneme> timed, V6Controls? controls = null, V6PitchEdit? pitchEdit = null, IReadOnlyList<(double start, double end)>? breaths = null, int exhalation = 5)
	{
		if ((object)controls == null)
		{
			controls = new V6Controls();
		}
		IReadOnlyList<V6Note> readOnlyList = notes;
		double end = readOnlyList[readOnlyList.Count - 1].End;
		int partFrames = (int)Math.Round(end * 200.0, MidpointRounding.AwayFromZero);
		Task<float[]> task = Task.Run(() => F0(notes, timed, pitchEdit));
		List<(int origin, int frames, float[] vec)> sections = Timing.Sections(timed).AsParallel().AsOrdered()
			.Select(((double origin, List<V6Phoneme> phonemes) s) =>
			{
				float[] item3 = FrameVectors(s.phonemes, out var frames);
				return (origin: (int)Math.Round(s.origin * 200.0, MidpointRounding.AwayFromZero), frames: frames, vec: item3);
			})
			.ToList();
		float[] f0 = task.Result;
		bool withBreaths = breaths != null && breaths.Count > 0;
		float[] gate = FrameDriver.Gate(timed, partFrames, breaths: false);
		float[] breathGate = (withBreaths ? FrameDriver.Gate(timed, partFrames, breaths: true, exhalation) : null);
		float[] harmonics = (withBreaths ? FrameDriver.BreathHarmonics(timed, partFrames) : null);
		List<(float[] dry, float[] wet)> mixed = sections.AsParallel().AsOrdered().Select((Func<(int, int, float[]), (float[], float[])>)(((int origin, int frames, float[] vec) s) =>
		{
			float[] audio;
			if (omnivocal != null)
			{
				audio = Omnivocal(s.vec, s.frames, (int num4) => f0[At(num4)]);
				return (Gated(gate), withBreaths ? Gated(breathGate) : null);
			}
			List<V6Frame> list2 = new List<V6Frame>();
			for (int num2 = 0; num2 < s.frames + 9; num2++)
			{
				int num3 = Math.Min(num2, s.frames - 1);
				list2.Add(new V6Frame(s.vec[(num3 * 47)..((num3 + 1) * 47)], Math.Clamp(f0[At(num3)], -6900f, 6200f), FrameDriver.Control(controls.ExpressionAt(At(num3)), expressionK), 0.3f * FrameDriver.Bipolar(controls.CharacterAt(At(num3)), -64, 63)));
			}
			var (ch0, ch1) = new FrameSynth(timbre.Root, timbreSpeaker).Run(list2);
			return (Mix(gate, null), withBreaths ? Mix(breathGate, harmonics) : null);
			int At(int num4)
			{
				return Math.Min(num4 + s.origin, partFrames - 1);
			}
			float[] Gated(float[] g)
			{
				return Apply(audio, s.frames, (int num4) => FrameDriver.DynamicsGain(controls.DynamicsAt(At(num4)), dynamicsOffset) * g[At(num4)]);
			}
			float[] Mix(float[] g, float[]? h)
			{
				return FrameDriver.Mix(ch0, ch1, s.frames, (int num4) => FrameDriver.Bipolar(controls.AirAt(At(num4)), -100, 100), (int num4) => FrameDriver.DynamicsGain(controls.DynamicsAt(At(num4)), dynamicsOffset), (int num4) => g[At(num4)], (int num4) =>
				{
					float[] array2 = h;
					return (array2 != null) ? array2[At(num4)] : 1f;
				});
			}
		}))
			.ToList();
		List<(int, float[])> list = sections.Select(((int origin, int frames, float[] vec) s, int i) =>
		{
			int num2 = s.origin * 160;
			float[] array2 = new float[(i == sections.Count - 1) ? (partFrames * 160 - num2) : mixed[i].dry.Length];
			Array.Copy(mixed[i].dry, array2, Math.Min(array2.Length, mixed[i].dry.Length));
			IReadOnlyList<(double, double)> readOnlyList2 = (withBreaths ? breaths : Array.Empty<(double, double)>());
			foreach (var item5 in readOnlyList2)
			{
				double item3 = item5.Item1;
				double item4 = item5.Item2;
				int num3 = (int)Math.Round(item3 * 32000.0);
				int num4 = (int)Math.Round(item4 * 32000.0);
				int num5 = Math.Min(320, (num4 - num3) / 2);
				for (int j = Math.Max(num3 - num2, 0); j < Math.Min(num4 - num2, mixed[i].wet.Length); j++)
				{
					int num6 = num2 + j;
					float num7 = ((num5 == 0) ? 1f : Math.Min(1f, (float)Math.Min(num6 - num3, num4 - 1 - num6) / (float)num5));
					array2[j] += num7 * (mixed[i].wet[j] - array2[j]);
				}
			}
			return (offset: Resampled(num2), samples: SpeexResampler.Resample(array2, 32000, 44100, Resampled(array2.Length)));
		}).ToList();
		float[] array = new float[Math.Max((int)Math.Round(end * 44100.0, MidpointRounding.AwayFromZero), list.Max(((int offset, float[] samples) o) => o.offset + o.samples.Length))];
		foreach (var item6 in list)
		{
			int item = item6.Item1;
			float[] item2 = item6.Item2;
			for (int num = 0; num < item2.Length; num++)
			{
				array[item + num] += item2[num];
			}
		}
		return (samples: array, f0: f0);
		static int Resampled(int samples)
		{
			return (int)Math.Ceiling((double)samples * 44100.0 / 32000.0);
		}
	}

	private float[] Omnivocal(float[] vec, int frames, Func<int, float> cents)
	{
		double[] array = new double[frames];
		for (int i = 0; i < frames; i++)
		{
			array[i] = ((cents(i) == float.MinValue) ? 0.0 : (440.0 * Math.Pow(2.0, (double)cents(i) / 1200.0)));
		}
		array = VXBetaVocoder.Continuous(array);
		float[] array2 = new float[frames * 40];
		for (int j = 0; j < frames; j++)
		{
			Array.Copy(vec, j * 47 + 7, array2, j * 40, 40);
		}
		float[][] features = omnivocal.Run(array2, frames, array.Select((double h) => (float)(1200.0 * Math.Log2(h / 440.0))).ToArray(), timbreSpeaker);
		return vocoder.Synthesize(features, array);
	}

	private static float[] Apply(float[] audio, int frames, Func<int, float> gain)
	{
		float[] array = new float[frames * 160];
		float num = gain(0);
		for (int i = 0; i < frames; i++)
		{
			float num2 = gain(i);
			for (int j = 0; j < 160 && i * 160 + j < audio.Length; j++)
			{
				array[i * 160 + j] = audio[i * 160 + j] * (num + (num2 - num) * (float)j / 160f);
			}
			num = num2;
		}
		return array;
	}
}
