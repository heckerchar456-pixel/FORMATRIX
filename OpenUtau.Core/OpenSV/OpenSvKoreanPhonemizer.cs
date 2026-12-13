using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV Korean", "OPENSV KO", null, "KO")]
public sealed class OpenSvKoreanPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "korean";
}
