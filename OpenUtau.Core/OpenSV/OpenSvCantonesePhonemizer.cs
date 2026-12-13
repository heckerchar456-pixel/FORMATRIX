using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV Cantonese", "OPENSV YUE", null, "ZH-YUE")]
public sealed class OpenSvCantonesePhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "cantonese";
}
