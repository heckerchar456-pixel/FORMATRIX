using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV English", "OPENSV EN", null, "EN")]
public sealed class OpenSvEnglishPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "english";
}
