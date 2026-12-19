using OpenUtau.Api;

namespace OpenUtau.Core.V7;

[Phonemizer("VOCALOID7 English (ARPAbet)", "V7 EN ARPA", null, "EN")]
public sealed class V7EnglishArpabetPhonemizer : V7Phonemizer
{
	protected override int LanguageId => 1;

	protected override bool Arpabet => true;
}
