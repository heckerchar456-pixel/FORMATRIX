using OpenUtau.Api;

namespace OpenUtau.Core.V7;

[Phonemizer("VOCALOID7 Japanese", "V7 JA", null, "JA")]
public sealed class V7JapanesePhonemizer : V7Phonemizer
{
	protected override int LanguageId => 0;
}
