namespace OpenUtau.Core.V6;

public sealed record V6Score(double tempoBpm, int languageId, V6ScoreNote[] notes, float[]? pitch = null, double pitchIntervalMs = 5.0, long[]? pitchTicks = null, V6Controller[]? controllers = null, V6Breath[]? breaths = null);
