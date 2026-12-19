using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class PitchModel
{
	private sealed class Biquad
	{
		private static readonly float B0;

		private static readonly float B1;

		private static readonly float A1;

		private static readonly float A2;

		private float x1;

		private float x2;

		private float y1;

		private float y2;

		static Biquad()
		{
			float num = MathF.Tan((float)Math.PI * 2f / 5f) * 2f;
			float num2 = num * num;
			float num3 = num * 4f + num2 + 4f;
			B0 = num2 / num3;
			B1 = (num2 + num2) / num3;
			A1 = (0f - (num2 + num2 - 8f)) / num3;
			A2 = (0f - (num2 - num * 4f + 4f)) / num3;
		}

		public float Run(float x)
		{
			float result = x1 * B1 + x * B0 + B0 * x2 + y1 * A1 + A2 * y2;
			x2 = x1;
			x1 = x;
			y2 = y1;
			y1 = result;
			return result;
		}
	}

	private const string NetKey = "20b8dac0362664a54f087204590292d1";

	private const string Config = "a4ba655a061e6151f80574e6088492a0";

	private const string Low = "205192c4ec6717232a8e5e2515841a42";

	private const string High = "f98f2b4f4eab060dad241d3e4fb1c4dc";

	private const string DerivativeWidth = "4736d5027136dcf78ab9c95afeb80c60";

	private readonly CausalStack net;

	private readonly float lo;

	private readonly float hi;

	private readonly float noiseScale;

	private readonly int speaker;

	private readonly float[] taps;

	private readonly float[] tapHistory;

	private readonly Xorshift128 rng = new Xorshift128();

	private readonly List<float[]> pitchRing = new List<float[]>();

	private readonly List<float[]> residualRing = new List<float[]>();

	private readonly Biquad[] smooth = new Biquad[2]
	{
		new Biquad(),
		new Biquad()
	};

	private readonly float hp0;

	private readonly float hp1;

	private readonly float hp2;

	private int steps;

	private float hpX;

	private float hpY;

	private float prev;

	private int hold;

	public PitchModel(JsonElement model, float[] firstRow, float noise, int speaker)
	{
		JsonElement property = model.GetProperty("a4ba655a061e6151f80574e6088492a0");
		lo = property.GetProperty("205192c4ec6717232a8e5e2515841a42").GetSingle();
		hi = property.GetProperty("f98f2b4f4eab060dad241d3e4fb1c4dc").GetSingle();
		net = new CausalStack(model.GetProperty("20b8dac0362664a54f087204590292d1"));
		taps = DerivativeTaps(property.GetProperty("4736d5027136dcf78ab9c95afeb80c60").GetSingle(), 0.005f);
		tapHistory = new float[taps.Length];
		noiseScale = noise;
		this.speaker = speaker;
		float num = MathF.Tan((float)Math.PI * 2f / 25f);
		float num2 = (hp0 = 1f / (num + 1f));
		hp1 = 0f - num2;
		hp2 = (1f - num) * num2;
		float num3 = 0f;
		for (int i = 0; i < net.ReceptiveField; i++)
		{
			num3 = NetworkStep(firstRow, firstRow[0], 0f).pitch;
		}
		prev = num3;
	}

	private static float Norm(float v, float lo, float hi)
	{
		return Math.Clamp((v - lo) * 2f / (hi - lo) - 1f, -1f, 1f);
	}

	private static float[] DerivativeTaps(float width, float period)
	{
		int num = (int)(width / period) / 2;
		int n = 2 * num;
		if (n + 1 < 2)
		{
			return new float[1] { 1f };
		}
		float[] array = (from k in Enumerable.Range(-num, n + 1)
			select (MathF.Cos((float)k * ((float)Math.PI * 2f) / (float)n) * 0.46f + 0.54f) * (float)k).Reverse().ToArray();
		float sum = 0f;
		float[] array2 = array;
		foreach (float x in array2)
		{
			sum += MathF.Abs(x);
		}
		return array.Select((float v) => v / (sum * 2f)).ToArray();
	}

	private float Derivative(float x)
	{
		Array.Copy(tapHistory, 0, tapHistory, 1, tapHistory.Length - 1);
		tapHistory[0] = x;
		double num = 0.0;
		for (int i = 0; i < taps.Length; i++)
		{
			num += (double)taps[i] * (double)tapHistory[i];
		}
		return (float)num;
	}

	private (float pitch, float residual) NetworkStep(float[] row, float previous, float noise)
	{
		Span<float> span = stackalloc float[2]
		{
			Norm(previous, lo, hi),
			MathF.Tanh(Derivative(previous)) + noise
		};
		float[] array = new float[65];
		Array.Copy(row, 29, array, 0, 64);
		float[] array2 = net.Step(span, array, speaker);
		int num = array2.Length / 2;
		float[] array3 = new float[num];
		float[] array4 = new float[num];
		for (int i = 0; i < num; i++)
		{
			array4[i] = (array2[2 * i + 1] + 1f) * 0.5f * 1200f - 600f;
			array3[i] = (array2[2 * i] + 1f) * 0.5f * (hi - lo) + lo + array4[i];
		}
		pitchRing.Add(array3);
		residualRing.Add(array4);
		int num2 = steps & 0xF;
		int num3 = pitchRing.Count - 1 - num2;
		float num4 = pitchRing[num3][num2];
		float num5 = residualRing[num3][num2];
		if (num2 < 8)
		{
			float num6 = (float)num2 * 0.125f;
			float num7 = ((num3 >= 16) ? pitchRing[num3 - 16][num2 + 16] : 0f);
			float num8 = ((num3 >= 16) ? residualRing[num3 - 16][num2 + 16] : 0f);
			num4 = (1f - num6) * num7 + num6 * num4;
			num5 = (1f - num6) * num8 + num6 * num5;
		}
		steps++;
		if (pitchRing.Count > 64)
		{
			pitchRing.RemoveAt(0);
			residualRing.RemoveAt(0);
		}
		return (pitch: num4, residual: num5);
	}

	public (float f0, float residual) Step(float[] row)
	{
		float noise = (float)(rng.Gauss() * (double)(Math.Clamp(noiseScale, 0f, 1f) * 5f));
		(float pitch, float residual) tuple = NetworkStep(row, prev, noise);
		float item = tuple.pitch;
		float item2 = tuple.residual;
		float num = row[0];
		float num2 = item - item2;
		int num3 = (int)MathF.Round(row[10]);
		float num4 = row[15];
		float num5 = row[23];
		float num6 = MathF.Max(row[11], 0f);
		float num7 = row[12];
		float num8 = MathF.Min(MathF.Max((0.6f - MathF.Max(0.2f - num7, 0f) * 0.2f / 0.2f) * num7, 0.1f), num7 * 0.6f);
		float num9 = MathF.Max(num7 * 0.65f, MathF.Min(num7 - 0.1f, num7 * 0.8f));
		if ((uint)(num3 - 1) > 1u || num6 < 0f || num7 <= num6)
		{
			if (num < num2)
			{
				num2 -= (num2 - num) * 0.7f;
			}
		}
		else
		{
			if (num6 < 0.005f)
			{
				hpX = (hpY = num2);
				hold = 0;
			}
			float num10 = hpX * hp1 + hp0 * num2 + hpY * hp2;
			hpX = num2;
			hpY = num10;
			float num11;
			if (!(num6 < num8))
			{
				num11 = ((!(num6 < num9)) ? MathF.Sqrt(MathF.Max(1f - (num6 - num9) / (num7 - num9), 0f)) : 1f);
			}
			else
			{
				num11 = num6 / num8 * (num6 / num8);
				if (num < num2 && num5 <= 0.5f)
				{
					num11 = MathF.Min(num11 + 0.6f, 1f);
				}
			}
			if (num7 < 0.25f && num4 > 0.5f && hold > 1)
			{
				num11 *= (float)Math.Pow(0.8999999761581421, hold);
			}
			num2 = num2 - num11 * (num2 - num) + num10 * MathF.Min(num11, num6);
		}
		float num12 = smooth[1].Run(smooth[0].Run(num2));
		float item3 = num12 + item2;
		if (MathF.Abs(num12 - num) < 10f)
		{
			hold++;
		}
		prev = item3;
		return (f0: item3, residual: item2);
	}
}
