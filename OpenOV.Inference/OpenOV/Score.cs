using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenOV;

public sealed class Score
{
	internal static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
	};

	public double TempoBpm { get; init; } = 120.0;

	public int LanguageId { get; init; } = 1;

	public string? Style { get; init; }

	public int? Speaker { get; init; }

	public List<ScoreNote> Notes { get; init; } = new List<ScoreNote>();

	public float[]? Pitch { get; init; }

	public long[]? PitchTicks { get; init; }

	public List<CurvePoint> Power { get; init; } = new List<CurvePoint>();

	public List<CurvePoint> Dynamics { get; init; } = new List<CurvePoint>();

	public static Score Load(string path)
	{
		Score? score = JsonSerializer.Deserialize<Score>(File.ReadAllText(path), JsonOptions) ?? throw new InvalidDataException("Score is empty.");
		score.Validate();
		return score;
	}

	public void Validate()
	{
		if (!double.IsFinite(TempoBpm) || TempoBpm <= 0.0)
		{
			throw new InvalidDataException("tempoBpm must be finite and positive.");
		}
		int languageId = LanguageId;
		if (((uint)languageId > 2u && languageId != 4) || 1 == 0)
		{
			throw new InvalidDataException("languageId must be 0 (Japanese), 1 (English), or 2/4 (Chinese).");
		}
		if (Speaker < 0)
		{
			throw new InvalidDataException("speaker must be nonnegative.");
		}
		if (Notes == null || Notes.Count == 0)
		{
			throw new InvalidDataException("Score has no notes.");
		}
		long num = 0L;
		foreach (ScoreNote note in Notes)
		{
			if (note == null || note.StartTick < num || note.DurationTick <= 0 || note.StartTick > long.MaxValue - note.DurationTick)
			{
				throw new InvalidDataException("Notes must be ordered, nonoverlapping, and have positive durations.");
			}
			languageId = note.Pitch;
			if ((languageId < 0 || languageId > 127) ? true : false)
			{
				throw new InvalidDataException("Note pitch must be a MIDI note from 0 through 127.");
			}
			if (note.Lyric == null || (string.IsNullOrWhiteSpace(note.Lyric) && string.IsNullOrWhiteSpace(note.Phonemes) && string.IsNullOrWhiteSpace(note.PhoneticHint)))
			{
				throw new InvalidDataException("Every note needs a lyric or explicit phonemes.");
			}
			num = note.StartTick + note.DurationTick;
		}
		if (!double.IsFinite((double)num * 60.0 / TempoBpm / 480.0) || (double)num * 60.0 / TempoBpm / 480.0 > 48695.547551020405)
		{
			throw new InvalidDataException("Score is too long to render in one buffer.");
		}
		if (Pitch == null != (PitchTicks == null) || (Pitch != null && (Pitch.Length == 0 || Pitch.Length != PitchTicks.Length)))
		{
			throw new InvalidDataException("pitch and pitchTicks must be nonempty arrays of equal length.");
		}
		if (Pitch != null)
		{
			for (int i = 0; i < Pitch.Length; i++)
			{
				bool flag = !float.IsFinite(Pitch[i]);
				if (!flag)
				{
					float num2 = Pitch[i];
					bool flag2 = ((num2 < 0f || num2 > 12700f) ? true : false);
					flag = flag2;
				}
				if (flag || PitchTicks[i] < 0 || (i > 0 && PitchTicks[i] <= PitchTicks[i - 1]))
				{
					throw new InvalidDataException("Pitch points need finite MIDI cents and strictly increasing nonnegative ticks.");
				}
			}
		}
		ValidateCurve(Power, -100f, 100f, "power");
		ValidateCurve(Dynamics, -120f, 24f, "dynamics");
	}

	private static void ValidateCurve(List<CurvePoint> points, float min, float max, string name)
	{
		if (points == null)
		{
			throw new InvalidDataException(name + " cannot be null.");
		}
		long num = -1L;
		foreach (CurvePoint point in points)
		{
			if (point == null || point.Tick < 0 || point.Tick <= num || !float.IsFinite(point.Value) || point.Value < min || point.Value > max)
			{
				throw new InvalidDataException($"{name} needs increasing nonnegative ticks and values in [{min}, {max}].");
			}
			num = point.Tick;
		}
	}
}
