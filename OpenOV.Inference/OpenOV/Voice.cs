using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace OpenOV;

public sealed class Voice
{
	public const int SampleRate = 32000;

	public const int Hop = 160;

	public const double FramePeriod = 0.005;

	private const string FrontendSection = "6dbe9f75292d82b3cc6c57bd65089b20";

	private const string PhonemeTable = "edc2ce94290a3b18bc7f745276643253";

	private const string SpeakerNames = "1a314735bf3ab7b6a72db7427319eb09";

	private static readonly HashSet<string> Unvoiced = new HashSet<string>
	{
		"sil", "br", "junk", "ch", "cl", "f", "h", "hh", "hy", "k",
		"ky", "p", "py", "s", "sh", "t", "th", "ts", "ty"
	};

	private readonly JsonElement frontend;

	private readonly AcousticModel acoustic;

	private readonly PitchModel pitch;

	private readonly Vocoder vocoder;

	private readonly VtmgModel timing;

	private readonly HashSet<string> phonemes;

	private readonly bool hasFlap;

	public IReadOnlyList<VoiceStyle> Styles { get; }

	public IReadOnlyList<(int row, string? name)> Speakers { get; }

	public Voice(string location, VoiceConfig config)
	{
		config.Validate();
		ModelFile modelFile = ModelFile.Load(Path.Combine(location, config.Timbre));
		frontend = modelFile.Root.GetProperty("6dbe9f75292d82b3cc6c57bd65089b20");
		phonemes = (from p in frontend.GetProperty("edc2ce94290a3b18bc7f745276643253").EnumerateObject()
			select p.Name).ToHashSet();
		hasFlap = phonemes.Contains("4");
		acoustic = new AcousticModel(modelFile);
		vocoder = new Vocoder(modelFile);
		pitch = new PitchModel(ModelFile.Load(Path.Combine(location, config.Pitch)));
		timing = VtmgModel.Load(Path.Combine(location, config.Timing));
		foreach (VoiceStyle style in config.Styles)
		{
			if (style.Timbre < 0 || style.Timbre >= acoustic.Speakers)
			{
				throw new InvalidDataException($"Style '{style.Name}' has no timbre row {style.Timbre}.");
			}
		}
		if (pitch.Styles.Count == 0)
		{
			throw new InvalidDataException("The pitch model lists no styles.");
		}
		if (config.Styles.Any((VoiceStyle s) => s.Timing >= timing.Conditions))
		{
			throw new InvalidDataException("A style refers to a timing condition absent from the model.");
		}
		Styles = config.Styles.Select((VoiceStyle s) => new VoiceStyle
		{
			Name = s.Name,
			Timbre = s.Timbre,
			Pitch = s.Pitch,
			Timing = s.Timing
		}).ToArray();
		Dictionary<int, string> names = frontend.GetProperty("1a314735bf3ab7b6a72db7427319eb09").EnumerateObject().ToDictionary((JsonProperty p) => p.Value.GetInt32(), (JsonProperty p) => p.Name);
		Speakers = (from r in Enumerable.Range(0, acoustic.Speakers)
			select (r: r, names.GetValueOrDefault(r))).ToArray();
	}

