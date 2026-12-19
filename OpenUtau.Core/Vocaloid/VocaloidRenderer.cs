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
		"dyn", "pitd", "clr", "clry", "brec", "bre", "genc", "gen", "xsy", "gwl",
		"grwc", "bric", "clec", "ope", "vol", "vel"
	};

	public USingerType SingerType => EngineSingerTypes.Vocaloid;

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
			string text = phrase.phones.FirstOrDefault()?.suffix ?? "";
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
			string cacheWav = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, $"voc-host9-{text2}-{vocaloidEngineChoice}-{hash:x16}.wav");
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

	internal VocaloidRenderJob BuildRenderJob(RenderPhrase phrase, VocaloidSinger? singer, string outputWav)
	{
		return BuildRenderJobDirect(phrase, singer, outputWav, "", VocaloidEngineChoice.Auto, "");
	}

	private VocaloidRenderJob BuildRenderJobDirect(RenderPhrase phrase, VocaloidSinger? singer, string outputWav, string bankId, VocaloidEngineChoice engineChoice, string primaryColor)
	{
		int num = phrase.phones.Select((RenderPhone p) => p.languageId).FirstOrDefault((int? id) => id.HasValue) ?? VocaloidSinger.GetLanguageId(singer?.Info.Language);
		string text = singer?.Location ?? string.Empty;
		if (!string.IsNullOrEmpty(primaryColor) && singer != null && singer.Info.SubbankDdbPaths.TryGetValue(primaryColor, out string value))
		{
			text = Path.GetDirectoryName(value) ?? text;
		}
		string text2 = singer?.Info.DdbPath;
		if (text2 != null && text2.Length > 0 && (string.IsNullOrEmpty(primaryColor) || primaryColor.Equals("Default", StringComparison.OrdinalIgnoreCase)))
		{
			text = Path.GetDirectoryName(text2) ?? text;
			primaryColor = Path.GetFileNameWithoutExtension(text2);
		}
		VocaloidRenderJob vocaloidRenderJob = new VocaloidRenderJob
		{
			SingerId = bankId,
			VoiceColor = primaryColor,
			VoicebankPath = text,
			Version = (int)(singer?.Info.Version ?? VocaloidVersion.Vocaloid4),
			LanguageId = num,
			OutputWavPath = outputWav,
			Tempo = 120.0,
			EngineChoice = engineChoice
		};
		int[] array = phrase.notes.Select((RenderNote n) => n.position).ToArray();
		int[] ends = phrase.notes.Select((RenderNote n) => n.end).ToArray();
		Dictionary<RenderNote, List<RenderPhone>> dictionary = phrase.notes.ToDictionary((RenderNote n) => n, (RenderNote _) => new List<RenderPhone>());
		RenderPhone[] phones = phrase.phones;
		foreach (RenderPhone renderPhone in phones)
		{
			int? scorePosition = renderPhone.scorePosition;
			int num3;
			if (scorePosition.HasValue)
			{
				int valueOrDefault = scorePosition.GetValueOrDefault();
				num3 = Array.IndexOf(array, valueOrDefault);
			}
			else
			{
				num3 = -1;
			}
			int num4 = num3;
			if (num4 < 0)
			{
				num4 = ResolvePhoneNote(array, ends, renderPhone.leaderPosition, renderPhone.index);
			}
			if (num4 >= 0 && num4 < phrase.notes.Length)
			{
				dictionary[phrase.notes[num4]].Add(renderPhone);
			}
		}
		RenderNote[] notes = phrase.notes;
		foreach (RenderNote renderNote in notes)
		{
			double num5 = renderNote.positionMs - phrase.positionMs + 500.0;
			double num6 = renderNote.endMs - phrase.positionMs + 500.0;
			long num7 = (long)Math.Round(num5 * 0.96, MidpointRounding.AwayFromZero);
			long num8 = (long)Math.Round(num6 * 0.96, MidpointRounding.AwayFromZero);
			long num9 = Math.Max(1L, num8 - num7);
			List<RenderPhone> source = dictionary[renderNote];
			string text3 = renderNote.lyric ?? string.Empty;
			string text4 = string.Join(" ", from p in source
				select p.phoneme into s
				where !string.IsNullOrWhiteSpace(s)
				select s);
			if (text3.StartsWith("+") || text3 == "-")
			{
				text3 = "-";
				if (string.IsNullOrWhiteSpace(text4))
				{
					text4 = "-";
				}
			}
			else if (string.IsNullOrWhiteSpace(text4))
			{
				text4 = ((num == 1) ? (VocaloidEnglishG2p.QueryAsV2V5Sampa(text3) ?? "") : ConvertLyricToPhoneme(text3));
				if (num == 1 && text4.Length == 0)
				{
					continue;
				}
			}
			if (num == 1)
			{
				text4 = VocaloidEnglishG2p.CleanStudioHint(text4, v7: false);
			}
			if (string.IsNullOrWhiteSpace(text3))
			{
				text3 = "あ";
			}
			if (string.IsNullOrWhiteSpace(text4))
			{
				text4 = "a";
			}
			int velocity = 64;
			if (renderNote.expressions != null && renderNote.expressions.TryGetValue("vel", out var value2))
			{
				velocity = (int)Math.Clamp(Math.Round((double)value2 * 0.64), 1.0, 127.0);
			}
			VocaloidNoteData vocaloidNoteData = new VocaloidNoteData
			{
				PositionTick = (int)num7,
				DurationTick = (int)num9,
				Tone = renderNote.tone,
				Lyric = text3,
				Phoneme = text4,
				Velocity = velocity
			};
			if (num == 1 && vocaloidRenderJob.Notes.Count != 0)
			{
				List<VocaloidNoteData> notes2 = vocaloidRenderJob.Notes;
				if (TryMergeEnglishHold(notes2[notes2.Count - 1], vocaloidNoteData))
				{
					continue;
				}
			}
			vocaloidRenderJob.Notes.Add(vocaloidNoteData);
		}
		ExtractParameter(phrase, phrase.dynamics, "dyn", "vol", 100f, 64, (float noteVol, float dynCurve) =>
		{
			float num14 = ((phrase.dynamics != null) ? dynCurve : 1f);
			return Math.Clamp((int)Math.Round((double)(noteVol / 100f * num14) * 64.0), 0, 127);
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
			int num10 = phrase.position - phrase.leading;
			long num11 = -1L;
			for (int num12 = 0; num12 < phrase.pitches.Length; num12++)
			{
				long num13 = (long)Math.Round((500.0 + phrase.timeAxis.TickPosToMsPos(num10 + num12 * 5) - phrase.positionMs) * 0.96, MidpointRounding.AwayFromZero);
				if (num13 <= num11)
				{
					num13 = num11 + 1;
				}
				if (num13 < 0)
				{
					num13 = 0L;
				}
				vocaloidRenderJob.PitchTicks[num12] = num13;
				num11 = num13;
			}
		}
		return vocaloidRenderJob;
	}

	internal static bool TryMergeEnglishHold(VocaloidNoteData previous, VocaloidNoteData hold)
	{
		if (hold.Lyric != "-" || previous.Tone != hold.Tone || previous.Velocity != hold.Velocity || previous.PositionTick + previous.DurationTick != hold.PositionTick)
		{
			return false;
		}
		string[] array = hold.Phoneme.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0 || array[0] != "-" || array.Skip(1).Any((string phone) =>
		{
			bool flag2 = !VocaloidEnglishG2p.AllKnownPhonemes.Contains(phone) || VocaloidEnglishG2p.V2V5Vowels.Contains(phone);
			if (!flag2)
			{
				bool flag3;
				switch (phone)
				{
				case "-":
				case "sil":
				case "Sil":
				case "br":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			return flag2;
		}))
		{
			return false;
		}
		bool flag;
		switch (previous.Phoneme)
		{
		case "br":
		case "sil":
		case "Sil":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return false;
		}
		previous.DurationTick += hold.DurationTick;
		if (array.Length > 1)
		{
			previous.Phoneme = previous.Phoneme + " " + string.Join(" ", array.Skip(1));
		}
		return true;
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
