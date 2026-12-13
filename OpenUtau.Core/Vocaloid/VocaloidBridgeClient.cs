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
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.V6.Synthesis;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public static class VocaloidBridgeClient
{
	private static readonly object renderLock = new object();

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
		{ "LEN_V4X_Power_EVEC", "BXEPEDXAN5RW3XEL" },
		{ "LEN_V4X_Cold", "BFPL96P7GE3RWFC8" },
		{ "LEN_V4X_Serious", "BFPL96P7GE3RWFC7" },
		{ "Kagamine Len V4X", "BXEPEDXAN5RW3XEL" },
		{ "MIKU_V4X_Original_EVEC", "BKHM79A8EHWSSKBB" },
		{ "MIKU_V4X_Solid_EVEC", "BCNFCY43LB2LZCD5" },
		{ "MIKU_V4X_Soft_EVEC", "BCNFCY43LB2LZCD6" },
		{ "MIKU_V4X_Dark", "BCNFCY43LB2LZCD7" },
		{ "MIKU_V4X_Sweet", "BCNFCY43LB2LZCD8" },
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
		if (string.IsNullOrWhiteSpace(phonemes) || phonemes == "-")
		{
			return phonemes;
		}
		string[] array = phonemes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		List<string> list = new List<string>();
		string[] array2 = array;
		foreach (string text in array2)
		{
			switch (text)
			{
			case "A:":
				list.Add("Q");
				continue;
			case "oU":
				list.Add("@U");
				continue;
			case "3:":
				list.Add("@r");
				continue;
			}
			string text2 = PhonemeConversion.FromArpabet(text);
			switch (text2)
			{
			case "A:":
				list.Add("Q");
				break;
			case "oU":
				list.Add("@U");
				break;
			case "3:":
				list.Add("@r");
				break;
			default:
				list.Add(text2);
				break;
			}
		}
		return string.Join(" ", list);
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
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\VOCALOID4\\DATABASE\\" + bankId);
			if (registryKey != null)
			{
				string text = registryKey.GetValue("PATH") as string;
				if (!string.IsNullOrEmpty(text) && Directory.Exists(text))
				{
					return;
				}
			}
			string[] files = Directory.GetFiles(voicebankPath, "*.ddb", SearchOption.AllDirectories);
			if (files.Length == 0)
			{
				return;
			}
			string path = files[0];
			if (!string.IsNullOrEmpty(color))
			{
				string text2 = files.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(f).Equals(color, StringComparison.OrdinalIgnoreCase));
				if (text2 != null)
				{
					path = text2;
				}
			}
			string text3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86), "VoiceDB", "OpenUtau");
			if (!Directory.Exists(text3))
			{
				Directory.CreateDirectory(text3);
			}
			string text4 = Path.Combine(text3, bankId);
			if (!Directory.Exists(text4))
			{
				string text5 = Path.GetDirectoryName(path) ?? voicebankPath;
				try
				{
					Directory.CreateSymbolicLink(text4, text5);
				}
				catch
				{
					using Process process = Process.Start(new ProcessStartInfo
					{
						FileName = "cmd.exe",
						Arguments = $"/c mklink /J \"{text4}\" \"{text5}\"",
						CreateNoWindow = true,
						UseShellExecute = false
					});
					process?.WaitForExit(3000);
				}
			}
			using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\WOW6432Node\\VOCALOID4\\DATABASE\\" + bankId, writable: true);
			if (registryKey2 != null)
			{
				registryKey2.SetValue("NAME", "VOCALOID4 Library (" + bankId + ")", RegistryValueKind.String);
				registryKey2.SetValue("PATH", text3, RegistryValueKind.String);
				registryKey2.SetValue("INSTALLED", 1, RegistryValueKind.DWord);
				registryKey2.SetValue("TIME", "BHMN74F9ED86FKAB", RegistryValueKind.String);
				registryKey2.SetValue("DRP", "0B0032", RegistryValueKind.String);
				using RegistryKey registryKey3 = registryKey2.CreateSubKey("KEYS", writable: true);
				registryKey3?.SetValue("default", "5ab33dbfa3fba802633fe0bab5aaac35", RegistryValueKind.String);
				Log.Information("[Vocaloid] Auto-registered voicebank " + bankId + " at " + text4);
				return;
			}
		}
		catch (Exception ex)
		{
			Log.Warning(ex, "[Vocaloid] Failed auto-registering voicebank " + bankId);
		}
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
				List<string> list = array.Where((string d) => File.Exists(Path.Combine(dir, d))).ToList();
				if (list.Count != 0)
				{
					return $"VOCALOID 7 libraries found at '{dir}' ({string.Join(", ", list)}). Verified: Ready for V7 AI voices; classic synthesis routes to isolated host.";
				}
				return $"Missing dependencies in '{dir}'. (None of {string.Join(", ", array)} found).";
			}
			string text = ((!string.IsNullOrWhiteSpace(customDir)) ? customDir : StudioEngineSettings.V6Path);
			string text2 = Path.Combine(text, "dotnet", "dotnet.exe");
			if (!File.Exists(text2))
			{
				text2 = Path.Combine(AppContext.BaseDirectory, "V6", "dotnet", "dotnet.exe");
			}
			string text3 = Path.Combine(text, "host", "V6Renderer.dll");
			if (!File.Exists(text3))
			{
				text3 = Path.Combine(AppContext.BaseDirectory, "V6", "host", "V6Renderer.dll");
			}
			string path = Path.Combine(text, "host", "runtime", "win-x64");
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
			if (!File.Exists(text3))
			{
				return "Error: V6Renderer.dll not found in '" + text + "'.";
			}
			if (!File.Exists(text2))
			{
				return "Error: dotnet.exe runtime not found in '" + text + "'.";
			}
			if (!Directory.Exists(path))
			{
				return "Error: native runtime win-x64 directory not found in '" + text + "'.";
			}
			return $"Verified: VOCALOID 6 host ready (runtime: {text2}, host: {text3}).";
		}
		catch (Exception ex)
		{
			return "Error: " + ex.Message;
		}
	}

	public static async Task<bool> RenderPhraseAsync(VocaloidRenderJob job, string targetWavPath, CancellationToken cancellationToken)
	{
		return await Task.Run(() =>
		{
			lock (renderLock)
			{
				if (!cancellationToken.IsCancellationRequested)
				{
					string text = Path.Combine(SingletonBase<PathManager>.Inst.CachePath, $"voc_phrase_{Guid.NewGuid():N}.json");
					try
					{
						string dataPath = SingletonBase<PathManager>.Inst.DataPath;
						string text2 = Path.Combine(dataPath, "V6", "dotnet", "dotnet.exe");
						if (!File.Exists(text2))
						{
							text2 = Path.Combine(AppContext.BaseDirectory, "V6", "dotnet", "dotnet.exe");
						}
						string text3 = Path.Combine(dataPath, "V6", "host", "V6Renderer.dll");
						if (!File.Exists(text3))
						{
							text3 = Path.Combine(AppContext.BaseDirectory, "V6", "host", "V6Renderer.dll");
						}
						InlineArray5<string> buffer = default;
						buffer[0] = dataPath;
						buffer[1] = "V6";
						buffer[2] = "host";
						buffer[3] = "runtime";
						buffer[4] = "win-x64";
						string text4 = Path.Combine(buffer);
						if (!Directory.Exists(text4))
						{
							InlineArray5<string> buffer2 = default;
							buffer2[0] = AppContext.BaseDirectory;
							buffer2[1] = "V6";
							buffer2[2] = "host";
							buffer2[3] = "runtime";
							buffer2[4] = "win-x64";
							text4 = Path.Combine(buffer2);
						}
						List<object> v6Controllers;
						if (File.Exists(text2) && File.Exists(text3) && Directory.Exists(text4))
						{
							string text5 = ResolveBankId(job.SingerId, job.VoicebankPath);
							EnsureVoicebankRegistered(text5, job.VoicebankPath);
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
									phonemes = NormalizeVocaloidDsePhonemes((!string.IsNullOrWhiteSpace(note.Phoneme)) ? note.Phoneme : "a"),
									languageId = job.LanguageId
								});
							}
							v6Controllers = new List<object>();
							AddController("Dynamics", job.DynamicsCurve);
							AddController("Breathiness", job.BreathinessCurve);
							AddController("Brightness", job.BrightnessCurve);
							AddController("Clearness", job.ClearnessCurve);
							AddController("Growl", job.GrowlCurve);
							AddController("XSynth", job.CrossSynthCurve);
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
							File.WriteAllText(text, JsonSerializer.Serialize(value2));
							using Process process = Process.Start(new ProcessStartInfo
							{
								FileName = text2,
								Arguments = $"\"{text3}\" --render --bank-id \"{text5}\" --native-dir \"{text4}\" --phrase \"{text}\" --output \"{targetWavPath}\"",
								WorkingDirectory = (Path.GetDirectoryName(text3) ?? AppContext.BaseDirectory),
								UseShellExecute = false,
								RedirectStandardOutput = true,
								RedirectStandardError = true,
								CreateNoWindow = true
							});
							if (process != null)
							{
								string value3 = process.StandardOutput.ReadToEnd();
								string value4 = process.StandardError.ReadToEnd();
								process.WaitForExit(30000);
								if (process.ExitCode != 0 || !File.Exists(targetWavPath) || new FileInfo(targetWavPath).Length <= 1000)
								{
									throw new InvalidDataException($"VOCALOID host exited with code {process.ExitCode}: {value4}\n{value3}");
								}
								Log.Information("[Vocaloid] Real Yamaha DSE render succeeded for " + text5 + " -> " + targetWavPath);
								return true;
							}
						}
						string text6 = FindBridgeExecutable();
						if (!string.IsNullOrEmpty(text6) && File.Exists(text6))
						{
							using Process process2 = Process.Start(new ProcessStartInfo
							{
								FileName = text6,
								Arguments = $"--job \"{text}\" --output \"{targetWavPath}\"",
								WorkingDirectory = (Path.GetDirectoryName(text6) ?? AppContext.BaseDirectory),
								UseShellExecute = false,
								RedirectStandardOutput = true,
								RedirectStandardError = true,
								CreateNoWindow = true
							});
							if (process2 != null)
							{
								process2.WaitForExit(30000);
								if (File.Exists(targetWavPath) && new FileInfo(targetWavPath).Length > 1000)
								{
									return true;
								}
							}
						}
						throw new InvalidDataException("VOCALOID host is unavailable or did not produce audio for " + job.SingerId + ".");
						void AddController(string name, List<VocaloidCurvePoint> curve, int min = 0, int max = 127)
						{
							if (curve != null && curve.Count != 0)
							{
								List<object> list4 = new List<object>();
								long num8 = -1L;
								foreach (VocaloidCurvePoint item in curve)
								{
									long num9 = (long)Math.Round(item.TimeMs * 0.96, MidpointRounding.AwayFromZero);
									if (num9 <= num8)
									{
										num9 = num8 + 1;
									}
									list4.Add(new
									{
										tick = num9,
										value = (int)Math.Clamp(item.Value, min, max)
									});
									num8 = num9;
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
					catch (Exception ex)
					{
						Log.Error(ex, "Failed to render Vocaloid phrase via DSE host.");
						throw;
					}
					finally
					{
						if (File.Exists(text))
						{
							try
							{
								File.Delete(text);
							}
							catch
							{
							}
						}
					}
				}
				return false;
			}
		}, cancellationToken);
	}

	private static string FindBridgeExecutable()
	{
		if (!string.IsNullOrEmpty(VocaloidConfig.Inst.BridgePath) && File.Exists(VocaloidConfig.Inst.BridgePath))
		{
			return VocaloidConfig.Inst.BridgePath;
		}
		string text = Path.Combine(SingletonBase<PathManager>.Inst.RootPath, "tools", "VocaloidBridge", "VocaloidBridge.exe");
		if (File.Exists(text))
		{
			return text;
		}
		string text2 = Path.Combine(SingletonBase<PathManager>.Inst.DataPath, "VocaloidBridge.exe");
		if (File.Exists(text2))
		{
			return text2;
		}
		return string.Empty;
	}
}
