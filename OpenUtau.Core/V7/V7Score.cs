using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OpenUtau.Core.V7;

public sealed class V7Score
{
	public double tempoBpm { get; set; } = 120.0;

	public int languageId { get; set; }

	public int take { get; set; }

	public List<V7ScoreNote> notes { get; set; } = new List<V7ScoreNote>();

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<V7Controller>? controllers { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<V7Breath>? breaths { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<float>? pitch { get; set; }

	public double pitchIntervalMs { get; set; } = 5.0;

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<long>? pitchTicks { get; set; }
}
