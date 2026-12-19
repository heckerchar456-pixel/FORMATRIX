using System.Collections.Generic;

namespace OpenUtau.Core.V7;

public sealed class V7Controller
{
	public string name { get; set; } = "";

	public List<V7ControllerEvent> events { get; set; } = new List<V7ControllerEvent>();
}
