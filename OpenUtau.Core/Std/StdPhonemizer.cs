using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Api;
using OpenUtau.Core.OpenSv;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core;

public abstract class StdPhonemizer : Phonemizer
{
	internal const int English = 0;

	internal const int Japanese = 1;

	internal const int Mandarin = 2;

	internal const int Cantonese = 3;

	private StdOfflineSinger? singer;

	protected abstract int StdLanguage { get; }

	internal static string NameOf(int language)
	{
		return language switch
		{
			1 => "japanese", 
			2 => "mandarin", 
			3 => "cantonese", 
			_ => "english", 
		};
	}

	internal static int? ReadLanguage(string path)
	{
		try
		{
			using FileStream fileStream = File.OpenRead(path);
			byte[] array = new byte[(int)Math.Min(fileStream.Length, 262144L)];
			fileStream.ReadExactly(array);
			ReadOnlySpan<byte> value = "\u0001\0\t\0.language"u8;
			Span<byte> span = array.AsSpan();
			while (true)
			{
				int num = ((ReadOnlySpan<byte>)span).IndexOf(value);
				if (num < 0)
				{
					break;
				}
				span = span.Slice(num + value.Length);
				if (span.Length < 4)
				{
					break;
				}
				int num2 = BinaryPrimitives.ReadInt32LittleEndian(span);
				bool flag = ((num2 < 1 || num2 > 16) ? true : false);
				if (!flag && span.Length >= num2 + 4)
				{
					int? result = Encoding.ASCII.GetString(span.Slice(4, num2)) switch
					{
						"english" => (int?)0, 
						"japanese" => 1, 
						"mandarin" => 2, 
						"cantonese" => 3, 
						_ => null, 
					};
					if (result.HasValue)
					{
						return result;
					}
				}
			}
		}
		catch (IOException)
		{
		}
		return null;
	}

	public override void SetSinger(USinger singer)
	{
		this.singer = singer as StdOfflineSinger;
	}

