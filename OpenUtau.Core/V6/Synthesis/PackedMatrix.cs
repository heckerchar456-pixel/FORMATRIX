using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class PackedMatrix
{
	private static readonly int Lanes = Vector<float>.Count;

	private static readonly int Block = 4 * Lanes;

	private readonly int rows;

	private readonly int cols;

	private readonly float[] packed;

	public PackedMatrix(float[] w, int rows, int cols)
	{
		this.rows = rows;
		this.cols = cols;
		packed = new float[(rows + Block - 1) / Block * cols * Block];
		for (int i = 0; i < rows; i++)
		{
			for (int j = 0; j < cols; j++)
			{
				packed[(i / Block * cols + j) * Block + i % Block] = w[i * cols + j];
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void MulAdd(ReadOnlySpan<float> x, Span<float> y)
	{
		int num = 0;
		for (int i = 0; i < rows; i += Block)
		{
			Vector<float> vector = default;
			Vector<float> vector2 = default;
			Vector<float> vector3 = default;
			Vector<float> vector4 = default;
			int num2 = 0;
			int num3 = num * cols * Block;
			while (num2 < cols)
			{
				Vector<float> right = new Vector<float>(x[num2]);
				vector = Vector.FusedMultiplyAdd(new Vector<float>(packed, num3), right, vector);
				vector2 = Vector.FusedMultiplyAdd(new Vector<float>(packed, num3 + Lanes), right, vector2);
				vector3 = Vector.FusedMultiplyAdd(new Vector<float>(packed, num3 + 2 * Lanes), right, vector3);
				vector4 = Vector.FusedMultiplyAdd(new Vector<float>(packed, num3 + 3 * Lanes), right, vector4);
				num2++;
				num3 += Block;
			}
			Add(y, i, vector);
			Add(y, i + Lanes, vector2);
			Add(y, i + 2 * Lanes, vector3);
			Add(y, i + 3 * Lanes, vector4);
			num++;
		}
	}

	private void Add(Span<float> y, int start, Vector<float> v)
	{
		if (start + Lanes <= rows)
		{
			(new Vector<float>((ReadOnlySpan<float>)y.Slice(start)) + v).CopyTo(y.Slice(start));
			return;
		}
		for (int i = start; i < rows; i++)
		{
			y[i] += v[i - start];
		}
	}
}
