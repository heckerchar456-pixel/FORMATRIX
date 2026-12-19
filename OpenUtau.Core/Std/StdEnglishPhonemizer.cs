using OpenUtau.Api;

namespace OpenUtau.Core;

[Phonemizer("SynthV STD English", "STD EN", null, "EN")]
public sealed class StdEnglishPhonemizer : StdPhonemizer
{
	protected override int StdLanguage => 0;
}
