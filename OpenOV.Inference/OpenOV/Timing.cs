using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenOV;

internal static class Timing
{
	private sealed record Record(double Start, double End, int Midi, bool Rest, string[] Phonemes, int Meter, float Position, bool Flag);

	private sealed record Entry(double Start, string[] Names, int Class, bool NoteStart, bool Nucleus, float Pitch, int Note);

	private const int None = 14;

	public const int Width = 82;

	private static readonly Record Pad = new Record(0.0, 2.0, -1, Rest: true, new string[1] { "sil" }, 0, 0f, Flag: false);

	public static readonly int[][] Conditions = new int[3][]
	{
		new int[5] { 8, 10, 15, 17, 19 },
		new int[5] { 2, 5, 3, 0, 1 },
		new int[5] { 20, 2, 8, 1, 24 }
	};

	private static int TimingClass(string name)
	{
		if (name == "junk")
		{
			return 13;
		}
		int num = ScoreFeatures.PhonemeClass(name);
		if (num != 13)
		{
			return num;
		}
		return 14;
	}

	private static int NucleusIndex(string[] phonemes)
	{
		if (phonemes[0] == "-")
		{
			return 0;
		}
		for (int num = phonemes.Length - 1; num >= 0; num--)
		{
			if (ScoreFeatures.Nuclei.Contains(phonemes[num]))
			{
				return num;
			}
		}
		return 0;
	}

	private static Record ToRecord(ModelNote note)
	{
		double start = note.Start;
		double end = note.End;
		int midi = (note.Rest ? (-1) : ((int)MathF.Round(note.Pitch.Value * 0.01f) + 69));
		int rest;
		if (!note.Rest)
		{
			string[] phonemes = note.Phonemes;
			rest = ((phonemes != null && phonemes.Length == 1 && phonemes[0] == "sil") ? 1 : 0);
		}
		else
		{
			rest = 1;
		}
		return new Record(start, end, midi, (byte)rest != 0, note.Phonemes, note.Meter, note.Position, note.Flag);
	}

	private static void Pair(float x, float lo, float hi, Span<float> output)
	{
		float num = Math.Clamp((x - lo) / (hi - lo), 0f, 1f);
		output[0] = 1f - num;
		output[1] = num;
	}

	private static void Row(Record cur, Record prev, Record next, Span<float> output)
	{
		string[] phonemes = cur.Phonemes;
		int num = phonemes.Length;
		int num2 = NucleusIndex(phonemes);
		int num3 = num - num2 - 1;
		output[num2] = 1f;
		output[num - num2 + 2] = 1f;
		output[6 + ((num2 > 0) ? TimingClass(phonemes[0]) : 14)] = 1f;
		output[21 + ((num2 > 0) ? TimingClass(phonemes[num2 - 1]) : 14)] = 1f;
		output[36 + ((num3 > 0) ? TimingClass(phonemes[num - num3]) : 14)] = 1f;
		output[51 + ((num3 > 0) ? TimingClass(phonemes[num - 1]) : 14)] = 1f;
		output[66] = (cur.Flag ? 1 : 0);
		output[67] = (prev.Flag ? 1 : 0);
		output[68] = (next.Flag ? 1 : 0);
		output[69] = (cur.Rest ? 1 : 0);
		output[70] = (prev.Rest ? 1 : 0);
		output[71] = (next.Rest ? 1 : 0);
		Pair((!cur.Rest && !prev.Rest) ? (cur.Midi - prev.Midi) : 0, -12f, 12f, output.Slice(72));
		Pair((!cur.Rest && !next.Rest) ? (next.Midi - cur.Midi) : 0, -12f, 12f, output.Slice(74));
		Pair(MathF.Log((float)(cur.End - cur.Start)), MathF.Log(0.05f), MathF.Log(2f), output.Slice(76));
		float num4 = ((cur.Meter != 0) ? (1f / (float)cur.Meter) : float.PositiveInfinity);
		double num5 = cur.Position;
		output[78] = ((Math.Abs(num5) < 0.0010000000474974513) ? 1 : 0);
		output[79] = ((Math.Abs(num5 % (double)num4) < 0.0010000000474974513) ? 1 : 0);
		output[80] = ((Math.Abs(num5 % (double)(num4 * 0.5f)) < 0.0010000000474974513) ? 1 : 0);
		output[81] = ((Math.Abs(num5 % (double)(num4 * 0.25f)) < 0.0010000000474974513) ? 1 : 0);
	}

	public static float[] Rows(IReadOnlyList<ModelNote> notes, out int rows)
	{
		Record[] array = Enumerable.Repeat(Pad, 3).Concat(notes.Select(ToRecord)).Concat(Enumerable.Repeat(Pad, 3))
			.ToArray();
		rows = array.Length;
		float[] array2 = new float[rows * 82];
		for (int i = 0; i < rows; i++)
		{
			Row(array[i], (i > 0) ? array[i - 1] : Pad, (i + 1 < rows) ? array[i + 1] : Pad, array2.AsSpan(i * 82, 82));
		}
		return array2;
	}

