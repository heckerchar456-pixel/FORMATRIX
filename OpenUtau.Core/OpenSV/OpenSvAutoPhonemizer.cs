using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

[Phonemizer("OpenSV automatic language", "OPENSV AUTO", null, null)]
public sealed class OpenSvAutoPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => null;
}
