using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.OpenSv;

public abstract class OpenSvPhonemizer : Phonemizer
{
	private sealed record PreparedGroup(Note[] Notes, string[] Phones);

	private OpenSvSinger? Singer;

	private readonly Dictionary<int, Phoneme[]> Results = new Dictionary<int, Phoneme[]>();

	private readonly Dictionary<int, Exception> Errors = new Dictionary<int, Exception>();

	protected abstract string? FixedLanguage { get; }

	public override void SetSinger(USinger singer)
	{
		Singer = singer as OpenSvSinger;
		Results.Clear();
		Errors.Clear();
	}

	public override void SetUp(Note[][] groups, UProject project, UTrack track)
	{
		base.SetUp(groups, project, track);
		Results.Clear();
		Errors.Clear();
		if (Singer == null || groups.Length == 0)
		{
			return;
		}
		string text = FixedLanguage ?? Singer.SingingLanguage;
		if (!Singer.Languages.Contains(text))
		{
			throw new NotSupportedException(Singer.Name + " does not support " + text);
		}
		List<PreparedGroup> list = new List<PreparedGroup>();
		foreach (Note[] item in groups.Where((Note[] g) => g.Length != 0))
		{
			if (list.Count > 0 && item[0].position > list[list.Count - 1].Notes[^1].position + list[list.Count - 1].Notes[^1].duration)
			{
				PredictSafely(list);
				list.Clear();
			}
			try
			{
				list.Add(new PreparedGroup(item, OpenSvG2p.Query(item[0].lyric, item[0].phoneticHint, text, Singer)));
			}
			catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is OutOfMemoryException))
			{
				if (list.Count > 0)
				{
					PredictSafely(list);
					list.Clear();
				}
				Errors[item[0].position] = PronunciationError(item, ex);
			}
		}
		if (list.Count > 0)
		{
			PredictSafely(list);
		}
	}

	private static Exception PronunciationError(Note[] group, Exception error)
	{
		return new InvalidDataException($"Cannot phonemize '{group[0].lyric}' at tick {group[0].position}: {error.Message}", error);
	}

	private void PredictSafely(List<PreparedGroup> groups)
	{
		try
		{
			Predict(groups);
		}
		catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is OutOfMemoryException))
		{
			bool flag = groups.Count > 1;
			if (flag)
			{
				flag = ((ex is InvalidDataException || ex is ArgumentException) ? true : false);
			}
			if (flag)
			{
				int num = groups.Count / 2;
				PredictSafely(groups.GetRange(0, num));
				PredictSafely(groups.GetRange(num, groups.Count - num));
				return;
			}
			foreach (PreparedGroup group in groups)
			{
				Errors[group.Notes[0].position] = PronunciationError(group.Notes, ex);
			}
		}
	}

	private void Predict(List<PreparedGroup> groups)
	{
		string language = FixedLanguage ?? Singer.SingingLanguage;
		double num = timeAxis.TickPosToMsPos(groups[0].Notes[0].position);
		List<object> list = new List<object>();
		list.Add(new
		{
			language = language,
			phones = new string[1] { "sil" },
			duration = 0.1,
			tone = groups[0].Notes[0].tone
		});
		List<object> list2 = list;
		List<int> list3 = new List<int> { -1 };
		List<(int, int, string[])> list4 = new List<(int, int, string[])>();
		list4.Add((groups[0].Notes[0].position, groups[0].Notes[0].position, new string[1] { "sil" }));
		List<(int, int, string[])> list5 = list4;
		foreach (PreparedGroup group in groups)
		{
			Note[] notes = group.Notes;
			string[] phones = group.Phones;
			(string[][], bool[]) tuple = Allocate(notes, phones, language);
			string[][] item = tuple.Item1;
			int num2;
			for (num2 = 0; num2 < notes.Length; num2++)
			{
				Note note = notes[num2];
				int i;
				for (i = num2; i + 1 < notes.Length && tuple.Item2[i + 1]; i++)
				{
				}
				List<string> list6 = item[num2].ToList();
				for (int j = num2 + 1; j <= i; j++)
				{
					list6.AddRange(item[j].Skip(1));
				}
				list2.Add(new
				{
					language = language,
					phones = list6.ToArray(),
					duration = (timeAxis.TickPosToMsPos(notes[i].position + notes[i].duration) - timeAxis.TickPosToMsPos(note.position)) / 1000.0,
					tone = note.tone
				});
				list3.Add(notes[0].position);
				list5.Add((note.position, notes[i].position, list6.ToArray()));
				num2 = i;
			}
		}
		Dictionary<int, List<Phoneme>> dictionary = groups.ToDictionary((PreparedGroup g) => g.Notes[0].position, (PreparedGroup _) => new List<Phoneme>());
		using OpenSvNative.NativeResult nativeResult = OpenSvNative.Execute(Singer, "duration", new
		{
			notes = list2
		});
		double num3 = num - 100.0;
		int[] array = new int[list3.Count];
		foreach (JsonElement item3 in nativeResult.Document.RootElement.GetProperty("phones").EnumerateArray())
		{
			int @int = item3.GetProperty("note").GetInt32();
			int num4 = array[@int]++;
			int num5 = list3[@int];
			if (num5 != -1)
			{
				List<Phoneme> list7 = dictionary[num5];
				(int, int, string[]) tuple2 = list5[item3.GetProperty("note").GetInt32()];
				string phone = item3.GetProperty("symbol").GetString();
				int num6 = Array.FindLastIndex(tuple2.Item3, (string p) => OpenSvPhones.Get(language)[p].IsNucleus);
				Phoneme item2 = default;
				int value;
				if (num4 <= num6)
				{
					(value, _, _) = tuple2;
				}
				else
				{
					value = tuple2.Item2;
				}
				item2.scorePosition = value;
				item2.index = list7.Count;
				item2.phoneme = OpenSvPhones.Alias(language, phone);
				item2.position = timeAxis.MsPosToTickPos(num3) - num5;
				list7.Add(item2);
			}
			num3 += item3.GetProperty("duration").GetDouble() * 1000.0;
		}
		foreach (KeyValuePair<int, List<Phoneme>> item4 in dictionary)
		{
			Results[item4.Key] = item4.Value.ToArray();
		}
	}

	public static bool IsVowelExtension(string lyric)
	{
		if (!(lyric == "-") && !lyric.StartsWith("+~"))
		{
			return lyric.StartsWith("+*");
		}
		return true;
	}

	public static string[][] Distribute(Note[] notes, string[] phones, string language)
	{
		return Allocate(notes, phones, language).Phones;
	}

	private static (string[][] Phones, bool[] Extensions) Allocate(Note[] notes, string[] phones, string language)
	{
		IReadOnlyDictionary<string, OpenSvPhones.Phone> set = OpenSvPhones.Get(language);
		int[] array = (from i in Enumerable.Range(0, phones.Length)
			where set[phones[i]].IsNucleus
			select i).ToArray();
		List<string[]> list = new List<string[]>();
		int num = 0;
		for (int num2 = 1; num2 < array.Length; num2++)
		{
			int num3 = array[num2 - 1] + 1;
			list.Add(phones[num..num3]);
			num = num3;
		}
		list.Add(phones[num..]);
		string[][] array2 = new string[notes.Length][];
		bool[] array3 = new bool[notes.Length];
		int num4 = notes.Count((Note n) => !IsVowelExtension(n.lyric));
		int num5 = 0;
		string text = phones.FirstOrDefault((string p) => set[p].IsNucleus) ?? phones[0];
		for (int num6 = 0; num6 < notes.Length; num6++)
		{
			if (num6 > 0 && IsVowelExtension(notes[num6].lyric))
			{
				array2[num6] = new string[1] { text };
				array3[num6] = true;
			}
			else if (num5 < list.Count)
			{
				num4--;
				array2[num6] = ((num4 == 0) ? list.Skip(num5).SelectMany((string[] s) => s).ToArray() : list[num5]);
				num5 = ((num4 == 0) ? list.Count : (num5 + 1));
				text = array2[num6].LastOrDefault((string p) => set[p].IsNucleus) ?? array2[num6][^1];
			}
			else
			{
				array2[num6] = new string[1] { text };
				array3[num6] = true;
			}
		}
		for (int num7 = 0; num7 < notes.Length; num7++)
		{
			int num8;
			for (num8 = num7; num8 + 1 < notes.Length && array3[num8 + 1]; num8++)
			{
			}
			if (num8 != num7)
			{
				int num9 = Array.FindLastIndex(array2[num7], (string p) => set[p].IsNucleus);
				if (num9 >= 0)
				{
					string[] subArray = array2[num7][(num9 + 1)..];
					array2[num7] = array2[num7][..(num9 + 1)];
					array2[num8] = array2[num8].Concat(subArray).ToArray();
				}
				num7 = num8;
			}
		}
		return (Phones: array2, Extensions: array3);
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		if (Singer == null)
		{
			throw new InvalidOperationException("Select an OpenSV singer for this phonemizer");
		}
		if (Errors.TryGetValue(notes[0].position, out Exception value))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = "error",
						position = 0,
						scorePosition = notes[0].position,
						error = value
					}
				}
			};
		}
		if (!Results.TryGetValue(notes[0].position, out Phoneme[] value2))
		{
			throw new InvalidOperationException("OpenSV phoneme timing is unavailable");
		}
		return new Result
		{
			phonemes = value2
		};
	}

	public override void CleanUp()
	{
		Results.Clear();
		Errors.Clear();
	}
}
