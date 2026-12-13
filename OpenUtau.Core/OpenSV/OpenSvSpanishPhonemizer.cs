using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV Spanish", "OPENSV ES", null, "ES")]
public sealed class OpenSvSpanishPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "spanish";
}
