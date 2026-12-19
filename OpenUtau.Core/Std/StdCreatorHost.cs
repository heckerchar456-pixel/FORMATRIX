using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

namespace OpenUtau.Core;

public static class StdCreatorHost
{
	public static string BundledDirectory => Path.Combine(AppContext.BaseDirectory, "StdOffline", "Creator");

	public static string Inspector => Path.Combine(BundledDirectory, "svdc2-cli.exe");

	internal static async Task Render(string creator, string bank, string output, StdCreatorImage.Note[] notes, CancellationToken token)
	{
		int num = notes.Length;
		if ((num < 1 || num > 200) ? true : false)
		{
			throw new InvalidDataException("Expected 1 to 200 STD notes.");
		}
		DirectoryInfo job = Directory.CreateTempSubdirectory("oustudio-std-");
		try
		{
			string resources = PrepareDictionary(Path.Combine(creator, "resources", "clf-data"), job.FullName, notes);
			string text = Path.Combine(job.FullName, "std-preview.exe");
			string wav = Path.Combine(job.FullName, "voice.wav");
			StdCreatorImage.Write(Path.Combine(creator, "utau2svdc2.exe"), text, bank, resources, wav, notes);
			ProcessStartInfo startInfo = new ProcessStartInfo(text)
			{
				WorkingDirectory = job.FullName,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			using Process process = Process.Start(startInfo) ?? throw new IOException("Could not start SynthV STD.");
			Task<string> stdout = process.StandardOutput.ReadToEndAsync();
			Task<string> stderr = process.StandardError.ReadToEndAsync();
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
			timeout.CancelAfter(TimeSpan.FromMinutes(3L));
			try
			{
				await process.WaitForExitAsync(timeout.Token);
			}
			catch (OperationCanceledException)
			{
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
				await process.WaitForExitAsync();
				token.ThrowIfCancellationRequested();
				throw new TimeoutException("SynthV STD rendering timed out.");
			}
			if (process.ExitCode != 0 || !File.Exists(wav) || new FileInfo(wav).Length <= 44)
			{
				object arg = process.ExitCode;
				throw new IOException($"SynthV STD preview failed (exit code {arg}).\n{await stderr}{await stdout}");
			}
			string text2 = Path.ChangeExtension(output, $"{Guid.NewGuid():N}.wav");
			try
			{
				File.Copy(wav, text2);
				File.Move(text2, output, overwrite: true);
			}
			finally
			{
				File.Delete(text2);
			}
		}
		finally
		{
			try
			{
				job.Delete(recursive: true);
			}
			catch (IOException ex2)
			{
				Log.Warning<string>((Exception)ex2, "Could not remove STD preview workspace {Path}", job.FullName);
			}
		}
	}

	private static string PrepareDictionary(string resources, string job, StdCreatorImage.Note[] notes)
	{
		for (int i = 0; i < notes.Length; i++)
		{
			StdCreatorImage.Note note = notes[i];
			if (note.phonemes == null || note.language == 0)
			{
				continue;
			}
			string text = string.Join(' ', note.phonemes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
			string text2 = StdPhonemizer.NameOf(note.language);
			string text3 = ((note.language == 1) ? "romaji" : "xsampa");
			string text4 = null;
			foreach (string item in File.ReadLines(Path.Combine(resources, text2 + "-" + text3 + "-dict.txt")))
			{
				string[] array = item.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (array.Length >= 2 && string.Equals(string.Join(' ', array, 1, array.Length - 1), text, StringComparison.Ordinal))
				{
					text4 = array[0];
					break;
				}
			}
			if (text4 == null && note.manual)
			{
				throw new InvalidDataException($"'{text}' does not match a {text2} syllable in the STD dictionary. Use one syllable per note.");
			}
			notes[i] = note with
			{
				lyric = (text4 ?? note.lyric),
				phonemes = null
			};
		}
		if (!Array.Exists(notes, (StdCreatorImage.Note note2) => note2.phonemes != null))
		{
			return resources;
		}
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		foreach (string item2 in File.ReadLines(Path.Combine(resources, "english-arpabet-phones.txt")))
		{
			string[] array2 = item2.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length >= 2)
			{
				Dictionary<string, bool> dictionary2 = dictionary;
				string key = array2[0];
				string text5 = array2[1];
				bool value = ((text5 == "vowel" || text5 == "diphthong") ? true : false);
				dictionary2[key] = value;
			}
		}
		string fullName = Directory.CreateDirectory(Path.Combine(job, "dictionary")).FullName;
		foreach (string item3 in Directory.EnumerateFiles(resources))
		{
			File.Copy(item3, Path.Combine(fullName, Path.GetFileName(item3)));
		}
		using StreamWriter streamWriter = new StreamWriter(Path.Combine(fullName, "cmudict-07b.txt"), append: true, Encoding.ASCII);
		for (int num = 0; num < notes.Length; num++)
		{
			string phonemes = notes[num].phonemes;
			if (phonemes == null)
			{
				continue;
			}
			List<string> list = new List<string>();
			bool flag = false;
			string[] array3 = StdPhonemizer.NormalizeEnglishHint(phonemes).ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			foreach (string text6 in array3)
			{
				Match match = Regex.Match(text6, "^([A-Z]+)([012]?)$");
				if (!match.Success || !dictionary.TryGetValue(match.Groups[1].Value, out var value2))
				{
					if (notes[num].manual)
					{
						throw new InvalidDataException("Unknown SynthV STD English phoneme: " + text6);
					}
					flag = true;
					break;
				}
				string value3 = match.Groups[2].Value;
				string value4 = match.Groups[1].Value;
				string text7;
				if (value2)
				{
					text7 = ((value3.Length == 0) ? "1" : value3);
				}
				else
				{
					text7 = "";
				}
				list.Add(value4 + text7);
			}
			if (!flag)
			{
				string text8 = $"zzoustd{(char)(ushort)(97 + num / 26)}{(char)(ushort)(97 + num % 26)}";
				streamWriter.WriteLine();
				streamWriter.WriteLine(text8.ToUpperInvariant() + "  " + string.Join(' ', list));
				notes[num] = notes[num] with
				{
					lyric = text8
				};
			}
		}
		return fullName;
	}
}
