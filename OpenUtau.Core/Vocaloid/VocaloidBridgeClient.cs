using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using NAudio.Wave;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public static class VocaloidBridgeClient
{
	private static readonly SemaphoreSlim renderLock = new SemaphoreSlim(1, 1);

	private static readonly Dictionary<string, string> KnownBankIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		{ "BHPEE2F2N2YK3HD2", "BHPEE2F2N2YK3HD2" },
		{ "Adachi_Rei_V5", "BHPEE2F2N2YK3HD2" },
		{ "VOCALOID Adachi_Rei_V5", "BHPEE2F2N2YK3HD2" },
		{ "BCNFC323LB2LZCD4", "BCNFC323LB2LZCD4" },
		{ "RIN_SP", "BCNFC323LB2LZCD4" },
		{ "Kagamine Rin SuperPack", "BCNFC323LB2LZCD4" },
		{ "BDGE8482FCTKTDBA", "BDGE8482FCTKTDBA" },
		{ "MEIKO_SP", "BDGE8482FCTKTDBA" },
		{ "MEIKO SuperPack", "BDGE8482FCTKTDBA" },
		{ "BFPL96P7GE3RWFC9", "BFPL96P7GE3RWFC9" },
		{ "LEN_SP", "BFPL96P7GE3RWFC9" },
		{ "Kagamine Len SuperPack", "BFPL96P7GE3RWFC9" },
		{ "BKHM79A8EHWSSKBB", "BKHM79A8EHWSSKBB" },
		{ "MIKU_SP", "BKHM79A8EHWSSKBB" },
		{ "Hatsune Miku SuperPack", "BKHM79A8EHWSSKBB" },
		{ "BKPLC9N7LH3RZKC8", "BKPLC9N7LH3RZKC8" },
		{ "KAITO_SP", "BKPLC9N7LH3RZKC8" },
		{ "KAITO SuperPack", "BKPLC9N7LH3RZKC8" },
		{ "BMMDDB7ZMLZH2MDE", "BMMDDB7ZMLZH2MDE" },
		{ "LUKA_SP", "BMMDDB7ZMLZH2MDE" },
		{ "Megurine Luka SuperPack", "BMMDDB7ZMLZH2MDE" },
		{ "BDHEBZG2KCWKYDC5", "BDHEBZG2KCWKYDC5" },
		{ "RIN_V4X_Warm", "BDHEBZG2KCWKYDC5" },
		{ "BKKP765AEHXWSKDB", "BKKP765AEHXWSKDB" },
		{ "RIN_V4X_Power_EVEC", "BKKP765AEHXWSKDB" },
		{ "Rin_V4", "BKKP765AEHXWSKDB" },
		{ "Kagamine Rin V4X", "BKKP765AEHXWSKDB" },
		{ "BLECA76YHKRGXLB7", "BLECA76YHKRGXLB7" },
		{ "RIN_V4X_Sweet", "BLECA76YHKRGXLB7" },
		{ "BXEPEDXAN5RW3XEL", "BXEPEDXAN5RW3XEL" },
		{ "Len_power", "BXEPEDXAN5RW3XEL" },
		{ "LEN_V4X_Power_EVEC", "BKPLC6S7LH3RZKC8" },
		{ "LEN_V4X_Cold", "BMGD88HZFLTHTMC7" },
		{ "LEN_V4X_Serious", "BKFFF663PHSL4KB6" },
		{ "Kagamine Len V4X", "BXEPEDXAN5RW3XEL" },
		{ "MIKU_V4X_Original_EVEC", "BCNFCY43LB2LZCD4" },
		{ "MIKU_V4X_Solid_EVEC", "BKGHF6Y5PHTN4KD6" },
		{ "MIKU_V4X_Soft_EVEC", "BFPL93T7GE3RWFC9" },
		{ "MIKU_V4X_Dark", "BHNME578NG2S3HD8" },
		{ "MIKU_V4X_Sweet", "BDGE8ZB2FCTKTDBA" },
		{ "Hatsune Miku V4X", "BKHM79A8EHWSSKBB" },
		{ "BLHP97PAGKSWWLDL", "BLHP97PAGKSWWLDL" },
		{ "Nekomura Iroha", "BLHP97PAGKSWWLDL" },
		{ "Nekomura_Iroha_V4", "BLHP97PAGKSWWLDL" },
		{ "Nekomura Iroha V4", "BLHP97PAGKSWWLDL" },
		{ "Nekomura_Iroha", "BLHP97PAGKSWWLDL" },
		{ "Iroha_Natural", "BLHP97PAGKSWWLDL" },
		{ "BMRFHBA3SLZL6ME4", "BMRFHBA3SLZL6ME4" },
		{ "Fukase_J_Normal", "BMRFHBA3SLZL6ME4" },
		{ "Fukase Normal", "BMRFHBA3SLZL6ME4" },
		{ "Fukase", "BMRFHBA3SLZL6ME4" },
		{ "Fukase_Japanese", "BMRFHBA3SLZL6ME4" },
		{ "Fukase Japanese", "BMRFHBA3SLZL6ME4" },
		{ "Fukase_SuperPack", "BMRFHBA3SLZL6ME4" },
		{ "Fukase SuperPack", "BMRFHBA3SLZL6ME4" },
		{ "BCRK83S6FBZPTCDK", "BCRK83S6FBZPTCDK" },
		{ "Fukase_J_Soft", "BCRK83S6FBZPTCDK" },
		{ "Fukase Soft", "BCRK83S6FBZPTCDK" },
		{ "BYHXELT8NXRS3YE3", "BYHXELT8NXRS3YE3" },
		{ "Fukase_E", "BYHXELT8NXRS3YE3" },
		{ "Fukase English", "BYHXELT8NXRS3YE3" },
		{ "Fukase_English", "BYHXELT8NXRS3YE3" },
		{ "BF4L93M7GE3RWFC9", "BF4L93M7GE3RWFC9" },
		{ "v4flower", "BF4L93M7GE3RWFC9" },
		{ "v4 flower", "BF4L93M7GE3RWFC9" },
		{ "vflower_v4", "BF4L93M7GE3RWFC9" }
	};

	public static string NormalizeVocaloidDsePhonemes(string phonemes)
	{
		if (!string.IsNullOrWhiteSpace(phonemes))
		{
			return VocaloidEnglishG2p.CleanStudioHint(phonemes, v7: true);
		}
		return phonemes;
	}

	public static string ResolveBankId(string singerId, string voicebankPath, string? color = null)
	{
		if (string.IsNullOrWhiteSpace(singerId))
		{
			singerId = string.Empty;
		}
		string[] array;
		if (!string.IsNullOrEmpty(voicebankPath) && Directory.Exists(voicebankPath))
		{
			string path = Path.Combine(voicebankPath, "vocaloid.yaml");
			if (File.Exists(path))
			{
				try
				{
					string text = null;
					string text2 = null;
					bool flag = false;
					array = File.ReadAllLines(path);
					foreach (string text3 in array)
					{
						string text4 = text3.Trim();
						if (text4.StartsWith("colors:", StringComparison.OrdinalIgnoreCase))
						{
							flag = true;
							continue;
						}
						if (flag)
						{
							if (!text3.StartsWith(" ") && !text3.StartsWith("\t"))
							{
								flag = false;
							}
							else if (!string.IsNullOrEmpty(color) && text4.StartsWith(color + ":", StringComparison.OrdinalIgnoreCase))
							{
								text = text4.Substring(color.Length + 1).Trim(new char[3] { ' ', '"', '\'' });
							}
						}
						if (!flag && text4.StartsWith("component_id:", StringComparison.OrdinalIgnoreCase))
						{
							text2 = text4.Substring("component_id:".Length).Trim(new char[3] { ' ', '"', '\'' });
						}
					}
					if (!string.IsNullOrEmpty(text))
					{
						return text;
					}
					if (string.IsNullOrEmpty(color) && !string.IsNullOrEmpty(text2))
					{
						return text2;
					}
				}
				catch
				{
				}
			}
		}
		if (!string.IsNullOrEmpty(color))
		{
			if (KnownBankIds.TryGetValue(color, out string value))
			{
				return value;
			}
			if (color.Length == 16 && color.All(char.IsLetterOrDigit))
			{
				return color;
			}
			if ((singerId + " " + voicebankPath).ToLowerInvariant().Contains("fukase"))
			{
				if (color.Equals("Soft", StringComparison.OrdinalIgnoreCase))
				{
					return "BCRK83S6FBZPTCDK";
				}
				if (color.Equals("Normal", StringComparison.OrdinalIgnoreCase))
				{
					return "BMRFHBA3SLZL6ME4";
				}
				if (color.Equals("English", StringComparison.OrdinalIgnoreCase))
				{
					return "BYHXELT8NXRS3YE3";
				}
			}
		}
		string text5 = singerId;
		array = new string[6] { "v2_", "v3_", "v4_", "v5_", "dir_", "custom_vocaloid_" };
		foreach (string text6 in array)
		{
			if (text5.StartsWith(text6, StringComparison.OrdinalIgnoreCase))
			{
				text5 = text5.Substring(text6.Length);
				break;
			}
		}
		if (KnownBankIds.TryGetValue(text5, out string value2))
		{
			return value2;
		}
		if (KnownBankIds.TryGetValue(singerId, out string value3))
		{
			return value3;
		}
		string fileName = Path.GetFileName(voicebankPath);
		if (KnownBankIds.TryGetValue(fileName, out string value4))
		{
			return value4;
		}
		if (text5.Length == 16 && text5.All(char.IsLetterOrDigit))
		{
			return text5;
		}
		if (singerId.Length == 16 && singerId.All(char.IsLetterOrDigit))
		{
			return singerId;
		}
		if (Directory.Exists(voicebankPath))
		{
			array = Directory.GetDirectories(voicebankPath);
			for (int i = 0; i < array.Length; i++)
			{
				string fileName2 = Path.GetFileName(array[i]);
				if (fileName2.Length == 16 && fileName2.All(char.IsLetterOrDigit))
				{
					return fileName2;
				}
			}
			string[] files = Directory.GetFiles(voicebankPath, "*.ddb", SearchOption.AllDirectories);
			if (files.Length != 0)
			{
				if (!string.IsNullOrEmpty(color))
				{
					string text7 = files.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(f).IndexOf(color, StringComparison.OrdinalIgnoreCase) >= 0);
					if (text7 != null)
					{
						string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text7);
						if (KnownBankIds.TryGetValue(fileNameWithoutExtension, out string value5))
						{
							return value5;
						}
					}
				}
				array = files;
				for (int i = 0; i < array.Length; i++)
				{
					string fileNameWithoutExtension2 = Path.GetFileNameWithoutExtension(array[i]);
					if (KnownBankIds.TryGetValue(fileNameWithoutExtension2, out string value6))
					{
						return value6;
					}
				}
				string fileName3 = Path.GetFileName(Path.GetDirectoryName(files[0]) ?? "");
				if (fileName3.Length == 16 && fileName3.All(char.IsLetterOrDigit))
				{
					return fileName3;
				}
			}
		}
		return text5;
	}

	public static void EnsureVoicebankRegistered(string bankId, string voicebankPath, string? color = null)
	{
		if (string.IsNullOrWhiteSpace(bankId) || string.IsNullOrWhiteSpace(voicebankPath) || !Directory.Exists(voicebankPath))
		{
			return;
		}
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86), "VoiceDB", "OpenUtau");
			string text2;
			using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\VOCALOID4\\DATABASE\\" + bankId))
			{
				text2 = registryKey?.GetValue("PATH") as string;
				if (!string.IsNullOrEmpty(text2) && Directory.Exists(text2))
				{
					string path = Path.Combine(text2, bankId);
					if ((!string.Equals(Path.GetFullPath(text2), text, StringComparison.OrdinalIgnoreCase) && !Path.GetFullPath(text2).Equals(Path.Combine(text, "Components"), StringComparison.OrdinalIgnoreCase)) || (Directory.Exists(path) && Directory.EnumerateFiles(path, "*.ddb").Take(2).Count() == 1))
					{
						return;
					}
				}
			}
			string[] files = Directory.GetFiles(voicebankPath, "*.ddb", SearchOption.AllDirectories);
			if (files.Length == 0)
			{
				return;
			}
			string text3 = (((string.IsNullOrWhiteSpace(color) || color.Equals("Default", StringComparison.OrdinalIgnoreCase)) && files.Length == 1) ? files[0] : files.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(f).Equals(color, StringComparison.OrdinalIgnoreCase)));
			if (text3 == null)
			{
				if (string.IsNullOrEmpty(text2))
				{
					return;
				}
				throw new InvalidDataException($"No DDB for voice color '{color}' ({bankId}).");
			}
			string directoryName = Path.GetDirectoryName(text3);
			string text4 = text;
			string text5 = Path.Combine(text4, bankId);
			string text6 = NativeComponentRoot(directoryName, bankId, text3);
			if (text6 != null)
			{
				text4 = text6;
				text5 = directoryName;
			}
			else if (Directory.EnumerateFiles(directoryName, "*.ddb").Take(2).Count() > 1 || IsDirectoryEntryPresent(text5))
			{
				text4 = Path.Combine(text, "Components");
				text5 = Path.Combine(text4, bankId);
				Directory.CreateDirectory(text5);
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text3);
				foreach (string item in Directory.EnumerateFiles(directoryName))
				{
					if (Path.GetFileNameWithoutExtension(item).Equals(fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase))
					{
						string text7 = Path.Combine(text5, Path.GetFileName(item));
						if (!File.Exists(text7) || new FileInfo(text7).Length != new FileInfo(item).Length)
						{
							string text8 = text7 + ".tmp";
							File.Copy(item, text8, overwrite: true);
							File.Move(text8, text7, overwrite: true);
						}
					}
				}
				if (!File.Exists(Path.Combine(text5, fileNameWithoutExtension + ".ddi")) || Directory.EnumerateFiles(text5, "*.ddb").Count() != 1)
				{
					throw new InvalidDataException("Component " + bankId + " does not contain an isolated DDB/DDI pair.");
				}
			}
			else
			{
				Directory.CreateDirectory(text4);
				try
				{
					Directory.CreateSymbolicLink(text5, directoryName);
				}
				catch (IOException)
				{
					Directory.CreateDirectory(text5);
					string fileNameWithoutExtension2 = Path.GetFileNameWithoutExtension(text3);
					foreach (string item2 in Directory.EnumerateFiles(directoryName))
					{
						if (Path.GetFileNameWithoutExtension(item2).Equals(fileNameWithoutExtension2, StringComparison.OrdinalIgnoreCase))
						{
							File.Copy(item2, Path.Combine(text5, Path.GetFileName(item2)), overwrite: true);
						}
					}
				}
			}
			using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\WOW6432Node\\VOCALOID4\\DATABASE\\" + bankId, writable: true);
			if (registryKey2 != null)
			{
				registryKey2.SetValue("NAME", "VOCALOID4 Library (" + bankId + ")", RegistryValueKind.String);
				registryKey2.SetValue("PATH", text4, RegistryValueKind.String);
				registryKey2.SetValue("INSTALLED", 1, RegistryValueKind.DWord);
				registryKey2.SetValue("TIME", "BHMN74F9ED86FKAB", RegistryValueKind.String);
				registryKey2.SetValue("DRP", "0B0032", RegistryValueKind.String);
				using RegistryKey registryKey3 = registryKey2.CreateSubKey("KEYS", writable: true);
				registryKey3?.SetValue("default", "5ab33dbfa3fba802633fe0bab5aaac35", RegistryValueKind.String);
				Log.Information("[Vocaloid] Auto-registered voicebank " + bankId + " at " + text5);
				return;
			}
		}
		catch (Exception ex2)
		{
			Log.Warning(ex2, "[Vocaloid] Failed auto-registering voicebank " + bankId);
			if (!string.IsNullOrEmpty(color))
			{
				throw new InvalidOperationException($"Could not prepare VOCALOID color '{color}' ({bankId}): {ex2.Message}", ex2);
			}
		}
	}

	internal static string? NativeComponentRoot(string directory, string bankId, string ddb)
	{
		if (!Path.GetFileName(directory).Equals(bankId, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.ChangeExtension(ddb, ".ddi")) || Directory.EnumerateFiles(directory, "*.ddb").Take(2).Count() != 1)
		{
			return null;
		}
		return Path.GetDirectoryName(directory);
	}

	private static bool IsDirectoryEntryPresent(string path)
	{
		string directoryName = Path.GetDirectoryName(path);
		if (Directory.Exists(directoryName))
		{
			return Directory.EnumerateFileSystemEntries(directoryName, Path.GetFileName(path)).Any();
		}
		return false;
	}

	internal static string? FindClassicDotnet(string kit)
	{
		string text = Path.Combine(kit, "dotnet", "dotnet.exe");
		if (File.Exists(text))
		{
			return text;
		}
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
		string text2 = Path.Combine(path, "dotnet.exe");
		string path2 = Path.Combine(path, "shared", "Microsoft.NETCore.App");
		if (!File.Exists(text2) || !Directory.Exists(path2) || !Directory.EnumerateDirectories(path2, "8.*").Any((string p) => File.Exists(Path.Combine(p, "coreclr.dll"))))
		{
			return null;
		}
		return text2;
	}

	public static string TestEngine(VocaloidEngineChoice choice, string? customDir = null)
	{
		try
		{
			if (choice == VocaloidEngineChoice.V7)
			{
				string dir = ((!string.IsNullOrWhiteSpace(customDir)) ? customDir : StudioEngineSettings.V7Path);
				if (!Directory.Exists(dir))
				{
					return "Not found: Directory '" + dir + "' does not exist.";
				}
				string[] array = new string[4] { "G2PAManager_ENG.dll", "VIS_DSE.dll", "VIS_Vocaloid.dll", "DSE.dll" };
				if (array.Where((string d) => File.Exists(Path.Combine(dir, d))).ToList().Count == 0)
				{
					return $"Missing dependencies in '{dir}'. (None of {string.Join(", ", array)} found).";
				}
				string text = FindExpressionLibrary(VocaloidEngineChoice.V7, "", dir);
				return (text == null) ? ("VOCALOID 7 libraries found at '" + dir + "', but Explib is missing or incomplete.") : $"VOCALOID 7 libraries found at '{dir}'. Classic-bank expression library: '{text}'.";
			}
			string text2 = ((!string.IsNullOrWhiteSpace(customDir)) ? customDir : StudioEngineSettings.V6Path);
			string text3 = FindClassicDotnet(text2) ?? FindClassicDotnet(Path.Combine(AppContext.BaseDirectory, "V6"));
			string text4 = Path.Combine(text2, "host", "V6Renderer.dll");
			if (!File.Exists(text4))
			{
				text4 = Path.Combine(AppContext.BaseDirectory, "V6", "host", "V6Renderer.dll");
			}
			string path = Path.Combine(text2, "host", "runtime", "win-x64");
			if (!Directory.Exists(path))
			{
				InlineArray5<string> buffer = default;
				buffer[0] = AppContext.BaseDirectory;
				buffer[1] = "V6";
				buffer[2] = "host";
				buffer[3] = "runtime";
				buffer[4] = "win-x64";
				path = Path.Combine(buffer);
			}
			if (!File.Exists(text4))
			{
				return "Error: V6Renderer.dll not found in '" + text2 + "'.";
			}
			if (!File.Exists(text3))
			{
				return "Error: dotnet.exe runtime not found in '" + text2 + "'.";
			}
			if (!Directory.Exists(path))
			{
				return "Error: native runtime win-x64 directory not found in '" + text2 + "'.";
			}
			return $"Verified: VOCALOID 6 host ready (runtime: {text3}, host: {text4}).";
		}
		catch (Exception ex)
		{
			return "Error: " + ex.Message;
		}
	}

	public static async Task<bool> RenderPhraseAsync(VocaloidRenderJob job, string targetWavPath, CancellationToken cancellationToken)
	{
		await renderLock.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			return await Task.Run(async () =>
			{
				cancellationToken.ThrowIfCancellationRequested();
				string phraseJson = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, $"voc_phrase_{Guid.NewGuid():N}.json");
				string pendingWav = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(targetWavPath)), $"voc_pending_{Guid.NewGuid():N}.wav");
				Directory.CreateDirectory(Path.GetDirectoryName(phraseJson));
				try
				{
					string text = new string[3]
					{
						StudioEngineSettings.V6Path,
						Path.Combine(SingletonBase<PathManager>.Inst.DataPath, "V6"),
						Path.Combine(AppContext.BaseDirectory, "V6")
					}.FirstOrDefault((string root) => FindClassicDotnet(root) != null && File.Exists(Path.Combine(root, "host", "V6Renderer.dll")) && Directory.Exists(Path.Combine(root, "host", "runtime", "win-x64")));
					if (text == null)
					{
						throw new DirectoryNotFoundException("Classic VOCALOID host kit missing. Set its folder in Settings → VOCALOID.");
					}
					string text2 = FindClassicDotnet(text);
					string text3 = Path.Combine(text, "host", "V6Renderer.dll");
					string text4 = Path.Combine(text, "host", "runtime", "win-x64");
					string text5 = FindExpressionLibrary(job.EngineChoice, text);
					if (text5 == null)
					{
						throw new DirectoryNotFoundException($"No VOCALOID {job.EngineChoice} expression library with expa2.ddb and expa2.ddi was found. Check Settings → VOCALOID.");
					}
					List<object> v6Controllers;
					if (File.Exists(text2) && File.Exists(text3) && Directory.Exists(text4))
					{
						string bankId = ((job.SingerId.Length == 16 && job.SingerId.All(char.IsAsciiLetterOrDigit)) ? job.SingerId : ResolveBankId(job.SingerId, job.VoicebankPath));
						EnsureVoicebankRegistered(bankId, job.VoicebankPath, job.VoiceColor);
						List<object> list = new List<object>();
						foreach (VocaloidNoteData note in job.Notes)
						{
							list.Add(new
							{
								startTick = (long)note.PositionTick,
								durationTick = (long)note.DurationTick,
								pitch = note.Tone,
								velocity = ((note.Velocity > 0) ? note.Velocity : 64),
								lyric = ((!string.IsNullOrWhiteSpace(note.Lyric)) ? note.Lyric : "あ"),
								phonemes = ((job.LanguageId == 1) ? NormalizeVocaloidDsePhonemes(note.Phoneme) : note.Phoneme),
								languageId = job.LanguageId
							});
						}
						v6Controllers = new List<object>();
						AddController("Dynamics", job.DynamicsCurve);
						AddController("Breathiness", job.BreathinessCurve);
						AddController("Brightness", job.BrightnessCurve);
						AddController("Clearness", job.ClearnessCurve);
						AddController("Growl", job.GrowlCurve);
						AddController("Character", job.GenderCurve, -64, 63);
						float[] pitch = null;
						long[] pitchTicks = null;
						double pitchIntervalMs = 0.0;
						if (job.Version >= 6)
						{
							pitch = job.Pitches;
							pitchTicks = job.PitchTicks;
							pitchIntervalMs = job.PitchIntervalMs;
						}
						else if (job.Pitches != null && job.Pitches.Length != 0 && job.PitchTicks != null && job.PitchTicks.Length == job.Pitches.Length && job.Notes.Count > 0)
						{
							v6Controllers.Add(new
							{
								name = "PitchBendSens",
								events = new List<object>
								{
									new
									{
										tick = 0L,
										value = 24
									}
								}
							});
							List<VocaloidNoteData> list2 = job.Notes.OrderBy((VocaloidNoteData n) => n.PositionTick).ToList();
							List<object> list3 = new List<object>();
							long num = -1L;
							int num2 = 0;
							for (int num3 = 0; num3 < job.Pitches.Length; num3++)
							{
								long num4 = job.PitchTicks[num3];
								float num5 = job.Pitches[num3];
								for (; num2 + 1 < list2.Count && num4 >= list2[num2 + 1].PositionTick; num2++)
								{
								}
								int tone = list2[num2].Tone;
								if (num4 < list2[num2].PositionTick && num2 > 0)
								{
									long num6 = list2[num2 - 1].PositionTick + list2[num2 - 1].DurationTick;
									long num7 = list2[num2].PositionTick;
									if (num4 < (num6 + num7) / 2)
									{
										tone = list2[num2 - 1].Tone;
									}
								}
								int value = (int)Math.Clamp(Math.Round((double)(num5 - (float)tone * 100f) * 3.412916666666667, MidpointRounding.AwayFromZero), -8192.0, 8191.0);
								if (num4 <= num)
								{
									num4 = num + 1;
								}
								num = num4;
								list3.Add(new
								{
									tick = num4,
									value = value
								});
							}
							if (list3.Count > 0)
							{
								v6Controllers.Add(new
								{
									name = "PitchBend",
									events = list3
								});
							}
						}
						var value2 = new
						{
							tempoBpm = ((job.Tempo > 0.0) ? job.Tempo : 120.0),
							languageId = job.LanguageId,
							notes = list,
							pitch = pitch,
							pitchTicks = pitchTicks,
							pitchIntervalMs = pitchIntervalMs,
							controllers = ((v6Controllers.Count > 0) ? v6Controllers : null)
						};
						File.WriteAllText(phraseJson, JsonSerializer.Serialize(value2));
						ProcessStartInfo processStartInfo = new ProcessStartInfo
						{
							FileName = text2,
							WorkingDirectory = (Path.GetDirectoryName(text3) ?? AppContext.BaseDirectory),
							UseShellExecute = false,
							RedirectStandardOutput = true,
							RedirectStandardError = true,
							CreateNoWindow = true
						};
						string[] array = new string[10] { text3, "--render", "--bank-id", bankId, "--native-dir", text4, "--phrase", phraseJson, "--output", pendingWav };
						foreach (string item in array)
						{
							processStartInfo.ArgumentList.Add(item);
						}
						if (text5 != null)
						{
							processStartInfo.ArgumentList.Add("--expression-library");
							processStartInfo.ArgumentList.Add(text5);
						}
						await RunRenderHostAsync(processStartInfo, pendingWav, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
						cancellationToken.ThrowIfCancellationRequested();
						File.Move(pendingWav, targetWavPath, overwrite: true);
						Log.Information<string, string>("[Vocaloid] Rendered bank {BankId} to {Path}", bankId, targetWavPath);
						return true;
					}
					throw new InvalidDataException("VOCALOID host is unavailable for " + job.SingerId + ".");
					void AddController(string name, List<VocaloidCurvePoint> curve, int min = 0, int max = 127)
					{
						if (curve != null && curve.Count != 0)
						{
							List<object> list4 = new List<object>();
							long num9 = -1L;
							foreach (VocaloidCurvePoint item2 in curve)
							{
								long num10 = (long)Math.Round(item2.TimeMs * 0.96, MidpointRounding.AwayFromZero);
								if (num10 <= num9)
								{
									num10 = num9 + 1;
								}
								list4.Add(new
								{
									tick = num10,
									value = (int)Math.Clamp(item2.Value, min, max)
								});
								num9 = num10;
							}
							if (list4.Count > 0)
							{
								v6Controllers.Add(new
								{
									name = name,
									events = list4
								});
							}
						}
					}
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					Log.Error(ex, "Failed to render Vocaloid phrase via DSE host.");
					throw;
				}
				finally
				{
					string[] array = new string[2] { phraseJson, pendingWav };
					foreach (string path in array)
					{
						try
						{
							File.Delete(path);
						}
						catch (IOException)
						{
						}
						catch (UnauthorizedAccessException)
						{
						}
					}
				}
			}, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			renderLock.Release();
		}
	}

	internal static string? FindExpressionLibrary(VocaloidEngineChoice choice, string kit, string? v7Directory = null)
	{
		if (v7Directory == null)
		{
			v7Directory = StudioEngineSettings.V7Path;
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
		IEnumerable<string> enumerable = new string[2]
		{
			Path.Combine(kit, "Explib"),
			Path.Combine(folderPath, "VOCALOID6", "Explib")
		};
		IEnumerable<string> enumerable2 = new string[3]
		{
			Path.Combine(v7Directory, "Explib"),
			Path.Combine(v7Directory, "..", "Explib"),
			Path.Combine(folderPath, "VOCALOID7", "Explib")
		};
		return (choice switch
		{
			VocaloidEngineChoice.V6 => enumerable, 
			VocaloidEngineChoice.V7 => enumerable2, 
			_ => enumerable.Concat(enumerable2), 
		}).Where(Path.IsPathFullyQualified).Select(Path.GetFullPath).FirstOrDefault((string path) => File.Exists(Path.Combine(path, "expa2.ddb")) && File.Exists(Path.Combine(path, "expa2.ddi")));
	}

	private static async Task RunRenderHostAsync(ProcessStartInfo startInfo, string output, CancellationToken token)
	{
		using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the VOCALOID host.");
		Task<string> stdout = process.StandardOutput.ReadToEndAsync();
		Task<string> stderr = process.StandardError.ReadToEndAsync();
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
		deadline.CancelAfter(TimeSpan.FromSeconds(60L));
		try
		{
			await process.WaitForExitAsync(deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
			InlineArray2<Task<string>> buffer = default;
			buffer[0] = stdout;
			buffer[1] = stderr;
			await Task.WhenAll<string>(buffer).WaitAsync(deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
			}
			catch (InvalidOperationException)
			{
			}
			token.ThrowIfCancellationRequested();
			throw new TimeoutException("VOCALOID host did not finish within 60 seconds.");
		}
		token.ThrowIfCancellationRequested();
		if (process.ExitCode != 0)
		{
			object arg = process.ExitCode;
			throw new InvalidDataException($"VOCALOID host exited with code {arg}: {await stderr}\n{await stdout}");
		}
		WaveFileReader val = new WaveFileReader(output);
		try
		{
			if (val.SampleCount == 0L)
			{
				throw new InvalidDataException("VOCALOID host returned an empty WAV.");
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}
}