	public static List<TimedPhoneme> Phonemes(IReadOnlyList<ModelNote> notes, float[] outputs, IReadOnlyDictionary<string, float> weights)
	{
		List<Entry> list = new List<Entry>();
		list.Add(new Entry(0.0, new string[1] { "sil" }, -1, NoteStart: true, Nucleus: true, -100000f, 0));
		List<Entry> list2 = list;
		float pitch = -100000f;
		for (int i = 1; i < notes.Count; i++)
		{
			ModelNote modelNote = notes[i - 1];
			ModelNote modelNote2 = notes[i];
			string[] phonemes = modelNote2.Phonemes;
			string[] phonemes2 = modelNote.Phonemes;
			int num = NucleusIndex(phonemes);
			int num2 = NucleusIndex(phonemes2);
			int num3 = phonemes2.Length - num2 - 1;
			double num4 = modelNote2.Start + T(outputs[i * 3]);
			double num5 = modelNote.Start + T(outputs[(i - 1) * 3]);
			double num6 = ((num > 0) ? T2(outputs[i * 3 + 1]) : 0.0);
			double num7 = Math.Min((num5 + num4) * 0.5, num5 + 0.06);
			double val = Math.Min((num7 + num5) * 0.5, num5 + 0.05);
			double num8 = Math.Max(num7, num4 - num6);
			double start = Math.Max(val, num8 - T2(outputs[(i - 1) * 3 + 2]));
			float num9 = NotePitch(modelNote2);
			if (num3 > 0)
			{
				list2.Add(new Entry(start, phonemes2[(num2 + 1)..], modelNote.Language, NoteStart: false, Nucleus: false, pitch, i - 1));
			}
			if (num > 0)
			{
				list2.Add(new Entry(num8, phonemes[..num], modelNote2.Language, NoteStart: true, Nucleus: false, num9, i));
			}
			list2.Add(modelNote2.Flag ? new Entry(num4, new string[1] { "-" }, modelNote2.Language, NoteStart: true, Nucleus: true, num9, i) : new Entry(num4, new string[1] { phonemes[num] }, modelNote2.Language, num == 0, Nucleus: true, num9, i));
			pitch = num9;
		}
		double end = notes[notes.Count - 1].End;
		List<(double, string, int, bool, bool, float, int)> list3 = new List<(double, string, int, bool, bool, float, int)>();
		for (int j = 0; j < list2.Count; j++)
		{
			Entry entry = list2[j];
			int n = entry.Names.Length;
			if (n == 1)
			{
				list3.Add((entry.Start, entry.Names[0], entry.Class, entry.NoteStart, entry.Nucleus, entry.Pitch, entry.Note));
				continue;
			}
			double span = ((j + 1 < list2.Count) ? list2[j + 1].Start : end) - entry.Start;
			double[] array = entry.Names.Select((string name) => (!weights.TryGetValue(name, out var value2)) ? (span / (double)n) : ((double)value2)).ToArray();
			double num10 = array.Sum();
			double num11 = entry.Start;
			for (int num12 = 0; num12 < n; num12++)
			{
				list3.Add((num11, entry.Names[num12], entry.Class, num12 == 0 && entry.NoteStart, num12 == n - 1 && entry.Nucleus, entry.Pitch, entry.Note));
				num11 += span / num10 * array[num12];
			}
		}
		(double, string, int, bool, bool, float, int) value = list3[0];
		value.Item6 = list3[1].Item6;
		list3[0] = value;
		for (int num13 = 1; num13 < list3.Count; num13++)
		{
			if (list3[num13].Item6 < -9999f)
			{
				int index = num13;
				value = list3[num13];
				value.Item6 = list3[num13 - 1].Item6;
				list3[index] = value;
			}
		}
		int index2 = list3.Count - 1;
		value = list3[list3.Count - 1];
		value.Item3 = -1;
		list3[index2] = value;
		List<TimedPhoneme> list4 = new List<TimedPhoneme>();
		for (int num14 = 0; num14 < list3.Count; num14++)
		{
			(double, string, int, bool, bool, float, int) tuple = list3[num14];
			TimedPhoneme timedPhoneme = new TimedPhoneme(tuple.Item1, (num14 + 1 < list3.Count) ? list3[num14 + 1].Item1 : end, tuple.Item2, tuple.Item6, tuple.Item4, tuple.Item5, tuple.Item3, tuple.Item7);
			if (tuple.Item2 == "sil" && num14 < list3.Count - 1)
			{
				if (timedPhoneme.Duration >= 1.0)
				{
					list4.Add(timedPhoneme with
					{
						End = timedPhoneme.End - 0.6
					});
					list4.Add(timedPhoneme with
					{
						Start = timedPhoneme.End - 0.6,
						Name = "br"
					});
					continue;
				}
				timedPhoneme = timedPhoneme with
				{
					Name = "br"
				};
			}
			list4.Add(timedPhoneme);
		}
		return list4;
		static float NotePitch(ModelNote modelNote3)
		{
			if (!modelNote3.Rest)
			{
				return MathF.Round(modelNote3.Pitch.Value * 0.01f) * 100f;
			}
			return -10000f;
		}
		static double T(float x)
		{
			return ((double)x + 1.0) * 0.5 * 0.32 - 0.16;
		}
		static double T2(float x)
		{
			return ((double)x + 1.0) * 0.5 * 0.31 + 0.01;
		}
	}

