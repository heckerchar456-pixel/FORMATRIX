using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace OpenUtau.Core.V6;

/// <summary>
/// 将西班牙语歌词（拉丁美洲读音）近似为 VOCALOID6 日语音素。
/// </summary>
public static class V6SpanishG2p
{
	/// <summary>辅音或元音单元；Glide 表示非音节核的 i/u。</summary>
	private sealed record Unit(string Phoneme, bool Vowel, bool Glide = false, char Letter = ' ');

	/// <summary>日语中辅音与 i 或 j 结合时使用的腭化音素。</summary>
	private static readonly Dictionary<string, string> Palatal = new Dictionary<string, string>
	{
		["k"] = "k'", ["g"] = "g'", ["b"] = "b'", ["p"] = "p'", ["m"] = "m'", ["4"] = "4'",
		["n"] = "J", ["h"] = "C", ["t"] = "t'", ["d"] = "d'", ["p\\"] = "p\\'"
	};

	/// <summary>把一个词切分为音节，每个音节是以空格分隔的音素；无法读出时返回 null。</summary>
	public static string[]? Syllables(string lyric)
	{
		List<Unit> units = Parse(Normalize(lyric));
		if (units.Count == 0)
		{
			return null;
		}
		int[] nuclei = Enumerable.Range(0, units.Count).Where(i => units[i].Vowel && !units[i].Glide).ToArray();
		List<int> starts = [0];
		for (int n = 1; n < nuclei.Length; n++)
		{
			int previous = nuclei[n - 1];
			int start = nuclei[n];
			// 后响音前的滑音属于上一个音节。
			int first = previous + 1;
			while (first < start && units[first].Vowel && units[first].Glide && !(first + 1 < units.Count && first + 1 == start))
			{
				first++;
			}
			if (start - 1 >= first)
			{
				start--;
				// 介音与其前面的辅音一起进入下一个音节。
				if (units[start].Glide && start - 1 >= first)
				{
					start--;
				}
				if (start - 1 >= first && IsOnsetCluster(units[start - 1], units[start]))
				{
					start--;
				}
			}
			starts.Add(start);
		}
		starts.Add(units.Count);
		return Enumerable.Range(0, starts.Count - 1)
			.Select(n => Render(units, starts[n], starts[n + 1]))
			.ToArray();
	}

	/// <summary>把音节分配到同一个词的多个音符上，规则与其他 V6 语言一致。</summary>
	public static string[] Distribute(string[] syllables, bool[] extend)
	{
		string[] result = Enumerable.Repeat("-", extend.Length).ToArray();
		int[] slots = Enumerable.Range(0, extend.Length).Where(i => i == 0 || !extend[i]).ToArray();
		int count = Math.Min(slots.Length, syllables.Length);
		for (int n = 0; n < count; n++)
		{
			int slot = slots[n];
			int next = n + 1 == count ? extend.Length : slots[n + 1];
			result[slot] = n + 1 == count ? string.Join(" ", syllables.Skip(n)) : syllables[n];
			if (next > slot + 1)
			{
				// 延长音符时把尾辅音移到最后一个音符。
				string[] tokens = result[slot].Split(' ');
				int vowel = Array.FindLastIndex(tokens, IsVowel);
				if (vowel >= 0 && vowel < tokens.Length - 1)
				{
					result[slot] = string.Join(" ", tokens[..(vowel + 1)]);
					result[next - 1] = "- " + string.Join(" ", tokens[(vowel + 1)..]);
				}
			}
		}
		return result;
	}

	private static bool IsVowel(string phoneme) => phoneme is "a" or "e" or "i" or "o" or "M";

	private static bool IsOnsetCluster(Unit first, Unit second)
	{
		return !first.Vowel && second.Letter is 'l' or 'r' && first.Letter is 'p' or 'b' or 't' or 'd' or 'k' or 'g' or 'f' or 'c' or 'v';
	}

	private static string Normalize(string lyric)
	{
		return new string(lyric.Normalize(NormalizationForm.FormC).ToLowerInvariant().Where(char.IsLetter).ToArray());
	}

	private static bool IsVowelLetter(char c) => "aeiouáéíóúü".Contains(c);

