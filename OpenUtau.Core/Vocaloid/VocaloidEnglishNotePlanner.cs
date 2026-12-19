using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Api;

namespace OpenUtau.Core.Vocaloid;

public sealed class VocaloidEnglishNotePlanner(bool v7, bool arpabet = false, Func<string, string?>? pronounce = null)
{
	private static readonly HashSet<string> Rests = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "", "r", "rest", "sil", "pau", "sp", "cl" };

	private static readonly HashSet<string> Breaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "br", "ap", "息" };

	private readonly Dictionary<int, string> planned = new Dictionary<int, string>();

	private readonly Dictionary<string, string?> pronunciations = new Dictionary<string, string>(StringComparer.Ordinal);

	private static string Lyric(Phonemizer.Note note)
	{
		return (note.lyric ?? "").Trim().Replace('’', '\'');
	}

	private static bool HasHint(Phonemizer.Note note)
	{
		return !string.IsNullOrWhiteSpace(note.phoneticHint);
	}

	private static bool IsContinuation(string lyric)
	{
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

	private static bool Touches(Phonemizer.Note left, Phonemizer.Note right)
	{
		return left.position + left.duration == right.position;
	}

	private static bool IsVowel(string phone)
	{
		if (!VocaloidEnglishG2p.V2V5Vowels.Contains(phone) && !VocaloidEnglishG2p.ArpaVowels.Contains(phone))
		{
			return phone == "ax";
		}
		return true;
	}

	public void Clear()
	{
		planned.Clear();
		pronunciations.Clear();
	}

	private string? Pronounce(string word)
	{
		if (pronunciations.TryGetValue(word, out string value))
		{
			return value;
		}
		object obj;
		if (!VocaloidEnglishG2p.IsPhoneticString(word))
		{
			obj = pronounce?.Invoke(word);
			if (obj == null)
			{
				if (!v7)
				{
					obj = VocaloidEnglishG2p.QueryAsV2V5Sampa(word);
				}
				else
				{
					string[] array = VocaloidEnglishG2p.QueryEnglishText(word);
					obj = ((array != null) ? string.Join(" ", array.Select(VocaloidEnglishG2p.ConvertArpaToV6V7)) : null);
				}
			}
		}
		else
		{
			obj = VocaloidEnglishG2p.CleanStudioHint(word, v7);
		}
		string text = (string)obj;
		return pronunciations[word] = text;
	}

	public void SetUp(Phonemizer.Note[][] groups)
	{
		Clear();
		Plan(groups.SelectMany((Phonemizer.Note[] group) => group).ToArray(), planned);
	}

	private void Plan(Phonemizer.Note[] notes, Dictionary<int, string> result)
	{
		int num = 0;
		while (num < notes.Length)
		{
			Phonemizer.Note note = notes[num];
			string text = Lyric(note);
			if (!HasHint(note) && (Rests.Contains(text) || Breaths.Contains(text) || IsContinuation(text)))
			{
				int position = note.position;
				string value;
				if (Rests.Contains(text))
				{
					value = "";
				}
				else
				{
					value = (Breaths.Contains(text) ? "br" : "-");
				}
				result[position] = value;
				num++;
				continue;
			}
			List<int> list = new List<int> { num };
			List<string> list2 = new List<string>();
			list2.Add(text.Trim(new char[2] { '+', '-' }));
			List<string> list3 = list2;
			int i = num + 1;
			bool flag = text.EndsWith('-');
			for (; i < notes.Length && Touches(notes[i - 1], notes[i]) && !HasHint(notes[i]); i++)
			{
				string text2 = Lyric(notes[i]);
				if (IsContinuation(text2))
				{
					if (text2 != "-" && text2 != "+~")
					{
						list.Add(i);
					}
					continue;
				}
				if (HasHint(note) || Rests.Contains(text2) || Breaths.Contains(text2) || (!flag && !text2.StartsWith('-')))
				{
					break;
				}
				list.Add(i);
				list3.Add(text2.Trim('-'));
				flag = text2.EndsWith('-');
			}
			string word = ((list3.Count == 1) ? list3[0] : string.Concat(list3));
			string text3 = (HasHint(note) ? VocaloidEnglishG2p.CleanStudioHint(note.phoneticHint, v7) : Pronounce(word));
			if (string.IsNullOrWhiteSpace(text3))
			{
				result[note.position] = "?";
				num = i;
				continue;
			}
			List<string> list4 = VocaloidEnglishG2p.SplitTokensIntoSyllables(text3.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), v7);
			int num2 = Math.Min(list.Count, list4.Count);
			for (int j = 0; j < num2; j++)
			{
				int num3 = list[j];
				int num4 = ((j + 1 < num2) ? list[j + 1] : i);
				string text4 = ((j + 1 == num2) ? string.Join(" ", list4.Skip(j)) : list4[j]);
				string[] array = text4.Split(' ');
				int num5 = Array.FindLastIndex(array, IsVowel);
				if (num3 + 1 == num4 || num5 < 0)
				{
					result[notes[num3].position] = text4;
					for (int k = num3 + 1; k < num4; k++)
					{
						result[notes[k].position] = "-";
					}
					continue;
				}
				result[notes[num3].position] = string.Join(" ", array.Take(num5 + 1));
				for (int l = num3 + 1; l < num4 - 1; l++)
				{
					result[notes[l].position] = "-";
				}
				result[notes[num4 - 1].position] = string.Join(" ", array.Skip(num5 + 1).Prepend("-"));
			}
			num = i;
		}
	}

	public Phonemizer.Result Process(Phonemizer.Note[] notes, Phonemizer.Note? previous)
	{
		if (notes.Length == 0)
		{
			return new Phonemizer.Result
			{
				phonemes = Array.Empty<Phonemizer.Phoneme>()
			};
		}
		Dictionary<int, string> dictionary = planned;
		if (!planned.ContainsKey(notes[0].position))
		{
			dictionary = new Dictionary<int, string>();
			Plan(notes, dictionary);
		}
		List<Phonemizer.Phoneme> list = new List<Phonemizer.Phoneme>();
		for (int i = 0; i < notes.Length; i++)
		{
			Phonemizer.Note note = notes[i];
			if (!dictionary.TryGetValue(note.position, out var value) || value.Length == 0)
			{
				continue;
			}
			if (value == "?")
			{
				list.Add(new Phonemizer.Phoneme
				{
					phoneme = "error",
					languageId = 1,
					scorePosition = note.position,
					position = note.position - notes[0].position,
					index = i * 1000,
					error = new InvalidDataException("No English pronunciation for '" + note.lyric + "'. Use a phonetic hint in brackets.")
				});
				continue;
			}
			string[] array = value.Split(' ');
			if (arpabet)
			{
				array = array.Select(VocaloidEnglishG2p.ToStudioArpabet).ToArray();
			}
			int num = ((!(array[0] == "-")) ? Array.FindIndex(array, IsVowel) : 0);
			int num2 = Math.Max(1, note.duration);
			if (array.Length > num2)
			{
				List<string> list2 = new List<string>();
				list2.AddRange(array.Take(num2 - 1));
				list2.Add(string.Join(" ", array.Skip(num2 - 1)));
				array = list2.ToArray();
			}
			int num3;
			if (i == 0 && previous.HasValue)
			{
				Phonemizer.Note valueOrDefault = previous.GetValueOrDefault();
				num3 = note.position - (valueOrDefault.position + valueOrDefault.duration);
			}
			else
			{
				num3 = 0;
			}
			int num4 = num3;
			int num5 = ((num > 0 && i == 0) ? Math.Min(Math.Min(num2 / 3, 30), Math.Max(0, (num4 > 0) ? num4 : (previous.HasValue ? (previous.GetValueOrDefault().duration / 4) : 30))) : 0);
			int num6 = ((num5 < num) ? Math.Min(num2 / 3, Math.Max(0, num)) : 0);
			if (num5 < num)
			{
				num5 = 0;
			}
			int num7 = Math.Max(num6, num2 * 2 / 3);
			int num8 = int.MinValue;
			for (int j = 0; j < array.Length; j++)
			{
				int val;
				if (num < 0)
				{
					val = j * num2 / array.Length;
				}
				else if (j < num)
				{
					val = ((num5 > 0) ? (-num5 + j * num5 / num) : (j * num6 / num));
				}
				else
				{
					val = ((j == num) ? num6 : (num7 + (j - num - 1) * (num2 - num7) / (array.Length - num - 1)));
				}
				val = Math.Min(val, num2 - (array.Length - j));
				val = Math.Max(num8 + 1, val);
				num8 = val;
				list.Add(new Phonemizer.Phoneme
				{
					phoneme = array[j],
					languageId = 1,
					scorePosition = note.position,
					position = note.position - notes[0].position + val,
					index = i * 1000 + j
				});
			}
		}
		return new Phonemizer.Result
		{
			phonemes = list.ToArray()
		};
	}
}
