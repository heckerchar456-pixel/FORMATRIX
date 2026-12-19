using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenUtau.Core.V6.Synthesis;

public static class PhonemeConversion
{
	private static readonly Dictionary<string, string> Japanese = Pairs("a a", "i i", "M u", "e e", "o o", "k k", "k' ky", "g g", "g' gy", "s s", "S sh", "t t", "t' ty", "d d", "d' dy", "tS ch", "ts ts", "n n", "J ny", "z z", "Z j", "dz z", "dZ j", "h h", "h\\ h", "C hy", "p p", "p' py", "p\\ f", "p\\' f", "b b", "b' by", "m m", "m' my", "j y", "4 r", "4' ry", "w w", "N\\ N", "- -", "Sil sil");

	private static readonly Dictionary<string, string> JapaneseBeforeI = Pairs("k' k", "t' t", "J n", "C h", "m' m", "4' r", "g' g", "d' d", "b' b", "p' p");

	private static readonly Dictionary<string, string> English = Pairs("{ ae", "@ ah", "@r er", "@U ow", "aI ay", "aU aw", "b b", "bh b", "d d", "D dh", "dh d", "dZ jh", "e eh", "eI ey", "f f", "g g", "gh g", "h hh", "I ih", "i: iy", "j y", "k k", "kh k", "l l", "l0 l", "m m", "n n", "N ng", "O: ao", "OI oy", "p p", "ph p", "Q aa", "r r", "s s", "S sh", "t t", "T th", "th t", "tS ch", "U uh", "u: uw", "v v", "V ah", "w w", "z z", "Z zh", "- -", "Sil sil", "A: aa", "3: er", "oU ow", "aa aa", "ae ae", "ah ah", "ao ao", "aw aw", "ay ay", "eh eh", "er er", "ey ey", "ih ih", "iy iy", "ow ow", "oy oy", "uh uh", "uw uw", "ch ch", "jh jh", "ng ng", "sh sh", "zh zh", "sil sil");

	private static readonly Dictionary<string, string[]> EnglishSplit = new Dictionary<string, string[]>
	{
		["I@"] = new string[2] { "ih", "r" },
		["O@"] = new string[2] { "ao", "r" },
		["Q@"] = new string[2] { "aa", "r" },
		["U@"] = new string[2] { "uh", "r" },
		["e@"] = new string[2] { "eh", "r" }
	};

	private static readonly Dictionary<string, string> FromArpabetTable = Pairs("aa Q", "ae {", "ah V", "ao O:", "aw aU", "ay aI", "b b", "ch tS", "d d", "dh D", "eh e", "er @r", "ey eI", "f f", "g g", "hh h", "ih I", "iy i:", "jh dZ", "k k", "l l", "m m", "n n", "ng N", "ow @U", "oy OI", "p p", "r r", "s s", "sh S", "t t", "th T", "uh U", "uw u:", "v v", "w w", "y j", "z z", "zh Z", "sil Sil", "- -");

	private static readonly Dictionary<string, string> Chinese = "N aa ae ah ao aw ay b by ch cl d dh dy e eh er ey f g gy h hh hy ih iy j jh k ky l m my n ng ny ow oy p py r ry s sh t th ts ty uh uw v w wo z zh 7 @N @U @_n @` AN AU UN aI a_n ei iN i\\ i_n i` k_h p_h s\\ s` t_h ts\\ ts\\_h ts_h ts` ts`_h x y_n z` -".Split(' ').ToDictionary((string p) => p, (string p) => p).Concat(Pairs("y y|CH", "a a|CH", "i i|CH", "u u|CH", "o o|CH", "Sil sil"))
		.ToDictionary((KeyValuePair<string, string> p) => p.Key, (KeyValuePair<string, string> p) => p.Value);

	private static readonly Dictionary<string, string[]> ChineseSplit = "ia i@U iAN iAU iE_n iE_r iUN u@N u@_n uAN ua uaI ua_n uei uo yE_r y{_n".Split(' ').ToDictionary((string p) => p, (string p) => new string[2]
	{
		p + "+0",
		p + "+1"
	});

	public static IReadOnlyList<string> ToArpabet(string token)
	{
		if (!English.TryGetValue(token, out string value))
		{
			if (!EnglishSplit.TryGetValue(token, out string[] value2))
			{
				return new string[1] { token };
			}
			return value2;
		}
		return new string[1] { value };
	}

	public static string FromArpabet(string token)
	{
		string text = Regex.Replace(token, "[012]$", "").ToLowerInvariant();
		if (text == "ax" || token.Equals("AH0", StringComparison.OrdinalIgnoreCase))
		{
			return "@";
		}
		return text switch
		{
			"dx" => "d", 
			"dr" => "d r", 
			"tr" => "t r", 
			_ => FromArpabetTable.GetValueOrDefault(text, token), 
		};
	}

	private static Dictionary<string, string> Pairs(params string[] pairs)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		for (int i = 0; i < pairs.Length; i++)
		{
			string[] array = pairs[i].Split(' ');
			if (array.Length >= 2)
			{
				dictionary[array[0]] = array[1];
			}
		}
		return dictionary;
	}

	public static List<(string name, int source)> ToModel(string phonemes, int language)
	{
		string[] array = phonemes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		List<(string, int)> result = new List<(string, int)>();
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i];
			switch (language)
			{
			case 0:
			{
				if (((i + 1 < array.Length) ? array[i + 1] : "Sil") == "i" && JapaneseBeforeI.TryGetValue(text, out string value))
				{
					result.Add((value, i));
				}
				else
				{
					result.Add((Japanese.GetValueOrDefault(text, "sil"), i));
				}
				break;
			}
			case 1:
				Add(text, i, English, EnglishSplit);
				break;
			case 4:
				Add(text, i, Chinese, ChineseSplit);
				break;
			default:
				throw new ArgumentOutOfRangeException("language");
			}
		}
		return result;
		void Add(string token, int item, Dictionary<string, string> map, Dictionary<string, string[]> split)
		{
			string[] value3;
			if (map.TryGetValue(token, out string value2))
			{
				result.Add((value2, item));
			}
			else if (split.TryGetValue(token, out value3))
			{
				result.AddRange(value3.Select((string p) => (p: p, i: item)));
			}
			else
			{
				result.Add(("sil", item));
			}
		}
	}
}
