using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.Render;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.OpenSv;

internal static class OpenSvPitch
{
	private sealed record Prediction(double StartMs, double Interval, float[] Tones, int?[] ScorePositions, float[] Intonation, float[] RapTone);

	private sealed record Input(double OriginMs, int?[] ScorePositions, object Request);

	private static readonly object PredictionLock = new object();

	private static readonly Dictionary<string, Task<Prediction>> Predictions = new Dictionary<string, Task<Prediction>>();

	internal static RenderNote NoteAt(RenderPhrase phrase, double ms)
	{
		return phrase.notes.LastOrDefault((RenderNote n) => n.positionMs <= ms) ?? phrase.notes[0];
	}

	internal static double Value(RenderNote note, string key, double fallback)
	{
		if (!note.expressions.TryGetValue(key, out var value))
		{
			return fallback;
		}
		if (!float.IsFinite(value))
		{
			return fallback;
		}
		switch (key)
		{
		case "vib":
			if (value < 0f || value > 2f)
			{
				return fallback;
			}
			break;
		case "pmod":
			if (value < 0f || value > 2f || value != MathF.Truncate(value))
			{
				return fallback;
			}
			break;
		case "inton":
			return Math.Clamp(value, -0.5f, 0.5f);
		case "tone":
			return Math.Clamp(value, -5f, 1f);
		}
		return value;
	}

	internal static double Parameter(RenderPhrase phrase, string key, double ms, double fallback)
	{
		double result = Value(NoteAt(phrase, ms), key, fallback);
		for (int i = 1; i < phrase.notes.Length; i++)
		{
			RenderNote renderNote = phrase.notes[i];
			RenderNote renderNote2 = phrase.notes[i - 1];
			if (!(renderNote.positionMs - renderNote2.endMs > 1.0) && !(Math.Abs(ms - renderNote.positionMs) >= 15.0))
			{
				double num = Math.Clamp((ms - renderNote.positionMs + 15.0) / 30.0, 0.0, 1.0);
				num = num * num * (3.0 - 2.0 * num);
				return Value(renderNote2, key, fallback) * (1.0 - num) + Value(renderNote, key, fallback) * num;
			}
		}
		return result;
	}

	internal static double Curve(RenderPhrase phrase, float[]? values, double ms, double fallback)
	{
		if (values == null || values.Length == 0)
		{
			return fallback;
		}
		double index = (double)(phrase.timeAxis.MsPosToTickPos(ms) - (phrase.position - phrase.leading)) / 5.0;
		return Sample(values, index);
	}

