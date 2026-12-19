using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenOV;
using OpenUtau.Core.Format;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using RenderResult = OpenUtau.Core.Render.RenderResult;

namespace OpenUtau.Core.OpenOv;

public sealed class OpenOvRenderer : IRenderer
{
	private record struct VoiceControls(string Style, int Language, int? Speaker);

	private record struct InputNote(RenderNote Source, string Lyric, string? Hint, VoiceControls Controls)
	{
		public bool Extends
		{
			get
			{
				if (Hint == null)
				{
					return OpenOV.Phonemizer.IsExtension(Lyric);
				}
				return false;
			}
		}
	}

	public const string Id = "OPENOV";

	internal const string Style = "ovstyle";

	internal const string Language = "ovlang";

	internal const string Speaker = "ovspk";

	internal const string Power = "ovpow";

	internal const string PowerCurve = "ovpowc";

	private const int SampleRate = 44100;

	private const double HeadMs = 500.0;

	private const double TailMs = 300.0;

	private static readonly Regex Hint = new Regex("\\[(.*)\\]");

	private static readonly HashSet<string> Supported = new HashSet<string>(StringComparer.Ordinal) { "ovstyle", "ovlang", "ovspk", "ovpow", "ovpowc", "dyn", "pitd" };

	public USingerType SingerType => EngineSingerTypes.OpenOv;

	public bool SupportsPhonemeEnvelope => false;

	public bool SupportsRenderPitch => true;

	public override string ToString()
	{
		return "OPENOV";
	}

	public bool SupportsExpression(UExpressionDescriptor descriptor)
	{
		return Supported.Contains(descriptor.abbr);
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings renderSettings)
	{
		if (!(singer is OpenOvSinger openOvSinger))
		{
			return Array.Empty<UExpressionDescriptor>();
		}
		return new UExpressionDescriptor[5]
		{
			new UExpressionDescriptor("OpenOV style", "ovstyle", isFlag: false, openOvSinger.Config.Styles.Select((VoiceStyle s) => s.Name).ToArray()),
			new UExpressionDescriptor("OpenOV language", "ovlang", isFlag: false, new string[4] { "English", "Japanese", "Mandarin", "Phonemizer" })
			{
				defaultValue = 3f
			},
			new UExpressionDescriptor("OpenOV speaker row (-1 = style)", "ovspk", -1f, 255f, -1f, "ovspk"),
			new UExpressionDescriptor("OpenOV power", "ovpow", -100f, 100f, 0f, "ovpow"),
			new UExpressionDescriptor("OpenOV power curve", "ovpowc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			}
		};
	}

	public (double HeadMs, double TailMs) PhrasePadding(USinger singer, IEnumerable<UPhoneme> phonemes)
	{
		return (HeadMs: 500.0, TailMs: 300.0);
	}

	public RenderResult Layout(RenderPhrase phrase)
	{
		return new RenderResult
		{
			positionMs = phrase.positionMs,
			leadingMs = 500.0,
			estimatedLengthMs = phrase.durationMs + 500.0 + 300.0
		};
	}

	public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null)
	{
		return Task.Run(() =>
		{
			RenderResult renderResult = Layout(phrase);
			renderResult.samples = Synthesize(phrase, cancellation.Token);
			Renderers.ApplyDynamics(phrase, renderResult);
			progress.Complete(phrase.phones.Length, "OPENOV");
			return renderResult;
		}, cancellation.Token);
	}