	private static List<Unit> Parse(string word)
	{
		List<Unit> units = [];
		char At(int i) => i >= 0 && i < word.Length ? word[i] : ' ';
		void Consonant(string phoneme, char letter) => units.Add(new Unit(phoneme, false, false, letter));
		for (int i = 0; i < word.Length; i++)
		{
			char c = word[i];
			char next = At(i + 1);
			bool front = "eiéí".Contains(next);
			switch (c)
			{
				case 'a' or 'á': units.Add(new Unit("a", true)); break;
				case 'e' or 'é': units.Add(new Unit("e", true)); break;
				case 'o' or 'ó': units.Add(new Unit("o", true)); break;
				case 'í': units.Add(new Unit("i", true)); break;
				case 'ú': units.Add(new Unit("M", true)); break;
				case 'ü': units.Add(new Unit("w", true, true)); break;
				case 'i' or 'u':
				{
					// 紧邻其他元音的非重读 i/u 作滑音；"iu"、"ui" 中前一个作滑音。
					bool before = IsVowelLetter(next) && next != c;
					bool after = i > 0 && units.Count > 0 && units[^1].Vowel && !units[^1].Glide;
					bool glide = before || after;
					string phoneme = c == 'i' ? (glide ? "j" : "i") : (glide ? "w" : "M");
					units.Add(new Unit(phoneme, true, glide));
					break;
				}
				case 'y':
					if (IsVowelLetter(next)) Consonant("j", 'y');
					else units.Add(units.Count > 0 && units[^1].Vowel ? new Unit("j", true, true) : new Unit("i", true));
					break;
				case 'b' or 'v': Consonant("b", c); break;
				case 'c':
					if (next == 'h') { Consonant("tS", 'h'); i++; }
					else Consonant(front ? "s" : "k", front ? 's' : 'c');
					break;
				case 'd': Consonant("d", c); break;
				case 'f': Consonant("p\\", c); break;
				case 'g':
					if (next == 'u' && "eiéí".Contains(At(i + 2))) { Consonant("g", c); i++; }
					else Consonant(front ? "h" : "g", front ? 'j' : 'g');
					break;
				case 'h': break;
				case 'j': Consonant("h", c); break;
				case 'k': Consonant("k", c); break;
				case 'l':
					if (next == 'l') { Consonant("j", 'y'); i++; }
					else Consonant("4", c);
					break;
				case 'm': Consonant("m", c); break;
				case 'n': Consonant("n", c); break;
				case 'ñ': Consonant("J", c); break;
				case 'p': Consonant("p", c); break;
				case 'q':
					Consonant("k", 'k');
					if (next == 'u') i++;
					break;
				case 'r':
					// 日语没有颤音，rr 用两个弹音近似。
					if (next == 'r') { Consonant("4 4", 'R'); i++; }
					else Consonant("4", c);
					break;
				case 's' or 'z': Consonant("s", 's'); break;
				case 't': Consonant("t", c); break;
				case 'w': units.Add(new Unit("w", true, true)); break;
				case 'x': Consonant("k", 'k'); Consonant("s", 's'); break;
				default: return [];
			}
		}
		// 只有滑音而没有音节核时（例如单独的 "y"），按元音处理。
		if (units.Count > 0 && units.All(u => !u.Vowel || u.Glide))
		{
			int last = units.FindLastIndex(u => u.Vowel);
			if (last >= 0)
			{
				string phoneme = units[last].Phoneme == "w" ? "M" : "i";
				units[last] = new Unit(phoneme, true);
			}
		}
		return units;
	}

	private static string Render(List<Unit> units, int start, int end)
	{
		List<string> result = [];
		for (int i = start; i < end; i++)
		{
			Unit unit = units[i];
			Unit? next = i + 1 < end ? units[i + 1] : null;
			string phoneme = unit.Phoneme;
			if (!unit.Vowel && next is { Phoneme: "i" or "j" } && Palatal.TryGetValue(phoneme, out string? palatal))
			{
				result.Add(palatal);
				// 滑音已体现在腭化辅音里。
				if (next.Glide)
				{
					i++;
				}
				continue;
			}
			// 音节尾的鼻音使用日语拨音。
			bool coda = phoneme is "n" or "m" && (next == null || !next.Vowel) && units.Take(i).Skip(start).Any(u => u.Vowel);
			result.Add(coda ? "N\\" : phoneme);
		}
		return string.Join(" ", result);
	}
}
