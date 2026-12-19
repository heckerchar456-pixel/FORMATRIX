using OpenUtau.Api;

namespace OpenUtau.Core.V6;

[Phonemizer("VOCALOID6 English (ARPAbet)", "V6 EN ARPA", null, "EN")]
public sealed class V6EnglishArpabetPhonemizer : V6Phonemizer
{
	protected override int LanguageId => 1;

	protected override bool Arpabet => true;
}
