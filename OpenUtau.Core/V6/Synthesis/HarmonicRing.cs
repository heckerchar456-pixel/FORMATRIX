using System;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class HarmonicRing
{
	private const int Size = 4096;

	private const int Width = 192;

	private static readonly float[] Poly = new float[4] { 0.004333095f, -0.07943434f, 0.64589286f, -1.570791f };

	private readonly float[] rows = new float[786432];

	private double phase;

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Advance(int t, float fHz)
	{
		if (!(fHz <= 0f))
		{
			int num = Math.Min(24, (int)(16000f / fHz * 0.125f + 1f));
			int num2 = 8 * num;
			uint num3 = (uint)(int)MathF.Round((float)phase * 16777216f, MidpointRounding.ToEven);
			int num4 = (t & 0xFFF) * 192;
			for (int i = 0; i < num2; i++)
			{
				uint num5 = (uint)(i + 1) * num3;
				float num6 = (float)(int)(num5 & 0x7FFFFF) * 2.3841858E-07f + -1f;
				float num7 = num6 * num6;
				float value = (((num7 * Poly[0] + Poly[1]) * num7 + Poly[2]) * num7 + Poly[3]) * num6;
				rows[num4 + i] = BitConverter.UInt32BitsToSingle(BitConverter.SingleToUInt32Bits(value) ^ (num5 >> 23 << 31));
			}
			phase += (double)fHz / 32000.0;
			if (phase > 1.0)
			{
				phase--;
			}
		}
	}

	public ReadOnlySpan<float> Row(int t)
	{
		return rows.AsSpan((t & 0xFFF) * 192, 192);
	}
}
