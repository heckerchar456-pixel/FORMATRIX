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
using OpenUtau.Core.Format;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.VXBeta;
using Serilog;

namespace OpenUtau.Core.V6;

public sealed class V6Renderer : IRenderer
{
	public const double HeadMs = 500.0;

	public const double TailMs = 1500.0;

	public const double LeadMs = 500.0;

	public const double TicksPerMs = 0.96;

	public const string Air = "air";

	public const string Character = "chr";

	public const string Expression = "exp";

	private static readonly SemaphoreSlim renderLock = new SemaphoreSlim(1);

	private readonly V6Variant variant;

	public USingerType SingerType => EngineSingerTypes.V6;

	public bool SupportsRenderPitch => true;

	public bool SupportsRealCurve => false;

	public string ExpressionGraphSlot => "VOCALOID6";

	public V6Renderer(V6Variant variant = V6Variant.Standard)
	{
		this.variant = variant;
	}

	public bool SupportsExpression(UExpressionDescriptor descriptor)
	{
		string abbr = descriptor.abbr;
		if (abbr != null)
		{
			int length = abbr.Length;
			if (length != 3)
			{
				if (length == 4)
				{
					switch (abbr[0])
					{
					case 'c':
						break;
					case 'a':
						goto IL_0148;
					case 'b':
						goto IL_0157;
					case 'g':
						goto IL_0166;
					case 'e':
						goto IL_0175;
					case 't':
						goto IL_0184;
					default:
						goto IL_0193;
					}
					if (abbr == "clry" || abbr == "chrc")
					{
						goto IL_0191;
					}
				}
			}
			else
			{
				switch (abbr[0])
				{
				case 'd':
					break;
				case 'c':
					goto IL_00aa;
				case 'a':
					goto IL_00cf;
				case 'b':
					goto IL_00e4;
				case 'g':
					goto IL_00f9;
				case 'e':
					goto IL_010e;
				case 't':
					goto IL_011d;
				default:
					goto IL_0193;
				}
				if (abbr == "dyn")
				{
					goto IL_0191;
				}
			}
		}
		goto IL_0193;
		IL_0157:
		if (abbr == "brec")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_0184:
		if (abbr == "tenc")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_00cf:
		if (abbr == "air")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_00e4:
		if (abbr == "bre")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_00aa:
		if (abbr == "clr" || abbr == "chr")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_0193:
		return false;
		IL_0191:
		return true;
		IL_010e:
		if (abbr == "exp")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_00f9:
		if (abbr == "gen")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_011d:
		if (abbr == "ten")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_0166:
		if (abbr == "genc")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_0175:
		if (abbr == "expc")
		{
			goto IL_0191;
		}
		goto IL_0193;
		IL_0148:
		if (abbr == "airc")
		{
			goto IL_0191;
		}
		goto IL_0193;
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings settings)
	{
		return new UExpressionDescriptor[12]
		{
			new UExpressionDescriptor("air", "air", -100f, 100f, 0f, "B"),
			new UExpressionDescriptor("air (curve)", "airc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("breathiness", "bre", -100f, 100f, 0f, "B"),
			new UExpressionDescriptor("breathiness (curve)", "brec", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("character", "chr", -64f, 63f, 0f, "g"),
			new UExpressionDescriptor("character (curve)", "chrc", -64f, 63f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("gender", "gen", -100f, 100f, 0f, "g"),
			new UExpressionDescriptor("gender (curve)", "genc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("expression", "exp", 0f, 100f, 50f, "t"),
			new UExpressionDescriptor("expression (curve)", "expc", 0f, 100f, 50f)
			{
				type = UExpressionType.Curve
			},
			new UExpressionDescriptor("tension", "ten", -100f, 100f, 0f, "t"),
			new UExpressionDescriptor("tension (curve)", "tenc", -100f, 100f, 0f)
			{
				type = UExpressionType.Curve
			}
		};
	}

	public override string ToString()
	{
		return variant switch
		{
			V6Variant.Experimental => "VOCALOID6 EXP", 
			V6Variant.VXBetaVocoder => "VOCALOID6 EXP 2", 
			V6Variant.Local => "VOCALOID6 LOCAL", 
			V6Variant.VXBetaVocoderLocal => "VOCALOID6 EXP 2 LOCAL", 
			_ => "VOCALOID6", 
		};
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
		return phrase.positionMs - phrase.notes.Min((RenderNote note) => note.positionMs) + 500.0;
	}

	public static long MillisecondsToTick(double ms)
	{
		if (!double.IsFinite(ms) || ms < 0.0 || ms * 0.96 > 2147482207.0)
		{
			throw new InvalidDataException("V6 phrase exceeds the native tick range.");
		}
		return checked((long)Math.Round(ms * 0.96, MidpointRounding.AwayFromZero));
	}

	public static V6Score BuildScore(RenderPhrase phrase, V6Singer singer, bool autoPitch = false)
	{
		return BuildScore(phrase, singer.Config.language_id, autoPitch);
	}

	public static V6Score BuildScore(RenderPhrase phrase, int languageId, bool autoPitch = false)
	{
		double num = OriginShiftMs(phrase);
		int[] positions = phrase.notes.Select((RenderNote note) => note.position).ToArray();
		int[] ends = phrase.notes.Select((RenderNote note) => note.end).ToArray();
		Dictionary<RenderNote, List<RenderPhone>> dictionary = phrase.notes.ToDictionary((RenderNote note) => note, (RenderNote _) => new List<RenderPhone>());
		List<(double, double)> list = new List<(double, double)>();
		RenderPhone[] phones = phrase.phones;
		foreach (RenderPhone renderPhone in phones)
		{
			if (IsBreath(renderPhone))
			{
				list.Add((renderPhone.positionMs - phrase.positionMs + num, renderPhone.endMs - phrase.positionMs + num));
			}
			else
			{
				dictionary[phrase.notes[ResolvePhoneNote(positions, ends, renderPhone.leaderPosition, renderPhone.index)]].Add(renderPhone);
			}
		}
		List<V6TimedNote> list2 = new List<V6TimedNote>();
		RenderNote[] notes = phrase.notes;
		foreach (RenderNote renderNote in notes)
		{
			List<RenderPhone> list3 = dictionary[renderNote];
			if (list3.Count == 0)
			{
				if (renderNote.lyric.StartsWith("+") || renderNote.lyric.Trim() == "~")
				{
					list2.Add(new V6TimedNote(renderNote.positionMs - phrase.positionMs + num, renderNote.endMs - phrase.positionMs + num, renderNote.tone, "-", "-"));
				}
				continue;
			}
			List<string> list4 = new List<string>();
			List<int?> list5 = new List<int?>();
			int? languageId2 = null;
			foreach (RenderPhone item in list3)
			{
				(int, string) tuple = V6Phonemizer.Decode(item.phoneme);
				list4.Add(tuple.Item2);
				list5.Add(item.positionEdited ? new int?(PhonemeTick(item.positionMs - renderNote.positionMs)) : ((int?)null));
				int valueOrDefault = languageId2.GetValueOrDefault();
				if (!languageId2.HasValue)
				{
					valueOrDefault = tuple.Item1;
					languageId2 = valueOrDefault;
				}
			}
			string lyric = ((string.IsNullOrWhiteSpace(renderNote.lyric) || renderNote.lyric.StartsWith("+") || renderNote.lyric.Trim() == "~") ? string.Join(" ", list4) : renderNote.lyric);
			list2.Add(new V6TimedNote(renderNote.positionMs - phrase.positionMs + num, renderNote.endMs - phrase.positionMs + num, renderNote.tone, lyric, string.Join(" ", list4), languageId2, list5.ToArray()));
		}
		float[] array = null;
		long[] array2 = null;
		if (!autoPitch)
		{
			array = phrase.pitches;
			array2 = new long[array.Length];
			double num3 = phrase.positionMs - num;
			for (int num4 = 0; num4 < array.Length; num4++)
			{
				double num5 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num4 * 5L);
				array2[num4] = (long)Math.Round((num5 - num3) * 0.96, MidpointRounding.AwayFromZero);
			}
		}
		return BuildScore(languageId, list2, array, array2, BuildControllers(phrase, num), list);
	}

	private static bool IsBreath(RenderPhone phone)
	{
		return phone.phoneme == "br";
	}

	private static V6Controller[]? BuildControllers(RenderPhrase phrase, double shift)
	{
		double num = phrase.positionMs - shift;
		int num2 = phrase.pitches.Length;
		if (num2 == 0)
		{
			return null;
		}
		List<V6Controller> list = new List<V6Controller>();
		float[] array = GetCurve("air");
		float[] array2 = GetCurve("brec") ?? GetCurve("bre");
		bool flag = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("air") || n.expressions.ContainsKey("bre"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "B", StringComparison.OrdinalIgnoreCase))));
		if ((array != null || array2 != null) | flag)
		{
			List<V6ControllerEvent> list2 = new List<V6ControllerEvent>();
			for (int num3 = 0; num3 < num2; num3++)
			{
				double num4 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num3 * 5L);
				long num5 = Math.Max(0L, (long)Math.Round((num4 - num) * 0.96, MidpointRounding.AwayFromZero));
				float num6 = SampleCurve(array, num3, 0f) + SampleCurve(array2, num3, 0f);
				float num7 = GetNoteParam(num4, "air", "B", 0f);
				if (num7 == 0f)
				{
					num7 = GetNoteParam(num4, "bre", "B", 0f);
				}
				int value = (int)Math.Round(Math.Clamp(num6 + num7, -100f, 100f));
				if (list2.Count > 0)
				{
					if (list2[list2.Count - 1].tick == num5)
					{
						list2[list2.Count - 1] = new V6ControllerEvent(num5, value);
						continue;
					}
				}
				if (list2.Count != 0)
				{
					if (list2[list2.Count - 1].tick >= num5)
					{
						continue;
					}
				}
				list2.Add(new V6ControllerEvent(num5, value));
			}
			if (list2.Count > 0 && list2.Any((V6ControllerEvent e) => e.value != 0))
			{
				list.Add(new V6Controller("S5Air", list2.ToArray()));
			}
		}
		float[] array3 = GetCurve("chr");
		float[] array4 = GetCurve("genc") ?? GetCurve("gen");
		bool flag2 = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("chr") || n.expressions.ContainsKey("gen"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "g", StringComparison.OrdinalIgnoreCase))));
		if ((array3 != null || array4 != null) | flag2)
		{
			List<V6ControllerEvent> list3 = new List<V6ControllerEvent>();
			for (int num8 = 0; num8 < num2; num8++)
			{
				double num9 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num8 * 5L);
				long num10 = Math.Max(0L, (long)Math.Round((num9 - num) * 0.96, MidpointRounding.AwayFromZero));
				float num11 = SampleCurve(array3, num8, 0f) + SampleCurve(array4, num8, 0f) * 0.63f;
				float num12 = GetNoteParam(num9, "chr", "", 0f);
				if (num12 == 0f)
				{
					num12 = GetNoteParam(num9, "gen", "g", 0f) * 0.63f;
				}
				int value2 = (int)Math.Round(Math.Clamp(num11 + num12, -64f, 63f));
				if (list3.Count > 0)
				{
					if (list3[list3.Count - 1].tick == num10)
					{
						list3[list3.Count - 1] = new V6ControllerEvent(num10, value2);
						continue;
					}
				}
				if (list3.Count != 0)
				{
					if (list3[list3.Count - 1].tick >= num10)
					{
						continue;
					}
				}
				list3.Add(new V6ControllerEvent(num10, value2));
			}
			if (list3.Count > 0 && list3.Any((V6ControllerEvent e) => e.value != 0))
			{
				list.Add(new V6Controller("S5Character", list3.ToArray()));
			}
		}
		float[] array5 = GetCurve("exp");
		float[] array6 = GetCurve("tenc") ?? GetCurve("ten");
		bool flag3 = phrase.notes.Any((RenderNote n) => n.expressions != null && (n.expressions.ContainsKey("exp") || n.expressions.ContainsKey("ten"))) || (phrase.phones != null && phrase.phones.Any((RenderPhone p) => p.flags != null && p.flags.Any((Tuple<string, int?, string> f) => string.Equals(f.Item1, "t", StringComparison.OrdinalIgnoreCase))));
		if ((array5 != null || array6 != null) | flag3)
		{
			List<V6ControllerEvent> list4 = new List<V6ControllerEvent>();
			for (int num13 = 0; num13 < num2; num13++)
			{
				double num14 = phrase.timeAxis.TickPosToMsPos(phrase.position - phrase.leading + (long)num13 * 5L);
				long num15 = Math.Max(0L, (long)Math.Round((num14 - num) * 0.96, MidpointRounding.AwayFromZero));
				float num16 = SampleCurve(array5, num13, 50f) + SampleCurve(array6, num13, 0f) * 0.5f;
				float num17 = 0f;
				num17 = ((!phrase.notes.Any((RenderNote n) => n.expressions != null && n.expressions.ContainsKey("exp"))) ? (GetNoteParam(num14, "ten", "t", 0f) * 0.5f) : (GetNoteParam(num14, "exp", "", 50f) - 50f));
				int value3 = (int)Math.Round(Math.Clamp(num16 + num17, 0f, 100f));
				if (list4.Count > 0)
				{
					if (list4[list4.Count - 1].tick == num15)
					{
						list4[list4.Count - 1] = new V6ControllerEvent(num15, value3);
						continue;
					}
				}
				if (list4.Count != 0)
				{
					if (list4[list4.Count - 1].tick >= num15)
					{
						continue;
					}
				}
				list4.Add(new V6ControllerEvent(num15, value3));
			}
			if (list4.Count > 0 && list4.Any((V6ControllerEvent e) => e.value != 50))
			{
				list.Add(new V6Controller("Expression", list4.ToArray()));
			}
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list.ToArray();
		float[]? GetCurve(string abbr)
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
							goto IL_00b5;
						case 'c':
							goto IL_00ca;
						case 'g':
							goto IL_00df;
						case 'e':
							goto IL_00f4;
						case 't':
							goto IL_0109;
						default:
							goto IL_0328;
						}
						if (text == "airc")
						{
							goto IL_0199;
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
						goto IL_0130;
					case 'c':
						goto IL_0145;
					case 'g':
						goto IL_015a;
					case 'e':
						goto IL_016f;
					case 't':
						goto IL_0184;
					default:
						goto IL_0328;
					}
					if (text == "air")
					{
						goto IL_0199;
					}
				}
			}
			goto IL_0328;
			IL_01d4:
			float[] array7 = phrase.breathiness;
			if (array7 == null)
			{
				Tuple<string, float[]>? tuple = phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "bre" || c.Item1 == "brec");
				if (tuple == null)
				{
					return null;
				}
				array7 = tuple.Item2;
			}
			return array7;
			IL_0259:
			float[] array8 = phrase.gender;
			if (array8 == null)
			{
				Tuple<string, float[]>? tuple2 = phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "gen" || c.Item1 == "genc");
				if (tuple2 == null)
				{
					return null;
				}
				array8 = tuple2.Item2;
			}
			return array8;
			IL_00f4:
			if (text == "expc")
			{
				goto IL_02a3;
			}
			goto IL_0328;
			IL_0130:
			if (text == "bre")
			{
				goto IL_01d4;
			}
			goto IL_0328;
			IL_0145:
			if (text == "chr")
			{
				goto IL_021e;
			}
			goto IL_0328;
			IL_016f:
			if (text == "exp")
			{
				goto IL_02a3;
			}
			goto IL_0328;
			IL_015a:
			if (text == "gen")
			{
				goto IL_0259;
			}
			goto IL_0328;
			IL_0184:
			if (text == "ten")
			{
				goto IL_02de;
			}
			goto IL_0328;
			IL_02de:
			float[] array9 = phrase.tension;
			if (array9 == null)
			{
				Tuple<string, float[]>? tuple3 = phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "ten" || c.Item1 == "tenc");
				if (tuple3 == null)
				{
					return null;
				}
				array9 = tuple3.Item2;
			}
			return array9;
			IL_00df:
			if (text == "genc")
			{
				goto IL_0259;
			}
			goto IL_0328;
			IL_0328:
			return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == abbr)?.Item2;
			IL_0199:
			return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "airc" || c.Item1 == "air")?.Item2;
			IL_00ca:
			if (text == "chrc")
			{
				goto IL_021e;
			}
			goto IL_0328;
			IL_02a3:
			return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "expc" || c.Item1 == "exp")?.Item2;
			IL_0109:
			if (text == "tenc")
			{
				goto IL_02de;
			}
			goto IL_0328;
			IL_021e:
			return phrase.curves.FirstOrDefault((Tuple<string, float[]> c) => c.Item1 == "chrc" || c.Item1 == "chr")?.Item2;
			IL_00b5:
			if (text == "brec")
			{
				goto IL_01d4;
			}
			goto IL_0328;
		}
		float GetNoteParam(double ms, string expKey, string flagKey, float fallback)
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
				if (renderPhone != null && renderPhone.flags != null)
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
				if (note.expressions.TryGetValue(expKey, out var value4))
				{
					return value4;
				}
				if (!string.IsNullOrEmpty(flagKey) && note.expressions.TryGetValue(flagKey, out var value5))
				{
					return value5;
				}
			}
			return fallback;
		}
		static float SampleCurve(float[]? curveData, int j, float fallback)
		{
			if (curveData == null || curveData.Length == 0)
			{
				return fallback;
			}
			int num18 = Math.Clamp(j, 0, curveData.Length - 1);
			return curveData[num18];
		}
	}

	public static float PitchTick(RenderPhrase phrase, double frameMs, int index)
	{
		double num = (double)index * frameMs - 500.0 - OriginShiftMs(phrase);
		return phrase.timeAxis.TicksBetweenMsPos(phrase.positionMs, phrase.positionMs + num);
	}

	public static int ResolvePhoneNote(int[] positions, int[] ends, int leaderPosition, int index)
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

	private static bool HasPitchEdits(RenderPhrase phrase)
	{
		if (phrase.notes.Any((RenderNote note) => Math.Abs(note.adjustedTone - (float)note.tone) > 0.001f))
		{
			return true;
		}
		int i;
		for (i = 0; i < phrase.pitches.Length; i++)
		{
			float num = (phrase.notes.LastOrDefault((RenderNote n) => n.position <= (long)i * 5L) ?? phrase.notes[0]).adjustedTone * 100f;
			if (Math.Abs(phrase.pitches[i] - num) > 0.5f)
			{
				return true;
			}
		}
		return false;
	}

	private static int PhonemeTick(double ms)
	{
		if (!double.IsFinite(ms) || Math.Abs(ms) * 0.96 > 2147482207.0)
		{
			throw new InvalidDataException("V6 phoneme timing exceeds the native tick range.");
		}
		return checked((int)Math.Round(ms * 0.96, MidpointRounding.AwayFromZero));
	}

	public static V6Score BuildScore(int languageId, IEnumerable<V6TimedNote> notes, float[]? pitch = null, long[]? pitchTicks = null, V6Controller[]? controllers = null, IEnumerable<(double startMs, double endMs)>? breaths = null)
	{
		if ((uint)languageId > 1u && languageId != 4)
		{
			throw new InvalidDataException("Invalid V6 language ID.");
		}
		if (pitch != null && (pitch.Length == 0 || pitch.Any((float value) => !float.IsFinite(value))))
		{
			throw new InvalidDataException("Invalid V6 pitch curve.");
		}
		if (pitchTicks != null && (pitch == null || pitchTicks.Length != pitch.Length || pitchTicks[0] < 0 || pitchTicks.Zip(pitchTicks.Skip(1)).Any(((long First, long Second) pair) => pair.Second < pair.First)))
		{
			throw new InvalidDataException("Invalid V6 pitch timing.");
		}
		if (controllers != null)
		{
			foreach (V6Controller v6Controller in controllers)
			{
				if (string.IsNullOrWhiteSpace(v6Controller.name) || v6Controller.events == null || v6Controller.events.Length == 0)
				{
					throw new InvalidDataException("Invalid V6 controller.");
				}
				for (int num2 = 0; num2 < v6Controller.events.Length; num2++)
				{
					if (v6Controller.events[num2].tick < 0 || (num2 > 0 && v6Controller.events[num2].tick <= v6Controller.events[num2 - 1].tick))
					{
						throw new InvalidDataException("V6 controller events must use strictly increasing non-negative ticks.");
					}
				}
			}
		}
		V6ScoreNote[] array = (from n in notes.Select((V6TimedNote note) =>
			{
				bool flag = note.startMs < 0.0 || note.endMs <= note.startMs || note.pitch < 0 || note.pitch > 127;
				if (!flag)
				{
					bool flag2 = note.languageId.HasValue;
					if (flag2)
					{
						bool flag3;
						switch (note.languageId)
						{
						case 0:
						case 1:
						case 4:
							flag3 = true;
							break;
						default:
							flag3 = false;
							break;
						}
						flag2 = !flag3;
					}
					flag = flag2;
				}
				if (flag || string.IsNullOrWhiteSpace(note.lyric) || string.IsNullOrWhiteSpace(note.phonemes))
				{
					throw new InvalidDataException($"Invalid V6 note: start={note.startMs:0.###} end={note.endMs:0.###} pitch={note.pitch} lyric='{note.lyric}' phonemes='{note.phonemes}'.");
				}
				long num4 = MillisecondsToTick(note.startMs);
				long num5 = MillisecondsToTick(note.endMs);
				if (num5 <= num4)
				{
					throw new InvalidDataException("V6 note is shorter than one native tick.");
				}
				return new V6ScoreNote(num4, num5 - num4, note.pitch, 64, note.lyric, note.phonemes, note.languageId, note.phonemeTicks);
			})
			orderby n.startTick
			select n).ToArray();
		if (array.Length == 0)
		{
			throw new InvalidDataException("V6 phrase contains no renderable notes.");
		}
		for (int num3 = 1; num3 < array.Length; num3++)
		{
			if (array[num3].startTick < array[num3 - 1].startTick + array[num3 - 1].durationTick)
			{
				throw new InvalidDataException("V6 phrases must be monophonic.");
			}
		}
		V6Breath[] breaths2 = breaths?.Select(((double startMs, double endMs) breath) => (start: MillisecondsToTick(breath.startMs), end: MillisecondsToTick(breath.endMs))).Where(((long start, long end) breath) => breath.end > breath.start).Select(((long start, long end) breath) => new V6Breath(breath.start, breath.end - breath.start))
			.ToArray();
		return new V6Score(120.0, languageId, array, pitch, 5.0, pitchTicks, controllers, breaths2);
	}

	public bool ShouldMergePhrases(UProject project, UTrack track, UPhoneme prev, UPhoneme next)
	{
		return prev.phoneme == "br";
	}

	public async Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null)
	{
		return await Render(phrase, progress, trackNo, cancellation, isPreRender, renderEvents, autoPitch: false);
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
		string work = null;
		try
		{
			token.ThrowIfCancellationRequested();
			V6Singer singer = (V6Singer)phrase.singer;
			singer.EnsureLoaded();
			singer.Config.Validate();
			if (phrase.phones.All(IsBreath))
			{
				RenderResult renderResult = Layout(phrase);
				renderResult.samples = Array.Empty<float>();
				progress.Complete(phrase.phones.Length, $"Track {trackNo + 1}: {this} {singer.Name}");
				return renderResult;
			}
			V6Score scoreData = BuildScore(phrase, singer, autoPitch);
			int? npIdx = SpeakerNPIdx(phrase, singer);
			string text = JsonSerializer.Serialize(scoreData);
			Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
			var (cache, pitchCache) = CachePaths(text, singer, npIdx);
			phrase.AddCacheFile(cache);
			if (((uint)(variant - 3) <= 1u || singer.Omnivocal) && (!File.Exists(cache) || !File.Exists(pitchCache)))
			{
				V6LocalVoice voice = V6LocalVoice.Get(singer.Location, singer.ModelDirectory, singer.Config.bank_id, singer.Config.language_id, npIdx);
				var (samples, pitch) = await Task.Run(() => voice.Render(scoreData), token);
				if (variant == V6Variant.VXBetaVocoderLocal && !singer.Omnivocal)
				{
					VXBetaVocoder vocoder = VXBetaVocoder.Load(VXBetaVocoder.FindModel(singer.Config.vxbeta_vocoder, singer.Location));
					float[] array = await Task.Run(() => vocoder.Resynthesize(samples, 44100), token);
					samples = array;
				}
				token.ThrowIfCancellationRequested();
				string temp = cache + ".tmp";
				string pitchTemp = pitchCache + ".tmp";
				WaveFileWriter val = new WaveFileWriter(temp, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
				try
				{
					val.WriteSamples(samples, 0, samples.Length);
				}
				finally
				{
					((IDisposable)val)?.Dispose();
				}
				await File.WriteAllTextAsync(pitchTemp, JsonSerializer.Serialize(pitch), token);
				File.Move(pitchTemp, pitchCache, overwrite: true);
				File.Move(temp, cache, overwrite: true);
			}
			else if (!File.Exists(cache) || !File.Exists(pitchCache))
			{
				work = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "v6-" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(work);
				string pitchTemp = Path.Combine(work, "phrase.json");
				string temp = Path.Combine(work, "render.wav");
				string features = ((variant == V6Variant.Experimental) ? Path.Combine(work, "render.v6f") : null);
				await File.WriteAllTextAsync(pitchTemp, text, token);
				await V6Host.Get(singer.Config, singer.Location, StudioEngineSettings.V6Path, SingletonBase<PathManager>.Inst.DataPath, npIdx).RenderAsync(pitchTemp, temp, pitchCache, features, token);
				token.ThrowIfCancellationRequested();
				float[] array2 = ReadSamples(temp);
				if (features != null)
				{
					if (!File.Exists(features))
					{
						throw new InvalidOperationException("The V6 host does not record decoder frames. Rebuild the V6 bundle (tools/bundle-v6.py) to use VOCALOID6 EXP.");
					}
					array2 = V6FeatureVocoder.Render(array2, V6FeatureVocoder.Read(features));
				}
				else if (variant == V6Variant.VXBetaVocoder)
				{
					array2 = VXBetaVocoder.Load(VXBetaVocoder.FindModel(singer.Config.vxbeta_vocoder, singer.Location)).Resynthesize(array2, 44100);
				}
				if (variant != V6Variant.Standard)
				{
					WaveFileWriter val2 = new WaveFileWriter(temp, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
					try
					{
						val2.WriteSamples(array2, 0, array2.Length);
					}
					finally
					{
						((IDisposable)val2)?.Dispose();
					}
				}
				File.Move(temp, cache, overwrite: true);
			}
			RenderResult renderResult2 = Layout(phrase);
			renderResult2.samples = ReadSamples(cache);
			Renderers.ApplyDynamics(phrase, renderResult2);
			progress.Complete(phrase.phones.Length, $"Track {trackNo + 1}: {this} {singer.Name}");
			return renderResult2;
		}
		catch (OperationCanceledException)
		{
			return new RenderResult();
		}
		finally
		{
			try
			{
				if (work != null)
				{
					Directory.Delete(work, recursive: true);
				}
			}
			finally
			{
				renderLock.Release();
			}
		}
	}

	private static int? SpeakerNPIdx(RenderPhrase phrase, V6Singer singer)
	{
		IReadOnlyList<V6Speaker> readOnlyList = V6Speakers.Available(singer);
		if (readOnlyList == null || readOnlyList.Count == 0)
		{
			return null;
		}
		string chosen = phrase.phones?.FirstOrDefault((RenderPhone p) => !string.IsNullOrEmpty(p.suffix))?.suffix;
		if (string.IsNullOrEmpty(chosen))
		{
			string[] array = (from c in singer.Subbanks.Select((USubbank s) => s.Color).ToHashSet()
				orderby c
				select c).ToArray();
			RenderNote[] notes = phrase.notes;
			foreach (RenderNote renderNote in notes)
			{
				if (renderNote.expressions != null && renderNote.expressions.TryGetValue("clr", out var value))
				{
					int num2 = (int)value;
					if (num2 >= 0 && num2 < array.Length && !string.IsNullOrEmpty(array[num2]))
					{
						chosen = array[num2];
						break;
					}
				}
			}
		}
		if (string.IsNullOrEmpty(chosen) && phrase.phones != null)
		{
			RenderPhone[] phones = phrase.phones;
			foreach (RenderPhone renderPhone in phones)
			{
				if (renderPhone.flags != null)
				{
					Tuple<string, int?, string>[] flags = renderPhone.flags;
					foreach (Tuple<string, int?, string> tuple in flags)
					{
						if ((string.Equals(tuple.Item1, "spk", StringComparison.OrdinalIgnoreCase) || string.Equals(tuple.Item3, "clr", StringComparison.OrdinalIgnoreCase)) && tuple.Item2.HasValue)
						{
							chosen = tuple.Item2.Value.ToString();
							break;
						}
					}
				}
				if (!string.IsNullOrEmpty(chosen))
				{
					break;
				}
			}
		}
		if (string.IsNullOrEmpty(chosen))
		{
			return null;
		}
		V6Speaker v6Speaker = readOnlyList.FirstOrDefault((V6Speaker s) => string.Equals(s.Name, chosen, StringComparison.OrdinalIgnoreCase));
		if (v6Speaker != null)
		{
			return V6Speakers.NPIdx(singer, v6Speaker.Row);
		}
		if (int.TryParse(chosen, out var rowNum))
		{
			V6Speaker v6Speaker2 = readOnlyList.FirstOrDefault((V6Speaker s) => s.Row == rowNum);
			if (v6Speaker2 != null)
			{
				return V6Speakers.NPIdx(singer, v6Speaker2.Row);
			}
		}
		v6Speaker = readOnlyList.FirstOrDefault((V6Speaker s) => s.Name.Contains(chosen, StringComparison.OrdinalIgnoreCase));
		if (v6Speaker != null)
		{
			return V6Speakers.NPIdx(singer, v6Speaker.Row);
		}
		return null;
	}

	private (string Wav, string Pitch) CachePaths(string score, V6Singer singer, int? npIdx)
	{
		string[] array = new string[6]
		{
			singer.Location,
			singer.Version,
			singer.ModelFingerprint(),
			score,
			Yaml.DefaultSerializer.Serialize(singer.Config),
			null
		};
		int? num = npIdx;
		array[5] = num.ToString();
		string s = string.Concat(array);
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
		string text2 = variant switch
		{
			V6Variant.Experimental => "v6x-r1", 
			V6Variant.VXBetaVocoder => "v6xb-r1", 
			V6Variant.Local => "v6l-r4", 
			V6Variant.VXBetaVocoderLocal => "v6lxb-r1", 
			_ => "v6-r3", 
		};
		return (Wav: Path.Combine(SingletonBase<PathManager>.Inst.CachePath, text2 + "-" + text + ".wav"), Pitch: Path.Combine(SingletonBase<PathManager>.Inst.CachePath, text2 + "-" + text + ".pitch.json"));
	}

	public RenderPitchResult LoadRenderedPitch(RenderPhrase phrase)
	{
		if (phrase.phones.All(IsBreath))
		{
			return null;
		}
		V6Singer v6Singer = (V6Singer)phrase.singer;
		v6Singer.EnsureLoaded();
		v6Singer.Config.Validate();
		V6Score value = BuildScore(phrase, v6Singer, autoPitch: true);
		string item = CachePaths(JsonSerializer.Serialize(value), v6Singer, SpeakerNPIdx(phrase, v6Singer)).Pitch;
		if (!File.Exists(item))
		{
			Render(phrase, new Progress(1), 0, new CancellationTokenSource(), isPreRender: true, null, autoPitch: true).GetAwaiter().GetResult();
		}
		V6Pitch v6Pitch = JsonSerializer.Deserialize<V6Pitch>(File.ReadAllText(item)) ?? throw new InvalidDataException("Empty V6 pitch data.");
		float[] array = new float[v6Pitch.pitches.Length];
		float[] array2 = new float[v6Pitch.pitches.Length];
		for (int i = 0; i < v6Pitch.pitches.Length; i++)
		{
			array[i] = PitchTick(phrase, v6Pitch.frameMs, i);
			array2[i] = v6Pitch.pitches[i];
		}
		Log.Information($"V6 pitch: pos={phrase.position} leading={phrase.leading} positionMs={phrase.positionMs:0.##} shift={OriginShiftMs(phrase):0.##} frames={v6Pitch.pitches.Length} frameMs={v6Pitch.frameMs:0.###} firstTick={array[0]:0.##} lastTick={array[^1]:0.##}");
		return new RenderPitchResult
		{
			ticks = array,
			tones = array2
		};
	}

	private static float[] ReadSamples(string path)
	{
		WaveStream val = Wave.OpenFile(path);
		try
		{
			if (val.WaveFormat.SampleRate != 44100 || val.WaveFormat.Channels != 1)
			{
				throw new InvalidDataException("V6 host must return mono 44.1 kHz WAV audio.");
			}
			float[] samples = Wave.GetSamples(WaveExtensionMethods.ToSampleProvider((IWaveProvider)(object)val));
			if (samples.Length == 0 || samples.Any((float s) => !float.IsFinite(s)))
			{
				throw new InvalidDataException("V6 host returned invalid audio.");
			}
			return samples;
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}
}
