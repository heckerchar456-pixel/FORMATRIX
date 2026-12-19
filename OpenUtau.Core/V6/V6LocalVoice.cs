using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenUtau.Core.V6.Synthesis;
using OpenUtau.Core.VXBeta;

namespace OpenUtau.Core.V6;

public sealed class V6LocalVoice
{
	private const double PrerollSeconds = 0.5;

	private const int TailTicks = 1440;

	private const int BarTicks = 1920;

	private static readonly Dictionary<string, V6LocalVoice> voices = new Dictionary<string, V6LocalVoice>();

	private readonly V6Synthesizer synthesizer;

	private readonly int? condition;

	private V6LocalVoice(string location, string models, string bankId, int language, int? npIdx)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(location, "bank.json")));
		JsonElement component = jsonDocument.RootElement.GetProperty("Components\\" + bankId);
		string text = component.GetProperty("PModelName").GetString();
		string text2 = (component.TryGetProperty("TModelName", out var value) ? value.GetString() : text);
		string path = Path.Combine(models, text2 + ".vtmg");
		if (!File.Exists(path))
		{
			path = Path.Combine(models, "VOCALOID6.vtmg");
		}
		string path2 = Path.Combine(models, text + ".vpit");
		if (!File.Exists(path2))
		{
			path2 = Path.Combine(models, "VOCALOID6.vpit");
		}
		V6ModelFile v6ModelFile = V6ModelFile.Load(Path.Combine(models, text2 + ".vtb2"));
		bool flag = OmnivocalModel.Is(v6ModelFile);
		condition = (component.TryGetProperty("TIdxs1", out var value2) ? new int?(value2.GetInt32() & 0xFF) : (flag ? ((int?)null) : new int?(Timing.Conditions[S5Language(language)][0])));
		VXBetaVocoder vocoder = (flag ? VXBetaVocoder.Load(Path.Combine(models, "3c42c3cdd40e6d27b41f8c0804728d76")) : null);
		synthesizer = new V6Synthesizer(v6ModelFile, V6ModelFile.Load(path2), VtmgModel.Load(path), npIdx ?? Int("NPIdx", 0), Int("ParamExp", 3000), Int("ParamDyn", 3000), vocoder);
		int Int(string name, int fallback)
		{
			if (!component.TryGetProperty(name, out var value3))
			{
				return fallback;
			}
			return value3.GetInt32();
		}
	}

	public static V6LocalVoice Get(string location, string models, string bankId, int language, int? npIdx = null)
	{
		lock (voices)
		{
			string[] array = new string[5] { location, "|", bankId, "|", null };
			int? num = npIdx;
			array[4] = num.ToString();
			string key = string.Concat(array);
			if (!voices.TryGetValue(key, out V6LocalVoice value))
			{
				return voices[key] = new V6LocalVoice(location, models, bankId, language, npIdx);
			}
			return value;
		}
	}

	public static void Invalidate(string location)
	{
		lock (voices)
		{
			foreach (string item in voices.Keys.Where((string k) => k.StartsWith(location + "|")).ToList())
			{
				voices.Remove(item);
			}
		}
	}

	private int Condition(V6Score score)
	{
		return condition ?? Timing.Conditions[S5Language(score.notes.FirstOrDefault()?.languageId ?? score.languageId)][0];
	}

	private static int S5Language(int vsmLanguage)
	{
		return vsmLanguage switch
		{
			0 => 0, 
			1 => 1, 
			4 => 2, 
			_ => throw new ArgumentOutOfRangeException("vsmLanguage"), 
		};
	}

	private static List<V6Note> Notes(V6Score score, double tick, out int[] index, out int[][] sources)
	{
		List<V6Note> list = new List<V6Note>();
		index = new int[score.notes.Length];
		sources = new int[score.notes.Length][];
		long num = -(long)Math.Round(0.5 / tick);
		for (int i = 0; i < score.notes.Length; i++)
		{
			V6ScoreNote note = score.notes[i];
			if (note.startTick > num)
			{
				list.Add(Rest(num, note.startTick));
			}
			int num2 = note.languageId ?? score.languageId;
			List<(string name, int source)> phonemes = PhonemeConversion.ToModel(note.phonemes, num2);
			int?[] phonemeTicks = ((note.phonemeTicks == null) ? null : phonemes.Select(((string name, int source) p, int num3) => (num3 > 0 && phonemes[num3 - 1].source == p.source) ? ((int?)null) : note.phonemeTicks[p.source]).ToArray());
			string[] array = phonemes.Select(((string name, int source) p) => p.name).ToArray();
			bool flag = array != null && array.Length == 1 && array[0] == "-";
			if (flag)
			{
				string[] array2 = new string[1];
				V6Note v6Note = list.LastOrDefault((V6Note n) => !n.Rest);
				array2[0] = (((object)v6Note != null) ? v6Note.Phonemes[^1] : null) ?? "sil";
				array = array2;
			}
			index[i] = list.Count;
			sources[i] = phonemes.Select(((string name, int source) p) => p.source).ToArray();
			list.Add(new V6Note(Time(note.startTick), Time(note.startTick + note.durationTick), (float)(note.pitch - 69) * 100f, array, 4, (float)(note.startTick % 1920) / 1920f, flag, S5Language(num2), phonemeTicks));
			num = note.startTick + note.durationTick;
		}
		list.Add(Rest(num, num + 1440));
		return list;
		V6Note Rest(long from, long to)
		{
			return new V6Note((from < 0) ? 0.0 : Time(from), Time(to), null, new string[1] { "sil" }, 4, (float)(((from < 0) ? to : from) % 1920) / 1920f, Flag: false, S5Language(score.languageId));
		}
		double Time(long t)
		{
			return 0.5 + (double)t * tick;
		}
	}

	public (float[] samples, V6Pitch pitch) Render(V6Score score)
	{
		double tick = 60.0 / (score.tempoBpm * 480.0);
		List<V6Note> list = Notes(score, tick, out int[] _, out int[][] _);
		List<V6Phoneme> timed = synthesizer.Time(list, Condition(score), tick);
		int frames = (int)Math.Round(list[list.Count - 1].End * 200.0, MidpointRounding.AwayFromZero);
		V6PitchEdit pitchEdit = ((score.pitch == null) ? null : new V6PitchEdit(score.pitchTicks, score.pitch, tick, 0.5));
		(float[] samples, float[] f0) tuple = synthesizer.Render(list, timed, Controls(score, frames, Time), pitchEdit, score.breaths?.Select((V6Breath b) => (Time(b.startTick), Time(b.startTick + b.durationTick))).ToList());
		float[] item = tuple.samples;
		float[] pitches = tuple.f0.Select((float c) => (c == float.MinValue) ? (-1f) : ((c + 6900f) / 100f)).ToArray();
		return (samples: item, pitch: new V6Pitch(5.0, pitches));
		double Time(long t)
		{
			return 0.5 + (double)t * tick;
		}
	}

	public int[][] PhonemePositions(V6Score score)
	{
		double tick = 60.0 / (score.tempoBpm * 480.0);
		List<V6Note> notes = Notes(score, tick, out int[] index, out int[][] sources);
		List<V6Phoneme> timed = synthesizer.Time(notes, Condition(score), tick);
		return ((IEnumerable<V6ScoreNote>)score.notes).Select((Func<V6ScoreNote, int, int[]>)((V6ScoreNote _, int i) =>
		{
			List<V6Phoneme> own = timed.Where((V6Phoneme p) => p.Note == index[i]).ToList();
			double start = notes[index[i]].Start;
			IEnumerable<int> source = from p in own.Where((V6Phoneme p, int k) => k <= 0 || !(p.Name == "br") || !(own[k - 1].Name == "sil")).ToList().Where((V6Phoneme v6Phoneme, int k) => k == 0 || sources[i][k] != sources[i][k - 1])
				select Tick(p.Start);
			List<V6Phoneme> list = own;
			return source.Append(Tick(list[list.Count - 1].End)).ToArray();
			int Tick(double time)
			{
				return (int)Math.Round((Math.Round(time * 172.265625, MidpointRounding.AwayFromZero) / 172.265625 - start) / tick, MidpointRounding.AwayFromZero);
			}
		})).ToArray();
	}

	private static V6Controls Controls(V6Score score, int frames, Func<long, double> time)
	{
		return new V6Controls(Curve("Expression"), null, Curve("S5Air"), Curve("S5Character"));
		int[]? Curve(string name)
		{
			V6Controller v6Controller = score.controllers?.FirstOrDefault((V6Controller c) => c.name == name);
			if (v6Controller == null)
			{
				return null;
			}
			int[] array = new int[frames];
			int num = -1;
			for (int num2 = 0; num2 < frames; num2++)
			{
				for (; num + 1 < v6Controller.events.Length && time(v6Controller.events[num + 1].tick) <= (double)num2 / 200.0; num++)
				{
				}
				array[num2] = ((num < 0) ? v6Controller.events[0].value : v6Controller.events[num].value);
			}
			return array;
		}
	}
}
