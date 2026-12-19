using OpenUtau.Api;

namespace OpenUtau.Core.V6;

[Phonemizer("VOCALOID6 English", "V6 EN", null, "EN")]
public sealed class V6EnglishPhonemizer : V6Phonemizer
{
	protected override int LanguageId => 1;
}
