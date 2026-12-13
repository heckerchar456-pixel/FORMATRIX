using System;

namespace OpenUtau.Core.Vocaloid;

[Serializable]
public class VocaloidCurvePoint
{
	public double TimeMs { get; set; }

	public double Value { get; set; }
}
