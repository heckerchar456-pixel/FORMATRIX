using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Serilog;

namespace OpenUtau.Core.Vocaloid;

public static class VocaloidRegistryScanner
{
	public static List<VocaloidVoicebankInfo> ScanAll()
	{
		List<VocaloidVoicebankInfo> list = new List<VocaloidVoicebankInfo>();
		HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			ScanWindowsRegistry(list, seenIds);
		}
		ScanStandardFilePaths(list, seenIds);
		return list;
	}

	private static void ScanWindowsRegistry(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds)
	{
		ScanVocaloid2Registry(list, seenIds, RegistryView.Registry32);
		ScanVocaloid2Registry(list, seenIds, RegistryView.Registry64);
		ScanVocaloid3Registry(list, seenIds, RegistryView.Registry32);
		ScanVocaloid3Registry(list, seenIds, RegistryView.Registry64);
		ScanVocaloid4Registry(list, seenIds, RegistryView.Registry32);
		ScanVocaloid4Registry(list, seenIds, RegistryView.Registry64);
		ScanVocaloid5Registry(list, seenIds, RegistryView.Registry64);
		ScanVocaloid5Registry(list, seenIds, RegistryView.Registry32);
	}

	private static void ScanVocaloid2Registry(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds, RegistryView view)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\VOCALOID2\\Database");
			if (registryKey2 == null)
			{
				return;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
				if (registryKey3 == null)
				{
					continue;
				}
				string name = (registryKey3.GetValue("VoiceName") as string) ?? (registryKey3.GetValue("Name") as string) ?? text;
				string text2 = (registryKey3.GetValue("Path") as string) ?? string.Empty;
				string lang = (registryKey3.GetValue("Language") as string) ?? "Japanese";
				if (string.IsNullOrEmpty(text2) || !Directory.Exists(text2))
				{
					continue;
				}
				string text3 = "v2_" + text;
				if (!seenIds.Contains(text3))
				{
					VocaloidVoicebankInfo vocaloidVoicebankInfo = CreateVoicebankInfo(text3, name, VocaloidVersion.Vocaloid2, text, text2, lang);
					if (vocaloidVoicebankInfo.IsValid)
					{
						list.Add(vocaloidVoicebankInfo);
						seenIds.Add(text3);
						Log.Information("[Vocaloid] Discovered VOCALOID2 voicebank: " + vocaloidVoicebankInfo.Name + " at " + vocaloidVoicebankInfo.InstallPath);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Debug(ex, "Failed scanning VOCALOID2 registry");
		}
	}

	private static void ScanVocaloid3Registry(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds, RegistryView view)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\VOCALOID3\\Components");
			if (registryKey2 == null)
			{
				return;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
				if (registryKey3 == null)
				{
					continue;
				}
				string name = (registryKey3.GetValue("Name") as string) ?? text;
				string text2 = (registryKey3.GetValue("Path") as string) ?? string.Empty;
				string lang = (registryKey3.GetValue("Language") as string) ?? "Japanese";
				if (string.IsNullOrEmpty(text2) || !Directory.Exists(text2))
				{
					continue;
				}
				string text3 = "v3_" + text;
				if (!seenIds.Contains(text3))
				{
					VocaloidVoicebankInfo vocaloidVoicebankInfo = CreateVoicebankInfo(text3, name, VocaloidVersion.Vocaloid3, text, text2, lang);
					if (vocaloidVoicebankInfo.IsValid)
					{
						list.Add(vocaloidVoicebankInfo);
						seenIds.Add(text3);
						Log.Information("[Vocaloid] Discovered VOCALOID3 voicebank: " + vocaloidVoicebankInfo.Name + " at " + vocaloidVoicebankInfo.InstallPath);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Debug(ex, "Failed scanning VOCALOID3 registry");
		}
	}

	private static void ScanVocaloid4Registry(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds, RegistryView view)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			string[] array = new string[3] { "SOFTWARE\\VOCALOID4\\DATABASE41", "SOFTWARE\\VOCALOID4\\DATABASE", "SOFTWARE\\VOCALOID4\\Components" };
			foreach (string name in array)
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey(name);
				if (registryKey2 == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
					if (registryKey3 == null)
					{
						continue;
					}
					string text2 = (registryKey3.GetValue("NAME") as string) ?? (registryKey3.GetValue("Name") as string) ?? text;
					string text3 = (registryKey3.GetValue("PATH") as string) ?? (registryKey3.GetValue("Path") as string) ?? string.Empty;
					string lang = (registryKey3.GetValue("Language") as string) ?? "Japanese";
					if (string.IsNullOrEmpty(text3) || !Directory.Exists(text3))
					{
						continue;
					}
					string text4 = "v4_" + text;
					if (!seenIds.Contains(text4))
					{
						VocaloidVoicebankInfo vocaloidVoicebankInfo = CreateVoicebankInfo(text4, text2, VocaloidVersion.Vocaloid4, text, text3, lang);
						vocaloidVoicebankInfo.HasXsy = true;
						vocaloidVoicebankInfo.HasGrowl = true;
						vocaloidVoicebankInfo.HasEvec = text2.Contains("V4X", StringComparison.OrdinalIgnoreCase);
						if (vocaloidVoicebankInfo.IsValid)
						{
							list.Add(vocaloidVoicebankInfo);
							seenIds.Add(text4);
							Log.Information($"[Vocaloid] Discovered VOCALOID4 voicebank: {vocaloidVoicebankInfo.Name} (ID: {text})");
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Debug(ex, "Failed scanning VOCALOID4 registry");
		}
	}

	private static void ScanVocaloid5Registry(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds, RegistryView view)
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\VOCALOID5\\Voice\\Components");
			if (registryKey2 != null)
			{
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text in subKeyNames)
				{
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text);
					if (registryKey3 == null)
					{
						continue;
					}
					string name = (registryKey3.GetValue("Name") as string) ?? (registryKey3.GetValue("BankName") as string) ?? text;
					string text2 = (registryKey3.GetValue("Path") as string) ?? string.Empty;
					string text3 = Path.Combine(text2, text);
					if (!Directory.Exists(text3) && Directory.Exists(text2))
					{
						text3 = text2;
					}
					if (!Directory.Exists(text3))
					{
						continue;
					}
					string text4 = "v5_" + text;
					if (!seenIds.Contains(text4))
					{
						VocaloidVoicebankInfo vocaloidVoicebankInfo = CreateVoicebankInfo(text4, name, VocaloidVersion.Vocaloid5, text, text3, "Japanese");
						vocaloidVoicebankInfo.HasXsy = true;
						vocaloidVoicebankInfo.HasGrowl = true;
						if (vocaloidVoicebankInfo.IsValid)
						{
							list.Add(vocaloidVoicebankInfo);
							seenIds.Add(text4);
							Log.Information($"[Vocaloid] Discovered VOCALOID5 voicebank: {vocaloidVoicebankInfo.Name} (ID: {text}) at {vocaloidVoicebankInfo.InstallPath}");
						}
					}
				}
			}
			string text5 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Yamaha\\VOCALOID5\\VoiceDB");
			if (Directory.Exists(text5))
			{
				ScanDirectoryForVocaloid(text5, VocaloidVersion.Vocaloid5, list, seenIds);
			}
		}
		catch (Exception ex)
		{
			Log.Debug(ex, "Failed scanning VOCALOID5 registry");
		}
	}

	private static void ScanStandardFilePaths(List<VocaloidVoicebankInfo> list, HashSet<string> seenIds)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86);
		foreach (var (text, fallbackVer) in new List<(string, VocaloidVersion)>
		{
			("C:\\Program Files (x86)\\VoiceDB", VocaloidVersion.Vocaloid3),
			("C:\\Program Files\\VoiceDB", VocaloidVersion.Vocaloid4),
			("C:\\Program Files\\Common Files\\VOCALOID5\\Voicelib", VocaloidVersion.Vocaloid5),
			(Path.Combine(folderPath, "VOCALOID5\\Voicelib"), VocaloidVersion.Vocaloid5),
			(Path.Combine(folderPath2, "VOCALOID5\\Voicelib"), VocaloidVersion.Vocaloid5),
			(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Yamaha\\VOCALOID5\\VoiceDB"), VocaloidVersion.Vocaloid5),
			(Path.Combine(folderPath2, "Yamaha\\VOCALOID3\\Components"), VocaloidVersion.Vocaloid3),
			(Path.Combine(folderPath2, "Yamaha\\VOCALOID4\\Components"), VocaloidVersion.Vocaloid4)
		})
		{
			if (Directory.Exists(text))
			{
				ScanDirectoryForVocaloid(text, fallbackVer, list, seenIds);
			}
		}
	}

	public static void ScanDirectoryForVocaloid(string rootDir, VocaloidVersion fallbackVer, List<VocaloidVoicebankInfo> list, HashSet<string> seenIds)
	{
		if (!Directory.Exists(rootDir))
		{
			return;
		}
		try
		{
			foreach (string item in Directory.EnumerateDirectories(rootDir))
			{
				string fileName = Path.GetFileName(item);
				string text = "dir_" + fileName;
				if (seenIds.Contains(text))
				{
					continue;
				}
				string[] files = Directory.GetFiles(item, "*.ddb", SearchOption.AllDirectories);
				if (files.Length == 0)
				{
					continue;
				}
				VocaloidVersion version = fallbackVer;
				if (fileName.Contains("V5", StringComparison.OrdinalIgnoreCase))
				{
					version = VocaloidVersion.Vocaloid5;
				}
				else if (fileName.Contains("V4", StringComparison.OrdinalIgnoreCase))
				{
					version = VocaloidVersion.Vocaloid4;
				}
				else if (fileName.Contains("V3", StringComparison.OrdinalIgnoreCase))
				{
					version = VocaloidVersion.Vocaloid3;
				}
				else if (fileName.Contains("V2", StringComparison.OrdinalIgnoreCase))
				{
					version = VocaloidVersion.Vocaloid2;
				}
				string text2 = fileName;
				if (fileName.Length == 16 && fileName.All((char c) => char.IsLetterOrDigit(c)))
				{
					text2 = fileName;
				}
				else
				{
					string[] directories = Directory.GetDirectories(item);
					for (int num = 0; num < directories.Length; num++)
					{
						string fileName2 = Path.GetFileName(directories[num]);
						if (fileName2.Length == 16 && fileName2.All((char c) => char.IsLetterOrDigit(c)))
						{
							text2 = fileName2;
							break;
						}
					}
					if (text2 == fileName && files.Length != 0)
					{
						string fileName3 = Path.GetFileName(Path.GetDirectoryName(files[0]) ?? "");
						if (fileName3.Length == 16 && fileName3.All((char c) => char.IsLetterOrDigit(c)))
						{
							text2 = fileName3;
						}
					}
				}
				VocaloidVoicebankInfo vocaloidVoicebankInfo = CreateVoicebankInfo(text, fileName, version, text2, item, "Japanese");
				if (vocaloidVoicebankInfo.IsValid)
				{
					list.Add(vocaloidVoicebankInfo);
					seenIds.Add(text);
					Log.Information($"[Vocaloid] Found voicebank in folder: {vocaloidVoicebankInfo.Name} ({vocaloidVoicebankInfo.Version}, ID: {vocaloidVoicebankInfo.ComponentId})");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Debug(ex, "Failed scanning folder " + rootDir);
		}
	}

	public static VocaloidVoicebankInfo CreateVoicebankInfo(string id, string name, VocaloidVersion version, string compId, string installPath, string lang)
	{
		VocaloidVoicebankInfo vocaloidVoicebankInfo = new VocaloidVoicebankInfo
		{
			Id = id,
			Name = name,
			Version = version,
			ComponentId = compId,
			InstallPath = installPath,
			Language = lang,
			HasXsy = (version >= VocaloidVersion.Vocaloid4),
			HasGrowl = (version >= VocaloidVersion.Vocaloid4),
			HasEvec = (version >= VocaloidVersion.Vocaloid4 && name.Contains("V4X", StringComparison.OrdinalIgnoreCase))
		};
		if (Directory.Exists(installPath))
		{
			string path = Path.Combine(installPath, "vocaloid.yaml");
			if (File.Exists(path))
			{
				try
				{
					string[] array = File.ReadAllLines(path);
					for (int i = 0; i < array.Length; i++)
					{
						string text = array[i].Trim();
						if (text.StartsWith("component_id:", StringComparison.OrdinalIgnoreCase))
						{
							string text2 = text.Substring("component_id:".Length).Trim(new char[3] { ' ', '"', '\'' });
							if (!string.IsNullOrEmpty(text2))
							{
								vocaloidVoicebankInfo.ComponentId = text2;
							}
						}
					}
				}
				catch
				{
				}
			}
			string[] files = Directory.GetFiles(installPath, "*.ddb", SearchOption.AllDirectories);
			string[] files2 = Directory.GetFiles(installPath, "*.ddi", SearchOption.AllDirectories);
			if (files.Length != 0)
			{
				vocaloidVoicebankInfo.DdbPath = files[0];
				string[] array = files;
				foreach (string text3 in array)
				{
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text3);
					vocaloidVoicebankInfo.Colors.Add(fileNameWithoutExtension);
					vocaloidVoicebankInfo.SubbankDdbPaths[fileNameWithoutExtension] = text3;
				}
			}
			if (files2.Length != 0)
			{
				vocaloidVoicebankInfo.DdiPath = files2[0];
				string[] array = files2;
				foreach (string text4 in array)
				{
					string fileNameWithoutExtension2 = Path.GetFileNameWithoutExtension(text4);
					vocaloidVoicebankInfo.SubbankDdiPaths[fileNameWithoutExtension2] = text4;
				}
			}
			string[] array2 = new string[5] { ".png", ".jpg", ".jpeg", ".bmp", ".ico" };
			foreach (string item in Directory.EnumerateFiles(installPath, "*.*", SearchOption.TopDirectoryOnly))
			{
				string value = Path.GetExtension(item).ToLowerInvariant();
				string text5 = Path.GetFileNameWithoutExtension(item).ToLowerInvariant();
				if (Array.IndexOf(array2, value) >= 0)
				{
					if (text5.Contains("icon") || text5.Contains("thumb") || text5.Contains("avatar"))
					{
						vocaloidVoicebankInfo.AvatarPath = item;
					}
					else if (text5.Contains("portrait") || text5.Contains("illust") || text5.Contains("char"))
					{
						vocaloidVoicebankInfo.PortraitPath = item;
					}
					else if (vocaloidVoicebankInfo.AvatarPath == null)
					{
						vocaloidVoicebankInfo.AvatarPath = item;
					}
				}
			}
		}
		return vocaloidVoicebankInfo;
	}
}
