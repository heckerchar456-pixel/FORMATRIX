using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal static class NativeMath
{
	public static float Exp(float x)
	{
		float num = x * 1.442695f;
		float num2 = ((num < 0f) ? 1f : 0f);
		float num3 = MathF.Max(num, -126f);
		float num4 = num3 - MathF.Truncate(num3) + num2;
		return BitConverter.UInt32BitsToSingle((uint)(long)((27.728024f / (4.8425255f - num4) + num3 + 121.274055f - num4 * 1.4901291f) * 8388608f));
	}

	public static float Tanh(float x)
	{
		return 2f / (Exp(x * -2f) + 1f) - 1f;
	}

	public static float Sigmoid(float x)
	{
		return 1f / (Exp(0f - x) + 1f);
	}

	public static float LeakyClamp(float x)
	{
		return MathF.Min((x < 0f) ? (x * 0.01f) : x, 4f);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
	{
		int length = a.Length;
		int i = 0;
		int count = Vector<float>.Count;
		Vector<float> zero = Vector<float>.Zero;
		for (; i <= length - count; i += count)
		{
			zero += new Vector<float>(a.Slice(i)) * new Vector<float>(b.Slice(i));
		}
		float num = Vector.Sum(zero);
		for (; i < length; i++)
		{
			num += a[i] * b[i];
		}
		return num;
	}

	public static void MatVec(float[] w, int rows, int cols, ReadOnlySpan<float> x, Span<float> y)
	{
		for (int i = 0; i < rows; i++)
		{
			y[i] += Dot(w.AsSpan(i * cols, cols), x.Slice(0, cols));
		}
	}
}
