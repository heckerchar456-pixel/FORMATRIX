using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenOV;

public sealed class ScoreRenderer(Voice voice, Func<string, int, List<string[]>>? pronunciation = null)
{
	public const double HeadSeconds = 0.5;

	public const double TailSeconds = 0.3;

	public RenderResult Render(Score score, RenderOptions? options = null)
	{
		if ((object)options == null)
		{
			options = new RenderOptions();
		}
		int sampleRate = options.SampleRate;
		if ((sampleRate != 32000 && sampleRate != 44100) || 1 == 0)
		{
			throw new ArgumentException("Sample rate must be 32000 or 44100.", "options");
		}
		var (readOnlyList, style) = Prepare(score, options);
		float[] array;
		if (score.Pitch != null)
		{
			array = new float[Math.Max(1, (int)(readOnlyList[readOnlyList.Count - 1].End / 0.005))];
		}
		else
		{
			array = voice.F0(readOnlyList, style);
		}
		float[] array2 = array;
		double num = 60.0 / score.TempoBpm / 480.0;
		float[] array3 = new float[array2.Length];
		CurvePoint[] array4 = score.Pitch?.Select((float p, int i) => new CurvePoint(score.PitchTicks[i], p - 6900f)).ToArray();
		for (int num2 = 0; num2 < array2.Length; num2++)
		{
			double tick = ((double)num2 * 0.005 - 0.5) / num;
			if (array4 != null)
			{
				array2[num2] = Sample(array4, tick, 0f);
			}
			array3[num2] = Sample(score.Power, tick, 0f) / 100f;
		}
		float[] array5 = voice.Render(readOnlyList, style, array2, array3);
		for (int num3 = 0; num3 < array5.Length; num3++)
		{
			double tick2 = ((double)num3 / 32000.0 - 0.5) / num;
			array5[num3] *= MathF.Pow(10f, Sample(score.Dynamics, tick2, 0f) / 20f);
			if (!float.IsFinite(array5[num3]))
			{
				throw new InvalidDataException("Inference produced nonfinite audio.");
			}
		}
		if (options.SampleRate != 32000)
		{
			array5 = SpeexResampler.Resample(array5, 32000, options.SampleRate, (int)Math.Ceiling((double)array5.Length * (double)options.SampleRate / 32000.0));
		}
		if (!options.KeepPadding)
		{
			array5 = array5[(int)(0.5 * (double)options.SampleRate)..];
		}
		return new RenderResult(array5, options.SampleRate, array2, readOnlyList, options.KeepPadding ? 0.5 : 0.0);
	}

	public (IReadOnlyList<TimedPhoneme> Phonemes, VoiceStyle Style) Prepare(Score score, RenderOptions? options = null)
	{
		score.Validate();
		if ((object)options == null)
		{
			options = new RenderOptions();
		}
		VoiceStyle voiceStyle = voice.Style(options.Style ?? score.Style);
		int? num = options.Speaker ?? score.Speaker;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			voiceStyle = voice.WithSpeaker(voiceStyle, valueOrDefault);
		}
		int language = ((score.LanguageId == 4) ? 2 : score.LanguageId);
		IReadOnlyList<ModelNote> notes = PrepareNotes(score);
		List<TimedPhoneme> timed = voice.Time(notes, voiceStyle, language, 60.0 / score.TempoBpm / 480.0);
		return (Phonemes: timed.Select((TimedPhoneme p, int i) => p with
		{
			Class = ((i == 0 || i == timed.Count - 1) ? (-1) : 0)
		}).ToArray(), Style: voiceStyle);
	}

	public IReadOnlyList<ModelNote> PrepareNotes(Score score)
	{
		score.Validate();
		int language = ((score.LanguageId == 4) ? 2 : score.LanguageId);
		string[][] array = Phonemizer.Assign(score.Notes, language, pronunciation, voice.HasPhoneme);
		double num = 60.0 / score.TempoBpm / 480.0;
		List<ModelNote> list = new List<ModelNote>();
		list.Add(new ModelNote(0.0, 0.5, null, new string[1] { "sil" }, 4, 0f, Flag: false, language));
		List<ModelNote> list2 = list;
		double num2 = 0.5;
		string text = "sil";
		for (int i = 0; i < score.Notes.Count; i++)
		{
			ScoreNote scoreNote = score.Notes[i];
			double num3 = 0.5 + (double)scoreNote.StartTick * num;
			double num4 = 0.5 + (double)(scoreNote.StartTick + scoreNote.DurationTick) * num;
			if (num3 > num2 + 1E-09)
			{
				list2.Add(new ModelNote(num2, num3, null, new string[1] { "sil" }, 4, 0f, Flag: false, language));
			}
			string[] array2 = array[i] ?? new string[1] { text };
			string[] array3 = array2;
			foreach (string text2 in array3)
			{
				if (text2 != "-" && !voice.HasPhoneme(text2))
				{
					throw new InvalidDataException("The voice has no phoneme '" + text2 + "'.");
				}
			}
			if (array2.Length > 8)
			{
				throw new InvalidDataException("A timing note can contain at most eight phonemes. Spread syllables across '+' notes.");
			}
			bool flag = array2 != null && array2.Length == 1 && array2[0] == "sil";
			list2.Add(new ModelNote(num3, num4, flag ? ((float?)null) : new float?((float)(scoreNote.Pitch - 69) * 100f), array2, 4, (float)(scoreNote.StartTick % 1920) / 1920f, array[i] == null || array2[0] == "-", language, (scoreNote.PhonemeOffsets?.Length == array2.Length) ? scoreNote.PhonemeOffsets : null));
			num2 = num4;
			text = array2[^1];
		}
		list2.Add(new ModelNote(num2, num2 + 0.3, null, new string[1] { "sil" }, 4, 0f, Flag: false, language));
		return list2;
	}

	private static float Sample(IReadOnlyList<CurvePoint> points, double tick, float fallback)
	{
		if (points.Count == 0)
		{
			return fallback;
		}
		if (tick <= (double)points[0].Tick)
		{
			return points[0].Value;
		}
		if (tick >= (double)points[points.Count - 1].Tick)
		{
			return points[points.Count - 1].Value;
		}
		int num = 0;
		int num2 = points.Count - 1;
		while (num2 - num > 1)
		{
			int num3 = num + (num2 - num) / 2;
			if ((double)points[num3].Tick <= tick)
			{
				num = num3;
			}
			else
			{
				num2 = num3;
			}
		}
		return points[num].Value + (points[num2].Value - points[num].Value) * (float)((tick - (double)points[num].Tick) / ((double)points[num2].Tick - (double)points[num].Tick));
	}
}
