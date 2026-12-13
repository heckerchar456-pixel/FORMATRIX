using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV Mandarin", "OPENSV ZH", null, "ZH")]
public sealed class OpenSvMandarinPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "mandarin";
}
