using OpenUtau.Api;

namespace OpenUtau.Core.V7;

[Phonemizer("VOCALOID7 English", "V7 EN", null, "EN")]
public sealed class V7EnglishPhonemizer : V7Phonemizer
{
	protected override int LanguageId => 1;
}
