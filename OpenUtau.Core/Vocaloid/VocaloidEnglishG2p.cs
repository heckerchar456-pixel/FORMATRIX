using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenUtau.Core.G2p;

namespace OpenUtau.Core.Vocaloid;

public static class VocaloidEnglishG2p
{
	private static readonly object Gate = new object();

	private static ArpabetG2p? g2pInstance;

	private static readonly Dictionary<string, string> ArpaToV2V5Table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["aa"] = "A:",
		["ae"] = "{",
		["ah"] = "V",
		["ao"] = "O:",
		["aw"] = "aU",
		["ay"] = "aI",
		["b"] = "b",
		["ch"] = "tS",
		["d"] = "d",
		["dh"] = "D",
		["eh"] = "e",
		["er"] = "@r",
		["ey"] = "eI",
		["f"] = "f",
		["g"] = "g",
		["hh"] = "h",
		["ih"] = "I",
		["iy"] = "i:",
		["jh"] = "dZ",
		["k"] = "k",
		["l"] = "l",
		["m"] = "m",
		["n"] = "n",
		["ng"] = "N",
		["ow"] = "oU",
		["oy"] = "OI",
		["p"] = "p",
		["r"] = "r",
		["s"] = "s",
		["sh"] = "S",
		["t"] = "t",
		["th"] = "T",
		["uh"] = "U",
		["uw"] = "u:",
		["v"] = "v",
		["w"] = "w",
		["y"] = "j",
		["z"] = "z",
		["zh"] = "Z",
		["sil"] = "Sil",
		["sp"] = "Sil",
		["-"] = "-"
	};

	private static readonly Dictionary<string, string> ArpaToV6V7Table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["aa"] = "Q",
		["ae"] = "{",
		["ah"] = "V",
		["ao"] = "O:",
		["aw"] = "aU",
		["ay"] = "aI",
		["b"] = "b",
		["ch"] = "tS",
		["d"] = "d",
		["dh"] = "D",
		["eh"] = "e",
		["er"] = "@r",
		["ey"] = "eI",
		["f"] = "f",
		["g"] = "g",
		["hh"] = "h",
		["ih"] = "I",
		["iy"] = "i:",
		["jh"] = "dZ",
		["k"] = "k",
		["l"] = "l",
		["m"] = "m",
		["n"] = "n",
		["ng"] = "N",
		["ow"] = "@U",
		["oy"] = "OI",
		["p"] = "p",
		["r"] = "r",
		["s"] = "s",
		["sh"] = "S",
		["t"] = "t",
		["th"] = "T",
		["uh"] = "U",
		["uw"] = "u:",
		["v"] = "v",
		["w"] = "w",
		["y"] = "j",
		["z"] = "z",
		["zh"] = "Z",
		["sil"] = "Sil",
		["sp"] = "Sil",
		["-"] = "-"
	};

	public static readonly HashSet<string> V2V5Vowels = new HashSet<string>(StringComparer.Ordinal)
	{
		"A:", "{", "V", "@", "O:", "aU", "aI", "e", "@r", "3:",
		"eI", "I", "i:", "oU", "@U", "OI", "U", "u:", "Q", "I@",
		"O@", "Q@", "U@", "e@"
	};

	public static readonly HashSet<string> V6V7Vowels = new HashSet<string>(StringComparer.Ordinal)
	{
		"{", "@", "@r", "@U", "aI", "aU", "e", "eI", "I", "i:",
		"O:", "OI", "Q", "U", "u:", "V", "I@", "O@", "Q@", "U@",
		"e@"
	};

	public static readonly HashSet<string> ArpaVowels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"aa", "ae", "ah", "ao", "aw", "ay", "eh", "er", "ey", "ih",
		"iy", "ow", "oy", "uh", "uw"
	};

	public static readonly HashSet<string> AllKnownPhonemes = new HashSet<string>(StringComparer.Ordinal)
	{
		"A:", "{", "V", "@", "O:", "aU", "aI", "e", "@r", "3:",
		"eI", "I", "i:", "oU", "@U", "OI", "U", "u:", "Q", "I@",
		"O@", "Q@", "U@", "e@", "b", "tS", "d", "D", "f", "g",
		"h", "dZ", "k", "l", "m", "n", "N", "p", "r", "s",
		"S", "t", "T", "v", "w", "j", "z", "Z", "Sil", "sil",
		"-", "br"
	};

	public static ArpabetG2p G2p
	{
		get
		{
			if (g2pInstance == null)
			{
				lock (Gate)
				{
					if (g2pInstance == null)
					{
						g2pInstance = new ArpabetG2p();
					}
				}
			}
			return g2pInstance;
		}
	}

	public static string ConvertArpaToV2V5(string arpaPhone)
	{
		string text = Regex.Replace(arpaPhone, "[0-9]+$", "").ToLowerInvariant();
		if (!ArpaToV2V5Table.TryGetValue(text, out string value))
		{
			return text;
		}
		return value;
	}

	public static string ConvertArpaToV6V7(string arpaPhone)
	{
		string text = Regex.Replace(arpaPhone, "[0-9]+$", "").ToLowerInvariant();
		if (!ArpaToV6V7Table.TryGetValue(text, out string value))
		{
			return text;
		}
		return value;
	}

	public static bool IsPhoneticString(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		string text2 = text.Trim();
		if (text2.StartsWith('[') && text2.EndsWith(']'))
		{
			return true;
		}
		string[] array = text2.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return false;
		}
		return array.All((string tok) => AllKnownPhonemes.Contains(tok) || ArpaToV2V5Table.ContainsKey(tok));
	}

	public static string CleanPhoneticHint(string hint, bool targetV6V7 = false)
	{
		if (string.IsNullOrWhiteSpace(hint))
		{
			return "";
		}
		IEnumerable<string> values = hint.Trim().Trim(new char[2] { '[', ']' }).Split(' ', StringSplitOptions.RemoveEmptyEntries)
			.Select((string tok) =>
			{
				string key = Regex.Replace(tok, "[0-9]+$", "").ToLowerInvariant();
				if (targetV6V7)
				{
					switch (tok)
					{
					case "A:":
						return "Q";
					case "oU":
						return "@U";
					case "3:":
						return "@r";
					default:
					{
						if (!ArpaToV6V7Table.TryGetValue(key, out string value))
						{
							return tok;
						}
						return value;
					}
					}
				}
				switch (tok)
				{
				case "Q":
					return "A:";
				case "@U":
					return "oU";
				case "@r":
				case "3:":
					return "@r";
				default:
				{
					if (!ArpaToV2V5Table.TryGetValue(key, out string value2))
					{
						return tok;
					}
					return value2;
				}
				}
			});
		return string.Join(" ", values);
	}

	public static string[]? QueryWordArpa(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return null;
		}
		string text = new string(word.Where((char c) => char.IsLetter(c) || c == '\'').ToArray()).ToLowerInvariant();
		if (text.Length == 0)
		{
			return null;
		}
		try
		{
			string[] array = G2p.Query(text);
			if (array != null && array.Length != 0)
			{
				return array.Select((string p) => Regex.Replace(p, "[0-9]+$", "").ToLowerInvariant()).ToArray();
			}
		}
		catch
		{
		}
		return null;
	}

	public static string? QueryAsV2V5Sampa(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return null;
		}
		string text = word.Trim();
		if (IsPhoneticString(text))
		{
			return CleanPhoneticHint(text);
		}
		string[] array = QueryWordArpa(text);
		if (array != null && array.Length != 0)
		{
			return string.Join(" ", array.Select(ConvertArpaToV2V5));
		}
		return null;
	}

	public static string? QueryAsV6Sampa(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return null;
		}
		string text = word.Trim();
		if (IsPhoneticString(text))
		{
			return CleanPhoneticHint(text, targetV6V7: true);
		}
		string[] array = QueryWordArpa(text);
		if (array != null && array.Length != 0)
		{
			return string.Join(" ", array.Select(ConvertArpaToV6V7));
		}
		return null;
	}

	public static List<string> SplitTokensIntoSyllables(string[] tokens, bool targetV6V7 = false)
	{
		HashSet<string> hashSet = (targetV6V7 ? V6V7Vowels : V2V5Vowels);
		List<int> list = new List<int>();
		for (int i = 0; i < tokens.Length; i++)
		{
			if (hashSet.Contains(tokens[i]) || ArpaVowels.Contains(tokens[i]))
			{
				list.Add(i);
			}
		}
		List<string> list2 = new List<string>();
		if (list.Count <= 1)
		{
			list2.Add(string.Join(" ", tokens));
			return list2;
		}
		int num = 0;
		for (int j = 0; j < list.Count - 1; j++)
		{
			int num2 = list[j];
			int num3 = list[j + 1] - num2 - 1;
			int num4 = num2 + 1 + ((num3 >= 2) ? 1 : 0);
			list2.Add(string.Join(" ", tokens[num..num4]));
			num = num4;
		}
		list2.Add(string.Join(" ", tokens[num..]));
		return list2;
	}

	public static string[] AssignV7Syllables(string word, bool[] extend)
	{
		string[] array = Enumerable.Repeat("-", extend.Length).ToArray();
		if (string.IsNullOrWhiteSpace(word))
		{
			return array;
		}
		string text = QueryAsV6Sampa(word);
		if (string.IsNullOrEmpty(text))
		{
			array[0] = word;
			return array;
		}
		List<string> list = SplitTokensIntoSyllables(text.Split(' ', StringSplitOptions.RemoveEmptyEntries), targetV6V7: true);
		int num = 0;
		for (int i = 0; i < extend.Length; i++)
		{
			if (i == 0 || !extend[i])
			{
				if (num < list.Count)
				{
					array[i] = list[num];
					num++;
				}
				else
				{
					array[i] = "-";
				}
			}
			else
			{
				array[i] = "-";
			}
		}
		if (num < list.Count)
		{
			int num2 = extend.Length - 1;
			array[num2] = ((array[num2] == "-") ? "" : (array[num2] + " ")) + string.Join(" ", list.Skip(num));
		}
		return array;
	}
}
