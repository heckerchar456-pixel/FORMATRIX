using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OpenUtau.Core.V7;

public sealed class V7ScoreNote
{
	public long startTick { get; set; }

	public long durationTick { get; set; }

	public int pitch { get; set; }

	public string lyric { get; set; } = "";

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? phonemes { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? phoneticHint { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public int? languageId { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<int?>? phonemeTicks { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public V7AiParams? aiParams { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public V7Vibrato? vibrato { get; set; }
}
