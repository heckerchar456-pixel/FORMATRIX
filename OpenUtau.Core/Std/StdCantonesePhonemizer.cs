using OpenUtau.Api;

namespace OpenUtau.Core;

[Phonemizer("SynthV STD Cantonese", "STD YUE", null, "ZH-YUE")]
public sealed class StdCantonesePhonemizer : StdPhonemizer
{
	protected override int StdLanguage => 3;
}
