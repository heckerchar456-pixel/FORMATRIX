using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class ArInput
{
	private readonly float[][] maxima;

	private readonly float[][] minima;

	private readonly int[] groups;

	private readonly bool noisy;

	private readonly Xorshift128 rng = new Xorshift128();

	private int countdown;

	public ArInput(float[][] maxima, float[][] minima, float noise)
	{
		this.maxima = maxima;
		this.minima = minima;
		noisy = noise - 0.59900004f > 0f;
		groups = maxima.Select((float[] m) => m.Length).ToArray();
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public float[] Run(float[] source)
	{
		float[] array = new float[groups.Sum()];
		int num = 0;
		for (int i = 0; i < groups.Length; i++)
		{
			int num2 = groups[i];
			double num3 = (noisy ? (Math.Abs(rng.Gauss()) * 12.0 - 140.0) : (-140.0));
			float num4 = MathF.Pow(10f, (float)num3 * 0.1f);
			for (int j = 0; j < num2; j++)
			{
				float x = MathF.Pow(10f, source[num + j] * 0.1f) + num4;
				x = (float)Math.Log10(MathF.Max(x, 1.1754944E-38f)) * 10f - minima[i][j];
				array[num + j] = Math.Clamp((x + x) / (maxima[i][j] - minima[i][j]) - 1f, -1f, 1f);
			}
			if (countdown < 1)
			{
				for (int k = 0; k < 12; k++)
				{
					rng.Next();
				}
				countdown = (int)(rng.Next() % 30 + 10);
			}
			else
			{
				countdown--;
			}
			double num5 = (noisy ? 0.6000000238418579 : 0.10000000149011612);
			for (int l = 0; l < num2; l++)
			{
				array[num + l] = (float)(rng.Gauss() * num5 + (double)array[num + l]);
			}
			num += num2;
		}
		return array;
	}
}
