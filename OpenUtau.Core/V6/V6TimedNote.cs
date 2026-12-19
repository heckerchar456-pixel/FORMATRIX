namespace OpenUtau.Core.V6;

public sealed record V6TimedNote(double startMs, double endMs, int pitch, string lyric, string phonemes, int? languageId = null, int?[]? phonemeTicks = null);
