using System.IO;
using System.Text.Json;

namespace OpenUtau.Core.V6;

public sealed record V6Registration(string TimbreModel, int NPIdx)
{
	public int TimbreRow => NPIdx & 0xFF;

	public int PitchRow => (NPIdx >> 8) & 0xFF;

	public static V6Registration Read(string location, string bankId)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(location, "bank.json")));
		JsonElement property = jsonDocument.RootElement.GetProperty("Components\\" + bankId);
		string text = property.GetProperty("PModelName").GetString();
		string? timbreModel = (property.TryGetProperty("TModelName", out var value) ? value.GetString() : text);
		int nPIdx = (property.TryGetProperty("NPIdx", out var value2) ? value2.GetInt32() : 0);
		return new V6Registration(timbreModel, nPIdx);
	}
}
