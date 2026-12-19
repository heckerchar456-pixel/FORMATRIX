using OpenUtau.Api;

namespace OpenUtau.Core.OpenOv;

[Phonemizer("OpenOV English", "EN OPENOV", null, "EN")]
public sealed class OpenOvEnglishPhonemizer : OpenOvPhonemizer
{
	protected override int? DefaultLanguage => 1;
}