	public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevNeighbours)
	{
		Note note = notes[0];
		int? num = singer?.Language;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault != StdLanguage)
			{
				throw new InvalidDataException("This STD bank uses " + NameOf(valueOrDefault) + ". Select its matching SynthV STD phonemizer.");
			}
		}
		string text = note.lyric.Trim();
		if (string.IsNullOrWhiteSpace(note.phoneticHint) ? IsSilentMarker(text) : IsPause(note.phoneticHint.Trim()))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = "sil",
						languageId = StdLanguage,
						scorePosition = note.position,
						end = notes[^1].position + notes[^1].duration - note.position
					}
				}
			};
		}
		if (text.StartsWith('+') || text == "-")
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = text,
						languageId = StdLanguage
					}
				}
			};
		}
		string language = NameOf(StdLanguage);
		string hint = ((StdLanguage == 0 && !string.IsNullOrWhiteSpace(note.phoneticHint)) ? NormalizeEnglishHint(note.phoneticHint) : note.phoneticHint);
		string[] array = OpenSvG2p.Query(text, hint, language);
		IReadOnlyDictionary<string, OpenSvPhones.Phone> inventory = OpenSvPhones.Get(language);
		int[] array2 = (from i in Enumerable.Range(0, notes.Length)
			where i == 0 || AdvancesSyllable(notes[i].lyric)
			select i).ToArray();
		string[][] array3 = SplitSyllables(array, inventory);
		int num2 = Math.Min(array2.Length, array3.Length);
		List<Phoneme> list = new List<Phoneme>(array.Length);
		for (int num3 = 0; num3 < num2; num3++)
		{
			Note note2 = notes[array2[num3]];
			int endPosition = ((num3 + 1 < num2) ? notes[array2[num3 + 1]].position : (notes[^1].position + notes[^1].duration));
			string[] phones = ((num3 == num2 - 1) ? array3.Skip(num3).SelectMany((string[] p) => p).ToArray() : array3[num3]);
			list.AddRange(Layout(phones, inventory, note2.position, endPosition, note.position, list.Count));
		}
		return new Result
		{
			phonemes = list.ToArray()
		};
	}

	internal static string NormalizeEnglishHint(string hint)
	{
		return string.Join(' ', from token in hint.Trim().Trim(new char[2] { '[', ']' }).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			select token.ToLowerInvariant() switch
			{
				"vf" => "q", 
				"dw" => "d w", 
				"tw" => "t w", 
				_ => token, 
			});
	}

	internal static bool IsPause(string phone)
	{
		switch (phone.ToLowerInvariant())
		{
		case "sil":
		case "pau":
		case "sp":
			return true;
		default:
			return false;
		}
	}

	internal static bool IsSilentMarker(string lyric)
	{
		string text = lyric.ToLowerInvariant();
		if (text != null)
		{
			switch (text.Length)
			{
			case 1:
			{
				char c = text[0];
				if (c != 'r' && c != '息')
				{
					break;
				}
				goto case 0;
			}
			case 3:
			{
				char c = text[0];
				if (c != 'p')
				{
					if (c != 's' || !(text == "sil"))
					{
						break;
					}
				}
				else if (!(text == "pau"))
				{
					break;
				}
				goto case 0;
			}
			case 2:
			{
				char c = text[0];
				if (c != 'a')
				{
					if (c != 'b')
					{
						if (c != 's' || !(text == "sp"))
						{
							break;
						}
					}
					else if (!(text == "br"))
					{
						break;
					}
				}
				else if (!(text == "ap"))
				{
					break;
				}
				goto case 0;
			}
			case 4:
				if (!(text == "rest"))
				{
					break;
				}
				goto case 0;
			case 0:
				return true;
			}
		}
		return false;
	}

	internal static bool AdvancesSyllable(string lyric)
	{
		lyric = lyric.Trim();
		if (!(lyric == "+"))
		{
			if (lyric.Length > 1 && lyric[0] == '+')
			{
				return lyric.Substring(1).All(char.IsAsciiDigit);
			}
			return false;
		}
		return true;
	}

	private static string[][] SplitSyllables(string[] phones, IReadOnlyDictionary<string, OpenSvPhones.Phone> inventory)
	{
		int[] array = (from i in Enumerable.Range(0, phones.Length)
			where inventory[phones[i]].IsNucleus
			select i).ToArray();
		List<string[]> list = new List<string[]>();
		int num = 0;
		for (int num2 = 1; num2 < array.Length; num2++)
		{
			int num3 = array[num2] - array[num2 - 1] - 1;
			int num4 = array[num2] - num3 + ((num3 > 1) ? 1 : 0);
			list.Add(phones[num..num4]);
			num = num4;
		}
		list.Add(phones[num..]);
		return list.ToArray();
	}

	private Phoneme[] Layout(string[] phones, IReadOnlyDictionary<string, OpenSvPhones.Phone> inventory, int position, int endPosition, int groupPosition, int firstIndex)
	{
		int num = Math.Max(1, endPosition - position);
		double num2 = ((timeAxis == null) ? ((double)num * 500.0 / 480.0) : (timeAxis.TickPosToMsPos(position + num) - timeAxis.TickPosToMsPos(position)));
		double[] array = phones.Select((string phone) =>
		{
			if (inventory[phone].IsNucleus)
			{
				return 0.0;
			}
			int num14;
			switch (inventory[phone].Type)
			{
			case "stop":
			case "affricate":
				num14 = 55;
				break;
			case "fricative":
			case "aspirate":
				num14 = 65;
				break;
			default:
				num14 = 40;
				break;
			}
			return num14;
		}).ToArray();
		int num3 = array.Count((double weight) => weight == 0.0);
		if (num3 > 0)
		{
			double num4 = array.Sum();
			double num5 = ((num4 == 0.0) ? 1.0 : Math.Min(1.0, num2 * 0.55 / num4));
			double num6 = (num2 - num4 * num5) / (double)num3;
			for (int num7 = 0; num7 < array.Length; num7++)
			{
				array[num7] = ((array[num7] == 0.0) ? num6 : (array[num7] * num5));
			}
		}
		double num8 = array.Sum();
		double num9 = 0.0;
		int num10 = 0;
		Phoneme[] array2 = new Phoneme[Math.Min(phones.Length, num)];
		double num11 = timeAxis?.TickPosToMsPos(position) ?? 0.0;
		for (int num12 = 0; num12 < array2.Length; num12++)
		{
			num9 += array[num12];
			int value = ((timeAxis == null) ? ((int)Math.Round((double)num * num9 / num8)) : ((int)Math.Round(timeAxis.MsPosToNonExactTickPos(num11 + num2 * num9 / num8)) - position));
			bool flag = num12 == array2.Length - 1;
			int num13 = (flag ? num : Math.Clamp(value, num10 + 1, num - (array2.Length - 1 - num12)));
			array2[num12] = new Phoneme
			{
				phoneme = ((flag && array2.Length < phones.Length) ? string.Join(' ', phones.Skip(num12)) : phones[num12]),
				position = position - groupPosition + num10,
				end = position - groupPosition + num13,
				index = firstIndex + num12,
				scorePosition = position,
				languageId = StdLanguage
			};
			num10 = num13;
		}
		return array2;
	}
}
