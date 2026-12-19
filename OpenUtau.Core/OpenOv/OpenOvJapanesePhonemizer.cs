using OpenUtau.Api;

namespace OpenUtau.Core.OpenOv;

[Phonemizer("OpenOV Japanese", "JA OPENOV", null, "JA")]
public sealed class OpenOvJapanesePhonemizer : OpenOvPhonemizer
{
	protected override int? DefaultLanguage => 0;
}
