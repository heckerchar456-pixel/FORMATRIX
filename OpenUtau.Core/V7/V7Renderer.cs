using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.Vocaloid;
using Serilog;

namespace OpenUtau.Core.V7;

public sealed class V7Renderer : IRenderer
{
	public const double HeadMs = 500.0;

	public const double TailMs = 1500.0;

	public const double TicksPerMs = 0.96;

	private static readonly SemaphoreSlim renderLock = new SemaphoreSlim(1);

	public USingerType SingerType => EngineSingerTypes.V7;

	public bool SupportsRenderPitch => true;

	public bool SupportsRealCurve => false;

	public string ExpressionGraphSlot => "VOCALOID7";

	public RenderPitchResult? LoadRenderedPitch(RenderPhrase phrase)
	{
		if (phrase.phones.All((RenderPhone p) => p.phoneme == "br"))
		{
			return null;
		}
		if (!(phrase.singer is V7Singer v7Singer))
		{
			return null;
		}
		v7Singer.EnsureLoaded();
		string scoreJson = JsonSerializer.Serialize(BuildScore(phrase, v7Singer, out string voiceType, autoPitch: true));
		string item = CachePaths(v7Singer.Location, voiceType, scoreJson).Pitch;
		if (!File.Exists(item))
		{
			Render(phrase, new Progress(1), 0, new CancellationTokenSource(), isPreRender: true, null, autoPitch: true).GetAwaiter().GetResult();
		}
		if (!File.Exists(item))
		{
			return null;
		}
		V7Pitch v7Pitch = null;
		try
		{
			v7Pitch = JsonSerializer.Deserialize<V7Pitch>(File.ReadAllText(item));
		}
		catch (Exception ex)
		{
			Log.Warning<string>(ex, "Failed to deserialize V7 pitch cache at {Path}", item);
			return null;
		}
		if (v7Pitch == null || v7Pitch.pitches == null || v7Pitch.pitches.Length == 0)
		{
			return null;
		}
		float[] array = new float[v7Pitch.pitches.Length];
		float[] array2 = new float[v7Pitch.pitches.Length];
		for (int num = 0; num < v7Pitch.pitches.Length; num++)
		{
			array[num] = PitchTick(phrase, v7Pitch.frameMs, num);
			array2[num] = v7Pitch.pitches[num];
		}
		return new RenderPitchResult
		{
			ticks = array,
			tones = array2
		};
	}

	public static float PitchTick(RenderPhrase phrase, double frameMs, int index)
	{
		double num = (double)index * frameMs - 500.0 - OriginShiftMs(phrase);
		return phrase.timeAxis.TicksBetweenMsPos(phrase.positionMs, phrase.positionMs + num);
	}

	public static bool HasPitchEdits(RenderPhrase phrase)
	{
		return phrase.hasPitchEdits;
	}

