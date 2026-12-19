using System;

namespace OpenUtau.Core.V6.Synthesis;

public sealed record V6Controls(int[]? Expression = null, int[]? Dynamics = null, int[]? Air = null, int[]? Character = null)
{
	private static int At(int[]? curve, int frame, int fallback)
	{
		if (curve != null && curve.Length != 0)
		{
			return curve[Math.Clamp(frame, 0, curve.Length - 1)];
		}
		return fallback;
	}

	public int ExpressionAt(int frame)
	{
		return At(Expression, frame, 50);
	}

	public int DynamicsAt(int frame)
	{
		return At(Dynamics, frame, 64);
	}

	public int AirAt(int frame)
	{
		return At(Air, frame, 0);
	}

	public int CharacterAt(int frame)
	{
		return At(Character, frame, 0);
	}
}