	internal static float[] Synthesize(RenderPhrase phrase, CancellationToken cancellation)
	{
		//IL_017a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Expected Obj, but got Unknown
		//IL_01db: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e5: Expected Obj, but got Unknown
		//IL_01c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c7: Expected Obj, but got Unknown
		OpenOvSinger singer = (OpenOvSinger)phrase.singer;
		ScoreRenderer val = null;
		var models = new string[3]
		{
			singer.Config.Timbre,
			singer.Config.Pitch,
			singer.Config.Timing
		}.Select((string relative) =>
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(singer.Location, relative));
			return new
			{
				FullName = fileInfo.FullName,
				Length = fileInfo.Length,
				Modified = fileInfo.LastWriteTimeUtc.Ticks
			};
		}).ToArray();
		string metadata = File.ReadAllText(Path.Combine(singer.Location, "omnivocal.yaml"));
		Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
		float[] array = new float[(int)Math.Ceiling((phrase.durationMs + 500.0 + 300.0 + 10.0) * 44100.0 / 1000.0)];
		double[] sampleTimes = GetSampleTimes(phrase);
		foreach (InputNote[] item in Segments(phrase, singer))
		{
			cancellation.ThrowIfCancellationRequested();
			Score val2 = MakeScore(phrase, sampleTimes, item, item[0].Controls);
			string text = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
			{
				Version = 3,
				models = models,
				metadata = metadata,
				score = val2
			})));
			string text2 = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "openov-" + text + ".wav");
			phrase.AddCacheFile(text2);
			float[] samples;
			try
			{
				if (File.Exists(text2))
				{
					AudioFileReader val3 = new AudioFileReader(text2);
					try
					{
						samples = Wave.GetSamples((ISampleProvider)(object)val3);
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
				}
				else
				{
					if (val == null)
					{
						val = new ScoreRenderer(singer.GetModel(), (Func<string, int, List<string[]>>)OpenOvPhonemizer.Pronounce);
					}
					samples = val.Render(val2, new RenderOptions((string)null, (int?)null, 44100, true)).Samples;
					cancellation.ThrowIfCancellationRequested();
					WriteCache(text2, samples);
				}
			}
			catch (InvalidDataException ex)
			{
				throw new InvalidDataException($"OpenOV {singer.Name}, tick {phrase.position + item[0].Source.position}: {ex.Message}", ex);
			}
			cancellation.ThrowIfCancellationRequested();
			int num = (int)Math.Round((item[0].Source.positionMs - phrase.positionMs) * 44100.0 / 1000.0);
			for (int num2 = Math.Max(0, -num); num2 < samples.Length && num2 + num < array.Length; num2++)
			{
				array[num2 + num] += samples[num2];
			}
		}
		return array;
	}

	private static void WriteCache(string path, float[] samples)
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Expected Obj, but got Unknown
		string text = Path.ChangeExtension(path, $"{Guid.NewGuid():N}.tmp");
		try
		{
			WaveFileWriter val = new WaveFileWriter(text, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
			try
			{
				val.WriteSamples(samples, 0, samples.Length);
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			File.Move(text, path, overwrite: true);
		}
		finally
		{
			File.Delete(text);
		}
	}

	private static IEnumerable<InputNote[]> Segments(RenderPhrase phrase, OpenOvSinger singer)
	{
		InputNote[] notes = (from note in phrase.notes
			select Parse(singer, note) into n
			orderby n.Source.position
			select n).ToArray();
		int num = 0;
		while (num < notes.Length)
		{
			int end = num + 1;
			for (VoiceControls controls = notes[num].Controls; end < notes.Length && (notes[end].Extends || notes[end].Controls == controls); end++)
			{
			}
			yield return notes[num..end];
			num = end;
		}
	}

	private static InputNote Parse(OpenOvSinger singer, RenderNote source)
	{
		Match match = Hint.Match(source.lyric);
		string lyric = OpenOvPhonemizer.NormalizeLyric(Hint.Replace(source.lyric, ""));
		string hint = (match.Success ? OpenOvPhonemizer.NormalizeHint(match.Groups[1].Value) : null);
		int index = Math.Clamp((int)Value(source, "ovstyle"), 0, singer.Config.Styles.Count - 1);
		int language = (source.expressions.TryGetValue("ovlang", out var value) ? OpenOvPhonemizer.FromFlag((int)value) : ((int?)null)) ?? source.languageId ?? OpenOvPhonemizer.DetectLanguage(lyric);
		int num = (int)Value(source, "ovspk", -1f);
		return new InputNote(source, lyric, hint, new VoiceControls(singer.Config.Styles[index].Name, language, (num < 0) ? ((int?)null) : new int?(num)));
	}

	private static float Value(RenderNote note, string key, float fallback = 0f)
	{
		if (!note.expressions.TryGetValue(key, out var value))
		{
			return fallback;
		}
		return value;
	}

	private static double[] GetSampleTimes(RenderPhrase phrase)
	{
		double[] array = new double[phrase.pitches.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + i * 5);
		}
		return array;
	}

	private static Score MakeScore(RenderPhrase phrase, double[] sampleTimes, InputNote[] input, VoiceControls controls, bool autoPitch = false)
	{
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_0144: Unknown result type (might be due to invalid IL or missing references)
		//IL_0180: Expected Obj, but got Unknown
		//IL_03d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_03fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0404: Unknown result type (might be due to invalid IL or missing references)
		//IL_0435: Unknown result type (might be due to invalid IL or missing references)
		//IL_0453: Unknown result type (might be due to invalid IL or missing references)
		//IL_0472: Expected Obj, but got Unknown
		double origin = input[0].Source.positionMs;
		List<ScoreNote> list = new List<ScoreNote>(input.Length);
		Dictionary<int, int?[]> dictionary = (from phone in phrase.phones
			group phone by phone.scorePosition ?? phone.leaderPosition).ToDictionary((IGrouping<int, RenderPhone> group) => group.Key, (IGrouping<int, RenderPhone> group) => group.Select((RenderPhone phone) => (!phone.positionEdited) ? ((int?)null) : new int?((int)Math.Round((phone.positionMs - phone.originalPositionMs) * 0.96))).ToArray());
		long val = 0L;
		for (int num = 0; num < input.Length; num++)
		{
			InputNote inputNote = input[num];
			long num2 = Math.Max(val, Tick(inputNote.Source.positionMs));
			long num3 = Math.Max(num2 + 1, Tick(inputNote.Source.endMs));
			dictionary.TryGetValue(inputNote.Source.position, out var value);
			list.Add(new ScoreNote
			{
				StartTick = num2,
				DurationTick = num3 - num2,
				Pitch = Math.Clamp(inputNote.Source.tone, 0, 127),
				Lyric = inputNote.Lyric,
				PhoneticHint = inputNote.Hint,
				PhonemeOffsets = ((value != null && value.Any((int? offset) => offset.HasValue)) ? value : null)
			});
			val = num3;
		}
		SortedDictionary<long, float> sortedDictionary = new SortedDictionary<long, float>();
		SortedDictionary<long, float> sortedDictionary2 = new SortedDictionary<long, float>();
		if (!autoPitch && phrase.pitches.Length != 0)
		{
			double num4 = Math.Clamp((double)(input[0].Source.position + phrase.leading) / 5.0, 0.0, phrase.pitches.Length - 1);
			int num5 = (int)num4;
			int num6 = Math.Min(num5 + 1, phrase.pitches.Length - 1);
			sortedDictionary2[0L] = Math.Clamp(phrase.pitches[num5] + (float)(num4 - (double)num5) * (phrase.pitches[num6] - phrase.pitches[num5]), 0f, 12700f);
		}
		float[] array = phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "ovpowc")?.Item2;
		int num7 = 0;
		int num8 = Array.BinarySearch(sampleTimes, origin);
		if (num8 < 0)
		{
			num8 = ~num8;
		}
		double endMs = input[^1].Source.endMs;
		for (int num9 = num8; num9 < sampleTimes.Length && sampleTimes[num9] <= endMs; num9++)
		{
			double num10;
			for (num10 = sampleTimes[num9]; num7 + 1 < list.Count && num10 >= input[num7 + 1].Source.positionMs; num7++)
			{
			}
			long key = Tick(num10);
			sortedDictionary[key] = Math.Clamp(Value(input[num7].Source, "ovpow") + ((array != null) ? array[num9] : 0f), -100f, 100f);
			if (!autoPitch)
			{
				sortedDictionary2[key] = Math.Clamp(phrase.pitches[num9], 0f, 12700f);
			}
		}
		for (int num11 = 0; num11 < list.Count; num11++)
		{
			sortedDictionary.TryAdd(list[num11].StartTick, Math.Clamp(Value(input[num11].Source, "ovpow"), -100f, 100f));
		}
		return new Score
		{
			LanguageId = controls.Language,
			Style = controls.Style,
			Speaker = controls.Speaker,
			Notes = list,
			Power = ((IEnumerable<KeyValuePair<long, float>>)sortedDictionary).Select((Func<KeyValuePair<long, float>, CurvePoint>)((KeyValuePair<long, float> p) =>
			{
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0014: Expected Obj, but got Unknown
				return new CurvePoint(p.Key, p.Value);
			})).ToList(),
			Pitch = ((sortedDictionary2.Count == 0) ? null : sortedDictionary2.Values.ToArray()),
			PitchTicks = ((sortedDictionary2.Count == 0) ? null : sortedDictionary2.Keys.ToArray())
		};
		long Tick(double ms)
		{
			return Math.Max(0L, (long)Math.Round((ms - origin) * 0.96));
		}
	}

	public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase)
	{
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		OpenOvSinger openOvSinger = (OpenOvSinger)phrase.singer;
		Voice model = openOvSinger.GetModel();
		ScoreRenderer val = new ScoreRenderer(model, (Func<string, int, List<string[]>>)OpenOvPhonemizer.Pronounce);
		List<float> list = new List<float>();
		List<float> list2 = new List<float>();
		List<bool> list3 = new List<bool>();
		double[] sampleTimes = GetSampleTimes(phrase);
		foreach (InputNote[] item3 in Segments(phrase, openOvSinger))
		{
			Score val2 = MakeScore(phrase, sampleTimes, item3, item3[0].Controls, autoPitch: true);
			(IReadOnlyList<TimedPhoneme>, VoiceStyle) tuple = val.Prepare(val2, (RenderOptions)null);
			IReadOnlyList<TimedPhoneme> item = tuple.Item1;
			VoiceStyle item2 = tuple.Item2;
			float[] array = model.F0(item, item2);
			double positionMs = item3[0].Source.positionMs;
			double endMs = item3[^1].Source.endMs;
			int i = 0;
			for (int j = 0; j < array.Length; j++)
			{
				double num = (double)j * 0.005;
				double num2 = positionMs + num * 1000.0 - 500.0;
				if (!(num2 < positionMs))
				{
					if (num2 >= endMs)
					{
						break;
					}
					for (; i + 1 < item.Count && item[i].End <= num; i++)
					{
					}
					list.Add((float)(phrase.timeAxis.MsPosToNonExactTickPos(num2) - (double)phrase.position));
					list2.Add((array[j] + 6900f) / 100f);
					list3.Add(num >= item[i].Start && num < item[i].End && Voice.IsVoicedPhoneme(item[i].Name));
				}
			}
		}
		return new RenderPitchResult
		{
			ticks = list.ToArray(),
			tones = list2.ToArray(),
			voiced = list3.ToArray()
		};
	}
}