	public bool SupportsExpression(UExpressionDescriptor descriptor)
	{
		switch (descriptor.abbr)
		{
		case "exp":
		case "exh":
		case "air":
		case "atk":
		case "chr":
		case "clr":
		case "dyn":
		case "gen":
		case "bre":
		case "ten":
		case "xsy":
		case "vib":
		case "expc":
		case "exhc":
		case "airc":
		case "vibr":
		case "chrc":
		case "atkc":
		case "take":
		case "dync":
		case "genc":
		case "tenc":
		case "brec":
		case "clry":
		case "tune":
		case "pfine":
		case "tunec":
		case "pdrift":
		case "ptrans":
			return true;
		default:
			return false;
		}
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings settings)
	{
		return new UExpressionDescriptor[26]
		{
			new UExpressionDescriptor("expression", "exp", 0f, 100f, 50f, "t"),
			new UExpressionDescriptor("expression (curve)", "expc", 0f, 100f, 50f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("air", "air", -100f, 100f, 0f, "B"),
			new UExpressionDescriptor("air (curve)", "airc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("character", "chr", -64f, 63f, 0f, "g"),
			new UExpressionDescriptor("character (curve)", "chrc", -64f, 63f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("attack", "atk", -100f, 100f, 0f),
			new UExpressionDescriptor("attack (curve)", "atkc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("exhalation", "exh", 0f, 10f, 5f),
			new UExpressionDescriptor("exhalation (curve)", "exhc", 0f, 10f, 5f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("take", "take", 1f, 5f, 1f),
			new UExpressionDescriptor("autotune", "tune", 0f, 100f, 0f),
			new UExpressionDescriptor("autotune (curve)", "tunec", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("dynamics", "dyn", 0f, 127f, 64f, "D"),
			new UExpressionDescriptor("dynamics (curve)", "dync", 0f, 127f, 64f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("gender", "gen", -100f, 100f, 0f, "g"),
			new UExpressionDescriptor("gender (curve)", "genc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("breathiness", "bre", -100f, 100f, 0f, "B"),
			new UExpressionDescriptor("breathiness (curve)", "brec", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("tension", "ten", -100f, 100f, 0f, "t"),
			new UExpressionDescriptor("tension (curve)", "tenc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("vibrato depth", "vib", 0f, 127f, 64f),
			new UExpressionDescriptor("vibrato rate", "vibr", 0f, 127f, 64f),
			new UExpressionDescriptor("pitch fine", "pfine", -100f, 100f, 0f),
			new UExpressionDescriptor("pitch drift", "pdrift", -100f, 100f, 0f),
			new UExpressionDescriptor("pitch transition", "ptrans", -100f, 100f, 0f)
		};
	}

	public override string ToString()
	{
		return "VOCALOID7";
	}

	public RenderResult Layout(RenderPhrase phrase)
	{
		double num = OriginShiftMs(phrase);
		return new RenderResult
		{
			leadingMs = 500.0 + num,
			positionMs = phrase.positionMs,
			estimatedLengthMs = 500.0 + num + phrase.durationMs + 1500.0
		};
	}

	private static double OriginShiftMs(RenderPhrase phrase)
	{
		if (phrase.notes.Length == 0)
		{
			return 500.0;
		}
		return phrase.positionMs - phrase.notes.Min((RenderNote note) => note.positionMs) + 500.0;
	}

	public static long MillisecondsToTick(double ms)
	{
		if (!double.IsFinite(ms) || ms < 0.0)
		{
			return 0L;
		}
		return checked((long)Math.Round(ms * 0.96, MidpointRounding.AwayFromZero));
	}

	public static string NormalizeV7Phonemes(string phonemes)
	{
		return string.Join(" ", phonemes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany((string token) => VocaloidEnglishG2p.NormalizeStudioPhone(token, v7: true)));
	}

	public static V7Score BuildScore(RenderPhrase phrase, V7Singer singer, out string? voiceType, bool autoPitch = false)
	{
		voiceType = phrase.phones.FirstOrDefault()?.suffix;
		if (string.IsNullOrEmpty(voiceType))
		{
			voiceType = null;
		}
		double num = OriginShiftMs(phrase);
		int valueOrDefault = phrase.phones.Select((RenderPhone p) => p.languageId).FirstOrDefault((int? id) => id.HasValue).GetValueOrDefault();
		int num2 = valueOrDefault;
		List<V7ScoreNote> list = new List<V7ScoreNote>();
		int[] array = phrase.notes.Select((RenderNote renderNote) => renderNote.position).ToArray();
		int[] ends = phrase.notes.Select((RenderNote renderNote) => renderNote.end).ToArray();
		Dictionary<RenderNote, List<RenderPhone>> dictionary = phrase.notes.ToDictionary((RenderNote result) => result, (RenderNote _) => new List<RenderPhone>());
		List<V7Breath> list2 = new List<V7Breath>();
		int take = 0;
		RenderPhone[] phones = phrase.phones;
		foreach (RenderPhone renderPhone in phones)
		{
			if (renderPhone.phoneme == "br")
			{
				long startTick = MillisecondsToTick(renderPhone.positionMs - phrase.positionMs + num);
				long num4 = MillisecondsToTick(renderPhone.durationMs);
				if (num4 > 0)
				{
					list2.Add(new V7Breath
					{
						startTick = startTick,
						durationTick = num4
					});
				}
				continue;
			}
			int? scorePosition = renderPhone.scorePosition;
			int num5;
			if (scorePosition.HasValue)
			{
				int valueOrDefault2 = scorePosition.GetValueOrDefault();
				num5 = Array.IndexOf(array, valueOrDefault2);
			}
			else
			{
				num5 = -1;
			}
			int num6 = num5;
			if (num6 < 0)
			{
				num6 = ResolvePhoneNote(array, ends, renderPhone.leaderPosition, renderPhone.index);
			}
			if (num6 >= 0 && num6 < phrase.notes.Length)
			{
				dictionary[phrase.notes[num6]].Add(renderPhone);
			}
		}
		float[] curve = GetCurve(phrase, "tune");
		RenderNote[] notes = phrase.notes;
		foreach (RenderNote note in notes)
		{
			long num7 = MillisecondsToTick(note.positionMs - phrase.positionMs + num);
			long num8 = MillisecondsToTick(note.endMs - phrase.positionMs + num);
			long durationTick = Math.Max(1L, num8 - num7);
			if (note.expressions.TryGetValue("take", out var value))
			{
				take = Math.Clamp((int)value - 1, 0, 4);
			}
			List<RenderPhone> list3 = dictionary[note];
			num2 = list3.Select((RenderPhone p) => p.languageId).FirstOrDefault((int? id) => id.HasValue) ?? num2;
			if (list3.Count == 0)
			{
				if (note.lyric.StartsWith("+"))
				{
					list.Add(new V7ScoreNote
					{
						startTick = num7,
						durationTick = durationTick,
						pitch = note.tone,
						lyric = "-",
						phonemes = "-",
						languageId = num2
					});
				}
				continue;
			}
			string text = string.Join(" ", from p in list3
				select p.phoneme into p
				where !string.IsNullOrEmpty(p) && p != "br"
				select p);
			if (num2 == 1)
			{
				text = NormalizeV7Phonemes(text);
			}
			string text2 = note.lyric;
			if (note.lyric.StartsWith("+") || text == "-")
			{
				text2 = "-";
				if (string.IsNullOrWhiteSpace(text))
				{
					text = "-";
				}
			}
			else if (string.IsNullOrWhiteSpace(text2))
			{
				text2 = text;
			}
			List<int?> phonemeTicks = null;
			if (list3.Any((RenderPhone p) => p.positionEdited))
			{
				phonemeTicks = (from p in list3
					where !string.IsNullOrEmpty(p.phoneme) && p.phoneme != "br"
					select (!p.positionEdited) ? ((int?)null) : new int?((int)Math.Round((p.positionMs - note.positionMs) * 0.96))).ToList();
			}
			V7AiParams v7AiParams = new V7AiParams();
			bool flag = false;
			if (note.expressions.TryGetValue("atk", out var value2))
			{
				float pitchTransitionStart = (v7AiParams.amplitudeStart = Math.Clamp(0.5f + value2 / 200f, 0f, 1f));
				v7AiParams.pitchTransitionStart = pitchTransitionStart;
				flag = true;
			}
			if (note.expressions.TryGetValue("exh", out var value3))
			{
				v7AiParams.amplitudeEnd = Math.Clamp(value3 / 10f, 0f, 1f);
				flag = true;
			}
			if (note.expressions.TryGetValue("pfine", out var value4))
			{
				v7AiParams.pitchFine = Math.Clamp(0.5f + value4 / 200f, 0f, 1f);
				flag = true;
			}
			if (note.expressions.TryGetValue("pdrift", out var value5))
			{
				float pitchDriftEnd = (v7AiParams.pitchDriftStart = Math.Clamp(0.5f + value5 / 200f, 0f, 1f));
				v7AiParams.pitchDriftEnd = pitchDriftEnd;
				flag = true;
			}
			if (note.expressions.TryGetValue("ptrans", out var value6))
			{
				float pitchTransitionEnd = (v7AiParams.pitchTransitionStart = Math.Clamp(0.5f + value6 / 200f, 0f, 1f));
				v7AiParams.pitchTransitionEnd = pitchTransitionEnd;
				flag = true;
			}
			float num12 = 0f;
			if (note.expressions.TryGetValue("tune", out var value7))
			{
				num12 = Math.Clamp(value7 / 100f, 0f, 1f);
			}
			if (curve != null && curve.Length != 0)
			{
				int num13 = Math.Clamp((int)((note.positionMs - phrase.positionMs + num) / 5.0), 0, curve.Length - 1);
				float num14 = curve[num13];
				num12 = Math.Clamp(num12 + num14 / 100f, 0f, 1f);
			}
			if (num12 > 0.001f)
			{
				float num15 = 1f - num12;
				v7AiParams.pitchScalingCenter = Math.Clamp(0.5f * num15, 0f, 1f);
				v7AiParams.pitchScalingOrigin = Math.Clamp(0.5f * num15, 0f, 1f);
				v7AiParams.pitchDriftStart = Math.Clamp(v7AiParams.pitchDriftStart * num15, 0f, 1f);
				v7AiParams.pitchDriftEnd = Math.Clamp(v7AiParams.pitchDriftEnd * num15, 0f, 1f);
				v7AiParams.pitchTransitionStart = Math.Clamp(v7AiParams.pitchTransitionStart * num15, 0f, 1f);
				v7AiParams.pitchTransitionEnd = Math.Clamp(v7AiParams.pitchTransitionEnd * num15, 0f, 1f);
				v7AiParams.vibratoLeadingDepth = Math.Clamp(v7AiParams.vibratoLeadingDepth * num15, 0f, 1f);
				v7AiParams.vibratoFollowingDepth = Math.Clamp(v7AiParams.vibratoFollowingDepth * num15, 0f, 1f);
				flag = true;
			}
			V7Vibrato vibrato = null;
			if (num12 >= 0.99f)
			{
				vibrato = new V7Vibrato
				{
					depth = 0,
					rate = 64,
					ai = false
				};
			}
			else
			{
				bool flag2 = false;
				int num16 = 64;
				int rate = 64;
				if (note.expressions.TryGetValue("vib", out var value8))
				{
					num16 = (int)Math.Clamp(value8, 0f, 127f);
					flag2 = true;
				}
				if (note.expressions.TryGetValue("vibr", out var value9))
				{
					rate = (int)Math.Clamp(value9, 0f, 127f);
					flag2 = true;
				}
				if (num12 > 0.001f)
				{
					num16 = (int)Math.Round((float)num16 * (1f - num12));
					flag2 = true;
				}
				if (flag2)
				{
					vibrato = new V7Vibrato
					{
						depth = num16,
						rate = rate,
						ai = true
					};
				}
			}
			V7ScoreNote item = new V7ScoreNote
			{
				startTick = num7,
				durationTick = durationTick,
				pitch = note.tone,
				lyric = text2,
				phonemes = (string.IsNullOrWhiteSpace(text) ? null : text),
				phonemeTicks = phonemeTicks,
				languageId = num2,
				aiParams = (flag ? v7AiParams : null),
				vibrato = vibrato
			};
			list.Add(item);
		}
		list.Sort((V7ScoreNote a, V7ScoreNote b) => a.startTick.CompareTo(b.startTick));
		for (int num17 = 1; num17 < list.Count; num17++)
		{
			V7ScoreNote v7ScoreNote = list[num17 - 1];
			V7ScoreNote v7ScoreNote2 = list[num17];
			if (v7ScoreNote2.startTick < v7ScoreNote.startTick + v7ScoreNote.durationTick)
			{
				v7ScoreNote.durationTick = Math.Max(1L, v7ScoreNote2.startTick - v7ScoreNote.startTick);
				if (v7ScoreNote2.startTick < v7ScoreNote.startTick + v7ScoreNote.durationTick)
				{
					v7ScoreNote2.startTick = v7ScoreNote.startTick + v7ScoreNote.durationTick;
				}
			}
		}
		List<V7Controller> controllers = BuildControllers(phrase, num);
		List<float> pitch = null;
		List<long> list4 = null;
		if (!autoPitch && phrase.pitches != null && phrase.pitches.Length != 0)
		{
			pitch = phrase.pitches.ToList();
			list4 = new List<long>(phrase.pitches.Length);
			double num18 = phrase.positionMs - num;
			for (int num19 = 0; num19 < phrase.pitches.Length; num19++)
			{
				double num20 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num19 * 5L);
				list4.Add(MillisecondsToTick(num20 - num18));
			}
		}
		return new V7Score
		{
			tempoBpm = 120.0,
			languageId = valueOrDefault,
			take = take,
			notes = list,
			controllers = controllers,
			breaths = ((list2.Count > 0) ? list2 : null),
			pitch = pitch,
			pitchTicks = list4
		};
	}

	private static float[]? GetCurve(RenderPhrase phrase, string abbr)
	{
		string text = abbr;
		if (text != null)
		{
			int length = text.Length;
			if (length != 3)
			{
				if (length == 4)
				{
					switch (text[0])
					{
					case 'a':
						break;
					case 'b':
						goto IL_0180;
					case 'c':
						goto IL_0195;
					case 'g':
						goto IL_01aa;
					case 'e':
						goto IL_01bf;
					case 't':
						goto IL_01e4;
					case 'd':
						goto IL_01f9;
					default:
						goto IL_0442;
					}
					if (text == "airc")
					{
						goto IL_020e;
					}
					if (text == "atkc")
					{
						goto IL_03d0;
					}
				}
			}
			else
			{
				switch (text[0])
				{
				case 'a':
					break;
				case 'b':
					goto IL_00cd;
				case 'c':
					goto IL_00e2;
				case 'g':
					goto IL_00f7;
				case 'e':
					goto IL_010c;
				case 't':
					goto IL_0131;
				case 'd':
					goto IL_0146;
				default:
					goto IL_0442;
				}
				if (text == "air")
				{
					goto IL_020e;
				}
				if (text == "atk")
				{
					goto IL_03d0;
				}
			}
		}
		goto IL_0442;
		IL_01f9:
		if (text == "dync")
		{
			goto IL_0394;
		}
		goto IL_0442;
		IL_0290:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "chrc" || c.Item1 == "chr")?.Item2;
		IL_01bf:
		if (text == "expc")
		{
			goto IL_0312;
		}
		if (text == "exhc")
		{
			goto IL_0409;
		}
		goto IL_0442;
		IL_0409:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "exhc" || c.Item1 == "exh")?.Item2;
		IL_00cd:
		if (text == "bre")
		{
			goto IL_024a;
		}
		goto IL_0442;
		IL_00e2:
		if (text == "chr")
		{
			goto IL_0290;
		}
		goto IL_0442;
		IL_0146:
		if (text == "dyn")
		{
			goto IL_0394;
		}
		goto IL_0442;
		IL_010c:
		if (text == "exp")
		{
			goto IL_0312;
		}
		if (text == "exh")
		{
			goto IL_0409;
		}
		goto IL_0442;
		IL_024a:
		return phrase.breathiness ?? phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "brec" || c.Item1 == "bre")?.Item2;
		IL_00f7:
		if (text == "gen")
		{
			goto IL_02cc;
		}
		goto IL_0442;
		IL_0131:
		if (text == "ten")
		{
			goto IL_034e;
		}
		goto IL_0442;
		IL_0442:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == abbr)?.Item2;
		IL_0195:
		if (text == "chrc")
		{
			goto IL_0290;
		}
		goto IL_0442;
		IL_0312:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "expc" || c.Item1 == "exp")?.Item2;
		IL_020e:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "airc" || c.Item1 == "air")?.Item2;
		IL_02cc:
		return phrase.gender ?? phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "genc" || c.Item1 == "gen")?.Item2;
		IL_01aa:
		if (text == "genc")
		{
			goto IL_02cc;
		}
		goto IL_0442;
		IL_01e4:
		if (text == "tenc")
		{
			goto IL_034e;
		}
		goto IL_0442;
		IL_034e:
		return phrase.tension ?? phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "tenc" || c.Item1 == "ten")?.Item2;
		IL_0394:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "dync" || c.Item1 == "dyn")?.Item2;
		IL_0180:
		if (text == "brec")
		{
			goto IL_024a;
		}
		goto IL_0442;
		IL_03d0:
		return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "atkc" || c.Item1 == "atk")?.Item2;
	}

	private static float GetNoteParam(RenderPhrase phrase, double ms, string expKey, string flagKey, float fallback)
	{
		if (phrase.notes.Length == 0)
		{
			return fallback;
		}
		RenderNote note = phrase.notes.LastOrDefault((RenderNote n) => n.positionMs <= ms) ?? phrase.notes[0];
		if (phrase.phones != null && phrase.phones.Length != 0)
		{
			RenderPhone renderPhone = phrase.phones.FirstOrDefault((RenderPhone p) => ms >= p.positionMs && ms < p.endMs);
			if (renderPhone == null)
			{
				renderPhone = phrase.phones.FirstOrDefault((RenderPhone p) => p.positionMs >= note.positionMs && p.endMs <= note.endMs);
			}
			if (renderPhone?.flags != null)
			{
				Tuple<string, int?, string>[] flags = renderPhone.flags;
				foreach (Tuple<string, int?, string> tuple in flags)
				{
					if (string.Equals(tuple.Item3, expKey, StringComparison.OrdinalIgnoreCase) && tuple.Item2.HasValue)
					{
						return tuple.Item2.Value;
					}
				}
			}
		}
		if (note.expressions != null)
		{
			if (note.expressions.TryGetValue(expKey, out var value))
			{
				return value;
			}
			if (!string.IsNullOrEmpty(flagKey) && note.expressions.TryGetValue(flagKey, out var value2))
			{
				return value2;
			}
		}
		return fallback;
	}

	private static float SampleCurve(float[]? curveData, int j, float fallback)
	{
		if (curveData == null || curveData.Length == 0)
		{
			return fallback;
		}
		int num = Math.Clamp(j, 0, curveData.Length - 1);
		return curveData[num];
	}

	private static List<V7Controller>? BuildControllers(RenderPhrase phrase, double shift)
	{
		List<V7Controller> list = new List<V7Controller>();
		double num = phrase.positionMs - shift;
		int num2 = phrase.pitches.Length;
		if (num2 == 0)
		{
			return null;
		}
		float[] curve = GetCurve(phrase, "dyn");
		bool flag = phrase.notes.Any((RenderNote n) => n.expressions != null && n.expressions.ContainsKey("dyn")) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "D", StringComparison.OrdinalIgnoreCase))));
		if ((curve != null) | flag)
		{
			V7Controller v7Controller = new V7Controller
			{
				name = "Dynamics"
			};
			for (int num3 = 0; num3 < num2; num3++)
			{
				double num4 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num3 * 5L);
				long num5 = Math.Max(0L, checked((long)Math.Round((num4 - num) * 0.96, MidpointRounding.AwayFromZero)));
				float num6 = ((curve != null) ? SampleCurve(curve, num3, 64f) : 64f);
				float noteParam = GetNoteParam(phrase, num4, "dyn", "D", 64f);
				int value = (int)Math.Round(Math.Clamp((curve != null) ? (num6 + (noteParam - 64f)) : noteParam, 0f, 127f));
				if (v7Controller.events.Count > 0)
				{
					List<V7ControllerEvent> events = v7Controller.events;
					if (events[events.Count - 1].tick == num5)
					{
						List<V7ControllerEvent> events2 = v7Controller.events;
						events2[events2.Count - 1] = new V7ControllerEvent
						{
							tick = num5,
							value = value
						};
						continue;
					}
				}
				if (v7Controller.events.Count != 0)
				{
					List<V7ControllerEvent> events3 = v7Controller.events;
					if (events3[events3.Count - 1].tick >= num5)
					{
						continue;
					}
				}
				v7Controller.events.Add(new V7ControllerEvent
				{
					tick = num5,
					value = value
				});
			}
			if (v7Controller.events.Count > 0 && v7Controller.events.Any((V7ControllerEvent e) => e.value != 64))
			{
				list.Add(v7Controller);
			}
		}
		float[] curve2 = GetCurve(phrase, "exp");
		float[] curve3 = GetCurve(phrase, "ten");
		bool flag2 = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("exp") || n.expressions.ContainsKey("ten"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "t", StringComparison.OrdinalIgnoreCase))));
		if ((curve2 != null || curve3 != null) | flag2)
		{
			V7Controller v7Controller2 = new V7Controller
			{
				name = "Expression"
			};
			for (int num7 = 0; num7 < num2; num7++)
			{
				double num8 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num7 * 5L);
				long num9 = Math.Max(0L, checked((long)Math.Round((num8 - num) * 0.96, MidpointRounding.AwayFromZero)));
				float num10 = ((curve2 != null) ? SampleCurve(curve2, num7, 50f) : 50f);
				float num11 = SampleCurve(curve3, num7, 0f) * 0.5f;
				float num12 = 0f;
				num12 = ((!phrase.notes.Any((RenderNote n) => n.expressions != null && n.expressions.ContainsKey("exp"))) ? (GetNoteParam(phrase, num8, "ten", "t", 0f) * 0.5f) : (GetNoteParam(phrase, num8, "exp", "", 50f) - 50f));
				int value2 = (int)Math.Round(Math.Clamp(num10 + num11 + num12, 0f, 100f));
				if (v7Controller2.events.Count > 0)
				{
					List<V7ControllerEvent> events4 = v7Controller2.events;
					if (events4[events4.Count - 1].tick == num9)
					{
						List<V7ControllerEvent> events5 = v7Controller2.events;
						events5[events5.Count - 1] = new V7ControllerEvent
						{
							tick = num9,
							value = value2
						};
						continue;
					}
				}
				if (v7Controller2.events.Count != 0)
				{
					List<V7ControllerEvent> events6 = v7Controller2.events;
					if (events6[events6.Count - 1].tick >= num9)
					{
						continue;
					}
				}
				v7Controller2.events.Add(new V7ControllerEvent
				{
					tick = num9,
					value = value2
				});
			}
			if (v7Controller2.events.Count > 0 && v7Controller2.events.Any((V7ControllerEvent e) => e.value != 50))
			{
				list.Add(v7Controller2);
			}
		}
		float[] curve4 = GetCurve(phrase, "air");
		float[] curve5 = GetCurve(phrase, "bre");
		float[] curve6 = GetCurve(phrase, "exh");
		bool flag3 = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("air") || n.expressions.ContainsKey("bre") || n.expressions.ContainsKey("exh"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "B", StringComparison.OrdinalIgnoreCase))));
		if ((curve4 != null || curve5 != null || curve6 != null) | flag3)
		{
			V7Controller v7Controller3 = new V7Controller
			{
				name = "S5Air"
			};
			for (int num13 = 0; num13 < num2; num13++)
			{
				double num14 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num13 * 5L);
				long num15 = Math.Max(0L, checked((long)Math.Round((num14 - num) * 0.96, MidpointRounding.AwayFromZero)));
				float num16 = SampleCurve(curve4, num13, 0f) + SampleCurve(curve5, num13, 0f);
				if (curve6 != null)
				{
					num16 += (SampleCurve(curve6, num13, 5f) - 5f) * 5f;
				}
				float num17 = GetNoteParam(phrase, num14, "air", "B", 0f);
				if (num17 == 0f)
				{
					num17 = GetNoteParam(phrase, num14, "bre", "B", 0f);
				}
				float noteParam2 = GetNoteParam(phrase, num14, "exh", "", 5f);
				if (noteParam2 != 5f)
				{
					num17 += (noteParam2 - 5f) * 5f;
				}
				int value3 = (int)Math.Round(Math.Clamp(num16 + num17, -100f, 100f));
				if (v7Controller3.events.Count > 0)
				{
					List<V7ControllerEvent> events7 = v7Controller3.events;
					if (events7[events7.Count - 1].tick == num15)
					{
						List<V7ControllerEvent> events8 = v7Controller3.events;
						events8[events8.Count - 1] = new V7ControllerEvent
						{
							tick = num15,
							value = value3
						};
						continue;
					}
				}
				if (v7Controller3.events.Count != 0)
				{
					List<V7ControllerEvent> events9 = v7Controller3.events;
					if (events9[events9.Count - 1].tick >= num15)
					{
						continue;
					}
				}
				v7Controller3.events.Add(new V7ControllerEvent
				{
					tick = num15,
					value = value3
				});
			}
			if (v7Controller3.events.Count > 0 && v7Controller3.events.Any((V7ControllerEvent e) => e.value != 0))
			{
				list.Add(v7Controller3);
			}
		}
		float[] curve7 = GetCurve(phrase, "chr");
		float[] curve8 = GetCurve(phrase, "gen");
		bool flag4 = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("chr") || n.expressions.ContainsKey("gen"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "g", StringComparison.OrdinalIgnoreCase))));
		if ((curve7 != null || curve8 != null) | flag4)
		{
			V7Controller v7Controller4 = new V7Controller
			{
				name = "S5Character"
			};
			for (int num18 = 0; num18 < num2; num18++)
			{
				double num19 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num18 * 5L);
				long num20 = Math.Max(0L, checked((long)Math.Round((num19 - num) * 0.96, MidpointRounding.AwayFromZero)));
				float num21 = SampleCurve(curve7, num18, 0f) + SampleCurve(curve8, num18, 0f) * 0.63f;
				float num22 = GetNoteParam(phrase, num19, "chr", "", 0f);
				if (num22 == 0f)
				{
					num22 = GetNoteParam(phrase, num19, "gen", "g", 0f) * 0.63f;
				}
				int value4 = (int)Math.Round(Math.Clamp(num21 + num22, -64f, 63f));
				if (v7Controller4.events.Count > 0)
				{
					List<V7ControllerEvent> events10 = v7Controller4.events;
					if (events10[events10.Count - 1].tick == num20)
					{
						List<V7ControllerEvent> events11 = v7Controller4.events;
						events11[events11.Count - 1] = new V7ControllerEvent
						{
							tick = num20,
							value = value4
						};
						continue;
					}
				}
				if (v7Controller4.events.Count != 0)
				{
					List<V7ControllerEvent> events12 = v7Controller4.events;
					if (events12[events12.Count - 1].tick >= num20)
					{
						continue;
					}
				}
				v7Controller4.events.Add(new V7ControllerEvent
				{
					tick = num20,
					value = value4
				});
			}
			if (v7Controller4.events.Count > 0 && v7Controller4.events.Any((V7ControllerEvent e) => e.value != 0))
			{
				list.Add(v7Controller4);
			}
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list;
	}

	public static int ResolvePhoneNote(int[] positions, int[] ends, int leaderPosition, int index)
	{
		int num = Array.IndexOf(positions, leaderPosition);
		if (num < 0)
		{
			for (int i = 0; i < positions.Length; i++)
			{
				if (positions[i] <= leaderPosition && leaderPosition < ends[i])
				{
					num = i;
					break;
				}
			}
			if (num < 0)
			{
				num = 0;
			}
		}
		for (int j = 0; j < index / 1000; j++)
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

	public Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null)
	{
		return Render(phrase, progress, trackNo, cancellation, isPreRender, renderEvents, autoPitch: false);
	}

	public async Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender, RenderPhraseEvents? renderEvents, bool autoPitch)
	{
		CancellationToken token = cancellation.Token;
		try
		{
			await renderLock.WaitAsync(token);
		}
		catch (OperationCanceledException)
		{
			return new RenderResult();
		}
		try
		{
			token.ThrowIfCancellationRequested();
			USinger singer = phrase.singer;
			if (!(singer is V7Singer singer2))
			{
				throw new InvalidOperationException("VOCALOID7 renderer requires a VOCALOID7 singer.");
			}
			singer2.EnsureLoaded();
			if (phrase.notes.Length == 0)
			{
				RenderResult renderResult = Layout(phrase);
				renderResult.samples = Array.Empty<float>();
				progress.Complete(phrase.phones.Length, $"Track {trackNo + 1}: {this} {singer2.Name}");
				return renderResult;
			}
			V7Score v7Score = BuildScore(phrase, singer2, out string voiceType, autoPitch);
			if (v7Score.notes.Count == 0)
			{
				RenderResult renderResult2 = Layout(phrase);
				renderResult2.samples = Array.Empty<float>();
				progress.Complete(phrase.phones.Length, $"Track {trackNo + 1}: {this} {singer2.Name}");
				return renderResult2;
			}
			string text = JsonSerializer.Serialize(v7Score);
			Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
			var (cacheWav, cachePitch) = CachePaths(singer2.Location, voiceType, text);
			phrase.AddCacheFile(cacheWav);
			float[] samples;
			if (File.Exists(cacheWav))
			{
				samples = ReadSamples(cacheWav);
			}
			else
			{
				string tempDir = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "v7-temp-" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(tempDir);
				string tempScore = Path.Combine(tempDir, "score.json");
				string tempWav = Path.Combine(tempDir, "out.wav");
				string tempPitch = Path.Combine(tempDir, "f0.json");
				try
				{
					await File.WriteAllTextAsync(tempScore, text, token);
					await V7Host.RenderAsync(singer2.Location, tempScore, tempWav, voiceType, null, null, tempPitch, token);
					token.ThrowIfCancellationRequested();
					samples = ReadSamples(tempWav);
					try
					{
						File.Copy(tempWav, cacheWav, overwrite: true);
					}
					catch
					{
					}
					if (File.Exists(tempPitch))
					{
						try
						{
							File.Copy(tempPitch, cachePitch, overwrite: true);
						}
						catch
						{
						}
					}
				}
				finally
				{
					try
					{
						Directory.Delete(tempDir, recursive: true);
					}
					catch
					{
					}
				}
			}
			progress.Complete(phrase.phones.Length, $"Track {trackNo + 1}: {this} {singer2.Name}");
			RenderResult renderResult3 = Layout(phrase);
			renderResult3.samples = samples;
			Renderers.ApplyDynamics(phrase, renderResult3);
			return renderResult3;
		}
		finally
		{
			renderLock.Release();
		}
	}

	private static (string Wav, string Pitch) CachePaths(string singerLocation, string? voiceType, string scoreJson)
	{
		string text = HashString(singerLocation + "|" + voiceType + "|" + scoreJson);
		return (Wav: Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "v7-" + text + ".wav"), Pitch: Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "v7-" + text + ".pitch.json"));
	}

	private static string HashString(string input)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).Substring(0, 16).ToLowerInvariant();
	}

	private static float[] ReadSamples(string path)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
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
}
