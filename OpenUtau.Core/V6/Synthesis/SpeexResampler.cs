using System;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal static class SpeexResampler
{
	private static readonly double[] Kaiser8 = new double[36]
	{
		0.99635258, 1.0, 0.99635258, 0.98548012, 0.96759014, 0.943022, 0.91223751, 0.87580811, 0.83439927, 0.78875245,
		0.73966538, 0.68797126, 0.6345175, 0.58014482, 0.52566725, 0.47185369, 0.4194115, 0.36897272, 0.32108304, 0.27619388,
		0.23465776, 0.1967267, 0.1625538, 0.13219758, 0.10562887, 0.08273982, 0.06335451, 0.04724088, 0.03412321, 0.0236949,
		0.01563093, 0.00959968, 0.00527363, 0.00233883, 0.0005, 0.0
	};

	private const int KaiserOversample = 32;

	private const int FilterLength = 48;

	private const int Oversample = 8;

	private const float Cutoff = 0.917f;

	private static readonly float[] Table = BuildTable();

	private static double ComputeFunc(float x)
	{
		float num = x * 32f;
		int num2 = (int)Math.Floor(num);
		float num3 = num - (float)num2;
		double num4 = -0.1666666667 * (double)num3 + 0.1666666667 * (double)(num3 * num3 * num3);
		double num5 = (double)num3 + 0.5 * (double)(num3 * num3) - 0.5 * (double)(num3 * num3 * num3);
		double num6 = -0.3333333333 * (double)num3 + 0.5 * (double)(num3 * num3) - 0.1666666667 * (double)(num3 * num3 * num3);
		double num7 = 1.0 - num4 - num5 - num6;
		return num6 * Kaiser8[num2] + num7 * Kaiser8[num2 + 1] + num5 * Kaiser8[num2 + 2] + num4 * Kaiser8[num2 + 3];
	}

	private static float Sinc(float cutoff, float x, int n)
	{
		float num = x * cutoff;
		if ((double)Math.Abs(x) < 1E-06)
		{
			return cutoff;
		}
		if ((double)Math.Abs(x) > 0.5 * (double)n)
		{
			return 0f;
		}
		return (float)((double)cutoff * Math.Sin(Math.PI * (double)num) / (Math.PI * (double)num) * ComputeFunc((float)Math.Abs(2.0 * (double)x / (double)n)));
	}

	private static float[] BuildTable()
	{
		float[] array = new float[392];
		for (int i = -4; i < 388; i++)
		{
			array[i + 4] = Sinc(0.917f, (float)i / 8f - 24f, 48);
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static float[] Resample(float[] input, int inRate, int outRate, int outputLength)
	{
		int num = Gcd(inRate, outRate);
		int num2 = inRate / num;
		uint num3 = (uint)(outRate / num);
		int num4 = (int)((uint)num2 / num3);
		int num5 = (int)((uint)num2 % num3);
		float[] array = new float[47 + input.Length + 96];
		input.CopyTo(array, 47);
		float[] array2 = new float[outputLength];
		int num6 = 24;
		uint num7 = 0u;
		for (int i = 0; i < outputLength; i++)
		{
			if (num6 + 48 > array.Length)
			{
				break;
			}
			int num8 = (int)(num7 * 8 / num3);
			float num9 = (float)(num7 * 8 % num3) / (float)num3;
			float num10 = 0f;
			float num11 = 0f;
			float num12 = 0f;
			float num13 = 0f;
			for (int j = 0; j < 48; j++)
			{
				float num14 = array[num6 + j];
				int num15 = 4 + (j + 1) * 8 - num8;
				num10 += num14 * Table[num15 - 2];
				num11 += num14 * Table[num15 - 1];
				num12 += num14 * Table[num15];
				num13 += num14 * Table[num15 + 1];
			}
			float num16 = -0.16667f * num9 + 0.16667f * num9 * num9 * num9;
			float num17 = num9 + 0.5f * num9 * num9 - 0.5f * num9 * num9 * num9;
			float num18 = -0.33333f * num9 + 0.5f * num9 * num9 - 0.16667f * num9 * num9 * num9;
			float num19 = (float)(1.0 - (double)num16 - (double)num17 - (double)num18);
			array2[i] = num16 * num10 + num17 * num11 + num19 * num12 + num18 * num13;
			num6 += num4;
			num7 += (uint)num5;
			if (num7 >= num3)
			{
				num7 -= num3;
				num6++;
			}
		}
		return array2;
	}

	private static int Gcd(int a, int b)
	{
		if (b != 0)
		{
			return Gcd(b, a % b);
		}
		return a;
	}
}
