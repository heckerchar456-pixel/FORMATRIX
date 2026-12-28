using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.V6.Synthesis;

namespace OpenUtau.Core.V6;

public abstract class V6Phonemizer : Phonemizer
{
	private V6Singer? singer;

	private readonly Dictionary<int, Phoneme[]> results = new Dictionary<int, Phoneme[]>();

	private readonly Dictionary<int, string> failures = new Dictionary<int, string>();

	public const string Breath = "br";

	private static readonly HashSet<string> BreathLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "br", "息" };

	private static readonly HashSet<string> RestLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"r", "rest", "br", "息", "sil", "pau", "sp", "ap", "cl", "っ",
		"ッ"
	};

	private static readonly Regex Kana = new Regex("^[\\u3040-\\u30ff]+");

	private static readonly Regex PitchSuffix = new Regex("_?[A-G][#b]?\\d$");

	private const string ArpabetPrefix = "arpa:";

	protected abstract int LanguageId { get; }

	protected virtual bool Arpabet => false;

	public override void SetSinger(USinger singer)
	{
		this.singer = singer as V6Singer;
	}

	/// <summary>为同一个词的各个音符分配原生音素；派生类可替换歌词转换方式。</summary>
	protected virtual string[] AssignNotes(string lyric, string? hint, bool[] extend, string nativeDirectory)
	{
		return V6G2p.Assign(lyric, hint, LanguageId, extend, nativeDirectory);
	}

	public static bool Owns(string phonemizerName, Phonemizer? trackPhonemizer, Phonemizer self, string? noteOverride)
	{
		if (!string.IsNullOrEmpty(noteOverride))
		{
			return noteOverride == phonemizerName;
		}
		if (trackPhonemizer != null && trackPhonemizer != self)
		{
			return trackPhonemizer.Name == phonemizerName;
		}
		return true;
	}

	public override void SetUp(Note[][] groups, UProject project, UTrack track)
	{
		results.Clear();
		failures.Clear();
		if (singer == null)
		{
			throw new InvalidOperationException("VOCALOID6 phonemizers require a V6 voicebank.");
		}
		Note[][] source = groups.Where((Note[] group) => group.Length != 0).ToArray();
		foreach (Note[] item in source.Where((Note[] group) => IsRest(LanguageId, group)))
		{
			results[item[0].position] = (BreathLyrics.Contains(item[0].lyric.Trim()) ? new Phoneme[1]
			{
				new Phoneme
				{
					phoneme = "br"
				}
			} : Array.Empty<Phoneme>());
		}
		Note[][] array = source.Where((Note[] group) => !IsRest(LanguageId, group)).ToArray();
		if (array.Length == 0)
		{
			return;
		}
		string[] array2 = array.Select((Note[] group) => CleanLyric(LanguageId, group[0].lyric) ?? group[0].lyric).ToArray();
		string[] array3 = ((LanguageId == 4) ? BaseChinesePhonemizer.Romanize(array2) : array2);
		string nativeDirectory = V6Host.Get(singer.Config, singer.Location, Path.Combine(SingletonBase<PathManager>.Inst.RootPath, "V6"), SingletonBase<PathManager>.Inst.DataPath).NativeDirectory;
		Dictionary<Note[], string[][]> assigned = new Dictionary<Note[], string[][]>();
		for (int num = 0; num < array.Length; num++)
		{
			string text = array[num][0].phoneticHint;
			try
			{
				if (LanguageId == 1 && !string.IsNullOrWhiteSpace(text))
				{
					text = (Arpabet ? string.Join(" ", Tokens(text.Trim().Trim(new char[2] { '[', ']' })).Select(PhonemeConversion.FromArpabet)) : V6G2p.NormalizeEnglishHint(text));
				}
				assigned[array[num]] = AssignNotes(array3[num], text, array[num].Select((Note note) =>
				{
					bool flag = IsVowelExtension(note);
					if (!flag)
					{
						bool flag2 = LanguageId == 1;
						if (flag2)
						{
							string text2 = note.lyric.Trim();
							bool flag3 = ((text2 == "~" || text2 == "-") ? true : false);
							flag2 = flag3;
						}
						flag = flag2;
					}
					return flag;
				}).ToArray(), nativeDirectory).Select(Tokens).ToArray();
			}
			catch (InvalidDataException ex)
			{
				failures[array[num][0].position] = ex.Message;
			}
		}
		V6LocalVoice v6LocalVoice = V6LocalVoice.Get(singer.Location, singer.ModelDirectory, singer.Config.bank_id, singer.Config.language_id);
		Note[][][] array4 = Segments(array);
		foreach (Note[][] array5 in array4)
		{
			Note[][] array6 = array5.Where(assigned.ContainsKey).ToArray();
			if (array6.Length == 0)
			{
				continue;
			}
			double originMs = timeAxis.TickPosToMsPos(array5[0][0].position) - 500.0;
			V6ScoreNote[] notes = array6.SelectMany((Note[] group) => group.Select((Note note, int n) =>
			{
				long startTick = Tick(note.position);
				long durationTick = Tick(note.position + note.duration) - Tick(note.position);
				int tone = note.tone;
				string lyric = note.lyric;
				return new V6ScoreNote(startTick, durationTick, tone, 64, lyric, string.Join(" ", assigned[group][n]), LanguageId);
			})).ToArray();
			int[][] array7 = v6LocalVoice.PhonemePositions(new V6Score(120.0, singer.Config.language_id, notes));
			int num3 = 0;
			Note[][] array8 = array6;
			foreach (Note[] array9 in array8)
			{
				List<Phoneme> list = new List<Phoneme>();
				int num5 = 0;
				while (num5 < array9.Length)
				{
					string[] array10 = assigned[array9][num5];
					for (int num6 = 0; num6 < array10.Length; num6++)
					{
						list.Add(new Phoneme
						{
							phoneme = (Arpabet ? EncodeArpabet(array10[num6]) : Encode(LanguageId, array10[num6])),
							position = ToProjectTick(timeAxis, array9, num5, array7[num3][num6]),
							index = num5 * 1000 + num6
						});
					}
					if (num5 == array9.Length - 1)
					{
						Phoneme value = list[list.Count - 1];
						value.end = ToProjectTick(timeAxis, array9, num5, array7[num3][^1]);
						list[list.Count - 1] = value;
					}
					num5++;
					num3++;
				}
				results[array9[0].position] = list.ToArray();
			}
			long Tick(int position)
			{
				return V6Renderer.MillisecondsToTick(timeAxis.TickPosToMsPos(position) - originMs);
			}
		}
	}

	public static string? CleanLyric(int languageId, string lyric)
	{
		if (languageId == 1)
		{
			string text = lyric.Trim().Replace('’', '\'');
			bool flag = text.Length == 0 || RestLyrics.Contains(text);
			if (!flag)
			{
				bool flag2;
				switch (text)
				{
				case "~":
				case "+~":
				case "+*":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				return null;
			}
			return text.Trim(new char[6] { ',', '.', '!', '?', ';', '"' });
		}
		string[] array = lyric.Split(' ', StringSplitOptions.RemoveEmptyEntries);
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

	internal static bool OwnsEnglishExtension(Phonemizer? track, string lyric, string? noteOverride)
	{
		if (lyric.Trim() != "~")
		{
			return false;
		}
		if (string.IsNullOrEmpty(noteOverride))
		{
			if (track is V6EnglishPhonemizer || track is V6EnglishArpabetPhonemizer)
			{
				return true;
			}
			return false;
		}
		if (!(noteOverride == PhonemizerFactory.Get(typeof(V6EnglishPhonemizer)).name))
		{
			return noteOverride == PhonemizerFactory.Get(typeof(V6EnglishArpabetPhonemizer)).name;
		}
		return true;
	}

	internal static string EncodeArpabet(string native)
	{
		IReadOnlyList<string> readOnlyList = PhonemeConversion.ToArpabet(native);
		if (readOnlyList.Count != 1 || !(PhonemeConversion.FromArpabet(readOnlyList[0]) == native))
		{
			return Encode(1, native);
		}
		return "arpa:" + readOnlyList[0];
	}

	private static bool IsVowelExtension(Note note)
	{
		if (!note.lyric.StartsWith("+~"))
		{
			return note.lyric.StartsWith("+*");
		}
		return true;
	}

	public static int ToProjectTick(TimeAxis timeAxis, Note[] group, int note, int nativeTick)
	{
		return group[note].position - group[0].position + timeAxis.MsToTickAt((double)nativeTick / 0.96, group[note].position);
	}

	public static Note[][][] Segments(Note[][] groups)
	{
		List<List<Note[]>> list = new List<List<Note[]>>();
		foreach (Note[] array in groups)
		{
			object obj;
			if (list.Count != 0)
			{
				List<Note[]> list2 = list[list.Count - 1];
				obj = list2[list2.Count - 1];
			}
			else
			{
				obj = null;
			}
			Note[] array2 = (Note[])obj;
			if (array2 == null || array2[^1].position + array2[^1].duration != array[0].position)
			{
				list.Add(new List<Note[]>());
			}
			list[list.Count - 1].Add(array);
		}
		return list.Select((List<Note[]> segment) => segment.ToArray()).ToArray();
	}

	private static string[] Tokens(string phonemes)
	{
		return phonemes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
	}

	public static string Encode(int language, string phonemes)
	{
		return $"{language}:{phonemes}";
	}

	public static (int language, string phonemes) Decode(string alias)
	{
		if (alias.StartsWith("arpa:") && !string.IsNullOrWhiteSpace(alias.Substring("arpa:".Length)))
		{
			return (language: 1, phonemes: string.Join(" ", Tokens(alias.Substring("arpa:".Length)).Select(PhonemeConversion.FromArpabet)));
		}
		bool flag = alias.Length < 3 || alias[1] != ':';
		if (!flag)
		{
			bool flag2;
			switch (alias[0])
			{
			case '0':
			case '1':
			case '4':
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		if (flag || string.IsNullOrWhiteSpace(alias.Substring(2)))
		{
			throw new InvalidDataException("'" + alias + "' is not a VOCALOID6 phonemizer result. Select a VOCALOID6 EN, JP, or ZH phonemizer.");
		}
		return (language: alias[0] - 48, phonemes: alias.Substring(2));
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		if (failures.TryGetValue(notes[0].position, out string value))
		{
			throw new InvalidDataException(value);
		}
		if (!results.TryGetValue(notes[0].position, out Phoneme[] value2))
		{
			throw new InvalidOperationException("VOCALOID6 phonemization failed.");
		}
		return new Result
		{
			phonemes = value2
		};
	}

	public override void CleanUp()
	{
		results.Clear();
		failures.Clear();
	}
}
