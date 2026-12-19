using OpenUtau.Api;

namespace OpenUtau.Core;

[Phonemizer("SynthV STD Japanese", "STD JA", null, "JA")]
public sealed class StdJapanesePhonemizer : StdPhonemizer
{
	protected override int StdLanguage => 1;
}
