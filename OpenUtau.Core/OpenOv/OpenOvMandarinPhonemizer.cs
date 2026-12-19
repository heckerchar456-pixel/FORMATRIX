using OpenUtau.Api;

namespace OpenUtau.Core.OpenOv;

[Phonemizer("OpenOV Mandarin", "ZH OPENOV", null, "ZH")]
public sealed class OpenOvMandarinPhonemizer : OpenOvPhonemizer
{
	protected override int? DefaultLanguage => 2;
}
