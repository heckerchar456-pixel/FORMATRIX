using System;
using System.Collections.Generic;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.Vocaloid;

[Serializable]
public class VocaloidRenderJob
{
	public string SingerId { get; set; } = string.Empty;

	public string VoicebankPath { get; set; } = string.Empty;

	public int Version { get; set; } = 4;

	public string? VoiceColor { get; set; }

	public int LanguageId { get; set; }

	public string OutputWavPath { get; set; } = string.Empty;

	public double Tempo { get; set; } = 120.0;

	public VocaloidEngineChoice EngineChoice { get; set; }

	public string SecondarySingerId { get; set; } = string.Empty;

	public List<VocaloidNoteData> Notes { get; set; } = new List<VocaloidNoteData>();

	public List<VocaloidCurvePoint> PitchCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> DynamicsCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> BreathinessCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> BrightnessCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> ClearnessCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> GenderCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> GrowlCurve { get; set; } = new List<VocaloidCurvePoint>();

	public List<VocaloidCurvePoint> CrossSynthCurve { get; set; } = new List<VocaloidCurvePoint>();

	public float[]? Pitches { get; set; }

	public long[]? PitchTicks { get; set; }

	public double PitchIntervalMs { get; set; } = 5.0;
}
