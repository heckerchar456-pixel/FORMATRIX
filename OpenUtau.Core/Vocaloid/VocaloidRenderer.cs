using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public class VocaloidRenderer : IRenderer
{
	public const double LeadMs = 500.0;

	public const double TailMs = 1500.0;

	public const double TicksPerMs = 0.96;

	private const string DYN = "dyn";

	private const string PITD = "pitd";

	private const string CLR = "clr";

	private const string BREC = "brec";

	private const string GENC = "genc";

	private const string XSY = "xsy";

	private const string GWL = "gwl";

	private const string GRWC = "grwc";

	private const string BRIC = "bric";

	private const string CLEC = "clec";

	private const string OPE = "ope";

	private static readonly HashSet<string> supportedExpressions = new HashSet<string>
	{
		"dyn", "pitd", "clr", "brec", "bre", "genc", "gen", "xsy", "gwl", "grwc",
		"bric", "clec", "ope", "vol", "vel"
	};

	public USingerType SingerType => USingerType.Vocaloid;

	public bool SupportsRenderPitch => true;

	public bool SupportsPhonemeEnvelope => false;

	public bool SupportsExpression(UExpressionDescriptor descriptor)
	{
		return supportedExpressions.Contains(descriptor.abbr);
	}

	public RenderResult Layout(RenderPhrase phrase)
	{
		return new RenderResult
		{
			leadingMs = 500.0,
			positionMs = phrase.positionMs,
			estimatedLengthMs = 500.0 + phrase.durationMs + 1500.0
		};
	}

	public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender, RenderPhraseEvents? renderEvents = null)
	{
		return Task.Run(async () =>
		{
			cancellation.Token.ThrowIfCancellationRequested();
			string infoText = $"Track {trackNo + 1} [Vocaloid]: {string.Join(" ", phrase.phones.Select((RenderPhone p) => p.phoneme))}";
			progress.Complete(0, infoText);
			VocaloidSinger singer = phrase.singer as VocaloidSinger;
			string text = "";
			RenderNote[] notes = phrase.notes;
			for (int num = 0; num < notes.Length; num++)
			{
				if (notes[num].expressions.TryGetValue("clr", out var value))
				{
					int num2 = (int)value;
					if (singer?.Subbanks != null && num2 >= 0 && num2 < singer.Subbanks.Count)
					{
						text = singer.Subbanks[num2].Color;
						if (!string.IsNullOrEmpty(text))
						{
							break;
						}
					}
				}
			}
			string text2 = VocaloidBridgeClient.ResolveBankId((!string.IsNullOrEmpty(singer?.Info?.ComponentId)) ? singer.Info.ComponentId : (singer?.Id ?? "Unknown"), singer?.Location ?? string.Empty, text);
			VocaloidEngineChoice vocaloidEngineChoice = VocaloidEngineChoice.Auto;
			if (trackNo >= 0 && SingletonBase<DocManager>.Inst.Project.tracks != null && trackNo < SingletonBase<DocManager>.Inst.Project.tracks.Count)
			{
				vocaloidEngineChoice = SingletonBase<DocManager>.Inst.Project.tracks[trackNo].VocaloidEngine;
			}
			if (vocaloidEngineChoice == VocaloidEngineChoice.Auto)
			{
				vocaloidEngineChoice = StudioEngineSettings.Current.VocaloidClassicEngine;
			}
			ulong hash = phrase.hash;
			string cacheWav = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, $"voc-timing2-{text2}-{vocaloidEngineChoice}-{hash:x16}.wav");
			phrase.AddCacheFile(cacheWav);
			if (!File.Exists(cacheWav))
			{
				bool flag = await VocaloidBridgeClient.RenderPhraseAsync(BuildRenderJobDirect(phrase, singer, cacheWav, text2, vocaloidEngineChoice, text), cacheWav, cancellation.Token);
				cancellation.Token.ThrowIfCancellationRequested();
				if (!flag)
				{
					throw new InvalidDataException("VOCALOID failed to render " + singer?.Name + ": the host did not produce audio.");
				}
			}
			float[] samples = Array.Empty<float>();
			if (File.Exists(cacheWav))
			{
				samples = ReadSamples(cacheWav);
			}
			RenderResult renderResult = Layout(phrase);
			renderResult.samples = samples;
			Renderers.ApplyDynamics(phrase, renderResult);
			progress.Complete(100, infoText);
			return renderResult;
		});
	}

	private static float[] ReadSamples(string path)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
		try
		{
			AudioFileReader val = new AudioFileReader(path);
			try
			{
				int num = (int)(((Stream)(object)val).Length / 4);
				float[] array = new float[num];
				int num2 = val.Read(array, 0, num);
				if (num2 < num)
				{
					Array.Resize(ref array, num2);
				}
				return array;
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Failed loading rendered Vocaloid wav: " + path);
			return Array.Empty<float>();
		}
	}

	private VocaloidRenderJob BuildRenderJob(RenderPhrase phrase, VocaloidSinger? singer, string outputWav)
	{
		return BuildRenderJobDirect(phrase, singer, outputWav, "", VocaloidEngineChoice.Auto, "");
	}

	private VocaloidRenderJob BuildRenderJobDirect(RenderPhrase phrase, VocaloidSinger? singer, string outputWav, string bankId, VocaloidEngineChoice engineChoice, string primaryColor)
	{
		int num = ((singer != null && singer.Info?.Language?.Contains("English", StringComparison.OrdinalIgnoreCase) == true) ? 1 : 0);
		RenderPhone[] phones;
		if (num == 0)
		{
			phones = phrase.phones;
			foreach (RenderPhone renderPhone in phones)
			{
				if (VocaloidEnglishG2p.V6V7Vowels.Contains(renderPhone.phoneme) || VocaloidEnglishG2p.V2V5Vowels.Contains(renderPhone.phoneme) || renderPhone.phoneme == "Q" || renderPhone.phoneme == "A:")
				{
					num = 1;
					break;
				}
			}
		}
		string text = singer?.Location ?? string.Empty;
		if (!string.IsNullOrEmpty(primaryColor) && singer != null && singer.Info.SubbankDdbPaths.TryGetValue(primaryColor, out string value))
		{
			text = Path.GetDirectoryName(value) ?? text;
		}
		VocaloidRenderJob vocaloidRenderJob = new VocaloidRenderJob
		{
			SingerId = bankId,
			VoicebankPath = text,
			Version = (int)(singer?.Info.Version ?? VocaloidVersion.Vocaloid4),
			LanguageId = num,
			OutputWavPath = outputWav,
			Tempo = 120.0,
			EngineChoice = engineChoice
		};
		int[] positions = phrase.notes.Select((RenderNote n) => n.position).ToArray();
		int[] ends = phrase.notes.Select((RenderNote n) => n.end).ToArray();
		Dictionary<RenderNote, List<RenderPhone>> dictionary = phrase.notes.ToDictionary((RenderNote n) => n, (RenderNote _) => new List<RenderPhone>());
		phones = phrase.phones;
		foreach (RenderPhone renderPhone2 in phones)
		{
			int num2 = ResolvePhoneNote(positions, ends, renderPhone2.leaderPosition, renderPhone2.index);
			if (num2 >= 0 && num2 < phrase.notes.Length)
			{
				dictionary[phrase.notes[num2]].Add(renderPhone2);
			}
		}
		RenderNote[] notes = phrase.notes;
		foreach (RenderNote renderNote in notes)
		{
			double num3 = renderNote.positionMs - phrase.positionMs + 500.0;
			double num4 = renderNote.endMs - phrase.positionMs + 500.0;
			long num5 = (long)Math.Round(num3 * 0.96, MidpointRounding.AwayFromZero);
			long num6 = (long)Math.Round(num4 * 0.96, MidpointRounding.AwayFromZero);
			long num7 = Math.Max(1L, num6 - num5);
			List<RenderPhone> source = dictionary[renderNote];
			string text2 = renderNote.lyric ?? string.Empty;
			string text3 = string.Join(" ", from p in source
				select p.phoneme into s
				where !string.IsNullOrWhiteSpace(s)
				select s);
			if (text2.StartsWith("+") || text2 == "-")
			{
				text2 = "-";
				text3 = "-";
			}
			else if (string.IsNullOrWhiteSpace(text3))
			{
				text3 = ConvertLyricToPhoneme(text2);
			}
			if (string.IsNullOrWhiteSpace(text2))
			{
				text2 = "あ";
			}
			if (string.IsNullOrWhiteSpace(text3))
			{
				text3 = "a";
			}
			int velocity = 64;
			if (renderNote.expressions != null && renderNote.expressions.TryGetValue("vel", out var value2))
			{
				velocity = (int)Math.Clamp(Math.Round((double)value2 * 0.64), 1.0, 127.0);
			}
			vocaloidRenderJob.Notes.Add(new VocaloidNoteData
			{
				PositionTick = (int)num5,
				DurationTick = (int)num7,
				Tone = renderNote.tone,
				Lyric = text2,
				Phoneme = text3,
				Velocity = velocity
			});
		}
		ExtractParameter(phrase, phrase.dynamics, "dyn", "vol", 100f, 64, (float noteVol, float dynCurve) =>
		{
			float num12 = ((phrase.dynamics != null) ? dynCurve : 1f);
			return Math.Clamp((int)Math.Round((double)(noteVol / 100f * num12) * 64.0), 0, 127);
		}, vocaloidRenderJob.DynamicsCurve);
		ExtractParameter(phrase, phrase.gender, "genc", "gen", 0f, 0, (float noteGen, float curveGen) => Math.Clamp((int)Math.Round((double)Math.Clamp(noteGen + curveGen, -100f, 100f) * 64.0 / 100.0), -64, 63), vocaloidRenderJob.GenderCurve);
		ExtractParameter(phrase, phrase.breathiness, "brec", "bre", 0f, 0, (float noteBre, float curveBre) => Math.Clamp((int)Math.Round((double)Math.Clamp(noteBre + curveBre, 0f, 100f) * 1.27), 0, 127), vocaloidRenderJob.BreathinessCurve);
		ExtractParameter(phrase, null, "grwc", "gwl", 0f, 0, (float noteGrw, float curveGrw) => Math.Clamp((int)Math.Round((double)Math.Clamp(noteGrw + curveGrw, 0f, 100f) * 1.27), 0, 127), vocaloidRenderJob.GrowlCurve);
		ExtractParameter(phrase, null, "bric", "", 0f, 64, (float _, float curveBri) => Math.Clamp(64 + (int)Math.Round((double)curveBri * 63.0 / 100.0), 0, 127), vocaloidRenderJob.BrightnessCurve);
		ExtractParameter(phrase, null, "clec", "", 0f, 0, (float _, float curveCle) => Math.Clamp((int)Math.Round((double)Math.Max(0f, curveCle) * 1.27), 0, 127), vocaloidRenderJob.ClearnessCurve);
		ExtractParameter(phrase, phrase.xsy, "xsy", "", 0f, 0, (float _, float curveXsy) => Math.Clamp((int)Math.Round((double)curveXsy * 1.27), 0, 127), vocaloidRenderJob.CrossSynthCurve);
		if (phrase.pitches != null && phrase.pitches.Length != 0)
		{
			vocaloidRenderJob.Pitches = phrase.pitches;
			vocaloidRenderJob.PitchTicks = new long[phrase.pitches.Length];
			double num8 = (phrase.endMs - (phrase.positionMs - phrase.leadingMs)) / (double)Math.Max(1, phrase.pitches.Length);
			long num9 = -1L;
			for (int num10 = 0; num10 < phrase.pitches.Length; num10++)
			{
				long num11 = (long)Math.Round((500.0 - phrase.leadingMs + (double)num10 * num8) * 0.96, MidpointRounding.AwayFromZero);
				if (num11 <= num9)
				{
					num11 = num9 + 1;
				}
				if (num11 < 0)
				{
					num11 = 0L;
				}
				vocaloidRenderJob.PitchTicks[num10] = num11;
				num9 = num11;
			}
		}
		return vocaloidRenderJob;
	}

	private static int ResolvePhoneNote(int[] positions, int[] ends, int leaderPosition, int index)
	{
		int num = Array.IndexOf(positions, leaderPosition);
		if (num < 0)
		{
			return 0;
		}
		for (int i = 0; i < index / 1000; i++)
		{
			int num2 = Array.IndexOf(positions, ends[num]);
			if (num2 < 0)
			{
				break;
			}
			num = num2;
		}
		return num;
	}

	private static string ConvertLyricToPhoneme(string lyric)
	{
		if (string.IsNullOrWhiteSpace(lyric))
		{
			return "a";
		}
		string text = lyric.Trim();
		if (VocaloidJapaneseDictionary.TryGetPhoneme(text, out string phoneme))
		{
			return phoneme;
		}
		return text;
	}

	public RenderPitchResult? LoadRenderedPitch(RenderPhrase phrase)
	{
		return null;
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings renderSettings)
	{
		string[] options = (singer as VocaloidSinger)?.Info?.Colors?.ToArray() ?? Array.Empty<string>();
		return new UExpressionDescriptor[14]
		{
			new UExpressionDescriptor("dynamics (curve)", "dyn", -240f, 120f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("pitch deviation (curve)", "pitd", -1200f, 1200f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("voice color", "clr", isFlag: false, options),
			new UExpressionDescriptor("breath", "bre", 0f, 100f, 0f, "B"),
			new UExpressionDescriptor("breathiness (curve)", "brec", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("gender", "gen", -100f, 100f, 0f, "g"),
			new UExpressionDescriptor("gender (curve)", "genc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("cross synthesis (curve)", "xsy", 0f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("growl", "gwl", 0f, 100f, 0f, "GWL"),
			new UExpressionDescriptor("growl (curve)", "grwc", 0f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("brightness (curve)", "bric", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("clearness (curve)", "clec", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("velocity", "vel", 0f, 200f, 100f),
			new UExpressionDescriptor("volume", "vol", 0f, 200f, 100f)
		};
	}

	public override string ToString()
	{
		return "VOCALOID";
	}

	private void ExtractParameter(RenderPhrase phrase, float[]? primaryCurve, string? customCurveAbbr, string noteExpAbbr, float noteDefaultVal, int vsmDefaultVal, Func<float, float, int> valueMapper, List<VocaloidCurvePoint> targetList)
	{
		float[] array = null;
		if (!string.IsNullOrEmpty(customCurveAbbr))
		{
			Tuple<string, float[]>[] curves = phrase.curves;
			Tuple<string, float[]> tuple = ((curves != null) ? curves.FirstOrDefault((Tuple<string, float[]> x) => x.Item1 == customCurveAbbr) : null);
			if (tuple != null && tuple.Item2 != null && tuple.Item2.Length != 0)
			{
				array = tuple.Item2;
			}
		}
		float[] array2 = primaryCurve ?? array;
		double num = Math.Max(1.0, phrase.endMs - phrase.positionMs);
		if (array2 != null && array2.Length != 0)
		{
			double num2 = num / (double)Math.Max(1, array2.Length);
			int num3 = int.MinValue;
			for (int num4 = 0; num4 < array2.Length; num4++)
			{
				double curMs = phrase.positionMs + (double)num4 * num2;
				double timeMs = 500.0 + (double)num4 * num2;
				float arg = noteDefaultVal;
				RenderNote renderNote = phrase.notes.FirstOrDefault((RenderNote n) => n.positionMs <= curMs && curMs < n.endMs);
				if (renderNote?.expressions != null && !string.IsNullOrEmpty(noteExpAbbr) && renderNote.expressions.TryGetValue(noteExpAbbr, out var value))
				{
					arg = value;
				}
				int num5 = valueMapper(arg, array2[num4]);
				if (num5 != num3 || num4 == 0 || num4 == array2.Length - 1)
				{
					targetList.Add(new VocaloidCurvePoint
					{
						TimeMs = timeMs,
						Value = num5
					});
					num3 = num5;
				}
			}
			return;
		}
		bool flag = false;
		RenderNote[] notes;
		if (!string.IsNullOrEmpty(noteExpAbbr))
		{
			notes = phrase.notes;
			foreach (RenderNote renderNote2 in notes)
			{
				if (renderNote2.expressions != null && renderNote2.expressions.TryGetValue(noteExpAbbr, out var value2) && Math.Abs(value2 - noteDefaultVal) > 0.001f)
				{
					flag = true;
					break;
				}
			}
		}
		if (!flag)
		{
			return;
		}
		notes = phrase.notes;
		foreach (RenderNote renderNote3 in notes)
		{
			float arg2 = noteDefaultVal;
			if (renderNote3.expressions != null && !string.IsNullOrEmpty(noteExpAbbr) && renderNote3.expressions.TryGetValue(noteExpAbbr, out var value3))
			{
				arg2 = value3;
			}
			int num7 = valueMapper(arg2, 0f);
			double timeMs2 = renderNote3.positionMs - phrase.positionMs + 500.0;
			double timeMs3 = renderNote3.endMs - phrase.positionMs + 500.0;
			targetList.Add(new VocaloidCurvePoint
			{
				TimeMs = timeMs2,
				Value = num7
			});
			targetList.Add(new VocaloidCurvePoint
			{
				TimeMs = timeMs3,
				Value = vsmDefaultVal
			});
		}
	}
}
