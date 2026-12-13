using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.OpenSv;

public static class OpenSvExpressions
{
	public const string PitchMode = "pmod";

	public const string Vibrato = "vib";

	public const string Intonation = "inton";

	public const string RapTone = "tone";

	public const string Tension = "ten";

	public const string Breathiness = "bre";

	public const string Gender = "gen";

	public const string ToneShift = "shft";

	public const string Voicing = "voic";

	public const string VibratoEnvelope = "ven";

	public const string VibratoCurve = "ven";

	public static string ModeKey(string name)
	{
		return "vm_" + Regex.Replace(name.Trim().ToLowerInvariant(), "[^\\p{L}\\p{N}]+", "_").Trim('_');
	}

	internal static string LegacyModeKey(string name)
	{
		return "svm" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name))).Substring(0, 6).ToLowerInvariant();
	}

	public static bool IsContinuous(string key)
	{
		if (!key.StartsWith("vm_", StringComparison.Ordinal))
		{
			return key.StartsWith("svm", StringComparison.Ordinal);
		}
		return true;
	}

	public static decimal NoteScale(string key)
	{
		switch (key)
		{
		case "ten":
		case "bre":
		case "gen":
		case "voicc":
		case "voic":
		case "ven":
			return 0.01m;
		default:
			return 1m;
		}
	}

	public static UExpressionDescriptor[] Descriptors(OpenSvSinger singer)
	{
		List<UExpressionDescriptor> list = new List<UExpressionDescriptor>();
		list.Add(new UExpressionDescriptor("Pitch mode", "pmod", isFlag: false, new string[3] { "Sing (AI)", "Rap (AI)", "Manual" }));
		list.Add(new UExpressionDescriptor("Sing vibrato", "vib", 0f, 2f, 1f));
		list.Add(new UExpressionDescriptor("Rap intonation", "inton", -0.5f, 0.5f, 0f));
		list.Add(new UExpressionDescriptor("Rap tone", "tone", -5f, 1f, 0f));
		list.Add(new UExpressionDescriptor("Gender", "gen", -100f, 100f, 0f, "g"));
		list.Add(Curve("Gender (curve)", "genc", -100f, 100f, 0f));
		list.Add(new UExpressionDescriptor("Breathiness", "bre", -100f, 100f, 0f, "B"));
		list.Add(Curve("Breathiness (curve)", "brec", -100f, 100f, 0f));
		list.Add(new UExpressionDescriptor("Tension", "ten", -100f, 100f, 0f, "t"));
		list.Add(Curve("Tension (curve)", "tenc", -100f, 100f, 0f));
		list.Add(new UExpressionDescriptor("Tone shift", "shft", -36f, 36f, 0f, "S"));
		list.Add(Curve("Tone shift (cents)", "shfc", -1200f, 1200f, 0f));
		list.Add(new UExpressionDescriptor("Voicing", "voic", 0f, 100f, 100f, "V"));
		list.Add(Curve("Voicing (curve)", "voicc", 0f, 100f, 100f));
		list.Add(Curve("Vibrato envelope", "ven", 0f, 200f, 100f));
		string[] vocalModes = singer.VocalModes;
		foreach (string text in vocalModes)
		{
			list.Add(Curve(text + " (%)", ModeKey(text), 0f, 150f, 0f));
		}
		return list.ToArray();
	}

	internal static UExpressionDescriptor Curve(string name, string key, float min, float max, float value)
	{
		return new UExpressionDescriptor(name, key, min, max, value)
		{
			type = UExpressionType.Curve
		};
	}

	public static bool Supported(UExpressionDescriptor descriptor)
	{
		switch (descriptor.abbr)
		{
		case "pmod":
		case "tone":
		case "genc":
		case "tenc":
		case "pitd":
		case "clry":
		case "brec":
		case "shft":
		case "shfc":
		case "voic":
		case "vib":
		case "ven":
		case "dyn":
		case "clr":
		case "gen":
		case "bre":
		case "ten":
		case "inton":
		case "voicc":
			return true;
		default:
			if (!descriptor.abbr.StartsWith("vm_", StringComparison.Ordinal))
			{
				return descriptor.abbr.StartsWith("svm", StringComparison.Ordinal);
			}
			return true;
		}
	}

	public static void PrepareTrack(UProject project, UTrack track)
	{
		if (!(track.Singer is OpenSvSinger openSvSinger))
		{
			return;
		}
		if (track.Phonemizer is OpenSvAutoPhonemizer)
		{
			track.Phonemizer = PhonemizerFactory.Get(openSvSinger.DefaultPhonemizerType).Create();
		}
		UVoicePart[] array = (from p in project.parts.OfType<UVoicePart>()
			where p.trackNo == track.TrackNo
			select p).ToArray();
		string[] array2 = new string[2] { "inton", "tone" };
		UVoicePart[] array3;
		foreach (string key in array2)
		{
			UExpressionDescriptor uExpressionDescriptor = track.TrackExpressions.FirstOrDefault((UExpressionDescriptor d) => d.abbr == key);
			if (uExpressionDescriptor == null || (uExpressionDescriptor.type != UExpressionType.Options && !(uExpressionDescriptor.max > ((key == "inton") ? 0.5f : 1f))))
			{
				continue;
			}
			track.TrackExpressions.Remove(uExpressionDescriptor);
			array3 = array;
			for (int num2 = 0; num2 < array3.Length; num2++)
			{
				foreach (UNote note in array3[num2].notes)
				{
					note.phonemeExpressions.RemoveAll((UExpression e) => e.abbr == key);
				}
			}
		}
		Dictionary<string, UExpressionDescriptor> dictionary = Descriptors(openSvSinger).ToDictionary((UExpressionDescriptor d) => d.abbr);
		UNote[] array4 = array.SelectMany((UVoicePart p) => p.notes).ToArray();
		string[] array5 = (from d in track.TrackExpressions
			where d.abbr.StartsWith("svm") && d.type != UExpressionType.Curve
			select d.name.Replace(" (%)", "")).Concat(openSvSinger.VocalModes).Distinct().ToArray();
		array2 = array5;
		foreach (string text in array2)
		{
			dictionary.TryAdd(ModeKey(text), Curve(text + " (%)", ModeKey(text), 0f, 150f, 0f));
		}
		Dictionary<string, (string Key, float Scale)> numeric = new Dictionary<string, (string, float)>
		{
			["svpm"] = ("pmod", 1f),
			["svvm"] = ("vib", 1f),
			["svten"] = ("ten", 100f),
			["svbre"] = ("bre", 100f),
			["svgen"] = ("gen", 100f),
			["svsh"] = ("shft", 1f),
			["svvoi"] = ("voic", 100f),
			["svve"] = ("ven", 100f)
		};
		array2 = array5;
		foreach (string name in array2)
		{
			numeric[LegacyModeKey(name)] = (ModeKey(name), 1f);
		}
		bool flag = track.TrackExpressions.Any((UExpressionDescriptor d) => numeric.ContainsKey(d.abbr)) || array4.Any((UNote n) => n.phonemeExpressions.Any((UExpression e) => numeric.ContainsKey(e.abbr)));
		UExpressionDescriptor[] array6 = track.TrackExpressions.Where((UExpressionDescriptor d) => numeric.ContainsKey(d.abbr)).ToArray();
		foreach (UExpressionDescriptor uExpressionDescriptor2 in array6)
		{
			(string, float) tuple = numeric[uExpressionDescriptor2.abbr];
			UExpressionDescriptor target = dictionary[tuple.Item1].Clone();
			target.CustomDefaultValue = uExpressionDescriptor2.CustomDefaultValue * tuple.Item2;
			if (!track.TrackExpressions.Any((UExpressionDescriptor d) => d.abbr == target.abbr))
			{
				track.TrackExpressions.Add(target);
			}
		}
		foreach (UExpressionDescriptor target2 in dictionary.Values)
		{
			UExpressionDescriptor uExpressionDescriptor3 = track.TrackExpressions.FirstOrDefault((UExpressionDescriptor d) => d.abbr == target2.abbr);
			if (uExpressionDescriptor3 == null)
			{
				track.TrackExpressions.Add(target2);
			}
			else if (uExpressionDescriptor3.type != target2.type)
			{
				target2.CustomDefaultValue = uExpressionDescriptor3.CustomDefaultValue;
				track.TrackExpressions[track.TrackExpressions.IndexOf(uExpressionDescriptor3)] = target2;
			}
		}
		UNote[] array7 = array4;
		for (int num3 = 0; num3 < array7.Length; num3++)
		{
			UExpression[] array8 = array7[num3].phonemeExpressions.Where((UExpression e) => numeric.ContainsKey(e.abbr)).ToArray();
			foreach (UExpression uExpression in array8)
			{
				(string Key, float Scale) mapped = numeric[uExpression.abbr];
				float value = uExpression.value * mapped.Scale;
				uExpression.abbr = mapped.Key;
				uExpression.descriptor = track.TrackExpressions.First((UExpressionDescriptor d) => d.abbr == mapped.Key);
				uExpression.value = value;
			}
		}
		Dictionary<string, string> curves = new Dictionary<string, string> { ["svvec"] = "ven" };
		array2 = array5;
		foreach (string name2 in array2)
		{
			curves[LegacyModeKey(name2) + "c"] = ModeKey(name2);
		}
		array3 = array;
		UVoicePart[] array9 = array3;
		foreach (UVoicePart uVoicePart in array9)
		{
			UCurve[] array10 = uVoicePart.curves.ToArray();
			foreach (UCurve curve in array10)
			{
				bool flag2 = curves.TryGetValue(curve.abbr, out string key2);
				if (!flag2 && (!flag || !(curve.abbr == "voic")))
				{
					continue;
				}
				if (key2 == null)
				{
					key2 = curve.abbr;
				}
				UExpressionDescriptor uExpressionDescriptor4 = track.TrackExpressions.FirstOrDefault((UExpressionDescriptor d) => d.abbr == key2);
				if (uExpressionDescriptor4 == null)
				{
					continue;
				}
				if (flag2 && uVoicePart.curves.Any((UCurve c) => c != curve && c.abbr == key2))
				{
					uVoicePart.curves.Remove(curve);
					continue;
				}
				int i;
				for (i = 0; i < curve.ys.Count; i++)
				{
					float num5 = uVoicePart.notes.LastOrDefault((UNote n) => n.position <= curve.xs[i])?.phonemeExpressions.FirstOrDefault((UExpression e) => e.abbr == key2)?.value ?? uExpressionDescriptor4.CustomDefaultValue;
					string text2 = key2;
					float value2 = ((text2 == "voic" || text2 == "ven") ? ((float)curve.ys[i] * num5 / 100f) : ((float)curve.ys[i] + num5));
					curve.ys[i] = (int)Math.Round(Math.Clamp(value2, uExpressionDescriptor4.min, uExpressionDescriptor4.max));
				}
				curve.abbr = key2;
				curve.descriptor = uExpressionDescriptor4;
			}
		}
		track.TrackExpressions.RemoveAll((UExpressionDescriptor d) => numeric.ContainsKey(d.abbr) || curves.ContainsKey(d.abbr));
		track.TrackExpressions.RemoveAll((UExpressionDescriptor d) =>
		{
			string abbr = d.abbr;
			return (abbr == "svri" || abbr == "svrt") ? true : false;
		});
		array3 = array;
		array9 = array3;
		foreach (UVoicePart uVoicePart2 in array9)
		{
			array2 = (from e in uVoicePart2.notes.SelectMany((UNote n) => n.phonemeExpressions)
				select e.abbr).Where(IsContinuous).Distinct().ToArray();
			foreach (string key3 in array2)
			{
				if (!track.TryGetExpDescriptor(project, key3, out UExpressionDescriptor descriptor))
				{
					continue;
				}
				UCurve uCurve = uVoicePart2.curves.FirstOrDefault((UCurve c) => c.abbr == key3);
				UCurve uCurve2 = new UCurve(descriptor);
				(UNote, int, float)[] array11 = (from item in uVoicePart2.notes.Select((UNote note, int index) => (Note: note, Index: index, Value: note.phonemeExpressions.FirstOrDefault((UExpression e) => e.abbr == key3)?.value ?? descriptor.CustomDefaultValue))
					orderby item.Note.position, item.Index
					select item).ToArray();
				int num6 = Math.Max(uVoicePart2.duration, array11.Max(((UNote Note, int Index, float Value) item) => item.Note.End));
				PriorityQueue<int, long> priorityQueue = new PriorityQueue<int, long>();
				int num7 = 0;
				float num12;
				float num11;
				for (int num8 = 0; num8 <= num6; num12 = num11, uCurve2.xs.Add(num8), uCurve2.ys.Add((int)Math.Round(num12)), num8 += 5)
				{
					for (; num7 < array11.Length && array11[num7].Item1.position <= num8; num7++)
					{
						(UNote, int, float) tuple2 = array11[num7];
						long priority = -(tuple2.Item1.position * ((long)array11.Length + 1L) + tuple2.Item2);
						priorityQueue.Enqueue(num7, priority);
					}
					int element;
					long priority2;
					while (priorityQueue.TryPeek(out element, out priority2) && array11[element].Item1.End <= num8)
					{
						priorityQueue.Dequeue();
					}
					float num9 = (priorityQueue.TryPeek(out var element2, out priority2) ? array11[element2].Item3 : descriptor.CustomDefaultValue);
					if (uCurve != null && uCurve.xs.Count > 0 && num8 >= uCurve.xs[0])
					{
						int num10 = num8;
						List<int> xs = uCurve.xs;
						if (num10 <= xs[xs.Count - 1])
						{
							num11 = uCurve.Sample(num8);
							continue;
						}
					}
					num11 = num9;
				}
				if (uCurve != null)
				{
					uVoicePart2.curves.Remove(uCurve);
				}
				uCurve2.Simplify();
				uVoicePart2.curves.Add(uCurve2);
			}
			foreach (UNote note2 in uVoicePart2.notes)
			{
				note2.phonemeExpressions.RemoveAll((UExpression e) =>
				{
					bool flag3 = IsContinuous(e.abbr);
					if (!flag3)
					{
						string abbr = e.abbr;
						flag3 = ((abbr == "svri" || abbr == "svrt") ? true : false);
					}
					return flag3;
				});
			}
			foreach (UCurve curf in uVoicePart2.curves)
			{
				if (track.TryGetExpDescriptor(project, curf.abbr, out UExpressionDescriptor descriptor2))
				{
					curf.descriptor = descriptor2;
				}
			}
		}
	}
}
