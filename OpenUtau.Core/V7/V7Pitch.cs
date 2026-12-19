using System;

namespace OpenUtau.Core.V7;

public sealed class V7Pitch
{
	public double frameMs { get; set; } = 5.0;

	public float[] pitches { get; set; } = Array.Empty<float>();
}
