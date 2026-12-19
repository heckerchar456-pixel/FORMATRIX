using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.V6.Synthesis;
using OpenUtau.Core.VXBeta;

namespace OpenUtau.Core.V6;

public static class V6Changer
{
	private static readonly ConcurrentDictionary<string, V6ChangerSynth> engines = new ConcurrentDictionary<string, V6ChangerSynth>();

	public const int MaxShiftSemitones = 24;

	public static async Task<float[]> ConvertAsync(V6Singer singer, float[] samples, int sampleRate, int? npIdx, float pitchShiftCents, CancellationToken cancellation)
	{
		singer.EnsureLoaded();
		singer.Config.Validate();
		Directory.CreateDirectory(SingletonBase<PathManager>.Inst.CachePath);
		string cache = CachePath(singer, samples, sampleRate, npIdx, pitchShiftCents);
		if (!File.Exists(cache))
		{
			V6ChangerSynth engine = Engine(singer, npIdx);
			float[] array = await Task.Run(() => engine.Convert(samples, sampleRate, pitchShiftCents), cancellation);
			cancellation.ThrowIfCancellationRequested();
			string text = cache + ".tmp";
			WaveFileWriter val = new WaveFileWriter(text, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1));
			try
			{
				val.WriteSamples(array, 0, array.Length);
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			File.Move(text, cache, overwrite: true);
			return array;
		}
		WaveStream val2 = Wave.OpenFile(cache);
		try
		{
			return Wave.GetSamples(WaveExtensionMethods.ToSampleProvider((IWaveProvider)(object)val2));
		}
		finally
		{
			((IDisposable)val2)?.Dispose();
		}
	}

	private static V6ChangerSynth Engine(V6Singer singer, int? npIdx)
	{
		ConcurrentDictionary<string, V6ChangerSynth> concurrentDictionary = engines;
		string[] array = new string[5]
		{
			singer.Location,
			"|",
			singer.ModelFingerprint(),
			"|",
			null
		};
		int? num = npIdx;
		array[4] = num.ToString();
		return concurrentDictionary.GetOrAdd(string.Concat(array), (string _) =>
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(singer.Location, "bank.json")));
			JsonElement property = jsonDocument.RootElement.GetProperty("Components\\" + singer.Config.bank_id);
			string text = property.GetProperty("PModelName").GetString();
			string text2 = (property.TryGetProperty("TModelName", out var value) ? value.GetString() : text);
			VXBetaVocoder vocoder = (singer.Omnivocal ? VXBetaVocoder.Load(Path.Combine(singer.ModelDirectory, "3c42c3cdd40e6d27b41f8c0804728d76")) : null);
			return new V6ChangerSynth(V6ModelFile.Load(Path.Combine(singer.ModelDirectory, text2 + ".vtb2")), V6ModelFile.Load(Path.Combine(singer.ModelDirectory, "VOCALOID6.vpn2")), npIdx ?? property.GetProperty("NPIdx").GetInt32(), vocoder);
		});
	}

	public static async Task<string> ConvertWavePartAsync(UWavePart part, V6Singer singer, int? speaker, int shiftSemitones, CancellationToken cancellation)
	{
		await part.Peaks;
		float[] array = part.Samples ?? throw new InvalidDataException("Audio file could not be loaded: " + part.FilePath);
		float[] array2 = new float[array.Length / part.channels];
		for (int i = 0; i < array2.Length; i++)
		{
			float num = 0f;
			for (int j = 0; j < part.channels; j++)
			{
				num += array[i * part.channels + j];
			}
			array2[i] = num / (float)part.channels;
		}
		int? num2;
		if (speaker.HasValue)
		{
			int valueOrDefault = speaker.GetValueOrDefault();
			num2 = V6Speakers.NPIdx(singer, valueOrDefault);
		}
		else
		{
			num2 = null;
		}
		int? npIdx = num2;
		float[] array3 = await ConvertAsync(singer, array2, part.sampleRate, npIdx, (float)shiftSemitones * 100f, cancellation);
		string directoryName = Path.GetDirectoryName(part.FilePath);
		string text = ((shiftSemitones == 0) ? "" : $" {shiftSemitones:+0;-0}");
		string text2;
		if (speaker.HasValue)
		{
			int valueOrDefault2 = speaker.GetValueOrDefault();
			text2 = $" #{valueOrDefault2}";
		}
		else
		{
			text2 = "";
		}
		string text3 = text2;
		string text4 = string.Concat(new string[6]
		{
			Path.GetFileNameWithoutExtension(part.FilePath),
			" (",
			string.Concat(singer.Name.Split(Path.GetInvalidFileNameChars())),
			text3,
			text,
			")"
		});
		string text5 = Path.Combine(directoryName, text4 + ".wav");
		int num3 = 2;
		while (File.Exists(text5))
		{
			text5 = Path.Combine(directoryName, $"{text4} {num3}.wav");
			num3++;
		}
		WaveFileWriter val = new WaveFileWriter(text5, WaveFormat.CreateIeeeFloatWaveFormat(part.sampleRate, 1));
		try
		{
			val.WriteSamples(array3, 0, array3.Length);
			return text5;
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static string CachePath(V6Singer singer, float[] samples, int sampleRate, int? npIdx, float pitchShiftCents)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		Encoding uTF = Encoding.UTF8;
		string[] array = new string[9]
		{
			singer.Location,
			singer.Version,
			singer.ModelFingerprint(),
			Yaml.DefaultSerializer.Serialize(singer.Config),
			null,
			null,
			null,
			null,
			null
		};
		int? num = npIdx;
		array[4] = num.ToString();
		array[5] = "|";
		array[6] = sampleRate.ToString();
		array[7] = "|";
		array[8] = pitchShiftCents.ToString();
		incrementalHash.AppendData(uTF.GetBytes(string.Concat(array)));
		incrementalHash.AppendData(MemoryMarshal.AsBytes(samples.AsSpan()));
		return Path.Combine(SingletonBase<PathManager>.Inst.CachePath, "v6vc-r2-" + Convert.ToHexString(incrementalHash.GetHashAndReset()) + ".wav");
	}
}
