using OpenUtau.Api;

namespace OpenUtau.Core.V7;

[Phonemizer("VOCALOID7 Chinese", "V7 ZH", null, "ZH")]
public sealed class V7ChinesePhonemizer : V7Phonemizer
{
	protected override int LanguageId => 4;
}
