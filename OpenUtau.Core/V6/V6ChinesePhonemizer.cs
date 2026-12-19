using OpenUtau.Api;

namespace OpenUtau.Core.V6;

[Phonemizer("VOCALOID6 Chinese", "V6 ZH", null, "ZH")]
public sealed class V6ChinesePhonemizer : V6Phonemizer
{
	protected override int LanguageId => 4;
}