	public static List<TimedPhoneme> Run(VtmgModel model, IReadOnlyList<ModelNote> notes, int condition)
	{
		float[] features = Rows(notes, out var rows);
		return Phonemes(notes, model.Forward(features, rows, condition), model.ConsonantWeights);
	}

	public static List<TimedPhoneme> Edit(IReadOnlyList<TimedPhoneme> timed, IReadOnlyList<ModelNote> notes, double tick, bool relative = false)
	{
		List<TimedPhoneme> list = timed.ToList();
		double[] array = timed.Select((TimedPhoneme p) => notes[p.Note].Start + tick * Math.Round((Math.Round(p.Start * 172.265625, MidpointRounding.AwayFromZero) / 172.265625 - notes[p.Note].Start) / tick, MidpointRounding.AwayFromZero)).ToArray();
		int n;
		for (n = 0; n < notes.Count; n++)
		{
			int?[] phonemeTicks = notes[n].PhonemeTicks;
			if (phonemeTicks == null)
			{
				continue;
			}
			List<int> list2 = (from k in Enumerable.Range(0, timed.Count)
				where timed[k].Note == n
				select k).ToList();
			for (int num = 0; num < Math.Min(phonemeTicks.Length, list2.Count); num++)
			{
				int? num2 = phonemeTicks[num];
				if (!num2.HasValue)
				{
					continue;
				}
				int valueOrDefault = num2.GetValueOrDefault();
				int num3 = list2[num];
				double num4 = Math.Max(Tick(array[num3]) - 120.0, Tick(0.0));
				double num5 = Tick(array[num3]) + 120.0;
				if (num3 > 0)
				{
					num4 = Math.Max(num4, Math.Max(Tick(array[num3 - 1]), Floor(list[num3 - 1].Start)) + 10.0);
				}
				if (num3 + 1 < timed.Count)
				{
					num5 = Math.Min(num5, Math.Min(Tick(array[num3 + 1]), Floor(list[num3 + 1].Start)) - 10.0);
				}
				double value = (relative ? (Tick(array[num3]) + (double)valueOrDefault) : ((double)valueOrDefault));
				if (!(num5 < num4))
				{
					double num6 = notes[n].Start + Math.Clamp(value, num4, num5) * tick;
					list[num3] = list[num3] with
					{
						Start = num6
					};
					if (num3 > 0)
					{
						list[num3 - 1] = list[num3 - 1] with
						{
							End = num6
						};
					}
				}
			}
		}
		return list;
		double Floor(double time)
		{
			return Math.Floor((time - notes[n].Start) / tick + 1E-09);
		}
		double Tick(double time)
		{
			return Math.Round((time - notes[n].Start) / tick, MidpointRounding.AwayFromZero);
		}
	}

	public static List<(double origin, List<TimedPhoneme> phonemes)> Sections(IReadOnlyList<TimedPhoneme> timed)
	{
		List<(double, List<TimedPhoneme>)> list = new List<(double, List<TimedPhoneme>)>();
		List<TimedPhoneme> list2 = new List<TimedPhoneme>();
		double num = 0.0;
		for (int i = 0; i < timed.Count; i++)
		{
			TimedPhoneme timedPhoneme = timed[i];
			if (timedPhoneme.Name != "sil" || timedPhoneme.Duration <= 0.12)
			{
				list2.Add(timedPhoneme with
				{
					Start = Math.Max(timedPhoneme.Start - num, 0.06),
					End = timedPhoneme.End - num
				});
				continue;
			}
			if (i != 0)
			{
				list2.Add(timedPhoneme with
				{
					Start = timedPhoneme.Start - num,
					End = timedPhoneme.Start - num + 0.06
				});
				list.Add((num, list2));
				list2 = new List<TimedPhoneme>();
			}
			if (i < timed.Count - 1)
			{
				num = timedPhoneme.End - 0.06;
				list2.Add(timedPhoneme with
				{
					Start = 0.0,
					End = 0.06
				});
			}
		}
		if (list2.Count > 0)
		{
			list.Add((num, list2));
		}
		return list;
	}
}