	public static Voice Load(string package)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected Obj, but got Unknown
		string fullPath = Path.GetFullPath(Directory.Exists(package) ? Path.Combine(package, "omnivocal.yaml") : package);
		VoiceConfig voiceConfig = ((BuilderSkeleton<DeserializerBuilder>)new DeserializerBuilder()).WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<VoiceConfig>(File.ReadAllText(fullPath)) ?? throw new InvalidDataException("omnivocal.yaml is empty.");
		voiceConfig.Validate();
		return new Voice(Path.GetDirectoryName(fullPath), voiceConfig);
	}

	public static bool IsVoicedPhoneme(string name)
	{
		return !Unvoiced.Contains(name);
	}

	public bool HasPhoneme(string name)
	{
		bool flag = phonemes.Contains(name);
		if (!flag)
		{
			bool flag2 = ((name == "sil" || name == "br") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public VoiceStyle Style(string? name)
	{
		return (name == null) ? Styles[0] : (Styles.FirstOrDefault((VoiceStyle s) => s.Name == name) ?? throw new ArgumentException("Unknown style '" + name + "'.", "name"));
	}

	public VoiceStyle WithSpeaker(VoiceStyle style, int row)
	{
		if (row < 0 || row >= Speakers.Count)
		{
			throw new ArgumentOutOfRangeException("row");
		}
		string name = Speakers[row].name;
		int num = Enumerable.Range(0, pitch.Styles.Count).FirstOrDefault((int i) => pitch.Styles[i].Name == name, -1);
		return new VoiceStyle
		{
			Name = style.Name,
			Timbre = row,
			Pitch = ((num >= 0) ? num : style.Pitch),
			Timing = style.Timing
		};
	}

	public List<TimedPhoneme> Time(IReadOnlyList<ModelNote> notes, VoiceStyle style, int language, double? secondsPerTick = null)
	{
		if ((language < 0 || language > 2) ? true : false)
		{
			throw new ArgumentOutOfRangeException("language");
		}
		ValidateNotes(notes);
		List<TimedPhoneme> list = Timing.Run(timing, notes, (language == 1) ? style.Timing : Timing.Conditions[language][0]);
		if (secondsPerTick.HasValue)
		{
			double valueOrDefault = secondsPerTick.GetValueOrDefault();
			if (notes.Any((ModelNote n) => n.PhonemeTicks != null))
			{
				return Timing.Edit(list, notes, valueOrDefault, relative: true);
			}
		}
		return list;
	}

	public float[] F0(IReadOnlyList<TimedPhoneme> timed, VoiceStyle style)
	{
		ValidatePhonemes(timed);
		return pitch.F0(timed, pitch.Styles[Math.Clamp(style.Pitch, 0, pitch.Styles.Count - 1)]);
	}

	public float[] Render(IReadOnlyList<TimedPhoneme> timed, VoiceStyle style, float[] cents, float[] control)
	{
		ValidatePhonemes(timed);
		if (style.Timbre < 0 || style.Timbre >= Speakers.Count)
		{
			throw new ArgumentOutOfRangeException("style");
		}
		if (cents.Length == 0 || cents.Any((float c) => !float.IsFinite(c)))
		{
			throw new ArgumentException("Pitch must contain finite frame values.", "cents");
		}
		if (control.Length == 0 || control.Any((float c) => !float.IsFinite(c) || c < -1f || c > 1f))
		{
			throw new ArgumentException("Power must contain values in [-1, 1].", "control");
		}
		List<TimedPhoneme> timed2 = timed.Select((TimedPhoneme p) =>
		{
			TimedPhoneme timedPhoneme = p with
			{
				Name = ((hasFlap && p.Name == "r" && p.Class == 0) ? "4" : p.Name)
			};
			TimedPhoneme timedPhoneme2 = timedPhoneme;
			int num3 = p.Class;
			timedPhoneme2.Class = num3 switch
			{
				0 => 1, 
				1 => 0, 
				_ => num3, 
			};
			return timedPhoneme;
		}).ToList();
		float[] array = Frontend.FrameVectors(frontend, timed2, out var frames, warpLong: true);
		cents = (from f in Enumerable.Range(0, frames)
			select cents[Math.Min(f, cents.Length - 1)]).ToArray();
		control = (from f in Enumerable.Range(0, frames)
			select control[Math.Min(f, control.Length - 1)]).ToArray();
		float[] array2 = new float[frames * 40];
		int[] array3 = new int[frames];
		for (int num = 0; num < frames; num++)
		{
			Array.Copy(array, num * 47 + 7, array2, num * 40, 40);
			array3[num] = (int)array[num * 47];
		}
		float[] cond = acoustic.Run(array2, cents, array3, control, acoustic.SpeakerEmbedding(style.Timbre), out float[] levelDb);
		HashSet<int> hashSet = (from p in ModelFile.PhonemeTable(frontend.GetProperty("edc2ce94290a3b18bc7f745276643253"))
			where !IsVoicedPhoneme(p.Key)
			select p.Value).ToHashSet();
		float[] array4 = new float[frames];
		float[] array5 = new float[frames];
		for (int num2 = 0; num2 < frames; num2++)
		{
			array4[num2] = 440f * MathF.Pow(2f, cents[num2] / 1200f);
			if (!float.IsFinite(array4[num2]) || array4[num2] <= 0f || array4[num2] >= 16000f)
			{
				throw new InvalidDataException("OpenOV pitch is outside the vocoder's representable frequency range.");
			}
			array5[num2] = (hashSet.Contains(array3[num2]) ? 0f : 1f);
		}
		float[] array6 = vocoder.Synthesize(cond, array4, array5, frames);
		ApplyLevel(array6, levelDb, 0f - acoustic.LoudnessDb[style.Timbre]);
		return array6;
	}

	private static void ValidateNotes(IReadOnlyList<ModelNote> notes)
	{
		if (notes.Count >= 3 && notes[0].Rest)
		{
			if (notes[notes.Count - 1].Rest)
			{
				double num = 0.0;
				using IEnumerator<ModelNote> enumerator = notes.GetEnumerator();
				ModelNote current;
				for (; enumerator.MoveNext(); num = current.End)
				{
					current = enumerator.Current;
					if (double.IsFinite(current.Start) && double.IsFinite(current.End) && !(current.Start < num - 1E-09) && !(current.End <= current.Start) && current.Phonemes.Length != 0 && current.Phonemes.Length <= 8)
					{
						float? num2 = current.Pitch;
						if (!num2.HasValue)
						{
							continue;
						}
						float valueOrDefault = num2.GetValueOrDefault();
						if (float.IsFinite(valueOrDefault))
						{
							continue;
						}
					}
					throw new ArgumentException("Timing notes must be ordered, nonoverlapping, and have 1–8 phonemes.", "notes");
				}
				return;
			}
		}
		throw new ArgumentException("Timing needs leading and trailing rest notes.", "notes");
	}

	private static void ValidatePhonemes(IReadOnlyList<TimedPhoneme> timed)
	{
		if (timed.Count == 0)
		{
			throw new ArgumentException("No timed phonemes.", "timed");
		}
		double num = 0.0;
		foreach (TimedPhoneme item in timed)
		{
			bool flag = !double.IsFinite(item.Start) || !double.IsFinite(item.End) || item.Start < num - 1E-09 || item.End <= item.Start || !float.IsFinite(item.Pitch);
			if (!flag)
			{
				int num2 = item.Class;
				bool flag2 = ((num2 < -1 || num2 > 2) ? true : false);
				flag = flag2;
			}
			if (flag || string.IsNullOrWhiteSpace(item.Name))
			{
				throw new ArgumentException("Phonemes must be ordered, nonoverlapping, and have finite pitch and valid classes.", "timed");
			}
			num = item.End;
		}
		if (num < 0.005 || num * 32000.0 > 2147473647.0)
		{
			throw new ArgumentException("Phoneme timeline is too short or too long.", "timed");
		}
	}

	private static void ApplyLevel(float[] samples, float[] levelDb, float speakerDb)
	{
		float num = 2f * MathF.Tan((float)Math.PI / 160f);
		float num2 = num * num;
		float num3 = 4f * num + num2 + 4f;
		float num4 = num2 / num3;
		float num5 = 2f * num2 / num3;
		float num6 = (0f - (2f * num2 - 8f)) / num3;
		float num7 = (0f - (num2 - 4f * num + 4f)) / num3;
		float num9;
		float num10;
		float num11;
		float num8 = (num9 = (num10 = (num11 = MathF.Pow(10f, levelDb[0] / 20f))));
		float num12 = MathF.Pow(10f, speakerDb / 20f);
		for (int i = 0; i < samples.Length; i++)
		{
			float num13 = MathF.Pow(10f, levelDb[Math.Min(i / 160, levelDb.Length - 1)] / 20f);
			float num14 = num4 * num13 + num5 * num11 + num4 * num10 + num6 * num9 + num7 * num8;
			float num15 = num11;
			float num16 = num9;
			num9 = num14;
			num8 = num16;
			num11 = num13;
			num10 = num15;
			samples[i] *= num14 * num12;
		}
	}
}
