using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenOV;
using OpenUtau.Api;
using OpenUtau.Core.G2p;
using OpenUtau.Core.Ustx;
using Phonemizer = OpenUtau.Api.Phonemizer;

namespace OpenUtau.Core.OpenOv;

[Phonemizer("OpenOV Omnivocal", "OPENOV", null, null)]
public class OpenOvPhonemizer : Phonemizer
{
	private static readonly Lazy<ArpabetG2p> English = new Lazy<ArpabetG2p>();

	private static readonly Regex Stress = new Regex("^([a-z]+)[012]$", RegexOptions.IgnoreCase);

	private static readonly Regex PinyinToken = new Regex("[\\u3400-\\u9FFF]|[^\\s\\u3400-\\u9FFF]+");

	private OpenOvSinger? voice;

	protected virtual int? DefaultLanguage => null;

	public override void SetSinger(USinger singer)
	{
		voice = singer as OpenOvSinger;
	}

	internal static int? FromFlag(int flag)
	{
		return flag switch
		{
			0 => (int?)1, 
			1 => 0, 
			2 => 2, 
			_ => null, 
		};
	}

	internal static int DetectLanguage(string lyric)
	{
		if (lyric.Any((char c) => c >= '\u3040' && c <= 'ヿ'))
		{
			return 0;
		}
		if (!lyric.Any((char c) => c >= '㐀' && c <= '鿿'))
		{
			return 1;
		}
		return 2;
	}

	internal static string NormalizeLyric(string lyric)
	{
		lyric = lyric.Normalize(NormalizationForm.FormKC).Trim().Replace('’', '\'');
		if (OpenOV.Phonemizer.IsExtension(lyric) || !lyric.StartsWith('+'))
		{
			return lyric;
		}
		return lyric.Substring(1).Trim();
	}

	internal static string? NormalizeHint(string? hint)
	{
		if (string.IsNullOrWhiteSpace(hint))
		{
			return null;
		}
		return string.Join(" ", from phone in hint.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			select (!Stress.IsMatch(phone)) ? phone : Stress.Replace(phone.ToLowerInvariant(), "$1"));
	}