	internal static double CustomCurve(RenderPhrase phrase, string key, double ms, double fallback)
	{
		return Curve(phrase, phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == key)?.Item2, ms, fallback);
	}

	internal static double Effective(RenderPhrase phrase, string key, double ms, double fallback)
	{
		return Curve(phrase, (key == "voic") ? phrase.voicing : phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == key)?.Item2, ms, fallback);
	}

	internal static Task<float[]> DisplayAsync(RenderPhrase phrase, bool deviation = true)
	{
		Prediction prediction = null;
		return Task.FromResult((from i in Enumerable.Range(0, phrase.pitches.Length)
			select (float)(100.0 * Mixed(phrase, prediction, phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + i * 5), deviation))).ToArray());
	}

	internal static async Task<OpenSvRapControl[]> RapControls(RenderPhrase phrase)
	{
		Prediction prediction = await GetPrediction(phrase).ConfigureAwait(continueOnCapturedContext: false);
		return CreateInput(phrase).ScorePositions.Select((int? position, int i) => position.HasValue ? new OpenSvRapControl(position.Value, Math.Clamp(prediction.Intonation[i], -0.5f, 0.5f), Math.Clamp(prediction.RapTone[i], -5f, 1f)) : null).OfType<OpenSvRapControl>().ToArray();
	}

	private static double Sample(float[] values, double index)
	{
		index = Math.Clamp(index, 0.0, values.Length - 1);
		int num = (int)index;
		int num2 = Math.Min(num + 1, values.Length - 1);
		return (double)values[num] + (double)(values[num2] - values[num]) * (index - (double)num);
	}

	private static Input CreateInput(RenderPhrase phrase)
	{
		OpenSvSinger singer = (OpenSvSinger)phrase.singer;
		List<object> list = new List<object>();
		List<int?> list2 = new List<int?>();
		int[] array = new int[phrase.notes.Length];
		double positionMs = phrase.notes[0].positionMs;
		double num = positionMs;
		(string, string)? tuple = null;
		for (int i = 0; i < phrase.notes.Length; i++)
		{
			RenderNote renderNote = phrase.notes[i];
			(string, string)[] array2 = renderNote.phonemes.Select((string p) => OpenSvPhones.DecodeAlias(p, singer.SingingLanguage)).ToArray();
			bool flag = OpenSvPhonemizer.IsVowelExtension(renderNote.lyric) || (renderNote.lyric == "+" && !array2.Any(((string Language, string Symbol) p) => OpenSvPhones.Get(p.Language)[p.Symbol].IsNucleus));
			if (flag && tuple.HasValue && !array2.Any(((string Language, string Symbol) p) => OpenSvPhones.Get(p.Language)[p.Symbol].IsNucleus))
			{
				array2 = new (string, string)[1] { tuple.Value }.Concat(array2).ToArray();
			}
			string text = array2.FirstOrDefault().Item1 ?? singer.SingingLanguage;
			string[] array3 = ((array2.Length != 0) ? array2.Select(((string Language, string Symbol) p) => p.Symbol).ToArray() : new string[1] { "sil" });
			string[] array4 = array3;
			foreach (string text2 in array4)
			{
				if (OpenSvPhones.Get(text)[text2].IsNucleus)
				{
					tuple = (text, text2);
				}
			}
			if (renderNote.positionMs > num + 1.0)
			{
				list.Add(new
				{
					language = text,
					phones = new string[1] { "sil" },
					duration = (renderNote.positionMs - num) / 1000.0,
					tone = renderNote.tone
				});
				list2.Add(null);
			}
			array[i] = list.Count + 1;
			bool flag2 = Value(renderNote, "pmod", 0.0) == 1.0;
			list.Add(new
			{
				language = text,
				phones = array3,
				duration = renderNote.durationMs / 1000.0,
				tone = renderNote.tone,
				mode = (flag2 ? "rap" : "sing"),
				continuation = flag,
				vibrato = (flag2 ? 0.0 : Value(renderNote, "vib", 1.0)),
				intonation = ((flag2 && renderNote.expressions.TryGetValue("inton", out var _)) ? new float?((float)Value(renderNote, "inton", 0.0)) : ((float?)null)),
				rapTone = ((flag2 && renderNote.expressions.TryGetValue("tone", out var _)) ? new float?((float)Value(renderNote, "tone", 0.0)) : ((float?)null))
			});
			list2.Add(phrase.position + renderNote.position);
			num = renderNote.endMs;
		}
		double start = positionMs - 500.0;
		double num3 = num + 500.0;
		num = start;
		List<object> list3 = new List<object>();
		RenderPhone[] phones = phrase.phones;
		foreach (RenderPhone renderPhone in phones)
		{
			double num4 = Math.Clamp(renderPhone.positionMs, start, num3);
			double num5 = Math.Clamp(renderPhone.endMs, start, num3);
			if (!(num5 <= num))
			{
				(string, string) tuple2 = OpenSvPhones.DecodeAlias(renderPhone.phoneme, singer.SingingLanguage);
				if (num4 > num)
				{
					list3.Add(new
					{
						language = tuple2.Item1,
						symbol = "sil",
						note = 0,
						duration = (num4 - num) / 1000.0
					});
				}
				num = Math.Max(num, num4);
				list3.Add(new
				{
					language = tuple2.Item1,
					symbol = tuple2.Item2,
					note = array[renderPhone.noteIndex],
					duration = (num5 - num) / 1000.0
				});
				num = num5;
			}
		}
		if (num < num3)
		{
			list3.Add(new
			{
				language = singer.SingingLanguage,
				symbol = "sil",
				note = list.Count + 1,
				duration = (num3 - num) / 1000.0
			});
		}
		int count = (int)Math.Ceiling((num3 - start) / 5.0) + 4;
		double[] array5 = (from num6 in Enumerable.Range(0, count)
			select Math.Clamp(Effective(phrase, "ven", start + (double)(num6 * 5), 100.0) / 100.0, 0.0, 2.0)).ToArray();
		return new Input(positionMs, list2.ToArray(), new
		{
			notes = list,
			phones = list3,
			vibratoEnvelope = (array5.All((double v) => v == 1.0) ? Array.Empty<double>() : array5)
		});
	}

	private static Task<Prediction> GetPrediction(RenderPhrase phrase)
	{
		Input input = CreateInput(phrase);
		OpenSvSinger openSvSinger = (OpenSvSinger)phrase.singer;
		string[] array = openSvSinger.FindMissingModels().ToArray();
		if (array.Length != 0)
		{
			throw new FileNotFoundException("OpenSV model files are missing:\n" + string.Join("\n", array));
		}
		FileInfo fileInfo = new FileInfo(openSvSinger.EmbeddedModels ? openSvSinger.ConfigurationPath : openSvSinger.ResolvedModelPath("f0", openSvSinger.Models["f0"]));
		string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
		{
			schema = "opensv-pitch-r5",
			Identity = openSvSinger.Identity,
			model = openSvSinger.Models.GetValueOrDefault("f0", "embedded"),
			length = (fileInfo.Exists ? fileInfo.Length : 0),
			modified = (fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0),
			OriginMs = input.OriginMs,
			Request = input.Request
		})))).ToLowerInvariant();
		lock (PredictionLock)
		{
			if (Predictions.TryGetValue(key, out Task<Prediction> value) && !value.IsFaulted && !value.IsCanceled)
			{
				return value;
			}
			long num = Predictions.Values.Where((Task<Prediction> t) => t.IsCompletedSuccessfully).Sum((Task<Prediction> t) => (long)t.Result.Tones.Length * 4L);
			if (Predictions.Count >= 2048 || num > 67108864)
			{
				string[] array2 = Predictions.Where((KeyValuePair<string, Task<Prediction>> p) => p.Value.IsCompleted).Take(Math.Max(1, Predictions.Count / 4)).Select((KeyValuePair<string, Task<Prediction>> p) =>
				{
					KeyValuePair<string, Task<Prediction>> keyValuePair = p;
					return keyValuePair.Key;
				})
					.ToArray();
				foreach (string key2 in array2)
				{
					Predictions.Remove(key2);
				}
			}
			return Predictions[key] = Task.Run(() => RunPrediction(phrase, input, key));
		}
	}

	private static Prediction Predict(RenderPhrase phrase, CancellationToken token)
	{
		return GetPrediction(phrase).WaitAsync(token).GetAwaiter().GetResult();
	}

	private static Prediction RunPrediction(RenderPhrase phrase, Input input, string key)
	{
		OpenSvSinger singer = (OpenSvSinger)phrase.singer;
		string text = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "opensv-pitch-" + key + ".json");
		Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
		phrase.AddCacheFile(text);
		JsonDocument jsonDocument;
		lock (Renderers.GetCacheLock(text))
		{
			if (File.Exists(text))
			{
				jsonDocument = JsonDocument.Parse(File.ReadAllText(text));
			}
			else
			{
				using OpenSvNative.NativeResult nativeResult = OpenSvNative.Execute(singer, "pitch", input.Request);
				string rawText = nativeResult.Document.RootElement.GetRawText();
				string text2 = text + "." + Guid.NewGuid().ToString("N") + ".tmp";
				try
				{
					File.WriteAllText(text2, rawText);
					File.Move(text2, text, overwrite: true);
				}
				finally
				{
					if (File.Exists(text2))
					{
						File.Delete(text2);
					}
				}
				jsonDocument = JsonDocument.Parse(rawText);
			}
		}
		using (jsonDocument)
		{
			JsonElement rootElement = jsonDocument.RootElement;
			float[] array = rootElement.GetProperty("pitch").EnumerateArray().Select((JsonElement v) =>
			{
				JsonElement jsonElement = v;
				return jsonElement.GetSingle();
			})
				.ToArray();
			float[] array2 = new float[array.Length];
			int[] array3 = new int[5] { 1, 2, 3, 2, 1 };
			for (int num = 0; num < array.Length; num++)
			{
				double num2 = 0.0;
				for (int num3 = -2; num3 <= 2; num3++)
				{
					num2 += (double)(array[Math.Clamp(num + num3, 0, array.Length - 1)] * (float)array3[num3 + 2]);
				}
				array2[num] = (float)(num2 / 9.0);
			}
			return new Prediction(input.OriginMs - rootElement.GetProperty("leadingMs").GetDouble(), rootElement.GetProperty("frameMs").GetDouble(), array2, input.ScorePositions, rootElement.GetProperty("intonation").EnumerateArray().Select((JsonElement v) =>
			{
				JsonElement jsonElement = v;
				return jsonElement.GetSingle();
			})
				.ToArray(), rootElement.GetProperty("rapTone").EnumerateArray().Select((JsonElement v) =>
			{
				JsonElement jsonElement = v;
				return jsonElement.GetSingle();
			})
				.ToArray());
		}
	}

	internal static double[] Build(RenderPhrase phrase, double startMs, double interval, int frames, CancellationToken token, bool deviation = true)
	{
		Prediction prediction = null;
		double[] array = new double[frames];
		for (int i = 0; i < frames; i++)
		{
			double ms = startMs + (double)i * interval;
			array[i] = Mixed(phrase, prediction, ms, deviation);
		}
		return array;
	}

	private static double Mixed(RenderPhrase phrase, Prediction? prediction, double ms, bool deviation)
	{
		double num = Curve(phrase, phrase.pitchesBeforeDeviation, ms, 6000.0) / 100.0;
		double num2 = num;
		if (prediction != null)
		{
			double num3 = Sample(prediction.Tones, (ms - prediction.StartMs) / prediction.Interval);
			double num4 = ((Value(NoteAt(phrase, ms), "pmod", 0.0) != 2.0) ? 1 : 0);
			for (int i = 1; i < phrase.notes.Length; i++)
			{
				RenderNote renderNote = phrase.notes[i];
				RenderNote renderNote2 = phrase.notes[i - 1];
				if (!(renderNote.positionMs - renderNote2.endMs > 1.0) && !(Math.Abs(ms - renderNote.positionMs) >= 25.0))
				{
					double num5 = Math.Clamp((ms - renderNote.positionMs + 25.0) / 50.0, 0.0, 1.0);
					num5 = num5 * num5 * (3.0 - 2.0 * num5);
					num4 = (double)((Value(renderNote2, "pmod", 0.0) != 2.0) ? 1 : 0) * (1.0 - num5) + (double)((Value(renderNote, "pmod", 0.0) != 2.0) ? 1 : 0) * num5;
				}
			}
			num2 = num * (1.0 - num4) + num3 * num4;
		}
		if (deviation)
		{
			num2 += (Curve(phrase, phrase.pitches, ms, 6000.0) - Curve(phrase, phrase.pitchesBeforeDeviation, ms, 6000.0)) / 100.0;
		}
		return Math.Clamp(num2, -24.0, 160.0);
	}

	internal static float[] ImportBase(RenderPhrase phrase)
	{
		Prediction prediction = null;
		return (from i in Enumerable.Range(0, phrase.pitches.Length)
			select (float)(100.0 * Mixed(phrase, prediction, phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + i * 5), deviation: false))).ToArray();
	}

	internal static RenderPitchResult Estimate(RenderPhrase phrase, HashSet<int>? selected = null)
	{
		Prediction prediction = Predict(phrase, default);
		float[] tones = (float[])prediction.Tones.Clone();
		float[] array = new float[prediction.Tones.Length];
		bool[] array2 = new bool[array.Length];
		bool[] array3 = new bool[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			double ms = prediction.StartMs + (double)i * prediction.Interval;
			array[i] = phrase.timeAxis.MsPosToTickPos(ms) - phrase.position;
			array2[i] = phrase.phones.Any((RenderPhone p) =>
			{
				bool flag = ms >= p.positionMs && ms < p.endMs;
				if (flag)
				{
					bool flag2;
					switch (OpenSvPhones.DecodeAlias(p.phoneme, ((OpenSvSinger)phrase.singer).SingingLanguage).Symbol)
					{
					case "sil":
					case "pau":
					case "br":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = !flag2;
				}
				return flag;
			});
			RenderNote renderNote = NoteAt(phrase, ms);
			array3[i] = selected?.Contains(phrase.position + renderNote.position) ?? true;
		}
		return new RenderPitchResult
		{
			ticks = array,
			tones = tones,
			voiced = array2,
			retakeMask = array3
		};
	}
}
