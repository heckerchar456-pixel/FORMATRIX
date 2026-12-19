using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.V6;
using OpenUtau.Core.Vocaloid;

namespace OpenUtau.Core.V7;

public abstract class V7Phonemizer : Phonemizer
{
	protected V7Singer? singer;

	protected USinger? rawSinger;

	protected readonly Dictionary<int, Phoneme[]> results = new Dictionary<int, Phoneme[]>();

	protected readonly Dictionary<int, string> failures = new Dictionary<int, string>();

	private static readonly HashSet<string> BreathLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "br", "息" };

	private static readonly HashSet<string> RestLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"r", "rest", "br", "息", "sil", "pau", "sp", "ap", "cl", "っ",
		"ッ"
	};

	private static readonly Regex Kana = new Regex("^[\\u3040-\\u30ff]+");

	private static readonly Regex PitchSuffix = new Regex("_?[A-G][#b]?\\d$");

	private static readonly HashSet<string> JapaneseVowels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a", "i", "M", "u", "e", "o" };

	private static readonly HashSet<string> ChineseVowels = new HashSet<string>
	{
		"7", "@N", "@U", "@_n", "@`", "AN", "AU", "UN", "aI", "a_n",
		"ei", "iN", "i_n", "i`", "y_n", "y", "a", "i", "u", "o",
		"ia", "i@U", "iAN", "iAU", "iE_n", "iE_r", "iUN", "u@N", "u@_n", "uAN",
		"ua", "uaI", "ua_n", "uei", "uo", "yE_r", "y{_n"
	};

	private VocaloidEnglishNotePlanner? english;

	private static string? nativeDirectory;

	protected abstract int LanguageId { get; }

	protected virtual bool Arpabet => false;

	private VocaloidEnglishNotePlanner English => english ?? (english = new VocaloidEnglishNotePlanner(!(rawSinger is VocaloidSinger), Arpabet && !(rawSinger is VocaloidSinger), (rawSinger is VocaloidSinger) ? null : new Func<string, string>(PronounceV7)));

	private static string? PronounceV7(string word)
	{
		if (word.Any(char.IsWhiteSpace))
		{
			return null;
		}
		try
		{
			string text = V6G2p.Assign(word, null, 1, new bool[1], GetNativeDirectory())[0];
			if (text == "-" || text == word)
			{
				return null;
			}
			return VocaloidEnglishG2p.CleanStudioHint(string.Join(" ", from p in text.Split(' ')
				select p switch
				{
					"bh" => "b", 
					"gh" => "g", 
					"kh" => "k", 
					"ph" => "p", 
					"th" => "t", 
					"dh" => "d", 
					"l0" => "l", 
					_ => p, 
				}), v7: true);
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	public override void SetSinger(USinger singer)
	{
		if (rawSinger != singer)
		{
			english = null;
		}
		rawSinger = singer;
		this.singer = singer as V7Singer;
	}

	public static string GetNativeDirectory()
	{
		if (nativeDirectory != null && Directory.Exists(nativeDirectory))
		{
			return nativeDirectory;
		}
		string environmentVariable = Environment.GetEnvironmentVariable("OPENV7_NATIVE");
		if (!string.IsNullOrEmpty(environmentVariable) && Directory.Exists(environmentVariable))
		{
			return nativeDirectory = environmentVariable;
		}
		string[] array = new string[6];
		InlineArray5<string> buffer = default;
		buffer[0] = AppContext.BaseDirectory;
		buffer[1] = "V6";
		buffer[2] = "host";
		buffer[3] = "runtime";
		buffer[4] = "win-x64";
		array[0] = Path.Combine(buffer);
		array[1] = Path.Combine(AppContext.BaseDirectory, "V6", "host");
		array[2] = "C:\\Program Files\\VOCALOID7\\Editor";
		array[3] = "C:\\Program Files\\VOCALOID6\\Editor";
		array[4] = Path.Combine(AppContext.BaseDirectory, "OpenV7");
		array[5] = AppContext.BaseDirectory;
		string[] array2 = array;
		string[] array3 = array2;
		foreach (string path in array3)
		{
			if (File.Exists(Path.Combine(path, "G2PAManager_ENG.dll")))
			{
				return nativeDirectory = path;
			}
		}
		return nativeDirectory = array2[0];
	}

	public static string? CleanLyric(int languageId, string lyric)
	{
		if (string.IsNullOrWhiteSpace(lyric))
		{
			return null;
		}
		string text = lyric.Trim();
		if (RestLyrics.Contains(text))
		{
			return null;
		}
		if (languageId == 1 || VocaloidEnglishG2p.IsPhoneticString(text))
		{
			string text2 = text.TrimEnd(new char[2] { '↑', '↓' }).Trim();
			if (!VocaloidEnglishG2p.IsPhoneticString(text2))
			{
				text2 = PitchSuffix.Replace(text2, "").Trim();
			}
			if (!string.IsNullOrEmpty(text2) && !RestLyrics.Contains(text2))
			{
				return text2;
			}
			return null;
		}
		string[] array = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return null;
		}
		string input = array[^1];
		Match match = ((languageId == 0) ? Kana.Match(input) : Match.Empty);
		input = (match.Success ? match.Value : PitchSuffix.Replace(input, "").TrimEnd(new char[2] { '↑', '↓' }));
		if (input.Length != 0 && !RestLyrics.Contains(input))
		{
			return input;
		}
		return null;
	}

	public static bool IsRest(int languageId, Note[] group)
	{
		if (string.IsNullOrWhiteSpace(group[0].phoneticHint))
		{
			return CleanLyric(languageId, group[0].lyric) == null;
		}
		return false;
	}

	private static bool IsVowelExtension(Note note)
	{
		if (!(note.lyric == "-") && !note.lyric.StartsWith("+~") && !note.lyric.StartsWith("+*"))
		{
			return note.lyric.StartsWith("+");
		}
		return true;
	}

	private static bool IsVowel(int language, string phoneme)
	{
		return (language switch
		{
			0 => JapaneseVowels, 
			1 => VocaloidEnglishG2p.V6V7Vowels, 
			_ => ChineseVowels, 
		}).Contains(phoneme);
	}

	public override void SetUp(Note[][] groups, UProject project, UTrack track)
	{
		if (LanguageId == 1)
		{
			English.SetUp(groups);
			return;
		}
		results.Clear();
		failures.Clear();
		List<Note[]> list = new List<Note[]>();
		foreach (Note[] array in groups)
		{
			if (array.Length != 0)
			{
				Note note = array[0];
				string item = note.lyric?.Trim() ?? "";
				if (BreathLyrics.Contains(item))
				{
					results[note.position] = new Phoneme[1]
					{
						new Phoneme
						{
							phoneme = "br",
							position = 0
						}
					};
				}
				else if (IsRest(LanguageId, array))
				{
					results[note.position] = Array.Empty<Phoneme>();
				}
				else
				{
					list.Add(array);
				}
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		string text = GetNativeDirectory();
		for (int j = 0; j < list.Count; j++)
		{
			Note[] array2 = list[j];
			Note note2 = array2[0];
			int num = ((j > 0) ? (note2.position - (list[j - 1][^1].position + list[j - 1][^1].duration)) : int.MaxValue);
			List<Note[]> list2 = new List<Note[]> { array2 };
			int k;
			for (k = j + 1; k < list.Count; k++)
			{
				if (list[k][0].position != list2[list2.Count - 1][^1].position + list2[list2.Count - 1][^1].duration || !IsVowelExtension(list[k][0]))
				{
					break;
				}
				list2.Add(list[k]);
			}
			Note[] source = list2.SelectMany((Note[] g) => g).ToArray();
			string hint = ((!string.IsNullOrWhiteSpace(note2.phoneticHint)) ? note2.phoneticHint.Trim() : null);
			string text2 = CleanLyric(LanguageId, note2.lyric ?? "") ?? note2.lyric ?? "";
			string lyric = ((LanguageId == 4) ? BaseChinesePhonemizer.Romanize(new string[1] { text2 })[0] : text2);
			bool[] extend = source.Select(IsVowelExtension).ToArray();
			string[] array3;
			try
			{
				array3 = V6G2p.Assign(lyric, hint, LanguageId, extend, text);
			}
			catch (Exception ex)
			{
				failures[note2.position] = ex.Message;
				results[note2.position] = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = text2,
						position = 0
					}
				};
				continue;
			}
			int num2 = 0;
			for (int num3 = 0; num3 < list2.Count; num3++)
			{
				Note[] array4 = list2[num3];
				Note note3 = array4[0];
				int num4 = ((num3 == 0) ? num : 0);
				List<Phoneme> list3 = new List<Phoneme>();
				for (int num5 = 0; num5 < array4.Length; num5++)
				{
					int num6 = array4[num5].position - note3.position;
					string[] array5 = ((num2 < array3.Length) ? array3[num2] : "-").Split(' ', StringSplitOptions.RemoveEmptyEntries);
					if (array5.Length == 0)
					{
						array5 = new string[1] { "-" };
					}
					if (array5.Length == 1 && array5[0] == "-")
					{
						list3.Add(new Phoneme
						{
							phoneme = "-",
							position = num6,
							index = num5 * 1000
						});
					}
					else
					{
						int gapToPrev = ((num5 == 0) ? num4 : 0);
						Phoneme[] array6 = BuildTimedPhonemes(array5, array4[num5].duration, gapToPrev, LanguageId);
						for (int num7 = 0; num7 < array6.Length; num7++)
						{
							list3.Add(new Phoneme
							{
								phoneme = array6[num7].phoneme,
								position = num6 + array6[num7].position,
								index = num5 * 1000 + num7
							});
						}
					}
					num2++;
				}
				results[note3.position] = list3.ToArray();
			}
			j = k - 1;
		}
	}

	private static Phoneme[] BuildTimedPhonemes(string[] tokens, int noteDuration, int gapToPrev, int languageId)
	{
		if (tokens.Length == 0)
		{
			return Array.Empty<Phoneme>();
		}
		if (tokens.Length == 1)
		{
			return new Phoneme[1]
			{
				new Phoneme
				{
					phoneme = tokens[0],
					position = 0,
					index = 0
				}
			};
		}
		int num = -1;
		for (int i = 0; i < tokens.Length; i++)
		{
			if (IsVowel(languageId, tokens[i]))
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
				phoneme = tokens[0],
				position = 0,
				index = 0
			});
			int num2 = Math.Max(1, (int)((double)noteDuration * 0.7 / (double)(tokens.Length - 1)));
			for (int j = 1; j < tokens.Length; j++)
			{
				list.Add(new Phoneme
				{
					phoneme = tokens[j],
					position = Math.Min(Math.Max(0, noteDuration - 1), (int)((double)noteDuration * 0.3) + (j - 1) * num2),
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
					phoneme = tokens[k],
					position = position,
					index = k
				});
			}
			list.Add(new Phoneme
			{
				phoneme = tokens[num],
				position = 0,
				index = num
			});
			int num5 = tokens.Length - (num + 1);
			if (num5 > 0)
			{
				int num6 = (int)((double)noteDuration * 0.65);
				int num7 = Math.Max(1, (noteDuration - num6) / num5);
				for (int l = 0; l < num5; l++)
				{
					int num8 = num + 1 + l;
					list.Add(new Phoneme
					{
						phoneme = tokens[num8],
						position = Math.Min(Math.Max(0, noteDuration - 1), num6 + l * num7),
						index = num8
					});
				}
			}
		}
		return list.ToArray();
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		if (LanguageId == 1)
		{
			return English.Process(notes, prev);
		}
		Result result = ProcessCore(notes, prev, next, prevNeighbour, nextNeighbour, prevs);
		for (int i = 0; i < result.phonemes.Length; i++)
		{
			result.phonemes[i].languageId = LanguageId;
		}
		return result;
	}

	private Result ProcessCore(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		if (notes.Length == 0)
		{
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		}
		int position = notes[0].position;
		if (failures.TryGetValue(position, out string value))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = (notes[0].lyric ?? ""),
						error = new InvalidDataException(value)
					}
				}
			};
		}
		if (results.TryGetValue(position, out Phoneme[] value2))
		{
			return new Result
			{
				phonemes = value2
			};
		}
		string text = notes[0].lyric ?? "";
		if (BreathLyrics.Contains(text.Trim()))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = "br",
						position = 0
					}
				}
			};
		}
		if (IsRest(LanguageId, notes))
		{
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		}
		string text2 = CleanLyric(LanguageId, text) ?? text;
		string hint = ((!string.IsNullOrWhiteSpace(notes[0].phoneticHint)) ? notes[0].phoneticHint.Trim() : null);
		bool[] extend = notes.Select(IsVowelExtension).ToArray();
		try
		{
			string[] array = V6G2p.Assign(text2, hint, LanguageId, extend, GetNativeDirectory());
			int num = (prevNeighbour.HasValue ? (notes[0].position - (prevNeighbour.Value.position + prevNeighbour.Value.duration)) : int.MaxValue);
			List<Phoneme> list = new List<Phoneme>();
			for (int i = 0; i < notes.Length; i++)
			{
				int num2 = notes[i].position - notes[0].position;
				string[] array2 = ((i < array.Length) ? array[i] : "-").Split(' ', StringSplitOptions.RemoveEmptyEntries);
				if (array2.Length == 0)
				{
					array2 = new string[1] { "-" };
				}
				if (array2.Length == 1 && array2[0] == "-")
				{
					list.Add(new Phoneme
					{
						phoneme = "-",
						position = num2,
						index = i * 1000
					});
					continue;
				}
				int gapToPrev = ((i == 0) ? num : 0);
				Phoneme[] array3 = BuildTimedPhonemes(array2, notes[i].duration, gapToPrev, LanguageId);
				for (int j = 0; j < array3.Length; j++)
				{
					list.Add(new Phoneme
					{
						phoneme = array3[j].phoneme,
						position = num2 + array3[j].position,
						index = i * 1000 + j
					});
				}
			}
			return new Result
			{
				phonemes = list.ToArray()
			};
		}
		catch
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = text2,
						position = 0
					}
				}
			};
		}
	}

	public override void CleanUp()
	{
		english?.Clear();
		results.Clear();
		failures.Clear();
	}
}
