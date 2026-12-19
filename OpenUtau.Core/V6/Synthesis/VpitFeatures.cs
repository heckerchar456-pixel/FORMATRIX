using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace OpenUtau.Core.V6.Synthesis;

internal sealed class VpitFeatures
{
	private const string EncoderKey = "6dbe9f75292d82b3cc6c57bd65089b20";

	private const string NoteKey = "1dce9c8b2329f1cb9c73fd879bdeb54d";

	private const string NoteConfig = "5f6f2b54407c50ebf5343fcddbdb7c10";

	private const string NoteHidden = "b8efaa0567206ae04ab50308481882b2";

	private const string NoteBottleneck = "c1f0216d696655c00da1ce68cbc92033";

	private const string W1 = "220316df91912792cb42bc663a8df636";

	private const string B1 = "bf1fb08e8ffbab205dbb90120465e856";

	private const string W2 = "7352c2e9486a73ce344f167dfad31876";

	private const string B2 = "c968ce1719cfab911f40b224b5bb28df";

	private const string Stack = "9680b2b3ca5c84fcfbf088a3ead0ae22";

	private const string Config = "a4ba655a061e6151f80574e6088492a0";

	private const string Bins = "903afc65900371c7521ac167421196a6";

	private const string Low = "205192c4ec6717232a8e5e2515841a42";

	private const string High = "f98f2b4f4eab060dad241d3e4fb1c4dc";

	public const int Width = 93;

	private readonly JsonElement encoderDoc;

	private readonly Dictionary<string, int> table;

	private readonly GatedStack encoder;

	private readonly GatedStack note;

	private readonly int noteInputs;

	private readonly int noteHidden;

	private readonly int noteBottleneck;

	private readonly int bins;

	private readonly float lo;

	private readonly float hi;

	private readonly float[] w1;

	private readonly float[] b1;

	private readonly float[] w2;

	private readonly float[] b2;

	public VpitFeatures(JsonElement model)
	{
		encoderDoc = model.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20");
		table = ScoreFeatures.Table(encoderDoc);
		encoder = new GatedStack(encoderDoc.GetProperty("c688ac0ef614fc2004874245946c9580"), 415, 64, 40);
		JsonElement property = model.GetProperty("1dce9c8b2329f1cb9c73fd879bdeb54d");
		JsonElement property2 = property.GetProperty("5f6f2b54407c50ebf5343fcddbdb7c10");
		noteInputs = property2.GetProperty("3fecf2d78547692b4157889e04a498f0").GetInt32();
		noteHidden = property2.GetProperty("b8efaa0567206ae04ab50308481882b2").GetInt32();
		noteBottleneck = property2.GetProperty("c1f0216d696655c00da1ce68cbc92033").GetInt32();
		w1 = V6ModelFile.Floats(property.GetProperty("220316df91912792cb42bc663a8df636"));
		b1 = V6ModelFile.Floats(property.GetProperty("bf1fb08e8ffbab205dbb90120465e856"));
		w2 = V6ModelFile.Floats(property.GetProperty("7352c2e9486a73ce344f167dfad31876"));
		b2 = V6ModelFile.Floats(property.GetProperty("c968ce1719cfab911f40b224b5bb28df"));
		JsonElement property3 = model.GetProperty("a4ba655a061e6151f80574e6088492a0");
		bins = property3.GetProperty("903afc65900371c7521ac167421196a6").GetInt32();
		lo = property3.GetProperty("205192c4ec6717232a8e5e2515841a42").GetSingle();
		hi = property3.GetProperty("f98f2b4f4eab060dad241d3e4fb1c4dc").GetSingle();
		note = new GatedStack(property.GetProperty("9680b2b3ca5c84fcfbf088a3ead0ae22"), noteBottleneck + bins, 64, property2.GetProperty("2aff5930df33d03ad1f33c3091886f13").GetInt32());
	}

	private static float Onset(IReadOnlyList<V6Phoneme> phonemes, int i)
	{
		V6Phoneme v6Phoneme = phonemes[i];
		bool flag;
		switch (v6Phoneme.Name)
		{
		case "SIL":
		case "Sil":
		case "BR":
		case "Br":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return 1f;
		}
		int num = ((i > 0) ? ScoreFeatures.PhonemeClass(phonemes[i - 1].Name) : 0);
		int num2 = ScoreFeatures.PhonemeClass(v6Phoneme.Name);
		flag = i > 0 && !(phonemes[i - 1].Pitch < v6Phoneme.Pitch + 50f);
		if (flag)
		{
			flag = (((uint)(num2 - 2) <= 1u || (uint)(num2 - 7) <= 1u) ? true : false);
		}
		if (flag && num >= 2 && num <= 8)
		{
			return 1f;
		}
		return (v6Phoneme.Nucleus && v6Phoneme.Name != "sil") ? 1 : 0;
	}

