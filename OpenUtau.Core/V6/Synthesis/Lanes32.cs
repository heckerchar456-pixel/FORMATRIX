using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class Lanes32
{
	private readonly uint[] state = (from i in Enumerable.Range(0, 32)
		select (uint)(i + 2463534242u)).ToArray();

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public float[] Draw(int n)
	{
		float[] array = new float[(n + 31) / 32 * 32];
		float[] array2 = new float[32];
		for (int i = 0; i < array.Length; i += 32)
		{
			Array.Clear(array2);
			for (int j = 0; j < 12; j++)
			{
				for (int k = 0; k < 32; k++)
				{
					uint num = state[k];
					num ^= num << 13;
					num ^= num >> 17;
					num ^= num << 5;
					state[k] = num;
					array2[k] += (int)num;
				}
			}
			for (int l = 0; l < 32; l++)
			{
				array[i + l] = array2[l] / 4.2949673E+09f;
			}
		}
		return array[..n];
	}
}
