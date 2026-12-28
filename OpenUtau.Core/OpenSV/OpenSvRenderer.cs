using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.OpenSv;

public class OpenSvRenderer : IRenderer
{
	private sealed class FloatProvider(float[] samples, int rate) : ISampleProvider
	{
		private int Position;

		public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 1);

		public int Read(float[] buffer, int offset, int count)
		{
			count = Math.Min(count, samples.Length - Position);
			Array.Copy(samples, Position, buffer, offset, count);
			Position += count;
			return count;
		}
	}

	private const double FrameMs = 5.0;

	private const double PaddingMs = 100.0;

	private static readonly ConditionalWeakTable<RenderPhrase, Task<float[]>> DisplayPitches = new ConditionalWeakTable<RenderPhrase, Task<float[]>>();

	private static readonly ConditionalWeakTable<RenderPhrase, Task<float[]>> BasePitches = new ConditionalWeakTable<RenderPhrase, Task<float[]>>();

	public USingerType SingerType => EngineSingerTypes.OpenSv;

	public bool SupportsRenderPitch => true;

	public static Task<float[]> DisplayPitch(RenderPhrase phrase)
	{
		return DisplayPitches.GetValue(phrase, (RenderPhrase p) => OpenSvPitch.DisplayAsync(p));
	}

	public static Task<float[]> BasePitch(RenderPhrase phrase)
	{
		return BasePitches.GetValue(phrase, (RenderPhrase p) => OpenSvPitch.DisplayAsync(p, deviation: false));
	}

	public static Task<OpenSvRapControl[]> RapControls(RenderPhrase phrase)
	{
		return OpenSvPitch.RapControls(phrase);
	}

	public void PrepareTrackExpressions(UProject project, UTrack track)
	{
		OpenSvExpressions.PrepareTrack(project, track);
	}

	protected virtual string RendererName => "OPENSV";

	public override string ToString()
	{
		return RendererName;
	}

	public bool SupportsExpression(UExpressionDescriptor descriptor)
	{
		return OpenSvExpressions.Supported(descriptor);
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings settings)
	{
		if (!(singer is OpenSvSinger singer2))
		{
			return Array.Empty<UExpressionDescriptor>();
		}
		return OpenSvExpressions.Descriptors(singer2);
	}

	public (double HeadMs, double TailMs) PhrasePadding(USinger singer, IEnumerable<UPhoneme> phonemes)
	{
		return (HeadMs: 100.0, TailMs: 100.0);
	}

	public RenderResult Layout(RenderPhrase phrase)
	{
		return new RenderResult
		{
			positionMs = phrase.positionMs,
			leadingMs = 100.0,
			estimatedLengthMs = phrase.durationMs + 200.0
		};
	}

	private static OpenSvSinger Singer(RenderPhrase phrase)
	{
		return (phrase.singer as OpenSvSinger) ?? throw new InvalidOperationException("OPENSV requires an OpenSV singer");
	}

	internal static string CacheKey(RenderPhrase phrase)
	{
		OpenSvSinger openSvSinger = Singer(phrase);
		string value = string.Join(';', openSvSinger.Models.Select((KeyValuePair<string, string> m) =>
		{
			FileInfo fileInfo = new FileInfo(openSvSinger.ResolvedModelPath(m.Key, m.Value));
			return $"{m.Value}:{(fileInfo.Exists ? fileInfo.Length : 0)}:{(fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0)}";
		}));
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"opensv-abi3-controls-r4:{phrase.hash}:{openSvSinger.ConfigurationPath}:{openSvSinger.Identity}:{value}"))).ToLowerInvariant();
	}

	public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null)
	{
		return Task.Run(() =>
		{
			//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f0: Expected Obj, but got Unknown
			//IL_0628: Unknown result type (might be due to invalid IL or missing references)
			//IL_0632: Expected Obj, but got Unknown
			//IL_0679: Unknown result type (might be due to invalid IL or missing references)
			//IL_0680: Expected Obj, but got Unknown
			OpenSvSinger openSvSinger = Singer(phrase);
			RenderResult renderResult = Layout(phrase);
			CancellationToken token = cancellation.Token;
			token.ThrowIfCancellationRequested();
			string text = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "opensv-" + CacheKey(phrase) + ".wav");
			Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
			phrase.AddCacheFile(text);
			string info = $"Track {trackNo + 1}: OPENSV {openSvSinger.Name}";
			progress.Complete(0, info);
			lock (Renderers.GetCacheLock(text))
			{
				List<object> phones;
				int frame;
				double startMs;
				Dictionary<string, object> controls;
				if (File.Exists(text))
				{
					WaveFileReader val = new WaveFileReader(text);
					try
					{
						ISampleProvider provider = WaveExtensionMethods.ToSampleProvider((IWaveProvider)(object)val);
						renderResult.samples = ReadAll(provider);
					}
					finally
					{
						((IDisposable)val)?.Dispose();
					}
				}
				else
				{
					phones = new List<object>();
					frame = 0;
					startMs = phrase.positionMs - 100.0;
					Add(openSvSinger.SingingLanguage, "sil", phrase.positionMs);
					double num = phrase.positionMs;
					RenderPhone[] phones2 = phrase.phones;
					foreach (RenderPhone renderPhone in phones2)
					{
						token.ThrowIfCancellationRequested();
						var (language, symbol) = OpenSvPhones.DecodeAlias(renderPhone.phoneme, openSvSinger.SingingLanguage);
						if (renderPhone.positionMs - num >= 5.0)
						{
							Add(language, "sil", renderPhone.positionMs);
						}
						Add(language, symbol, renderPhone.endMs);
						num = renderPhone.endMs;
					}
					Add(openSvSinger.SingingLanguage, "sil", phrase.endMs + 100.0);
					double[] pitch = OpenSvPitch.Build(phrase, startMs, 5.0, frame, token);
					controls = new Dictionary<string, object>();
					Control("tension", "ten", "t", phrase.tension, 100.0, 0.0, -1.0, 1.0);
					Control("breathiness", "bre", "B", phrase.breathiness, 100.0, 0.0, -1.0, 1.0);
					Control("gender", "gen", "g", phrase.gender, 100.0, 0.0, -1.0, 1.0);
					ControlToneShift("toneShift", "shft", "S", phrase.toneShift, -400.0, 400.0);
					ControlVoicing("voicing", "voic", "V", phrase.voicing, 100.0, 1.0, 0.0, 1.0);
					Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
					string[] vocalModes = openSvSinger.VocalModes;
					string[] array = (from c in openSvSinger.Subbanks.Select((USubbank s) => s.Color).ToHashSet()
						orderby c
						select c).ToArray();
					string[] array2 = vocalModes;
					foreach (string text2 in array2)
					{
						string key = OpenSvExpressions.ModeKey(text2);
						double[] array3 = new double[frame];
						bool flag = false;
						for (int num2 = 0; num2 < frame; num2++)
						{
							double ms = startMs + (double)num2 * 5.0;
							double num3 = 0.0;
							RenderPhone renderPhone2 = phrase.phones.FirstOrDefault((RenderPhone p) => ms >= p.positionMs && ms < p.endMs);
							if (renderPhone2 != null && !string.IsNullOrEmpty(renderPhone2.suffix))
							{
								if (string.Equals(renderPhone2.suffix, text2, StringComparison.OrdinalIgnoreCase))
								{
									num3 = 1.0;
								}
							}
							else
							{
								RenderNote renderNote = OpenSvPitch.NoteAt(phrase, ms);
								if (renderNote != null && renderNote.expressions != null && renderNote.expressions.TryGetValue("clr", out var value))
								{
									int num4 = (int)value;
									if (num4 >= 0 && num4 < array.Length && string.Equals(array[num4], text2, StringComparison.OrdinalIgnoreCase))
									{
										num3 = 1.0;
									}
								}
							}
							double num5 = OpenSvPitch.Effective(phrase, key, ms, 0.0) / 100.0;
							if ((array3[num2] = Math.Clamp(num3 + num5, 0.0, 1.5)) > 0.0001)
							{
								flag = true;
							}
						}
						if (flag)
						{
							dictionary[text2] = array3;
						}
					}
					if (dictionary.Count > 0)
					{
						controls["vocalModes"] = dictionary;
					}
					using OpenSvNative.NativeResult nativeResult = OpenSvNative.Execute(openSvSinger, "render", new { phones, pitch, controls }, token);
					FloatProvider floatProvider = new FloatProvider(nativeResult.Samples, (int)nativeResult.SampleRate);
					renderResult.samples = ((nativeResult.SampleRate == 44100.0) ? nativeResult.Samples : ReadAll((ISampleProvider)new WdlResamplingSampleProvider((ISampleProvider)(object)floatProvider, 44100)));
					token.ThrowIfCancellationRequested();
					string text3 = text + "." + Guid.NewGuid().ToString("N") + ".tmp";
					try
					{
						WaveFileWriter val2 = new WaveFileWriter(text3, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
						try
						{
							val2.WriteSamples(renderResult.samples, 0, renderResult.samples.Length);
						}
						finally
						{
							((IDisposable)val2)?.Dispose();
						}
						token.ThrowIfCancellationRequested();
						File.Move(text3, text, overwrite: true);
					}
					finally
					{
						if (File.Exists(text3))
						{
							File.Delete(text3);
						}
					}
				}
				void Add(string language2, string symbol2, double endMs)
				{
					int num6 = (int)Math.Round((endMs - startMs) / 5.0);
					int num7 = num6 - frame;
					if (num7 > 0)
					{
						phones.Add(new
						{
							language = language2,
							symbol = symbol2,
							frames = num7
						});
						frame = num6;
					}
				}
				void Control(string name, string text4, string flagKey, float[]? builtInCurve, double divisor, double fallback, double min, double max)
				{
					double[] array4 = new double[frame];
					bool flag2 = false;
					for (int j = 0; j < frame; j++)
					{
						double ms2 = startMs + (double)j * 5.0;
						double num6 = ((builtInCurve != null && builtInCurve.Length != 0) ? OpenSvPitch.Curve(phrase, builtInCurve, ms2, fallback * divisor) : OpenSvPitch.Effective(phrase, text4, ms2, fallback * divisor));
						double noteOrPhoneParam = GetNoteOrPhoneParam(phrase, ms2, text4, flagKey, 0.0);
						if (Math.Abs((array4[j] = Math.Clamp((num6 + noteOrPhoneParam) / divisor, min, max)) - fallback) > 0.0001)
						{
							flag2 = true;
						}
					}
					if (flag2)
					{
						controls[name] = array4;
					}
				}
				void ControlToneShift(string name, string text4, string flagKey, float[]? builtInCurve, double min, double max)
				{
					double[] array4 = new double[frame];
					bool flag2 = false;
					for (int j = 0; j < frame; j++)
					{
						double ms2 = startMs + (double)j * 5.0;
						double num6 = ((builtInCurve != null && builtInCurve.Length != 0) ? OpenSvPitch.Curve(phrase, builtInCurve, ms2, 0.0) : OpenSvPitch.Effective(phrase, text4, ms2, 0.0));
						double noteOrPhoneParam = GetNoteOrPhoneParam(phrase, ms2, text4, flagKey, 0.0);
						double num7 = ((Math.Abs(noteOrPhoneParam) <= 36.0) ? (noteOrPhoneParam * 100.0) : noteOrPhoneParam);
						if (Math.Abs(array4[j] = Math.Clamp(num6 + num7, min, max)) > 0.0001)
						{
							flag2 = true;
						}
					}
					if (flag2)
					{
						controls[name] = array4;
					}
				}
				void ControlVoicing(string name, string text4, string flagKey, float[]? builtInCurve, double divisor, double fallback, double min, double max)
				{
					double[] array4 = new double[frame];
					bool flag2 = false;
					for (int j = 0; j < frame; j++)
					{
						double ms2 = startMs + (double)j * 5.0;
						double num6 = ((builtInCurve != null && builtInCurve.Length != 0) ? OpenSvPitch.Curve(phrase, builtInCurve, ms2, fallback * divisor) : OpenSvPitch.Effective(phrase, text4, ms2, fallback * divisor));
						double noteOrPhoneParam = GetNoteOrPhoneParam(phrase, ms2, text4, flagKey, fallback * divisor);
						if (Math.Abs((array4[j] = Math.Clamp(num6 / divisor * (noteOrPhoneParam / divisor), min, max)) - fallback) > 0.0001)
						{
							flag2 = true;
						}
					}
					if (flag2)
					{
						controls[name] = array4;
					}
				}
			}
			token.ThrowIfCancellationRequested();
			Renderers.ApplyDynamics(phrase, renderResult);
			progress.Complete(phrase.phones.Length, info);
			return renderResult;
		}, cancellation.Token);
	}

	public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase)
	{
		return OpenSvPitch.Estimate(phrase);
	}

	public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase, HashSet<int> selectedNotePositions)
	{
		return OpenSvPitch.Estimate(phrase, selectedNotePositions);
	}

	public float[] GetPitchImportBase(RenderPhrase phrase)
	{
		return OpenSvPitch.ImportBase(phrase);
	}

	private static double GetNoteOrPhoneParam(RenderPhrase phrase, double ms, string expKey, string flagKey, double fallback)
	{
		if (phrase.notes.Length == 0)
		{
			return fallback;
		}
		RenderNote renderNote = OpenSvPitch.NoteAt(phrase, ms);
		if (renderNote == null)
		{
			return fallback;
		}
		double result = GetVal(renderNote);
		for (int i = 1; i < phrase.notes.Length; i++)
		{
			RenderNote renderNote2 = phrase.notes[i];
			RenderNote renderNote3 = phrase.notes[i - 1];
			if (!(renderNote2.positionMs - renderNote3.endMs > 1.0) && !(Math.Abs(ms - renderNote2.positionMs) >= 15.0))
			{
				double num = Math.Clamp((ms - renderNote2.positionMs + 15.0) / 30.0, 0.0, 1.0);
				num = num * num * (3.0 - 2.0 * num);
				return GetVal(renderNote3) * (1.0 - num) + GetVal(renderNote2) * num;
			}
		}
		return result;
		double GetVal(RenderNote n)
		{
			if (phrase.phones != null && phrase.phones.Length != 0)
			{
				RenderPhone renderPhone = phrase.phones.FirstOrDefault((RenderPhone p) => ms >= p.positionMs && ms < p.endMs);
				if (renderPhone == null)
				{
					renderPhone = phrase.phones.FirstOrDefault((RenderPhone p) => p.positionMs >= n.positionMs && p.endMs <= n.endMs);
				}
				if (renderPhone != null && renderPhone.flags != null)
				{
					Tuple<string, int?, string>[] flags = renderPhone.flags;
					foreach (Tuple<string, int?, string> tuple in flags)
					{
						if (string.Equals(tuple.Item1, flagKey, StringComparison.OrdinalIgnoreCase) && tuple.Item2.HasValue)
						{
							return tuple.Item2.Value;
						}
						if (string.Equals(tuple.Item3, expKey, StringComparison.OrdinalIgnoreCase) && tuple.Item2.HasValue)
						{
							return tuple.Item2.Value;
						}
					}
				}
			}
			if (n.expressions != null)
			{
				if (n.expressions.TryGetValue(expKey, out var value))
				{
					return value;
				}
				if (!string.IsNullOrEmpty(flagKey) && n.expressions.TryGetValue(flagKey, out var value2))
				{
					return value2;
				}
			}
			return fallback;
		}
	}

	private static float[] ReadAll(ISampleProvider provider)
	{
		List<float> list = new List<float>();
		float[] array = new float[4096];
		int length;
		while ((length = provider.Read(array, 0, array.Length)) > 0)
		{
			list.AddRange(array.AsSpan(0, length).ToArray());
		}
		return list.ToArray();
	}
}