	private static List<V6Phoneme> EncoderPhonemes(IReadOnlyList<V6Phoneme> phonemes)
	{
		List<V6Phoneme> list = (from p in ScoreFeatures.BreathToSilence(phonemes)
			where p.Name != "-"
			select p).ToList();
		for (int num = 0; num + 1 < list.Count; num++)
		{
			list[num] = list[num] with
			{
				End = list[num + 1].Start
			};
		}
		int index = list.Count - 1;
		V6Phoneme value = list[list.Count - 1] with
		{
			End = phonemes[phonemes.Count - 1].End
		};
		list[index] = value;
		return list;
	}

	public float[] EncoderRows(IReadOnlyList<V6Phoneme> phonemes, out int frames)
	{
		int width;
		return ScoreFeatures.FrameRows(encoderDoc, EncoderPhonemes(phonemes), out frames, out width);
	}

	private static void Gaussian(float pitch, int bins, float lo, float hi, Span<float> output)
	{
		for (int i = 0; i < bins; i++)
		{
			float num = (float)i * (hi - lo) / (float)bins + lo - pitch;
			output[i] = MathF.Exp((0f - num) * num / 20000f);
		}
	}

	public float[] Rows(IReadOnlyList<V6Phoneme> phonemes, out int frames)
	{
		List<V6Phoneme> list = ScoreFeatures.BreathToSilence(phonemes);
		frames = (int)(list[list.Count - 1].End / 0.004999999888241291);
		float[] array = ScoreFeatures.FrameRecords(table, list, notes: true);
		float[] array2 = new float[frames];
		float[] array3 = new float[frames];
		Array.Fill(array2, list[list.Count - 1].Pitch);
		int num = 0;
		for (int i = 0; i < list.Count; i++)
		{
			int num2 = Math.Min((int)Math.Ceiling(list[i].End / 0.004999999888241291), frames);
			float num3 = Onset(list, i);
			for (int j = num; j < num2; j++)
			{
				array2[j] = list[i].Pitch;
				array3[j] = num3;
			}
			num = Math.Max(num, num2);
		}
		float[] array4 = encoder.RunAligned(EncoderRows(phonemes, out var frames2), frames2);
		int num4 = noteBottleneck + bins;
		float[] array5 = new float[frames * num4];
		float[] array6 = new float[noteHidden];
		for (int k = 0; k < frames; k++)
		{
			b1.CopyTo(array6, 0);
			NativeMath.MatVec(w1, noteHidden, noteInputs, array4.AsSpan(k * 40, noteInputs), array6);
			for (int l = 0; l < noteHidden; l++)
			{
				array6[l] = MathF.Tanh(array6[l]);
			}
			Span<float> span = array5.AsSpan(k * num4, noteBottleneck);
			b2.CopyTo(span);
			NativeMath.MatVec(w2, noteBottleneck, noteHidden, array6, span);
			for (int m = 0; m < noteBottleneck; m++)
			{
				span[m] = MathF.Tanh(span[m]);
			}
			Span<float> output = array5.AsSpan(k * num4 + noteBottleneck, bins);
			Gaussian(array2[k], bins, lo, hi, output);
			for (int n = 0; n < bins; n++)
			{
				output[n] *= array3[k];
			}
		}
		float[] sourceArray = note.RunAligned(array5, frames);
		int num5 = 64;
		float[] array7 = new float[frames * 93];
		int[] array8 = new int[11]
		{
			0, 1, 2, 3, 4, 5, 6, 7, 8, 10,
			9
		};
		for (int num6 = 0; num6 < frames; num6++)
		{
			int num7 = num6 * 93;
			int num8 = num6 * 3 * 11;
			array7[num7] = array2[num6];
			array7[num7 + 1] = array3[num6];
			for (int num9 = 0; num9 < 11; num9++)
			{
				array7[num7 + 2 + num9] = array[num8 + array8[num9]];
			}
			for (int num10 = 0; num10 < 8; num10++)
			{
				array7[num7 + 13 + num10] = array[num8 + 11 + num10];
			}
			for (int num11 = 0; num11 < 8; num11++)
			{
				array7[num7 + 21 + num11] = array[num8 + 22 + num11];
			}
			Array.Copy(sourceArray, num6 * num5, array7, num7 + 29, num5);
		}
		return array7;
	}
}
