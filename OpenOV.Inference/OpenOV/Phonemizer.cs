using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace OpenOV;

public static class Phonemizer
{
	private static readonly HashSet<string> Rests = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "r", "rest", "sil", "pau", "sp", "ap" };

	private static readonly HashSet<string> Breaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "br", "breath", "息" };

	private static readonly Lazy<Dictionary<string, string[]>> English = new Lazy<Dictionary<string, string[]>>(ReadDictionary);

	public static bool IsExtension(string lyric)
	{
		lyric = lyric.Trim();
		bool flag;
		switch (lyric)
		{
		case "+":
		case "+~":
		case "+*":
		case "-":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			if (lyric.Length > 1 && lyric[0] == '+')
			{
				return lyric.Substring(1).All(char.IsAsciiDigit);
			}
			return false;
		}
		return true;
	}

	public static string[] MatchVoicePhonemes(string[] phones, Func<string, bool> hasPhoneme)
	{
		return phones.SelectMany((string phone) => Expand(phone)).ToArray();
		string[] Expand(string phone)
		{
			string text = phone.ToLowerInvariant();
			bool flag;
			switch (text)
			{
			case "dx":
			case "dr":
			case "tr":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return new string[1] { phone };
			}
			if (hasPhoneme(text))
			{
				return new string[1] { text };
			}
			switch (text)
			{
			case "dx":
				if (hasPhoneme("d"))
				{
					return new string[1] { "d" };
				}
				if (hasPhoneme("t"))
				{
					return new string[1] { "t" };
				}
				break;
			case "dr":
				if (hasPhoneme("d") && hasPhoneme("r"))
				{
					return new string[2] { "d", "r" };
				}
				break;
			case "tr":
				if (hasPhoneme("t") && hasPhoneme("r"))
				{
					return new string[2] { "t", "r" };
				}
				break;
			}
			return new string[1] { phone };
		}
	}

	public static bool IsRest(string lyric)
	{
		return Rests.Contains(lyric.Trim());
	}

	public static List<string[]> Syllables(string lyric, int language)
	{
		lyric = lyric.Trim();
		if (IsRest(lyric))
		{
			List<string[]> list = new List<string[]>();
			list.Add(new string[1] { "sil" });
			return list;
		}
		if (Breaths.Contains(lyric))
		{
			List<string[]> list = new List<string[]>();
			list.Add(new string[1] { "br" });
			return list;
		}
		bool flag;
		switch (language)
		{
		case 1:
		{
			string key = new string(lyric.ToLowerInvariant().Where((char c) =>
			{
				bool flag2 = char.IsLetter(c);
				if (!flag2)
				{
					bool flag3 = ((c == '\'' || c == '-') ? true : false);
					flag2 = flag3;
				}
				return flag2;
			}).ToArray());
			if (!English.Value.TryGetValue(key, out string[] value))
			{
				throw new InvalidDataException("No English pronunciation for '" + lyric + "'. Supply model phonemes in phonemes or phoneticHint.");
			}
			return SplitSyllables(value);
		}
		case 2:
		case 4:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		int id = (flag ? 4 : language);
		return (LyricTables.Syllables(lyric, id, string.Empty) ?? throw new InvalidDataException("Cannot pronounce '" + lyric + "'. Use kana/romaji for Japanese, toneless pinyin for Chinese, or explicit model phonemes.")).Select((string s) => (from p in PhonemeConversion.ToModel(s, id)
			select p.name).ToArray()).ToList();
	}

	public static List<string[]> SplitSyllables(string[] phones)
	{
		List<int> vowels = (from i in Enumerable.Range(0, phones.Length)
			where ScoreFeatures.Nuclei.Contains(phones[i])
			select i).ToList();
		if (vowels.Count < 2)
		{
			return new List<string[]> { phones };
		}
		IEnumerable<int> source = vowels.Skip(1).Select((int v, int k) =>
		{
			int num2 = v - vowels[k] - 1;
			return (num2 > 1) ? (v - num2 + 1) : (v - num2);
		});
		List<string[]> list = new List<string[]>();
		int num = 0;
		foreach (int item in source.Append(phones.Length))
		{
			list.Add(phones[num..item]);
			num = item;
		}
		return list;
	}

	public static string[]?[] Assign(IReadOnlyList<ScoreNote> notes, int language, Func<string, int, List<string[]>>? pronunciation = null, Func<string, bool>? hasPhoneme = null)
	{
		string[][] array = new string[notes.Count][];
		int num = 0;
		while (num < notes.Count)
		{
			ScoreNote scoreNote = notes[num];
			string text = scoreNote.Phonemes ?? scoreNote.PhoneticHint;
			if (text == null && IsExtension(scoreNote.Lyric))
			{
				throw new InvalidDataException("An extension note must touch a preceding sung note.");
			}
			List<string[]> list = ((text != null) ? SplitSyllables(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : (pronunciation ?? new Func<string, int, List<string[]>>(Syllables))(scoreNote.Lyric, language));
			if (language == 1 && hasPhoneme != null)
			{
				list = list.Select((string[] phones) => MatchVoicePhonemes(phones, hasPhoneme)).ToList();
			}
			if (list.Count == 0 || list.Any((string[] s) => s.Length == 0))
			{
				throw new InvalidDataException("Explicit phonemes cannot be empty.");
			}
			int num2 = num + 1;
			if (!IsRest(scoreNote.Lyric) && !Breaths.Contains(scoreNote.Lyric.Trim()))
			{
				for (; num2 < notes.Count && notes[num2].StartTick == notes[num2 - 1].StartTick + notes[num2 - 1].DurationTick && notes[num2].Phonemes == null && notes[num2].PhoneticHint == null && IsExtension(notes[num2].Lyric); num2++)
				{
				}
			}
			int num3 = num2 - num;
			for (int num4 = 0; num4 < num3 && num4 < list.Count; num4++)
			{
				int num5 = num + num4;
				string[] array2 = list[num4];
				array[num5] = ((array2 != null && array2.Length == 1 && array2[0] == "-") ? null : list[num4]);
			}
			if (list.Count > num3)
			{
				array[num2 - 1] = list.Skip(num3 - 1).SelectMany((string[] s) => s).ToArray();
			}
			if (num3 > list.Count)
			{
				string[] array3 = array[num + list.Count - 1];
				if (array3 != null)
				{
					int num6 = Array.FindLastIndex(array3, ScoreFeatures.Nuclei.Contains);
					if (num6 >= 0 && num6 < array3.Length - 1)
					{
						array[num + list.Count - 1] = array3[..(num6 + 1)];
						int num7 = num2 - 1;
						string text2 = "-";
						string[] array2 = array3[(num6 + 1)..];
						int num8 = 0;
						string[] array4 = new string[1 + array2.Length];
						array4[num8] = text2;
						num8++;
						ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array2);
						readOnlySpan.CopyTo(new Span<string>(array4).Slice(num8, readOnlySpan.Length));
						num8 += readOnlySpan.Length;
						array[num7] = array4;
					}
				}
			}
			num = num2;
		}
		return array;
	}

	private static Dictionary<string, string[]> ReadDictionary()
	{
		using Stream stream = typeof(Phonemizer).Assembly.GetManifestResourceStream("OpenOV.Resources.cmudict-07b.txt.gz");
		using GZipStream stream2 = new GZipStream(stream, CompressionMode.Decompress);
		using StreamReader streamReader = new StreamReader(stream2);
		Dictionary<string, string[]> dictionary = new Dictionary<string, string[]>(StringComparer.Ordinal);
		while (true)
		{
			string text = streamReader.ReadLine();
			if (text == null)
			{
				break;
			}
			if (text.StartsWith(";;;", StringComparison.Ordinal))
			{
				continue;
			}
			string[] array = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length >= 2 && !array[0].Contains('('))
			{
				dictionary.TryAdd(array[0].ToLowerInvariant(), (from p in array.Skip(1)
					select p.TrimEnd(new char[3] { '0', '1', '2' }).ToLowerInvariant()).ToArray());
			}
		}
		return dictionary;
	}
}
