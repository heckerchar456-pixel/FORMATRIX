using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Format;
using OpenUtau.Core.OpenSv;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.Core;

public sealed class StdOfflineRenderer : IRenderer
{
	internal record struct Pause(int Start, int End);

	public const string Id = "SYNTHV STD";

	private const double LeadMs = 120.0;

	private const double TailMs = 300.0;

	private static readonly SemaphoreSlim Host = new SemaphoreSlim(1, 1);

	private const long AnalysisCacheLimit = 33554432L;

	private static (string Path, StdOfflinePitch.Analysis Analysis)? lastAnalysis;

	private static readonly Regex Hint = new Regex("\\[([^\\]]*)\\]");

	public USingerType SingerType => EngineSingerTypes.SynthVStd;

	public bool SupportsPhonemeEnvelope => false;

	public bool SupportsRenderPitch => true;

	public override string ToString()
	{
		return "SYNTHV STD";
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
					char c = abbr[0];
					if ((uint)c <= 103u)
					{
						if (c != 'b')
						{
							if (c == 'g' && abbr == "genc")
							{
								goto IL_00ea;
							}
						}
						else if (abbr == "brec")
						{
							goto IL_00ea;
						}
					}
					else if (c != 'p')
					{
						if (c == 't' && abbr == "tenc")
						{
							goto IL_00ea;
						}
					}
					else if (abbr == "pitd")
					{
						goto IL_00ea;
					}
				}
			}
			else
			{
				char c = abbr[0];
				if ((uint)c <= 100u)
				{
					if (c != 'b')
					{
						if (c == 'd' && abbr == "dyn")
						{
							goto IL_00ea;
						}
					}
					else if (abbr == "bre")
					{
						goto IL_00ea;
					}
				}
				else if (c != 'g')
				{
					if (c == 't' && abbr == "ten")
					{
						goto IL_00ea;
					}
				}
				else if (abbr == "gen")
				{
					goto IL_00ea;
				}
			}
		}
		return false;
		IL_00ea:
		return true;
	}

	public UExpressionDescriptor[] GetSuggestedExpressions(USinger singer, URenderSettings settings)
	{
		return new UExpressionDescriptor[6]
		{
			new UExpressionDescriptor("Gender", "gen", -100f, 100f, 0f, "g"),
			new UExpressionDescriptor("Breathiness", "bre", -100f, 100f, 0f, "B"),
			new UExpressionDescriptor("Tension", "ten", -100f, 100f, 0f, "t"),
			OpenSvExpressions.Curve("Gender (curve)", "genc", -100f, 100f, 0f),
			OpenSvExpressions.Curve("Breathiness (curve)", "brec", -100f, 100f, 0f),
			OpenSvExpressions.Curve("Tension (curve)", "tenc", -100f, 100f, 0f)
		};
	}

	public RenderPitchResult? LoadRenderedPitch(RenderPhrase phrase)
	{
		List<StdCreatorImage.Note> list = BuildNotes(phrase);
		if (list.Count == 0)
		{
			return null;
		}
		double[] array = StdOfflinePitch.Target(phrase);
		string path = PitchedAudioPath(AudioPath((StdOfflineSinger)phrase.singer, JsonSerializer.Serialize(new
		{
			notes = list
		})), array, StdOfflinePitch.BuildControls(phrase, array.Length), StdOfflineAudio.Timing(phrase, list, 120.0), HoldSamples(phrase), Pauses(phrase));
		if (!File.Exists(path))
		{
			return null;
		}
		return StdOfflinePitch.Analyze(phrase, ReadAudio(path), 120.0);
	}

	public bool ShouldMergePhrases(UProject project, UTrack track, UPhoneme prev, UPhoneme next)
	{
		return next.PositionMs - prev.EndMs <= 1000.0;
	}

	public (double HeadMs, double TailMs) PhrasePadding(USinger singer, IEnumerable<UPhoneme> phonemes)
	{
		return (HeadMs: 120.0, TailMs: 300.0);
	}

	public RenderResult Layout(RenderPhrase phrase)
	{
		return new RenderResult
		{
			positionMs = phrase.positionMs,
			leadingMs = 120.0,
			estimatedLengthMs = phrase.durationMs + 120.0 + 300.0
		};
	}

	public async Task<RenderResult> Render(RenderPhrase phrase, Progress progress, int trackNo, CancellationTokenSource cancellation, bool isPreRender = false, RenderPhraseEvents? renderEvents = null)
	{
		RenderResult result = Layout(phrase);
		RenderResult renderResult = result;
		renderResult.samples = await Synthesize(phrase, cancellation.Token);
		Renderers.ApplyDynamics(phrase, result);
		progress.Complete(phrase.phones.Length, "SYNTHV STD");
		return result;
	}

	internal static bool HasSyllable(RenderNote note)
	{
		if (StdPhonemizer.AdvancesSyllable(note.lyric) && note.languageId.HasValue)
		{
			return note.phonemes.Any((string phone) => !phone.StartsWith('+') && phone != "-" && !StdPhonemizer.IsSilentMarker(phone));
		}
		return false;
	}

	internal static List<StdCreatorImage.Note> BuildNotes(RenderPhrase phrase)
	{
		StdOfflineSinger stdOfflineSinger = (StdOfflineSinger)phrase.singer;
		List<StdCreatorImage.Note> list = new List<StdCreatorImage.Note>();
		RenderNote[] array = phrase.notes.OrderBy((RenderNote n) => n.position).ToArray();
		for (int num = 0; num < array.Length; num++)
		{
			RenderNote renderNote = array[num];
			string text = Hint.Match(renderNote.lyric).Groups[1].Value.Trim();
			string text2 = Hint.Replace(renderNote.lyric, "").Trim();
			double num2 = (renderNote.positionMs - phrase.positionMs + 120.0) / 1000.0;
			double num3 = renderNote.durationMs / 1000.0;
			if (StdPhonemizer.IsPause(text) || (renderNote.phonemes.Length != 0 && renderNote.phonemes.All(StdPhonemizer.IsPause)))
			{
				continue;
			}
			bool num4 = text2.StartsWith('+') || text2 == "-";
			bool flag = HasSyllable(renderNote);
			if (num4 && !flag)
			{
				if (list.Count > 0)
				{
					if (Math.Abs(list[list.Count - 1].start + list[list.Count - 1].duration - num2) < 0.002)
					{
						StdCreatorImage.Note note = list[list.Count - 1];
						list[list.Count - 1] = note with
						{
							duration = Math.Max(note.duration, num2 + num3 - note.start)
						};
					}
				}
			}
			else
			{
				if (text.Length <= 0 && StdPhonemizer.IsSilentMarker(text2))
				{
					continue;
				}
				int num5 = renderNote.languageId ?? stdOfflineSinger.Language.GetValueOrDefault();
				bool flag2 = text.Length != 0;
				if (flag2 && renderNote.languageId.HasValue)
				{
					for (int num6 = num + 1; num6 < array.Length && array[num6 - 1].end == array[num6].position && array[num6].lyric.TrimStart().StartsWith('+'); num6++)
					{
						if (HasSyllable(array[num6]))
						{
							text = "";
							flag2 = false;
							break;
						}
					}
				}
				if (!flag2 && renderNote.languageId.HasValue && renderNote.phonemes.Length != 0)
				{
					string text3 = string.Join(' ', renderNote.phonemes);
					if ((!(text3 == "sil") && !(text3 == "br")) || 1 == 0)
					{
						text = text3;
					}
				}
				if (text.Length > 0)
				{
					string[] source = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
					text = string.Join(' ', source.Where((string token) => !StdPhonemizer.IsPause(token)));
					if (text.Length == 0)
					{
						continue;
					}
				}
				if (num5 == 0 && text.Length > 0)
				{
					text = StdPhonemizer.NormalizeEnglishHint(text);
				}
				list.Add(new StdCreatorImage.Note((flag || text2.Length == 0) ? "ah" : text2, Math.Max(0.0, num2), num3, renderNote.adjustedTone, (text.Length == 0) ? null : text, num5, flag2 | flag));
			}
		}
		return list;
	}

	private static int[] HoldSamples(RenderPhrase phrase)
	{
		return (from note in phrase.notes.Where((RenderNote note, int i) => i > 0 && note.lyric.TrimStart().StartsWith('+') && !HasSyllable(note) && phrase.notes[i - 1].end == note.position)
			select (int)Math.Round((note.positionMs - phrase.positionMs + 120.0) * 44.1)).ToArray();
	}

	private static Pause[] Pauses(RenderPhrase phrase)
	{
		return (from phone in phrase.phones
			where StdPhonemizer.IsPause(phone.phoneme)
			select new Pause(Sample(phone.positionMs), Sample(phone.endMs))).ToArray();
		int Sample(double ms)
		{
			return (int)Math.Round((ms - phrase.positionMs + 120.0) * 44.1);
		}
	}

	private static string AudioPath(StdOfflineSinger singer, string payload)
	{
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"std-v6|{singer.BankPath}|{File.GetLastWriteTimeUtc(singer.BankPath).Ticks}|{payload}"))).Substring(0, 24);
		return Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "std-" + text + ".wav");
	}

	private static string PitchedAudioPath(string audioPath, double[] target, StdOfflinePitch.Controls controls, StdOfflineAudio.TimingPoint[] timing, int[] holds, Pause[] pauses)
	{
		string text = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
		{
			version = 7,
			target = target,
			controls = controls,
			timing = timing,
			holds = holds,
			pauses = pauses
		}))).Substring(0, 24);
		return Path.ChangeExtension(audioPath, text + ".wav");
	}

	private static float[] ReadAudio(string path)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Expected Obj, but got Unknown
		AudioFileReader val = new AudioFileReader(path);
		try
		{
			return Wave.GetSamples((ISampleProvider)(object)val);
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	internal static async Task<float[]> Synthesize(RenderPhrase phrase, CancellationToken token, string? toolsDir = null)
	{
		StdOfflineSinger singer = (StdOfflineSinger)phrase.singer;
		List<StdCreatorImage.Note> notes = BuildNotes(phrase);
		if (notes.Count == 0)
		{
			return new float[(int)Math.Ceiling((phrase.durationMs + 120.0 + 300.0) * 44.1)];
		}
		if (notes.Count > 200)
		{
			throw new InvalidDataException("A SynthV STD phrase supports at most 200 notes.");
		}
		string payload = JsonSerializer.Serialize(new { notes });
		string audioPath = AudioPath(singer, payload);
		double[] target = StdOfflinePitch.Target(phrase);
		StdOfflinePitch.Controls controls = StdOfflinePitch.BuildControls(phrase, target.Length);
		StdOfflineAudio.TimingPoint[] timing = StdOfflineAudio.Timing(phrase, notes, 120.0);
		int[] holds = HoldSamples(phrase);
		Pause[] pauses = Pauses(phrase);
		string pitchedPath = PitchedAudioPath(audioPath, target, controls, timing, holds, pauses);
		phrase.AddCacheFile(audioPath);
		phrase.AddCacheFile(pitchedPath);
		if (File.Exists(pitchedPath))
		{
			return ReadAudio(pitchedPath);
		}
		if (toolsDir == null)
		{
			toolsDir = StdCreatorHost.BundledDirectory;
		}
		Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
		await Host.WaitAsync(token);
		try
		{
			if (File.Exists(pitchedPath))
			{
				return ReadAudio(pitchedPath);
			}
			bool rawCacheHit = File.Exists(audioPath);
			if (!rawCacheHit)
			{
				await StdCreatorHost.Render(toolsDir, singer.BankPath, audioPath, notes.ToArray(), token);
			}
			token.ThrowIfCancellationRequested();
			StdOfflinePitch.Analysis analysis;
			if (rawCacheHit)
			{
				(string, StdOfflinePitch.Analysis)? tuple = lastAnalysis;
				if (tuple.HasValue)
				{
					(string, StdOfflinePitch.Analysis) valueOrDefault = tuple.GetValueOrDefault();
					if (valueOrDefault.Item1 == audioPath)
					{
						analysis = valueOrDefault.Item2;
						goto IL_0378;
					}
				}
			}
			lastAnalysis = null;
			analysis = StdOfflinePitch.AnalyzeSource(ReadAudio(audioPath));
			if (analysis.ByteSize <= 33554432)
			{
				lastAnalysis = (audioPath, analysis);
			}
			goto IL_0378;
			IL_0378:
			token.ThrowIfCancellationRequested();
			float[] array = StdOfflinePitch.Apply(StdOfflinePitch.BlendHolds(StdOfflineAudio.Warp(analysis, timing), holds, controls), target, controls);
			if (array == analysis.Samples)
			{
				array = (float[])array.Clone();
			}
			int[] array2 = holds;
			foreach (int center in array2)
			{
				StdOfflineAudio.SmoothHoldLevel(array, center);
			}
			StdOfflineAudio.ShapeOutput(array, notes);
			Pause[] array3 = pauses;
			for (int i = 0; i < array3.Length; i++)
			{
				Pause pause = array3[i];
				int num = Math.Clamp(pause.Start, 0, array.Length);
				int num2 = Math.Clamp(pause.End, num, array.Length);
				if (num2 <= num)
				{
					continue;
				}
				Array.Clear(array, num, num2 - num);
				for (int j = 0; j < 132; j++)
				{
					if (num > j)
					{
						array[num - j - 1] *= (float)j / 132f;
					}
					if (num2 + j < array.Length)
					{
						array[num2 + j] *= (float)j / 132f;
					}
				}
			}
			token.ThrowIfCancellationRequested();
			string text = Path.ChangeExtension(pitchedPath, $"{Guid.NewGuid():N}.wav");
			try
			{
				Wave.WriteMono16Wav(text, array);
				File.Move(text, pitchedPath, overwrite: true);
			}
			finally
			{
				File.Delete(text);
			}
			return ReadAudio(pitchedPath);
		}
		finally
		{
			Host.Release();
		}
	}
}
