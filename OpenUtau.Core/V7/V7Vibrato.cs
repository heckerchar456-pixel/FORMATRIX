using System.Text.Json.Serialization;

namespace OpenUtau.Core.V7;

public sealed class V7Vibrato
{
	public int depth { get; set; } = 64;

	public int rate { get; set; } = 64;

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public int? beginRate { get; set; }

	public bool ai { get; set; } = true;
}
