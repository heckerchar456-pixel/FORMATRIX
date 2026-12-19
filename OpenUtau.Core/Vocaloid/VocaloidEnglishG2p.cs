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
		string[] array = text2.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return false;
		}
		if (array.Length == 1 && Regex.IsMatch(text2, "^[A-Za-z]+$"))
		{
			return false;
		}
		return array.All((string tok) => AllKnownPhonemes.Contains(tok) || ArpaToV2V5Table.ContainsKey(Regex.Replace(tok, "[0-2]$", "").ToLowerInvariant()));
	}

	public static string CleanPhoneticHint(string hint, bool targetV6V7 = false)
	{
		if (string.IsNullOrWhiteSpace(hint))
		{
			return "";
		}
		IEnumerable<string> values = hint.Trim().Trim(new char[2] { '[', ']' }).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			.Select((string tok) =>
			{
				string key = Regex.Replace(tok, "[0-2]$", "").ToLowerInvariant();
				if (tok.Length == 1 && AllKnownPhonemes.Contains(tok))
				{
					return tok;
				}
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

	public static string CleanStudioHint(string hint, bool v7)
	{
		string[] source = hint.Trim().Trim(new char[2] { '[', ']' }).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		Dictionary<string, string> arpaTable = (v7 ? ArpaToV6V7Table : ArpaToV2V5Table);
		bool upperArpa = source.Any((string t) => t.Length >= 2 && t == t.ToUpperInvariant()) && source.All((string t) => t == t.ToUpperInvariant() && (arpaTable.ContainsKey(Regex.Replace(t, "[012]$", "")) || t == "AX"));
		return string.Join(" ", source.SelectMany((string token) => NormalizeStudioPhone(upperArpa ? token.ToLowerInvariant() : token, v7)));
	}

	public static string[] NormalizeStudioPhone(string token, bool v7)
	{
		string text = Regex.Replace(token, "[012]$", "").ToLowerInvariant();
		if (!(text == "ax") && !token.Equals("AH0", StringComparison.OrdinalIgnoreCase))
		{
			bool flag;
			switch (token)
			{
			case "Q@":
			case "I@":
			case "O@":
			case "U@":
			case "e@":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				string text2;
				if (token == "Q@")
				{
					text2 = (v7 ? "Q" : "A:");
				}
				else
				{
					text2 = ((!(token == "O@")) ? token.Substring(0, 1) : "O:");
				}
				return new string[2] { text2, "r" };
			}
			if ((!(token == "A:") && !(token == "Q")) || 1 == 0)
			{
				if ((!(token == "oU") && !(token == "@U")) || 1 == 0)
				{
					switch (token)
					{
					case "3:":
						return new string[1] { "@r" };
					case "bh":
					case "gh":
					case "kh":
					case "ph":
					case "l0":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (!flag)
					{
						if (AllKnownPhonemes.Contains(token) && token != "sil")
						{
							return new string[1] { token };
						}
						Dictionary<string, string> dictionary = (v7 ? ArpaToV6V7Table : ArpaToV2V5Table);
						return new string[1] { dictionary.GetValueOrDefault(text, token) };
					}
					return new string[1] { token.Substring(0, 1) };
				}
				return new string[1] { v7 ? "@U" : "oU" };
			}
			return new string[1] { v7 ? "Q" : "A:" };
		}
		return new string[1] { "@" };
	}

	public static string ToStudioArpabet(string token)
	{
		string text;
		if (!(token == "@"))
		{
			text = ArpaToV6V7Table.FirstOrDefault((KeyValuePair<string, string> pair) => pair.Value == token).Key;
			if (text == null)
			{
				return token;
			}
		}
		else
		{
			text = "ax";
		}
		return text;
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
			return G2p.Query(text)?.Select((string p) => Regex.Replace(p, "[0-9]+$", "").ToLowerInvariant()).ToArray();
		}
		catch
		{
			return null;
		}
	}

	public static string[]? QueryEnglishText(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return null;
		}
		MatchCollection matchCollection = Regex.Matches(word.Replace('’', '\'').ToLowerInvariant(), "[a-z]+(?:'[a-z]+)*");
		List<string> list = new List<string>();
		foreach (Match item in matchCollection)
		{
			string[] array = G2p.Query(item.Value);
			if (array == null || array.Length == 0)
			{
				return null;
			}
			list.AddRange(array.Select((string p) => Regex.Replace(p, "[0-9]+$", "").ToLowerInvariant()));
		}
		if (list.Count > 0)
		{
			return list.ToArray();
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
		string[] array = QueryEnglishText(text);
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

	public static string[] AssignWithSustainNotes(string[] lyrics, Func<int, string[]> assign)
	{
		int[] array = (from i in Enumerable.Range(0, lyrics.Length)
			where i == 0 || !lyrics[i].Trim().StartsWith("+~", StringComparison.Ordinal)
			select i).ToArray();
		string[] array2 = Enumerable.Repeat("-", lyrics.Length).ToArray();
		string[] array3 = assign(array.Length);
		for (int num = 0; num < array.Length && num < array3.Length; num++)
		{
			int num2 = array[num];
			array2[num2] = array3[num];
			int num3 = ((num + 1 < array.Length) ? array[num + 1] : lyrics.Length) - 1;
			if (num3 <= num2)
			{
				continue;
			}
			string[] array4 = array3[num].Split(' ', StringSplitOptions.RemoveEmptyEntries);
			int num4 = Array.FindLastIndex(array4, (string p) => V2V5Vowels.Contains(p) || V6V7Vowels.Contains(p));
			if (num4 >= 0)
			{
				array2[num2] = string.Join(" ", array4.Take(num4 + 1));
				for (int num5 = num2 + 1; num5 < num3; num5++)
				{
					array2[num5] = array4[num4];
				}
				array2[num3] = string.Join(" ", array4.Skip(num4));
			}
		}
		return array2;
	}

	public static string[] AssignV7Syllables(string word, bool[] extend, string? hint = null)
	{
		string[] array = Enumerable.Repeat("-", extend.Length).ToArray();
		if (string.IsNullOrWhiteSpace(word))
		{
			return array;
		}
		object obj = hint;
		if (obj == null)
		{
			if (!IsPhoneticString(word))
			{
				string[] array2 = QueryEnglishText(word);
				obj = ((array2 != null) ? string.Join(" ", array2.Select(ConvertArpaToV6V7)) : null);
			}
			else
			{
				obj = CleanPhoneticHint(word, targetV6V7: true);
			}
		}
		string text = (string)obj;
		List<string> list = ((!string.IsNullOrEmpty(text)) ? SplitTokensIntoSyllables(text.Split(' ', StringSplitOptions.RemoveEmptyEntries), targetV6V7: true) : new List<string> { word });
		if (list.Count <= 1 || extend.Length <= 1)
		{
			if (array.Length == 0)
			{
				return array;
			}
			array[0] = ((list.Count > 0) ? string.Join(" ", list) : word);
			return array;
		}
		int num = Math.Min(list.Count, extend.Length);
		for (int i = 0; i < num; i++)
		{
			if (i == extend.Length - 1 && list.Count > extend.Length)
			{
				array[i] = string.Join(" ", list.Skip(i));
			}
			else
			{
				array[i] = list[i];
			}
		}
		return array;
	}
}
