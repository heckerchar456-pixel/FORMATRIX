using OpenUtau.Api;

namespace OpenUtau.Core.OpenSv;

// Phonemizers for Synthesizer V Lite voicebanks rendered by the OPENSV-LITE plugin (renderer LITESV).
// Same G2P as the OpenSV phonemizers; Lite voices are single-language, so use the one matching the voicebank.

[Phonemizer("LiteSV Japanese", "LITESV JA", null, "JA")]
public sealed class LiteSvJapanesePhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "japanese";
}

[Phonemizer("LiteSV English", "LITESV EN", null, "EN")]
public sealed class LiteSvEnglishPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "english";
}

[Phonemizer("LiteSV Mandarin", "LITESV ZH", null, "ZH")]
public sealed class LiteSvMandarinPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "mandarin";
}

[Phonemizer("LiteSV Cantonese", "LITESV YUE", null, "ZH-YUE")]
public sealed class LiteSvCantonesePhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "cantonese";
}

[Phonemizer("LiteSV Spanish", "LITESV ES", null, "ES")]
public sealed class LiteSvSpanishPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "spanish";
}

[Phonemizer("LiteSV Korean", "LITESV KO", null, "KO")]
public sealed class LiteSvKoreanPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => "korean";
}

[Phonemizer("LiteSV voicebank language", "LITESV AUTO", null, null)]
public sealed class LiteSvAutoPhonemizer : OpenSvPhonemizer
{
	protected override string? FixedLanguage => null;
}