	internal static List<string[]> Pronounce(string lyric, int language)
	{
		lyric = NormalizeLyric(lyric);
		bool flag = OpenOV.Phonemizer.IsRest(lyric);
		if (!flag)
		{
			bool flag2;
			switch (lyric)
			{
			case "br":
			case "breath":
			case "息":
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
			return OpenOV.Phonemizer.Syllables(lyric, language);
		}
		switch (language)
		{
		case 0:
			return OpenOV.Phonemizer.Syllables(lyric, language);
		case 1:
			return lyric.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany((string word) => EnglishSyllables(word)).ToList();
		default:
		{
			IEnumerable<string> values = from token in BaseChinesePhonemizer.Romanize(from m in PinyinToken.Matches(lyric)
					select m.Value)
				select string.Concat(from c in token.ToLowerInvariant().Replace("u:", "v").Normalize(NormalizationForm.FormD)
						.Replace("u\u0308", "v")
					where CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark
					where !char.IsAsciiDigit(c)
					select c);
			return OpenOV.Phonemizer.Syllables(string.Join(" ", values), language);
		}
		}
	}

	private static List<string[]> EnglishSyllables(string word)
	{
		try
		{
			return OpenOV.Phonemizer.Syllables(word, 1);
		}
		catch (InvalidDataException)
		{
			string text = new string(word.ToLowerInvariant().Where((char c) =>
			{
				switch (c)
				{
				case '\'':
				case '-':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
				case 'g':
				case 'h':
				case 'i':
				case 'j':
				case 'k':
				case 'l':
				case 'm':
				case 'n':
				case 'o':
				case 'p':
				case 'q':
				case 'r':
				case 's':
				case 't':
				case 'u':
				case 'v':
				case 'w':
				case 'x':
				case 'y':
				case 'z':
					return true;
				default:
					return false;
				}
			}).ToArray());
			if (text.Length == 0)
			{
				throw;
			}
			string[] array = English.Value.Query(text);
			if (array == null || array.Length == 0)
			{
				throw;
			}
			return OpenOV.Phonemizer.SplitSyllables(array);
		}
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs)
	{
		//IL_010d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0125: Unknown result type (might be due to invalid IL or missing references)
		//IL_013a: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Expected Obj, but got Unknown
		//IL_01b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d2: Expected Obj, but got Unknown
		if (notes.Length == 0)
		{
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		}
		int origin = notes[0].position;
		string lyric = NormalizeLyric(notes[0].lyric);
		int num = notes[0].languageId ?? DefaultLanguage ?? DetectLanguage(lyric);
		double originMs = timeAxis?.TickPosToMsPos(origin) ?? 0.0;
		ScoreNote[] array = new ScoreNote[notes.Length];
		long val = 0L;
		for (int i = 0; i < notes.Length; i++)
		{
			Note note = notes[i];
			long num2 = Math.Max(val, EngineTick(note.position));
			long num3 = Math.Max(num2 + 1, EngineTick(note.position + note.duration));
			array[i] = new ScoreNote
			{
				StartTick = num2,
				DurationTick = num3 - num2,
				Pitch = Math.Clamp(note.tone, 0, 127),
				Lyric = NormalizeLyric(note.lyric),
				PhoneticHint = NormalizeHint(note.phoneticHint)
			};
			val = num3;
		}
		if (voice != null && timeAxis != null)
		{
			Voice model = voice.GetModel();
			ScoreRenderer val2 = new ScoreRenderer(model, (Func<string, int, List<string[]>>)Pronounce);
			Score val3 = new Score
			{
				LanguageId = num,
				Notes = array.ToList()
			};
			IReadOnlyList<ModelNote> readOnlyList = val2.PrepareNotes(val3);
			Dictionary<long, int> dictionary = array.Select((ScoreNote val4, int item) => (StartTick: val4.StartTick, i: item)).ToDictionary(((long StartTick, int i) x) => x.StartTick, ((long StartTick, int i) x) => x.i);
			List<Phoneme> list = new List<Phoneme>();
			foreach (TimedPhoneme item in model.Time(readOnlyList, model.Style((string)null), num, (double?)null))
			{
				if (item.Note <= 0 || item.Note >= readOnlyList.Count - 1)
				{
					continue;
				}
				long key = (long)Math.Round((readOnlyList[item.Note].Start - 0.5) * 960.0);
				if (dictionary.TryGetValue(key, out var value))
				{
					int num4 = ToTick(item.Start);
					int num5 = ToTick(item.End);
					if (num5 > num4)
					{
						list.Add(new Phoneme
						{
							phoneme = item.Name,
							position = num4,
							end = num5,
							index = list.Count,
							scorePosition = notes[value].position,
							languageId = num
						});
					}
				}
			}
			return new Result
			{
				phonemes = list.ToArray()
			};
		}
		string[][] array2 = OpenOV.Phonemizer.Assign((IReadOnlyList<ScoreNote>)array, num, (Func<string, int, List<string[]>>)Pronounce, (voice == null) ? null : new Func<string, bool>(HasPhoneme));
		List<Phoneme> list2 = new List<Phoneme>();
		for (int num6 = 0; num6 < notes.Length; num6++)
		{
			Note note2 = notes[num6];
			string[] array3 = array2[num6] ?? new string[1] { "-" };
			for (int num7 = 0; num7 < array3.Length && num7 < note2.duration; num7++)
			{
				list2.Add(new Phoneme
				{
					phoneme = array3[num7],
					position = note2.position - origin + num7 * note2.duration / array3.Length,
					end = note2.position - origin + ((num7 + 1 == Math.Min(array3.Length, note2.duration)) ? note2.duration : ((num7 + 1) * note2.duration / array3.Length)),
					scorePosition = note2.position,
					languageId = num
				});
			}
		}
		return new Result
		{
			phonemes = list2.ToArray()
		};
		long EngineTick(int tick)
		{
			if (timeAxis != null)
			{
				return (long)Math.Round((timeAxis.TickPosToMsPos(tick) - originMs) * 0.96);
			}
			return tick - origin;
		}
		bool HasPhoneme(string phone)
		{
			return voice.GetModel().HasPhoneme(phone);
		}
		int ToTick(double sec)
		{
			return timeAxis.MsPosToTickPos(originMs + (sec - 0.5) * 1000.0) - origin;
		}
	}
}
