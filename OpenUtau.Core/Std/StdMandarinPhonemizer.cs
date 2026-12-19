using OpenUtau.Api;

namespace OpenUtau.Core;

[Phonemizer("SynthV STD Mandarin", "STD ZH", null, "ZH")]
public sealed class StdMandarinPhonemizer : StdPhonemizer
{
	protected override int StdLanguage => 2;
}
