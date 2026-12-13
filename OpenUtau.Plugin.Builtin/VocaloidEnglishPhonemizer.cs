using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Vocaloid;

namespace OpenUtau.Plugin.Builtin;

[Phonemizer("Vocaloid English Phonemizer", "EN VOCALOID", "OpenUtau Fork", "EN")]
public class VocaloidEnglishPhonemizer : Phonemizer
{
	private readonly Dictionary<int, string> notePhonemes = new Dictionary<int, string>();

	private static readonly HashSet<string> RestLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "r", "rest", "sil", "pau", "sp", "", "cl" };

	private static readonly HashSet<string> BreathLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "br", "ap", "息" };

	private static readonly Dictionary<string, string> RomajiFallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["a"] = "A:",
		["i"] = "i:",
		["u"] = "u:",
		["e"] = "e",
		["o"] = "oU",
		["n"] = "n",
		["nn"] = "n",
		["ka"] = "k A:",
		["ki"] = "k i:",
		["ku"] = "k u:",
		["ke"] = "k e",
		["ko"] = "k oU",
		["sa"] = "s A:",
		["si"] = "S i:",
		["shi"] = "S i:",
		["su"] = "s u:",
		["se"] = "s e",
		["so"] = "s oU",
		["ta"] = "t A:",
		["ti"] = "tS i:",
		["chi"] = "tS i:",
		["tu"] = "ts u:",
		["tsu"] = "ts u:",
		["te"] = "t e",
		["to"] = "t oU",
		["na"] = "n A:",
		["ni"] = "n i:",
		["nu"] = "n u:",
		["ne"] = "n e",
		["no"] = "n oU",
		["ha"] = "h A:",
		["hi"] = "h i:",
		["fu"] = "f u:",
		["hu"] = "h u:",
		["he"] = "h e",
		["ho"] = "h oU",
		["ma"] = "m A:",
		["mi"] = "m i:",
		["mu"] = "m u:",
		["me"] = "m e",
		["mo"] = "m oU",
		["ya"] = "j A:",
		["yu"] = "j u:",
		["yo"] = "j oU",
		["ra"] = "r A:",
		["ri"] = "r i:",
		["ru"] = "r u:",
		["re"] = "r e",
		["ro"] = "r oU",
		["wa"] = "w A:",
		["wo"] = "w oU",
		["ga"] = "g A:",
		["gi"] = "g i:",
		["gu"] = "g u:",
		["ge"] = "g e",
		["go"] = "g oU",
		["za"] = "z A:",
		["ji"] = "dZ i:",
		["zu"] = "z u:",
		["ze"] = "z e",
		["zo"] = "z oU",
		["da"] = "d A:",
		["de"] = "d e",
		["do"] = "d oU",
		["ba"] = "b A:",
		["bi"] = "b i:",
		["bu"] = "b u:",
		["be"] = "b e",
		["bo"] = "b oU",
		["pa"] = "p A:",
		["pi"] = "p i:",
		["pu"] = "p u:",
		["pe"] = "p e",
		["po"] = "p oU"
	};

	private static readonly HashSet<string> EnglishVowels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"{", "@", "@r", "@U", "aI", "aU", "e", "eI", "I", "i:",
		"O:", "OI", "Q", "U", "u:", "V", "I@", "O@", "Q@", "U@",
		"e@", "A:", "3:", "oU", "aa", "ae", "ah", "ao", "aw", "ay",
		"eh", "er", "ey", "ih", "iy", "ow", "oy", "uh", "uw"
	};

	public override void SetSinger(USinger singer)
	{
	}

	public override void SetUp(Note[][] groups, UProject project, UTrack track)
	{
		notePhonemes.Clear();
		if (groups == null || groups.Length == 0)
		{
			return;
		}
		int num = 0;
		while (num < groups.Length)
		{
			Note[] array = groups[num];
			if (array.Length == 0)
			{
				num++;
				continue;
			}
			Note note = array[0];
			string text = (note.lyric ?? string.Empty).Trim();
			if (RestLyrics.Contains(text))
			{
				notePhonemes[note.position] = "";
				num++;
				continue;
			}
			if (BreathLyrics.Contains(text))
			{
				notePhonemes[note.position] = "br";
				num++;
				continue;
			}
			if (!string.IsNullOrWhiteSpace(note.phoneticHint))
			{
				notePhonemes[note.position] = VocaloidEnglishG2p.CleanPhoneticHint(note.phoneticHint);
				AssignExtensions(array, "-");
				num++;
				continue;
			}
			if (IsExtension(text))
			{
				notePhonemes[note.position] = "-";
				AssignExtensions(array, "-");
				num++;
				continue;
			}
			if (text.StartsWith('[') && text.EndsWith(']'))
			{
				string value = VocaloidEnglishG2p.CleanPhoneticHint(text);
				notePhonemes[note.position] = value;
				AssignExtensions(array, "-");
				num++;
				continue;
			}
			if (text.EndsWith('-') || (num + 1 < groups.Length && groups[num + 1].Length != 0 && (groups[num + 1][0].lyric ?? "").Trim().StartsWith('-')))
			{
				List<Note[]> list = new List<Note[]>();
				List<string> list2 = new List<string>();
				list.Add(array);
				list2.Add(text.Trim('-'));
				int num2 = num + 1;
				while (num2 < groups.Length && groups[num2].Length != 0)
				{
					string text2 = (groups[num2][0].lyric ?? "").Trim();
					if (!text2.StartsWith('-') && !text2.EndsWith('-'))
					{
						break;
					}
					list.Add(groups[num2]);
					string text3 = text2.Trim('-');
					if (text3.Length > 0)
					{
						list2.Add(text3);
					}
					num2++;
					if (!text2.EndsWith('-') && (num2 >= groups.Length || !(groups[num2][0].lyric ?? "").Trim().StartsWith('-')))
					{
						break;
					}
				}
				string text4 = VocaloidEnglishG2p.QueryAsV2V5Sampa(string.Join("", list2));
				if (text4 != null)
				{
					List<string> list3 = VocaloidEnglishG2p.SplitTokensIntoSyllables(text4.Split(' ', StringSplitOptions.RemoveEmptyEntries));
					for (int i = 0; i < list.Count; i++)
					{
						Note[] array2 = list[i];
						string value2 = ((i < list3.Count) ? list3[i] : "-");
						notePhonemes[array2[0].position] = value2;
						AssignExtensions(array2, "-");
					}
					if (list3.Count > list.Count && list.Count > 0)
					{
						Note note2 = list[list.Count - 1][0];
						notePhonemes.TryGetValue(note2.position, out string _);
						string value4 = string.Join(" ", list3.Skip(list.Count - 1));
						notePhonemes[note2.position] = value4;
					}
					num = num2;
					continue;
				}
			}
			string text5 = text.Trim();
			string text6 = null;
			if (VocaloidEnglishG2p.IsPhoneticString(text5))
			{
				text6 = VocaloidEnglishG2p.CleanPhoneticHint(text5);
			}
			if (text6 == null && RomajiFallback.TryGetValue(text5, out string value5))
			{
				text6 = value5;
			}
			if (text6 == null)
			{
				text6 = VocaloidEnglishG2p.QueryAsV2V5Sampa(text5);
			}
			if (string.IsNullOrWhiteSpace(text6))
			{
				text6 = text5;
			}
			notePhonemes[note.position] = text6;
			AssignExtensions(array, "-");
			num++;
		}
	}

	private static Phoneme[] BuildTimedPhonemes(string ph, int noteDuration, int gapToPrev)
	{
		if (string.IsNullOrWhiteSpace(ph))
		{
			return Array.Empty<Phoneme>();
		}
		string[] array = ph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return Array.Empty<Phoneme>();
		}
		if (array.Length == 1)
		{
			return new Phoneme[1]
			{
				new Phoneme
				{
					phoneme = array[0],
					position = 0,
					index = 0
				}
			};
		}
		int num = -1;
		for (int i = 0; i < array.Length; i++)
		{
			if (EnglishVowels.Contains(array[i]))
			{
				num = i;
				break;
			}
		}
		List<Phoneme> list = new List<Phoneme>();
		if (num <= 0)
		{
			list.Add(new Phoneme
			{
				phoneme = array[0],
				position = 0,
				index = 0
			});
			int num2 = Math.Max(20, (int)((double)noteDuration * 0.7 / (double)(array.Length - 1)));
			for (int j = 1; j < array.Length; j++)
			{
				list.Add(new Phoneme
				{
					phoneme = array[j],
					position = Math.Min(noteDuration - 20, (int)((double)noteDuration * 0.3) + (j - 1) * num2),
					index = j
				});
			}
		}
		else
		{
			int num3 = num;
			int val = 40;
			if (gapToPrev < int.MaxValue)
			{
				val = ((gapToPrev <= 0) ? 30 : Math.Min(val, (int)((double)gapToPrev * 0.75)));
			}
			int num4 = Math.Max(15, Math.Min(val, num3 * 30));
			for (int k = 0; k < num3; k++)
			{
				int position = -num4 + k * num4 / num3;
				list.Add(new Phoneme
				{
					phoneme = array[k],
					position = position,
					index = k
				});
			}
			list.Add(new Phoneme
			{
				phoneme = array[num],
				position = 0,
				index = num
			});
			int num5 = array.Length - (num + 1);
			if (num5 > 0)
			{
				int num6 = (int)((double)noteDuration * 0.65);
				int num7 = Math.Max(20, (int)((double)(noteDuration - num6) / (double)num5));
				for (int l = 0; l < num5; l++)
				{
					int num8 = num + 1 + l;
					list.Add(new Phoneme
					{
						phoneme = array[num8],
						position = Math.Min(noteDuration - 20, num6 + l * num7),
						index = num8
					});
				}
			}
		}
		return list.ToArray();
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		if (notes == null || notes.Length == 0)
		{
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		}
		Note note = notes[0];
		string text = (note.lyric ?? string.Empty).Trim();
		int gapToPrev = (prevNeighbour.HasValue ? (note.position - (prevNeighbour.Value.position + prevNeighbour.Value.duration)) : int.MaxValue);
		if (!string.IsNullOrEmpty(note.phoneticHint))
		{
			List<Phoneme> list = new List<Phoneme>(BuildTimedPhonemes(VocaloidEnglishG2p.CleanPhoneticHint(note.phoneticHint), note.duration, gapToPrev));
			for (int i = 1; i < notes.Length; i++)
			{
				list.Add(new Phoneme
				{
					phoneme = "-",
					position = notes[i].position - note.position,
					index = i * 1000
				});
			}
			return new Result
			{
				phonemes = list.ToArray()
			};
		}
		if (RestLyrics.Contains(text))
		{
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		}
		if (BreathLyrics.Contains(text))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = "br",
						position = 0,
						index = 0
					}
				}
			};
		}
		if (IsExtension(text))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = "-",
						position = 0,
						index = 0
					}
				}
			};
		}
		if (!notePhonemes.TryGetValue(note.position, out string value) || string.IsNullOrEmpty(value))
		{
			value = VocaloidEnglishG2p.QueryAsV2V5Sampa(text) ?? text;
		}
		List<Phoneme> list2 = new List<Phoneme>(BuildTimedPhonemes(value, note.duration, gapToPrev));
		for (int j = 1; j < notes.Length; j++)
		{
			string phoneme = (notePhonemes.TryGetValue(notes[j].position, out string value2) ? value2 : "-");
			list2.Add(new Phoneme
			{
				phoneme = phoneme,
				position = notes[j].position - note.position,
				index = j * 1000
			});
		}
		return new Result
		{
			phonemes = list2.ToArray()
		};
	}

	public override void CleanUp()
	{
		notePhonemes.Clear();
	}

	private void AssignExtensions(Note[] group, string phoneme)
	{
		for (int i = 1; i < group.Length; i++)
		{
			notePhonemes[group[i].position] = phoneme;
		}
	}

	private static bool IsExtension(string lyric)
	{
		if (!lyric.StartsWith("+~") && !lyric.StartsWith("+*") && !lyric.StartsWith("+"))
		{
			return lyric == "-";
		}
		return true;
	}
}
