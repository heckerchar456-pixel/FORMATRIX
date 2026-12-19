using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class CausalStack
{
	public readonly int Inputs;

	public readonly int Hidden;

	public readonly int Skips;

	public readonly int Outputs;

	public readonly int ConditionWidth;

	private readonly int[] dilations;

	private readonly bool tanhPost;

	private readonly float[] embedding;

	private readonly PackedMatrix pre;

	private readonly PackedMatrix condition;

	private readonly PackedMatrix final;

	private readonly PackedMatrix[] layers;

	private readonly PackedMatrix[] skips;

	private readonly PackedMatrix[] posts;

	private readonly float[][] history;

	private readonly int span;

	private readonly float[] input;

	private readonly float[] x;

	private readonly float[] a;

	private readonly float[] skip;

	private readonly float[] y;

	private readonly float[] z;

	private readonly float[] result;

	private int t;

	public int ReceptiveField => 2 * dilations.Sum() + 1;

	public CausalStack(JsonElement section)
	{
		JsonElement property = section.GetProperty("3c77d931295c40d4d75d971398fee8a1");
		Inputs = property.GetProperty("3fecf2d78547692b4157889e04a498f0").GetInt32();
		Hidden = property.GetProperty("247e226db757c8012220030394d22b2e").GetInt32();
		Skips = property.GetProperty("731aacbf65e8845bb02f662f0b402053").GetInt32();
		Outputs = property.GetProperty("2aff5930df33d03ad1f33c3091886f13").GetInt32();
		tanhPost = property.GetProperty("69ebce9ff768f54cd4d95647e4d878cf").GetString() == "8a8d5b352266bf85b49ce7ad682a1149";
		dilations = V6ModelFile.Ints(property.GetProperty("b028f94998d330bc643746f7a453feed"));
		pre = new PackedMatrix(V6ModelFile.Floats(section.GetProperty("932ef94a406f2ac2793fd98a2fe2e008").GetProperty("30c16498ff30815c43d58f610a91f938")), Hidden, Inputs);
		embedding = V6ModelFile.Floats(section.GetProperty("084246b66df966440092e15db1a64d20"));
		float[] array = V6ModelFile.Floats(section.GetProperty("72e89ef9aa4547f206cecfa2269de01b").GetProperty("30c16498ff30815c43d58f610a91f938"));
		ConditionWidth = array.Length / Skips;
		condition = new PackedMatrix(array, Skips, ConditionWidth);
		JsonElement[] source = section.GetProperty("60934ffa2a466aa4dea617defa78f36b").EnumerateArray().ToArray();
		layers = source.Select((JsonElement l) =>
		{
			float[] sourceArray = GatedStack.KernelMajor(V6ModelFile.Floats(l.GetProperty("3d8a9ac90f7ac150415ce60a7b3aea38").GetProperty("30c16498ff30815c43d58f610a91f938")), Hidden);
			float[] sourceArray2 = V6ModelFile.Floats(l.GetProperty("477aa7b96a1e0944307793fdd4f4a96b").GetProperty("30c16498ff30815c43d58f610a91f938"));
			int num = 3 * Hidden + ConditionWidth;
			float[] array2 = new float[2 * Hidden * num];
			for (int i = 0; i < 2 * Hidden; i++)
			{
				Array.Copy(sourceArray, i * 3 * Hidden, array2, i * num, 3 * Hidden);
				Array.Copy(sourceArray2, i * ConditionWidth, array2, i * num + 3 * Hidden, ConditionWidth);
			}
			return new PackedMatrix(array2, 2 * Hidden, num);
		}).ToArray();
		skips = source.Select((JsonElement l) => new PackedMatrix(V6ModelFile.Floats(l.GetProperty("88f599b6848cb38e980ea3467fbec4b6").GetProperty("30c16498ff30815c43d58f610a91f938")), Skips, Hidden)).ToArray();
		posts = section.GetProperty("ed68c4c9013230e898fe12529dc1a63e")[0].EnumerateArray().Select((JsonElement l) =>
		{
			JsonElement jsonElement = l;
			return new PackedMatrix(V6ModelFile.Floats(jsonElement.GetProperty("96e855e8076802b01546388bf18cd3c8").GetProperty("30c16498ff30815c43d58f610a91f938")), Skips, Skips);
		}).ToArray();
		final = new PackedMatrix(V6ModelFile.Floats(section.GetProperty("a3e0d41f3cb9977373f3e0fd64b59617")[0].GetProperty("30c16498ff30815c43d58f610a91f938")), Outputs, Skips);
		span = 2 * dilations.Max() + 1;
		history = dilations.Select((int _) => new float[span * Hidden]).ToArray();
		input = new float[3 * Hidden + ConditionWidth];
		x = new float[Hidden];
		a = new float[2 * Hidden];
		skip = new float[Skips];
		y = new float[Skips];
		z = new float[Skips];
		result = new float[Outputs];
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public float[] Step(ReadOnlySpan<float> feedback, ReadOnlySpan<float> conditioning, int speaker)
	{
		Span<float> span = input.AsSpan(3 * Hidden);
		int num = ConditionWidth - conditioning.Length;
		conditioning.CopyTo(span);
		embedding.AsSpan(speaker * num, num).CopyTo(span.Slice(conditioning.Length));
		Array.Clear(x);
		pre.MulAdd(feedback, x);
		Array.Clear(skip);
		condition.MulAdd(span, skip);
		for (int i = 0; i < dilations.Length; i++)
		{
			int num2 = dilations[i];
			float[] array = history[i];
			x.CopyTo(array, t % this.span * Hidden);
			int start = ((t - num2) % this.span + this.span) % this.span * Hidden;
			int start2 = ((t - 2 * num2) % this.span + this.span) % this.span * Hidden;
			array.AsSpan(start2, Hidden).CopyTo(input);
			array.AsSpan(start, Hidden).CopyTo(input.AsSpan(Hidden));
			x.CopyTo(input, 2 * Hidden);
			Array.Clear(a);
			layers[i].MulAdd(input, a);
			for (int j = 0; j < Hidden; j++)
			{
				x[j] = NativeMath.Tanh(a[j]) * NativeMath.Sigmoid(a[Hidden + j]);
			}
			skips[i].MulAdd(x, skip);
		}
		t++;
		for (int k = 0; k < Skips; k++)
		{
			y[k] = Activate(skip[k]);
		}
		PackedMatrix[] array2 = posts;
		foreach (PackedMatrix obj in array2)
		{
			Array.Clear(z);
			obj.MulAdd(y, z);
			for (int m = 0; m < Skips; m++)
			{
				y[m] = Activate(z[m]);
			}
		}
		Array.Clear(result);
		final.MulAdd(y, result);
		return result;
	}

	private float Activate(float v)
	{
		if (!tanhPost)
		{
			return NativeMath.LeakyClamp(v);
		}
		return NativeMath.Tanh(v);
	}
}
