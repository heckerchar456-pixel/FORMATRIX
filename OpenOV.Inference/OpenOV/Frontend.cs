using System;
using System.Collections.Generic;
using System.Text.Json;

namespace OpenOV;

internal static class Frontend
{
	public static float[] FrameVectors(JsonElement frontend, IReadOnlyList<TimedPhoneme> timed, out int frames, bool warpLong = false)
	{
		List<TimedPhoneme> phonemes = ScoreFeatures.MergeDashes(timed);
		float[] x = ScoreFeatures.FrameRows(frontend, phonemes, out frames, out var width, warpLong);
		float[] sourceArray = new GatedStack(frontend.GetProperty("c688ac0ef614fc2004874245946c9580"), width, 64, 40).RunAligned(x, frames);
		float[] sourceArray2 = ScoreFeatures.FrameRecords(ScoreFeatures.Table(frontend), phonemes, notes: false);
		float[] array = new float[frames * 47];
		for (int i = 0; i < frames; i++)
		{
			Array.Copy(sourceArray2, i * 3 * 11, array, i * 47, 7);
			Array.Copy(sourceArray, i * 40, array, i * 47 + 7, 40);
		}
		return array;
	}
}
