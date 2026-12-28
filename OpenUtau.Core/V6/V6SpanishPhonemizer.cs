using System.IO;
using OpenUtau.Api;

namespace OpenUtau.Core.V6;

/// <summary>用日语音素演唱西班牙语歌词的 V6 音素器。</summary>
[Phonemizer("VOCALOID6 Spanish (Japanese phonemes)", "V6 ES", null, "ES")]
public sealed class V6SpanishPhonemizer : V6Phonemizer
{
	protected override int LanguageId => 0;

	protected override string[] AssignNotes(string lyric, string? hint, bool[] extend, string nativeDirectory)
	{
		// 手动填写的音素提示按日语音素原样处理。
		if (!string.IsNullOrWhiteSpace(hint))
		{
			return base.AssignNotes(lyric, hint, extend, nativeDirectory);
		}
		string[] syllables = V6SpanishG2p.Syllables(lyric) ?? throw new InvalidDataException($"V6 cannot phonemize '{lyric}' in Spanish.");
		return V6SpanishG2p.Distribute(syllables, extend);
	}
}
