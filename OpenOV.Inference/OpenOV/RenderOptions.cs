namespace OpenOV;

public sealed record RenderOptions(string? Style = null, int? Speaker = null, int SampleRate = 32000, bool KeepPadding = false);
