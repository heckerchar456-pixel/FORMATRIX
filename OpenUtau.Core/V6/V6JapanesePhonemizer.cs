using OpenUtau.Api;

namespace OpenUtau.Core.V6;

[Phonemizer("VOCALOID6 Japanese", "V6 JP", null, "JA")]
public sealed class V6JapanesePhonemizer : V6Phonemizer
{
	protected override int LanguageId => 0;
}
