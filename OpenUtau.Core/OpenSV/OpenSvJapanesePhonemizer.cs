using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV Japanese", "OPENSV JA", null, "JA")]
public sealed class OpenSvJapanesePhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "japanese";
}
