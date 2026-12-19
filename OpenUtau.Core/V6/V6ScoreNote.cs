namespace OpenUtau.Core.V6;

public sealed record V6ScoreNote(long startTick, long durationTick, int pitch, int velocity, string lyric, string phonemes, int? languageId = null, int?[]? phonemeTicks = null);
