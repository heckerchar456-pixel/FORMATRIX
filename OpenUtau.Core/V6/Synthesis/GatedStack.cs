using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class GatedStack
{
	private enum Activation
	{
		Tanh,
		Leaky,
		Identity
	}

	private readonly int inputs;

	private readonly int hidden;

	private readonly int skips;

	private readonly int outputs;

	private readonly int[] dilations;

	private readonly float[] preB;

	private readonly float[] finalB;

	private readonly float[][] convB;

	private readonly float[][] postB;

	private readonly PackedMatrix pre;

	private readonly PackedMatrix final;

	private readonly PackedMatrix[] conv;

	private readonly PackedMatrix[] skip;

	private readonly PackedMatrix[] post;

	private readonly Activation skipActivation;

	private readonly Activation postActivation;

	private readonly Activation finalActivation;

	private readonly float slope;

	public int Latency => dilations.Sum();

	public GatedStack(JsonElement section, int inputs, int hidden, int outputs)
	{
		this.inputs = inputs;
		this.hidden = hidden;
		this.outputs = outputs;
		dilations = V6ModelFile.Ints(section.GetProperty("3c77d931295c40d4d75d971398fee8a1").GetProperty("b028f94998d330bc643746f7a453feed"));
		pre = new PackedMatrix(V6ModelFile.Floats(section.GetProperty("932ef94a406f2ac2793fd98a2fe2e008").GetProperty("30c16498ff30815c43d58f610a91f938")), hidden, inputs);
		preB = V6ModelFile.Floats(section.GetProperty("932ef94a406f2ac2793fd98a2fe2e008").GetProperty("c169d8ef47cc23f097ff312d08a6f829"));
		JsonElement[] source = section.GetProperty("60934ffa2a466aa4dea617defa78f36b").EnumerateArray().ToArray();
		conv = source.Select((JsonElement l) => new PackedMatrix(KernelMajor(V6ModelFile.Floats(l.GetProperty("3d8a9ac90f7ac150415ce60a7b3aea38").GetProperty("30c16498ff30815c43d58f610a91f938")), hidden), 2 * hidden, 3 * hidden)).ToArray();
		convB = source.Select((JsonElement l) => V6ModelFile.Floats(l.GetProperty("3d8a9ac90f7ac150415ce60a7b3aea38").GetProperty("c169d8ef47cc23f097ff312d08a6f829"))).ToArray();
		float[][] array = source.Select((JsonElement l) => V6ModelFile.Floats(l.GetProperty("88f599b6848cb38e980ea3467fbec4b6").GetProperty("30c16498ff30815c43d58f610a91f938"))).ToArray();
		skips = array[0].Length / hidden;
		skip = array.Select((float[] w) => new PackedMatrix(w, skips, hidden)).ToArray();
		JsonElement[] source2 = section.GetProperty("ed68c4c9013230e898fe12529dc1a63e")[0].EnumerateArray().Select((JsonElement p) =>
		{
			JsonElement jsonElement = p;
			return jsonElement.GetProperty("96e855e8076802b01546388bf18cd3c8");
		}).ToArray();
		post = source2.Select((JsonElement p) => new PackedMatrix(V6ModelFile.Floats(p.GetProperty("30c16498ff30815c43d58f610a91f938")), skips, skips)).ToArray();
		postB = source2.Select((JsonElement p) => V6ModelFile.Floats(p.GetProperty("c169d8ef47cc23f097ff312d08a6f829"))).ToArray();
		JsonElement property = section.GetProperty("3c77d931295c40d4d75d971398fee8a1");
		skipActivation = ActivationOf(property, "dbb1623d192b0983649ce6508da1a3ff");
		postActivation = ActivationOf(property, "69ebce9ff768f54cd4d95647e4d878cf");
		finalActivation = ActivationOf(property, "d34c7bf42043b58d4eb5483d8d325020");
		slope = property.GetProperty("ea550b9288c5b12815e06f02ce754396").GetSingle();
		final = new PackedMatrix(V6ModelFile.Floats(section.GetProperty("a3e0d41f3cb9977373f3e0fd64b59617")[0].GetProperty("30c16498ff30815c43d58f610a91f938")), outputs, skips);
		finalB = V6ModelFile.Floats(section.GetProperty("a3e0d41f3cb9977373f3e0fd64b59617")[0].GetProperty("c169d8ef47cc23f097ff312d08a6f829"));
	}

	private static Activation ActivationOf(JsonElement config, string key)
	{
		string text = config.GetProperty(key).GetString();
		if (!(text == "8a8d5b352266bf85b49ce7ad682a1149"))
		{
			if (text == "34ba56d070398e5047e4595a67f8b009")
			{
				return Activation.Leaky;
			}
			return Activation.Identity;
		}
		return Activation.Tanh;
	}

	private float Activate(Activation activation, float x)
	{
		return activation switch
		{
			Activation.Tanh => NativeMath.Tanh(x), 
			Activation.Leaky => (x >= 0f) ? x : (x * slope), 
			_ => x, 
		};
	}

	public static float[] KernelMajor(float[] w, int hidden)
	{
		float[] array = new float[w.Length];
		int num = w.Length / (hidden * 3);
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				for (int k = 0; k < hidden; k++)
				{
					array[(i * 3 + j) * hidden + k] = w[(i * hidden + k) * 3 + j];
				}
			}
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public float[] Run(float[] x, int frames)
	{
		float[] h = new float[frames * hidden];
		Parallel.For(0, frames, (int t) =>
		{
			Span<float> span = h.AsSpan(t * hidden, hidden);
			preB.CopyTo(span);
			pre.MulAdd(x.AsSpan(t * inputs, inputs), span);
		});
		float[] skipSum = new float[frames * skips];
		float[] array = new float[frames * hidden];
		for (int num = 0; num < dilations.Length; num++)
		{
			int d = dilations[num];
			int delay = dilations.Skip(num + 1).Sum();
			PackedMatrix layer = conv[num];
			float[] b = convB[num];
			float[] cur = h;
			float[] output = array;
			Parallel.For(0, frames, () => (taps: new float[3 * hidden], a: new float[2 * hidden]), (int t, ParallelLoopState _, (float[] taps, float[] a) buf) =>
			{
				for (int i = 0; i < 3; i++)
				{
					int num2 = t - (2 - i) * d;
					Span<float> destination = buf.taps.AsSpan(i * hidden, hidden);
					if (num2 >= 0)
					{
						cur.AsSpan(num2 * hidden, hidden).CopyTo(destination);
					}
					else
					{
						destination.Clear();
					}
				}
				b.CopyTo(buf.a, 0);
				layer.MulAdd(buf.taps, buf.a);
				for (int j = 0; j < hidden; j++)
				{
					output[t * hidden + j] = NativeMath.Tanh(buf.a[j]) * NativeMath.Sigmoid(buf.a[hidden + j]);
				}
				return buf;
			}, ((float[] taps, float[] a) _) =>
			{
			});
			float[] array2 = array;
			array = h;
			h = array2;
			float[] hl = h;
			PackedMatrix layerSkip = skip[num];
			Parallel.For(0, Math.Max(frames - delay, 0), (int t) =>
			{
				layerSkip.MulAdd(hl.AsSpan(t * hidden, hidden), skipSum.AsSpan((t + delay) * skips, skips));
			});
		}
		float[] result = new float[frames * outputs];
		Parallel.For(0, frames, () => (y: new float[skips], z: new float[skips]), (int t, ParallelLoopState _, (float[] y, float[] z) buf) =>
		{
			(float[] y, float[] z) tuple = buf;
			float[] item = tuple.y;
			float[] item2 = tuple.z;
			for (int i = 0; i < skips; i++)
			{
				item[i] = Activate(skipActivation, skipSum[t * skips + i]);
			}
			for (int j = 0; j < post.Length; j++)
			{
				postB[j].CopyTo(item2, 0);
				post[j].MulAdd(item, item2);
				for (int k = 0; k < skips; k++)
				{
					item[k] = Activate(postActivation, item2[k]);
				}
			}
			Span<float> span = result.AsSpan(t * outputs, outputs);
			finalB.CopyTo(span);
			final.MulAdd(item, span);
			for (int l = 0; l < outputs; l++)
			{
				span[l] = Activate(finalActivation, span[l]);
			}
			return buf;
		}, ((float[] y, float[] z) _) =>
		{
		});
		return result;
	}

	public float[] RunAligned(float[] x, int frames)
	{
		int latency = Latency;
		int num = 2 * latency + 1;
		int num2 = num + frames + latency;
		float[] array = new float[num2 * inputs];
		for (int i = 0; i < num2; i++)
		{
			int num3 = ((i >= num) ? Math.Min(i - num, frames - 1) : 0);
			Array.Copy(x, num3 * inputs, array, i * inputs, inputs);
		}
		float[] sourceArray = Run(array, num2);
		float[] array2 = new float[frames * outputs];
		Array.Copy(sourceArray, (num + latency) * outputs, array2, 0, frames * outputs);
		return array2;
	}
}
