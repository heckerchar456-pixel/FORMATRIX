using System;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Vocaloid;

namespace OpenUtau.Plugin.Builtin;

[Phonemizer("Vocaloid Japanese Phonemizer", "JA VOCALOID", "OpenUtau Fork", "JA")]
public class VocaloidJapanesePhonemizer : Phonemizer
{
	public override void SetSinger(USinger singer)
	{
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
		if (!string.IsNullOrEmpty(note.phoneticHint))
		{
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = note.phoneticHint.Trim(),
						position = 0
					}
				}
			};
		}
		switch (text)
		{
		case "R":
		case "r":
		case "":
			return new Result
			{
				phonemes = Array.Empty<Phoneme>()
			};
		default:
		{
			string phoneme = text;
			if (VocaloidJapaneseDictionary.TryGetPhoneme(text, out string phoneme2))
			{
				phoneme = phoneme2;
			}
			return new Result
			{
				phonemes = new Phoneme[1]
				{
					new Phoneme
					{
						phoneme = phoneme,
						position = 0
					}
				}
			};
		}
		}
	}
}
