using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

namespace OpenUtau.Core.OpenSv;

public static class SfpkInstaller
{
	public enum ConflictKind
	{
		SingerVersion,
		Model
	}

	public enum ConflictChoice
	{
		Skip,
		Overwrite
	}

	public sealed record Conflict(string Id, ConflictKind Kind, string Label, string Description);

	public sealed record VoicePackage(string Archive, string? Entry, string Name, string Author, string Version, string DirectoryName, string ConfigurationHash, string ContentHash, IReadOnlyDictionary<string, string> Models, bool IsModelPack, IReadOnlyDictionary<string, string> PackedModels)
	{
		public string Display
		{
			get
			{
				if (!IsModelPack)
				{
					return Name + " " + Version;
				}
				return $"{Name} {Version} ({PackedModels.Count} models)";
			}
		}

		public string[] MissingModels
		{
			get
			{
				if (!IsModelPack && Models.Count != 0)
				{
					return OpenSvSinger.MissingModels(Models).ToArray();
				}
				return Array.Empty<string>();
			}
		}
	}

	public sealed record InstallResult(int Installed, int AlreadyInstalled, string[] MissingModels, int ModelsImported, int Replaced = 0, int Skipped = 0);

	private sealed class PackageArchive : IDisposable
	{
		private readonly ZipArchive outer;

		private readonly MemoryStream? buffer;

		private readonly ZipArchive? nested;

		public ZipArchive Archive { get; }

		public PackageArchive(ZipArchive outer, MemoryStream? buffer = null, ZipArchive? nested = null)
		{
			this.outer = outer;
			this.buffer = buffer;
			this.nested = nested;
			Archive = nested ?? outer;
		}

		public void Dispose()
		{
			nested?.Dispose();
			buffer?.Dispose();
			outer.Dispose();
		}
	}

	private sealed record PendingVoice(string Stage, string Destination, bool Replace);

	private sealed record PendingModel(string Stage, string Destination, bool Replace);

	private sealed record AppliedChange(string Destination, string? Backup, bool IsDirectory);

	private const long MaxPackage = 536870912L;

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);

	private static readonly string[] VoiceAssetNames = new string[7] { "info.nofs", "config.json", "profile.png", "background.png", "g2p.json", "license.txt", "license.md" };

	public static bool IsPackage(string path)
	{
		switch (Path.GetExtension(path).ToLowerInvariant())
		{
		case ".sfpk":
		case ".sfpks":
		case ".svpk":
			return true;
		default:
			return false;
		}
	}

	public static IReadOnlyList<VoicePackage> Preview(string path, CancellationToken token = default(CancellationToken))
	{
		if (!IsPackage(path))
		{
			throw new InvalidDataException("Select a .sfpk, .sfpks or .svpk archive");
		}
		using ZipArchive zipArchive = OpenSvPackageArchive.Open(File.OpenRead(path));
		ValidateArchive(zipArchive);
		List<VoicePackage> list = new List<VoicePackage>();
		if (!Path.GetExtension(path).Equals(".sfpks", StringComparison.OrdinalIgnoreCase))
		{
			list.AddRange(ReadAllPackages(path, null, zipArchive));
		}
		else
		{
			foreach (ZipArchiveEntry item in zipArchive.Entries.Where((ZipArchiveEntry e) => e.FullName.EndsWith(".sfpk", StringComparison.OrdinalIgnoreCase) || e.FullName.EndsWith(".svpk", StringComparison.OrdinalIgnoreCase)))
			{
				token.ThrowIfCancellationRequested();
				using MemoryStream source = ReadEntry(item, 536870912L);
				using ZipArchive archive = OpenSvPackageArchive.Open(source);
				ValidateArchive(archive);
				list.AddRange(ReadAllPackages(path, item.FullName, archive));
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("No voice packages found");
		}
		IGrouping<(string, string, string), VoicePackage>[] array = (from v in list
			where !v.IsModelPack
			group v by (v.Name.ToUpperInvariant(), v.Author.ToUpperInvariant(), v.Version.ToUpperInvariant())).ToArray();
		IGrouping<(string, string, string), VoicePackage>[] array2 = array;
		foreach (IGrouping<(string, string, string), VoicePackage> source2 in array2)
		{
			if (source2.Select((VoicePackage v) => v.ContentHash).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
			{
				throw new InvalidDataException("The package set contains different copies of the same singer/version: " + source2.First().Display);
			}
		}
		VoicePackage[] array3 = array.SelectMany((IGrouping<(string, string, string), VoicePackage> g) => g).Concat(list.Where((VoicePackage v) => v.IsModelPack && v.PackedModels.Count > 0)).OrderBy((VoicePackage v) => v.Name, StringComparer.Ordinal)
			.ToArray();
		if (array3.Length == 0)
		{
			throw new InvalidDataException("Package contains only a refresh marker, with no voices or models");
		}
		return array3;
	}

	private static List<VoicePackage> ReadAllPackages(string archivePath, string? entry, ZipArchive archive)
	{
		List<ZipArchiveEntry> list = archive.Entries.Where((ZipArchiveEntry e) => ArchivePath(e).EndsWith(".nofs", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			if (archive.Entries.Any((ZipArchiveEntry e) => e.FullName.EndsWith(".dnni", StringComparison.OrdinalIgnoreCase)))
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (ZipArchiveEntry item in archive.Entries.Where((ZipArchiveEntry e) => e.FullName.EndsWith(".dnni", StringComparison.OrdinalIgnoreCase)))
				{
					string text = PackedModelId(item);
					if (OpenSvSinger.IsSafeModelId(text))
					{
						string family = PackedModelFamily(item, new Dictionary<string, string>());
						dictionary[ModelKey(family, text)] = text;
					}
				}
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(archivePath);
				return new List<VoicePackage>
				{
					new VoicePackage(archivePath, entry, fileNameWithoutExtension, "OpenSV", "1.0", "models-" + Guid.NewGuid().ToString("N").Substring(0, 8), "models", "models", new Dictionary<string, string>(), IsModelPack: true, dictionary)
				};
			}
			throw new InvalidDataException("Package lacks info.nofs");
		}
		List<VoicePackage> list2 = new List<VoicePackage>();
		foreach (IGrouping<string, ZipArchiveEntry> item2 in list.GroupBy((ZipArchiveEntry e) =>
		{
			string text2 = ArchivePath(e);
			int num = text2.LastIndexOf('/');
			return (num < 0) ? "" : text2.Substring(0, num);
		}))
		{
			List<ZipArchiveEntry> list3 = item2.ToList();
			ZipArchiveEntry zipArchiveEntry = list3.FirstOrDefault((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).Equals("info.nofs", StringComparison.OrdinalIgnoreCase));
			if (zipArchiveEntry == null)
			{
				zipArchiveEntry = list3.FirstOrDefault((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).Equals("voice.nofs", StringComparison.OrdinalIgnoreCase));
			}
			if (zipArchiveEntry == null)
			{
				List<ZipArchiveEntry> list4 = list3.Where((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).StartsWith("info.", StringComparison.OrdinalIgnoreCase)).OrderByDescending((ZipArchiveEntry e) =>
				{
					string text2 = Path.GetFileName(ArchivePath(e)).Substring("info.".Length);
					if (text2.EndsWith(".nofs", StringComparison.OrdinalIgnoreCase))
					{
						text2 = text2.Substring(0, text2.Length - ".nofs".Length);
					}
					return VersionKey(text2);
				}).ToList();
				if (list4.Count > 0)
				{
					zipArchiveEntry = list4[0];
				}
			}
			if (zipArchiveEntry != null)
			{
				try
				{
					list2.Add(ReadPackage(archivePath, entry, archive, zipArchiveEntry));
				}
				catch (Exception ex)
				{
					Log.Warning<string, string>(ex, "Failed to read voice package candidate {Candidate} in {Archive}", zipArchiveEntry.FullName, archivePath);
				}
			}
			foreach (ZipArchiveEntry item3 in list3)
			{
				if (item3 == zipArchiveEntry)
				{
					continue;
				}
				string fileName = Path.GetFileName(ArchivePath(item3));
				if (!fileName.Equals("info.nofs", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("voice.nofs", StringComparison.OrdinalIgnoreCase) && !fileName.StartsWith("info.", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						list2.Add(ReadPackage(archivePath, entry, archive, item3));
					}
					catch (Exception ex2)
					{
						Log.Warning<string, string>(ex2, "Failed to read voice package candidate {Candidate} in {Archive}", item3.FullName, archivePath);
					}
				}
			}
		}
		if (list2.Count == 0 && list.Count > 0)
		{
			list2.Add(ReadPackage(archivePath, entry, archive, list[0]));
		}
		return list2;
	}

	public static (long Version, int Stable, long Beta, string Text) VersionKey(string version)
	{
		Match match = Regex.Match(version, "^(\\d+)(?:b(\\d+))?$");
		if (!match.Success || !long.TryParse(match.Groups[1].Value, out var result))
		{
			return (Version: 0L, Stable: 0, Beta: 0L, Text: version);
		}
		long result2;
		return (Version: result, Stable: (!match.Groups[2].Success) ? 1 : 0, Beta: (match.Groups[2].Success && long.TryParse(match.Groups[2].Value, out result2)) ? result2 : 0, Text: version);
	}

	private static VoicePackage ReadPackage(string archivePath, string? entry, ZipArchive archive, ZipArchiveEntry? candidateNofs = null)
	{
		Dictionary<string, ZipArchiveEntry> dictionary = VoiceAssets(archive, candidateNofs);
		using JsonDocument jsonDocument = ReadVoiceEntry(dictionary["info.nofs"]);
		JsonElement rootElement = jsonDocument.RootElement;
		string text = (rootElement.TryGetProperty("name", out var value) ? (value.GetString() ?? "") : "");
		if (string.IsNullOrWhiteSpace(text))
		{
			text = Path.GetFileNameWithoutExtension(ArchivePath(dictionary["info.nofs"]));
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			text = "OpenSV Voice";
		}
		string author = (rootElement.TryGetProperty("vendor", out var value2) ? (value2.GetString() ?? "") : "");
		string text2 = (rootElement.TryGetProperty("version", out var value3) ? value3.ToString() : "1.0");
		if (string.IsNullOrWhiteSpace(text2))
		{
			text2 = "1.0";
		}
		bool flag = !rootElement.TryGetProperty("language", out var value4) && text == "Refresh";
		if (!flag && value4.ValueKind == JsonValueKind.String)
		{
			try
			{
				OpenSvPhones.Get(value4.GetString());
			}
			catch
			{
			}
		}
		Dictionary<string, string> dictionary2;
		try
		{
			dictionary2 = ((flag || (rootElement.TryGetProperty("embedded", out var value5) && value5.ValueKind == JsonValueKind.True)) ? new Dictionary<string, string>() : OpenSvSinger.ReadModelReferences(rootElement));
		}
		catch
		{
			dictionary2 = new Dictionary<string, string>();
		}
		Dictionary<string, string> dictionary3 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (ZipArchiveEntry item in archive.Entries.Where((ZipArchiveEntry e) => e.FullName.EndsWith(".dnni", StringComparison.OrdinalIgnoreCase)))
		{
			string text3 = PackedModelId(item);
			if (OpenSvSinger.IsSafeModelId(text3))
			{
				string family = PackedModelFamily(item, dictionary2);
				dictionary3[ModelKey(family, text3)] = text3;
			}
		}
		string text4 = Regex.Replace(text, "[^\\p{L}\\p{N}._-]", "_").Trim('.');
		if (text4.Length == 0)
		{
			text4 = "voice";
		}
		string text5 = Convert.ToHexString(HashEntry(dictionary["info.nofs"], CancellationToken.None)).ToLowerInvariant();
		string contentHash = HashVoiceEntries(archive, dictionary["info.nofs"]);
		return new VoicePackage(archivePath, entry, text, author, text2, text4.Substring(0, Math.Min(60, text4.Length)) + "-" + text5.Substring(0, 12), text5, contentHash, dictionary2, flag, dictionary3);
	}

	public static async Task<IReadOnlyList<Conflict>> FindConflictsAsync(IReadOnlyList<VoicePackage> voices, CancellationToken token = default(CancellationToken))
	{
		await Gate.WaitAsync(token);
		try
		{
			return await Task.Run(() => FindConflicts(voices, token), token);
		}
		finally
		{
			Gate.Release();
		}
	}

	private static IReadOnlyList<Conflict> FindConflicts(IReadOnlyList<VoicePackage> voices, CancellationToken token)
	{
		Dictionary<string, Conflict> dictionary = new Dictionary<string, Conflict>(StringComparer.OrdinalIgnoreCase);
		OpenSvSinger[] source = OpenSvSinger.FindAll().OfType<OpenSvSinger>().ToArray();
		foreach (VoicePackage voice in voices.Where((VoicePackage v) => !v.IsModelPack))
		{
			token.ThrowIfCancellationRequested();
			OpenSvSinger[] array = source.Where((OpenSvSinger s) => SameVersion(s, voice)).ToArray();
			if (array.Length != 0 && !array.Any((OpenSvSinger s) => string.Equals(HashVoiceDirectory(s.Location), voice.ContentHash, StringComparison.OrdinalIgnoreCase)))
			{
				OpenSvSinger openSvSinger = array[0];
				string text = VoiceConflictId(voice);
				dictionary[text] = new Conflict(text, ConflictKind.SingerVersion, voice.Name + " " + voice.Version, $"{voice.Name} {voice.Version} by {voice.Author} is already installed at {openSvSinger.Location}. Replacing it keeps the installed singer ID.");
			}
		}
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (VoicePackage voice2 in voices)
		{
			token.ThrowIfCancellationRequested();
			using PackageArchive packageArchive = OpenArchive(voice2);
			ValidatePreview(voice2, packageArchive.Archive);
			foreach (ZipArchiveEntry item in packageArchive.Archive.Entries.Where((ZipArchiveEntry e) => e.FullName.EndsWith(".dnni", StringComparison.OrdinalIgnoreCase)))
			{
				token.ThrowIfCancellationRequested();
				string id = PackedModelId(item);
				if (!OpenSvSinger.IsSafeModelId(id))
				{
					throw new InvalidDataException("Invalid packed model identifier");
				}
				string family = PackedModelFamily(item, voice2.Models);
				string text2 = ModelKey(family, id);
				byte[] array2 = HashEntry(item, token);
				if (dictionary2.TryGetValue(text2, out var value))
				{
					if (!((ReadOnlySpan<byte>)value.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array2))
					{
						throw new InvalidDataException("The package set contains different model files with the same model ID: " + text2);
					}
					continue;
				}
				dictionary2.Add(text2, array2);
				string text3 = ModelPath(family, id);
				if (File.Exists(text3) && !EqualEntry(item, text3))
				{
					string text4 = ModelConflictId(family, id);
					dictionary[text4] = new Conflict(text4, ConflictKind.Model, text2, "The installed model " + text2 + " has different contents. Replacing it may affect every installed voice that uses this model ID.");
				}
			}
		}
		return dictionary.Values.OrderBy((Conflict c) => c.Kind).ThenBy((Conflict c) => c.Label, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	public static async Task<InstallResult> InstallAsync(IReadOnlyList<VoicePackage> voices, IReadOnlyDictionary<string, ConflictChoice>? choices = null, IProgress<string>? progress = null, CancellationToken token = default(CancellationToken))
	{
		await Gate.WaitAsync(token);
		try
		{
			return await Task.Run(() => Install(voices, choices ?? new Dictionary<string, ConflictChoice>(), progress, token), token);
		}
		finally
		{
			Gate.Release();
		}
	}

	private static InstallResult Install(IReadOnlyList<VoicePackage> voices, IReadOnlyDictionary<string, ConflictChoice> choices, IProgress<string>? progress, CancellationToken token)
	{
		Dictionary<string, Conflict> dictionary = FindConflicts(voices, token).ToDictionary((Conflict c) => c.Id, StringComparer.OrdinalIgnoreCase);
		foreach (Conflict value2 in dictionary.Values)
		{
			if (!choices.ContainsKey(value2.Id))
			{
				throw new InvalidOperationException("An OpenSV install conflict has no selected action: " + value2.Label);
			}
		}
		Directory.CreateDirectory(OpenSvSinger.VoicesPath);
		Directory.CreateDirectory(OpenSvSinger.ModelsPath);
		string text = Path.Combine(Path.GetDirectoryName(OpenSvSinger.VoicesPath), ".opensv-install");
		string text2 = Path.Combine(Path.GetDirectoryName(OpenSvSinger.ModelsPath), ".opensv-install");
		Directory.CreateDirectory(text);
		Directory.CreateDirectory(text2);
		string text3 = Path.Combine(text, Guid.NewGuid().ToString("N"));
		string text4 = Path.Combine(text2, Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text3);
		Directory.CreateDirectory(text4);
		List<AppliedChange> applied = new List<AppliedChange>();
		List<string> list = new List<string>();
		long current2 = 0L;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			OpenSvSinger[] source = OpenSvSinger.FindAll().OfType<OpenSvSinger>().ToArray();
			List<PendingVoice> list2 = new List<PendingVoice>();
			List<VoicePackage> list3 = new List<VoicePackage>();
			HashSet<string> skippedVoiceHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (VoicePackage voice in voices.Where((VoicePackage v) => !v.IsModelPack).DistinctBy((VoicePackage v) => v.ContentHash))
			{
				token.ThrowIfCancellationRequested();
				OpenSvSinger[] array = source.Where((OpenSvSinger s) => SameVersion(s, voice)).ToArray();
				if (array.FirstOrDefault((OpenSvSinger s) => string.Equals(HashVoiceDirectory(s.Location), voice.ContentHash, StringComparison.OrdinalIgnoreCase)) != null)
				{
					num++;
					continue;
				}
				string text5 = Path.Combine(OpenSvSinger.VoicesPath, voice.DirectoryName);
				bool flag = false;
				if (array.Length != 0)
				{
					string key = VoiceConflictId(voice);
					if (choices[key] == ConflictChoice.Skip)
					{
						num2++;
						skippedVoiceHashes.Add(voice.ContentHash);
						continue;
					}
					text5 = (array.FirstOrDefault((OpenSvSinger s) => IsUnder(OpenSvSinger.VoicesPath, s.Location)) ?? throw new InvalidDataException("The installed singer path is outside its managed directory")).Location;
					flag = true;
				}
				if (Directory.Exists(text5) && !flag)
				{
					throw new InvalidDataException("An unrelated voice already uses the generated install directory: " + text5);
				}
				string stage = Path.Combine(text3, voice.ContentHash);
				list2.Add(new PendingVoice(stage, text5, flag));
				list3.Add(voice);
			}
			Dictionary<string, PendingModel> dictionary2 = new Dictionary<string, PendingModel>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = list3.Select((VoicePackage v) => v.ContentHash).ToHashSet(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet4 = voices.Where((VoicePackage v) => !v.IsModelPack && !skippedVoiceHashes.Contains(v.ContentHash)).SelectMany((VoicePackage v) => v.Models.Select((KeyValuePair<string, string> m) => ModelKey(m.Key, m.Value))).ToHashSet(StringComparer.OrdinalIgnoreCase);
			foreach (VoicePackage voice2 in voices)
			{
				token.ThrowIfCancellationRequested();
				bool flag2 = !voice2.IsModelPack && skippedVoiceHashes.Contains(voice2.ContentHash);
				if (flag2 && !voice2.PackedModels.Keys.Any(hashSet4.Contains))
				{
					continue;
				}
				progress?.Report(voice2.Display);
				using PackageArchive packageArchive = OpenArchive(voice2);
				ValidatePreview(voice2, packageArchive.Archive);
				if (!voice2.IsModelPack && hashSet2.Contains(voice2.ContentHash) && hashSet3.Add(voice2.ContentHash))
				{
					string text6 = Path.Combine(text3, voice2.ContentHash);
					Directory.CreateDirectory(text6);
					foreach (KeyValuePair<string, ZipArchiveEntry> item2 in FindVoiceAssets(packageArchive.Archive, voice2))
					{
						token.ThrowIfCancellationRequested();
						ZipArchiveEntry value = item2.Value;
						string target = Path.Combine(text6, item2.Key);
						current2 = AddExtractedSize(current2, value);
						CopyEntry(value, target, token);
					}
					string text7 = Path.Combine(text6, "info.nofs");
					if (!File.Exists(text7))
					{
						string text8 = Directory.EnumerateFiles(text6, "*.nofs").FirstOrDefault();
						if (text8 != null)
						{
							File.Copy(text8, text7, overwrite: true);
						}
					}
					new OpenSvSinger(text7);
				}
				foreach (ZipArchiveEntry item3 in packageArchive.Archive.Entries.Where((ZipArchiveEntry e) => e.FullName.EndsWith(".dnni", StringComparison.OrdinalIgnoreCase)))
				{
					token.ThrowIfCancellationRequested();
					string text9 = PackedModelId(item3);
					if (!OpenSvSinger.IsSafeModelId(text9))
					{
						throw new InvalidDataException("Invalid packed model identifier");
					}
					string text10 = PackedModelFamily(item3, voice2.Models);
					string key2 = ModelKey(text10, text9);
					if ((flag2 && !hashSet4.Contains(key2)) || (!voice2.PackedModels.ContainsKey(key2) && !voice2.Models.Any((KeyValuePair<string, string> m) => ModelKey(m.Key, m.Value).Equals(key2, StringComparison.OrdinalIgnoreCase))))
					{
						continue;
					}
					current2 = AddExtractedSize(current2, item3);
					string text11 = Path.Combine(text4, text10, text9 + ".dnni");
					Directory.CreateDirectory(Path.GetDirectoryName(text11));
					if (!File.Exists(text11))
					{
						CopyEntry(item3, text11, token);
					}
					else if (!EqualFiles(text11, item3))
					{
						throw new InvalidDataException("The package set contains different model files with the same model ID: " + key2);
					}
					ValidateModel(text11);
					string text12 = ModelPath(text10, text9);
					bool flag3 = File.Exists(text12) && !EqualFiles(text11, text12);
					if (flag3 && choices[ModelConflictId(text10, text9)] == ConflictChoice.Skip)
					{
						if (hashSet.Add(key2))
						{
							num2++;
						}
					}
					else if ((!File.Exists(text12) | flag3) && !dictionary2.ContainsKey(key2))
					{
						dictionary2.Add(key2, new PendingModel(text11, text12, flag3));
					}
				}
			}
			HashSet<string> source2 = (from c in dictionary.Values
				where c.Kind == ConflictKind.Model && choices[c.Id] == ConflictChoice.Skip
				select c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
			HashSet<string> skippedModelKeys = source2.Select((string id) => id.Substring("model:".Length)).ToHashSet(StringComparer.OrdinalIgnoreCase);
			HashSet<string> voiceDependenciesBlocked = (from voicePackage in list3
				where voicePackage.Models.Any((KeyValuePair<string, string> m) => skippedModelKeys.Contains(ModelKey(m.Key, m.Value)))
				select voicePackage.ContentHash).ToHashSet(StringComparer.OrdinalIgnoreCase);
			if (voiceDependenciesBlocked.Count > 0)
			{
				PendingVoice[] array2 = list2.Where((PendingVoice p) => voiceDependenciesBlocked.Contains(Path.GetFileName(p.Stage))).ToArray();
				foreach (PendingVoice item in array2)
				{
					list2.Remove(item);
				}
				num2 += voiceDependenciesBlocked.Count;
				skippedVoiceHashes.UnionWith(voiceDependenciesBlocked);
			}
			foreach (PendingVoice item4 in list2)
			{
				token.ThrowIfCancellationRequested();
				if (!Directory.Exists(item4.Stage))
				{
					throw new InvalidDataException("Staged voice package is missing");
				}
				string text13 = Path.Combine(item4.Stage, "info.nofs");
				if (!File.Exists(text13))
				{
					string text14 = Directory.EnumerateFiles(item4.Stage, "*.nofs").FirstOrDefault();
					if (text14 != null)
					{
						File.Copy(text14, text13, overwrite: true);
					}
				}
				new OpenSvSinger(text13);
			}
			token.ThrowIfCancellationRequested();
			foreach (PendingModel value3 in dictionary2.Values)
			{
				ApplyChange(value3.Stage, value3.Destination, isDirectory: false, value3.Replace, applied, list);
				num3++;
				if (value3.Replace)
				{
					num4++;
				}
			}
			foreach (PendingVoice item5 in list2)
			{
				ApplyChange(item5.Stage, item5.Destination, isDirectory: true, item5.Replace, applied, list);
				if (item5.Replace)
				{
					num4++;
				}
			}
			foreach (string item6 in list)
			{
				TryDeleteBackup(item6);
			}
			string[] missingModels = voices.Where((VoicePackage v) => !v.IsModelPack && !skippedVoiceHashes.Contains(v.ContentHash)).SelectMany((VoicePackage v) => v.MissingModels).Distinct()
				.Order()
				.ToArray();
			return new InstallResult(Enumerable.Count(list2, (PendingVoice p) => !p.Replace), num, missingModels, num3, num4, num2);
		}
		catch
		{
			Rollback(applied);
			throw;
		}
		finally
		{
			CleanupStage(text, text3);
			CleanupStage(text2, text4);
		}
	}

	public static async Task<int> ImportModelsAsync(string directory, CancellationToken token = default(CancellationToken))
	{
		await Gate.WaitAsync(token);
		try
		{
			return await Task.Run(() =>
			{
				List<(string, string)> list = new List<(string, string)>();
				string[] families = OpenSvSinger.Families;
				foreach (string text in families)
				{
					string path = Path.Combine(directory, text);
					if (Directory.Exists(path))
					{
						foreach (string item in from file in Directory.EnumerateFiles(path)
							where Path.GetExtension(file).Equals(".dnni", StringComparison.OrdinalIgnoreCase)
							select file)
						{
							token.ThrowIfCancellationRequested();
							if (OpenSvSinger.IsSafeModelId(Path.GetFileNameWithoutExtension(item)))
							{
								ValidateModel(item);
								string text2 = ModelPath(text, Path.GetFileNameWithoutExtension(item));
								if (File.Exists(text2))
								{
									if (!EqualFiles(item, text2))
									{
										throw new InvalidDataException("Model identifier collision: " + text2);
									}
								}
								else
								{
									list.Add((item, text2));
								}
							}
						}
					}
				}
				foreach (var item2 in list)
				{
					token.ThrowIfCancellationRequested();
					Directory.CreateDirectory(Path.GetDirectoryName(item2.Item2));
					string text3 = item2.Item2 + "." + Guid.NewGuid().ToString("N") + ".tmp";
					try
					{
						File.Copy(item2.Item1, text3);
						token.ThrowIfCancellationRequested();
						File.Move(text3, item2.Item2);
					}
					finally
					{
						if (File.Exists(text3))
						{
							File.Delete(text3);
						}
					}
				}
				return list.Count;
			}, token);
		}
		finally
		{
			Gate.Release();
		}
	}

	private static string VoiceConflictId(VoicePackage voice)
	{
		return "voice:" + voice.ContentHash;
	}

	private static string ModelConflictId(string family, string id)
	{
		return "model:" + ModelKey(family, id);
	}

	private static string HashVoiceEntries(ZipArchive archive, ZipArchiveEntry? candidateNofs = null)
	{
		Dictionary<string, ZipArchiveEntry> dictionary = VoiceAssets(archive, candidateNofs);
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		string[] voiceAssetNames = VoiceAssetNames;
		foreach (string text in voiceAssetNames)
		{
			dictionary.TryGetValue(text, out var value);
			AppendVoiceFileHash(incrementalHash, text, value?.Open());
		}
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
	}

	private static string HashVoiceDirectory(string directory)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		string[] voiceAssetNames = VoiceAssetNames;
		foreach (string text in voiceAssetNames)
		{
			string path = Path.Combine(directory, text);
			AppendVoiceFileHash(incrementalHash, text, File.Exists(path) ? File.OpenRead(path) : null);
		}
		return Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
	}

	private static string ArchivePath(ZipArchiveEntry entry)
	{
		return entry.FullName.Replace('\\', '/');
	}

	private static string PackedModelId(ZipArchiveEntry entry)
	{
		return Path.GetFileNameWithoutExtension(ArchivePath(entry));
	}

	private static Dictionary<string, ZipArchiveEntry> VoiceAssets(ZipArchive archive, ZipArchiveEntry? candidateNofs = null)
	{
		ZipArchiveEntry zipArchiveEntry = candidateNofs;
		if (zipArchiveEntry == null)
		{
			List<ZipArchiveEntry> source = archive.Entries.Where((ZipArchiveEntry e) => ArchivePath(e).EndsWith(".nofs", StringComparison.OrdinalIgnoreCase)).ToList();
			zipArchiveEntry = source.FirstOrDefault((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).Equals("info.nofs", StringComparison.OrdinalIgnoreCase));
			if (zipArchiveEntry == null)
			{
				zipArchiveEntry = source.FirstOrDefault((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).Equals("voice.nofs", StringComparison.OrdinalIgnoreCase));
			}
			if (zipArchiveEntry == null)
			{
				zipArchiveEntry = source.Where((ZipArchiveEntry e) => Path.GetFileName(ArchivePath(e)).StartsWith("info.", StringComparison.OrdinalIgnoreCase)).OrderByDescending((ZipArchiveEntry e) =>
				{
					string text2 = Path.GetFileName(ArchivePath(e)).Substring("info.".Length);
					if (text2.EndsWith(".nofs", StringComparison.OrdinalIgnoreCase))
					{
						text2 = text2.Substring(0, text2.Length - ".nofs".Length);
					}
					return VersionKey(text2);
				}).FirstOrDefault();
			}
			if (zipArchiveEntry == null)
			{
				zipArchiveEntry = source.FirstOrDefault();
			}
		}
		if (zipArchiveEntry == null)
		{
			throw new InvalidDataException("Package lacks info.nofs");
		}
		string text;
		string path = (text = ArchivePath(zipArchiveEntry));
		int length = Path.GetFileName(path).Length;
		string prefix = text.Substring(0, text.Length - length);
		Dictionary<string, ZipArchiveEntry> dictionary = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal) { ["info.nofs"] = zipArchiveEntry };
		string fileName = Path.GetFileName(path);
		if (!fileName.Equals("info.nofs", StringComparison.OrdinalIgnoreCase))
		{
			dictionary[fileName] = zipArchiveEntry;
		}
		ZipArchiveEntry zipArchiveEntry2 = archive.Entries.FirstOrDefault((ZipArchiveEntry e) => ArchivePath(e).Equals(prefix + "config.json", StringComparison.OrdinalIgnoreCase));
		if (zipArchiveEntry2 == null)
		{
			zipArchiveEntry2 = archive.Entries.FirstOrDefault((ZipArchiveEntry e) => ArchivePath(e).Equals(prefix + "package-config", StringComparison.OrdinalIgnoreCase) || ArchivePath(e).Equals(prefix + "package-config.json", StringComparison.OrdinalIgnoreCase) || ArchivePath(e).Equals(prefix + "package.json", StringComparison.OrdinalIgnoreCase) || ArchivePath(e).Equals(prefix + "pkg.json", StringComparison.OrdinalIgnoreCase));
		}
		if (zipArchiveEntry2 != null)
		{
			dictionary["config.json"] = zipArchiveEntry2;
		}
		string[] voiceAssetNames = VoiceAssetNames;
		foreach (string name in voiceAssetNames)
		{
			if (name != "info.nofs" && name != "config.json")
			{
				ZipArchiveEntry zipArchiveEntry3 = archive.Entries.FirstOrDefault((ZipArchiveEntry e) => ArchivePath(e).Equals(prefix + name, StringComparison.OrdinalIgnoreCase));
				if (zipArchiveEntry3 != null)
				{
					dictionary[name] = zipArchiveEntry3;
				}
			}
		}
		return dictionary;
	}

	private static Dictionary<string, ZipArchiveEntry> FindVoiceAssets(ZipArchive archive, VoicePackage voice)
	{
		ZipArchiveEntry candidateNofs = archive.Entries.FirstOrDefault((ZipArchiveEntry e) => ArchivePath(e).EndsWith(".nofs", StringComparison.OrdinalIgnoreCase) && Convert.ToHexString(HashEntry(e, CancellationToken.None)).Equals(voice.ConfigurationHash, StringComparison.OrdinalIgnoreCase));
		return VoiceAssets(archive, candidateNofs);
	}

	private static JsonDocument ReadVoiceEntry(ZipArchiveEntry entry)
	{
		using Stream stream = entry.Open();
		Span<byte> span = stackalloc byte[4];
		stream.ReadExactly(span);
		if (BinaryPrimitives.ReadUInt32LittleEndian(span) != 62848)
		{
			using (MemoryStream memoryStream = ReadEntry(entry, 4194500L))
			{
				return OpenSvSinger.ReadConfiguration(memoryStream.ToArray());
			}
		}
		if (entry.Length > 536870912)
		{
			throw new InvalidDataException("Embedded voice exceeds the package size limit");
		}
		string path = Path.Combine(Path.GetTempPath(), "opensv-" + Guid.NewGuid().ToString("N") + ".nofs");
		try
		{
			using (FileStream fileStream = File.Create(path))
			{
				fileStream.Write(span);
				stream.CopyTo(fileStream);
			}
			return OpenSvNative.Inspect(path);
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}

	private static string PackedModelFamily(ZipArchiveEntry entry, IReadOnlyDictionary<string, string> references)
	{
		if (entry.Length < 28)
		{
			throw new InvalidDataException("Truncated packed model: " + entry.FullName);
		}
		string id = PackedModelId(entry);
		string[] array = references.Where((KeyValuePair<string, string> m) =>
		{
			KeyValuePair<string, string> keyValuePair = m;
			return keyValuePair.Value.Equals(id, StringComparison.OrdinalIgnoreCase);
		}).Select((KeyValuePair<string, string> m) =>
		{
			KeyValuePair<string, string> keyValuePair = m;
			return keyValuePair.Key;
		}).ToArray();
		if (array.Length > 1)
		{
			throw new InvalidDataException("One packed model is referenced by multiple families: " + id);
		}
		string text = array.FirstOrDefault();
		string[] folders = ArchivePath(entry).Split('/');
		if (text == null && folders.Length > 1)
		{
			text = OpenSvSinger.Families.FirstOrDefault((string f) => folders.Any((string part) => part.Equals(f, StringComparison.OrdinalIgnoreCase)));
		}
		if (text == null)
		{
			text = OpenSvSinger.Families.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(entry.Name).Contains(f, StringComparison.OrdinalIgnoreCase));
		}
		using Stream stream = entry.Open();
		try
		{
			return ModelFamily(stream, text);
		}
		catch (EndOfStreamException innerException)
		{
			throw new InvalidDataException("Truncated packed model: " + entry.FullName, innerException);
		}
	}

	private static void ValidatePreview(VoicePackage package, ZipArchive archive)
	{
		VoicePackage voicePackage = ReadAllPackages(package.Archive, package.Entry, archive).FirstOrDefault((VoicePackage v) => v.ConfigurationHash == package.ConfigurationHash) ?? ReadPackage(package.Archive, package.Entry, archive);
		if (voicePackage.ConfigurationHash != package.ConfigurationHash || voicePackage.ContentHash != package.ContentHash || voicePackage.PackedModels.Count != package.PackedModels.Count || voicePackage.PackedModels.Any((KeyValuePair<string, string> m) => !package.PackedModels.TryGetValue(m.Key, out string value) || value != m.Value))
		{
			throw new InvalidDataException("Package changed since preview: " + package.Display);
		}
	}

	private static void AppendVoiceFileHash(IncrementalHash hash, string name, Stream? content)
	{
		hash.AppendData(Encoding.UTF8.GetBytes(name));
		hash.AppendData((ReadOnlySpan<byte>)new byte[1] { 0 });
		hash.AppendData(new ReadOnlySpan<byte>((content != null) ? ((byte)1) : ((byte)0)));
		if (content != null)
		{
			using (content)
			{
				byte[] array = new byte[81920];
				int count;
				while ((count = content.Read(array, 0, array.Length)) > 0)
				{
					hash.AppendData(array, 0, count);
				}
			}
		}
		hash.AppendData((ReadOnlySpan<byte>)new byte[1] { 255 });
	}

	private static string ModelKey(string family, string id)
	{
		return family + "/" + id;
	}

	private static string ModelPath(string family, string id)
	{
		return OpenSvSinger.ModelPath(family, id);
	}

	private static bool SameVersion(OpenSvSinger singer, VoicePackage voice)
	{
		if (string.Equals(singer.Name, voice.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(singer.Author, voice.Author, StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(singer.Version, voice.Version, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static PackageArchive OpenArchive(VoicePackage voice)
	{
		ZipArchive zipArchive = OpenSvPackageArchive.Open(File.OpenRead(voice.Archive));
		try
		{
			ValidateArchive(zipArchive);
			if (voice.Entry == null)
			{
				return new PackageArchive(zipArchive);
			}
			MemoryStream memoryStream = ReadEntry(zipArchive.GetEntry(voice.Entry) ?? throw new InvalidDataException("Nested voice package disappeared"), 536870912L);
			ZipArchive zipArchive2 = null;
			try
			{
				zipArchive2 = OpenSvPackageArchive.Open(memoryStream);
				ValidateArchive(zipArchive2);
				return new PackageArchive(zipArchive, memoryStream, zipArchive2);
			}
			catch
			{
				zipArchive2?.Dispose();
				memoryStream.Dispose();
				throw;
			}
		}
		catch
		{
			zipArchive.Dispose();
			throw;
		}
	}

	private static long AddExtractedSize(long current, ZipArchiveEntry entry)
	{
		if (entry.Length > 536870912 || current > 4294967296L - entry.Length)
		{
			throw new InvalidDataException("Package extraction limit exceeded");
		}
		return current + entry.Length;
	}

	private static void CopyEntry(ZipArchiveEntry entry, string target, CancellationToken token)
	{
		using Stream input = entry.Open();
		using FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
		CopyBounded(input, output, entry.Length, token);
	}

	private static void ApplyChange(string staged, string destination, bool isDirectory, bool replace, List<AppliedChange> applied, List<string> backups)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(destination));
		bool flag = (isDirectory ? Directory.Exists(destination) : File.Exists(destination));
		if (flag && !replace)
		{
			throw new InvalidDataException("Install destination already exists: " + destination);
		}
		string text = null;
		if (flag)
		{
			text = Path.Combine(Path.GetDirectoryName(destination), ".opensv-backup-" + Guid.NewGuid().ToString("N"));
			if (isDirectory)
			{
				Directory.Move(destination, text);
			}
			else
			{
				File.Move(destination, text);
			}
			backups.Add(text);
		}
		AppliedChange item = new AppliedChange(destination, text, isDirectory);
		applied.Add(item);
		if (isDirectory)
		{
			Directory.Move(staged, destination);
		}
		else
		{
			File.Move(staged, destination);
		}
	}

	private static void Rollback(List<AppliedChange> applied)
	{
		for (int num = applied.Count - 1; num >= 0; num--)
		{
			AppliedChange appliedChange = applied[num];
			try
			{
				if (appliedChange.IsDirectory)
				{
					if (Directory.Exists(appliedChange.Destination))
					{
						Directory.Delete(appliedChange.Destination, recursive: true);
					}
				}
				else if (File.Exists(appliedChange.Destination))
				{
					File.Delete(appliedChange.Destination);
				}
				if (appliedChange.Backup != null && (appliedChange.IsDirectory ? Directory.Exists(appliedChange.Backup) : File.Exists(appliedChange.Backup)))
				{
					if (appliedChange.IsDirectory)
					{
						Directory.Move(appliedChange.Backup, appliedChange.Destination);
					}
					else
					{
						File.Move(appliedChange.Backup, appliedChange.Destination);
					}
				}
			}
			catch (Exception ex)
			{
				Log.Error<string>(ex, "Failed to roll back OpenSV install destination {Destination}", appliedChange.Destination);
			}
		}
	}

	private static void TryDeleteBackup(string backup)
	{
		try
		{
			if (Directory.Exists(backup))
			{
				Directory.Delete(backup, recursive: true);
			}
			else if (File.Exists(backup))
			{
				File.Delete(backup);
			}
		}
		catch (Exception ex)
		{
			Log.Warning<string>(ex, "Could not remove OpenSV install backup {Backup}", backup);
		}
	}

	private static void CleanupStage(string parent, string path)
	{
		string value = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string fullPath = Path.GetFullPath(path);
		if (fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase) && Directory.Exists(fullPath))
		{
			try
			{
				Directory.Delete(fullPath, recursive: true);
			}
			catch (Exception ex)
			{
				Log.Warning<string>(ex, "Could not remove OpenSV staging directory {Path}", fullPath);
			}
		}
	}

	private static bool IsUnder(string parent, string child)
	{
		string value = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		return (Path.GetFullPath(child).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).StartsWith(value, StringComparison.OrdinalIgnoreCase);
	}

	private static void ValidateModel(string path)
	{
		using FileStream stream = File.OpenRead(path);
		DnniContainer.ReadHeader(stream);
	}

	private static string ModelFamily(Stream stream, string? expectedFamily = null)
	{
		using (BinaryReader binaryReader = new BinaryReader(new MemoryStream(DnniContainer.ReadHeader(stream)), Encoding.UTF8))
		{
			if (binaryReader.ReadUInt32() != 2143944959)
			{
				throw new InvalidDataException("Invalid packed DNNI signature");
			}
			uint num = binaryReader.ReadUInt32();
			if (num - 1 > 2)
			{
				throw new InvalidDataException($"Cannot classify DNNI version {num} in a model package");
			}
			binaryReader.ReadUInt32();
			byte[] array = binaryReader.ReadBytes(8);
			if (array.Length != 8)
			{
				throw new InvalidDataException("Truncated model header");
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>
			{
				["_rldtg0"] = "acoustic",
				["_ddfg3b"] = "f0",
				["_ff0p3a"] = "f0",
				["_ff0p3b"] = "f0",
				["_pdwpv2"] = "duration",
				["_nhntv1"] = "vocoder",
				["_nhntv2"] = "vocoder"
			};
			if (num == 1 && dictionary.TryGetValue(Encoding.UTF8.GetString(array).TrimEnd('\0'), out var value))
			{
				return ValidateFamily(value);
			}
			ulong[] array2 = new ulong[12]
			{
				994549054972759844uL, 6427882937157198366uL, 14930868415327856575uL, 6209494400280542946uL, 13649607026028761678uL, 81985529216486895uL, 8526495043095935640uL, 163971057783956512uL, 17052990078250953966uL, 8094498335013366087uL,
				6506956324894235213uL, 422742811513uL
			};
			ulong num2 = BinaryPrimitives.ReadUInt64LittleEndian(array);
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				ulong[] array3 = array2;
				for (int i = 0; i < array3.Length; i++)
				{
					ulong num3 = array3[i];
					byte[] bytes = Encoding.ASCII.GetBytes(item.Key);
					foreach (byte b in bytes)
					{
						num3 = (num3 ^ b) * 1099511628211L;
					}
					if (num3 == num2)
					{
						return ValidateFamily(item.Value);
					}
				}
			}
			if (expectedFamily != null)
			{
				return expectedFamily;
			}
			return "acoustic";
		}
		string ValidateFamily(string family)
		{
			if (expectedFamily != null && expectedFamily != family)
			{
				throw new InvalidDataException("Packed model architecture does not match its " + expectedFamily + " reference");
			}
			return family;
		}
	}

	private static bool EqualFiles(string first, string second)
	{
		using FileStream fileStream = File.OpenRead(first);
		using FileStream fileStream2 = File.OpenRead(second);
		return fileStream.Length == fileStream2.Length && ((ReadOnlySpan<byte>)SHA256.HashData(fileStream).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)SHA256.HashData(fileStream2));
	}

	private static bool EqualFiles(string first, ZipArchiveEntry second)
	{
		using FileStream fileStream = File.OpenRead(first);
		using Stream source = second.Open();
		return fileStream.Length == second.Length && ((ReadOnlySpan<byte>)SHA256.HashData(fileStream).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)SHA256.HashData(source));
	}

	private static bool EqualEntry(ZipArchiveEntry first, string second)
	{
		using Stream source = first.Open();
		using FileStream fileStream = File.OpenRead(second);
		return first.Length == fileStream.Length && ((ReadOnlySpan<byte>)SHA256.HashData(source).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)SHA256.HashData(fileStream));
	}

	private static byte[] HashEntry(ZipArchiveEntry entry, CancellationToken token)
	{
		using Stream stream = entry.Open();
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		byte[] array = new byte[81920];
		long num = 0L;
		int num2;
		while ((num2 = stream.Read(array, 0, array.Length)) != 0)
		{
			token.ThrowIfCancellationRequested();
			num += num2;
			if (num > entry.Length)
			{
				throw new InvalidDataException("Archive expanded beyond its declared length");
			}
			incrementalHash.AppendData(array, 0, num2);
		}
		if (num != entry.Length)
		{
			throw new InvalidDataException("Archive entry is truncated");
		}
		return incrementalHash.GetHashAndReset();
	}

	private static MemoryStream ReadEntry(ZipArchiveEntry entry, long limit)
	{
		if (entry.Length > limit || entry.Length > int.MaxValue)
		{
			throw new InvalidDataException("Package entry is too large");
		}
		MemoryStream memoryStream = new MemoryStream((int)entry.Length);
		try
		{
			using Stream input = entry.Open();
			CopyBounded(input, memoryStream, entry.Length, default);
			memoryStream.Position = 0L;
			return memoryStream;
		}
		catch
		{
			memoryStream.Dispose();
			throw;
		}
	}

	private static void ValidateArchive(ZipArchive archive)
	{
		if (archive.Entries.Count > 10000)
		{
			throw new InvalidDataException("Too many archive entries");
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ZipArchiveEntry entry in archive.Entries)
		{
			string text = entry.FullName.Replace('\\', '/');
			if (text.StartsWith('/') || text.Contains(':') || text.Split('/').Any((string p) => (p == ".." || p == ".") ? true : false) || !hashSet.Add(text))
			{
				throw new InvalidDataException("Unsafe or duplicate archive path: " + entry.FullName);
			}
			if (entry.Length > 536870912)
			{
				throw new InvalidDataException("Archive entry exceeds size limit");
			}
		}
	}

	private static void CopyBounded(Stream input, Stream output, long limit, CancellationToken token)
	{
		byte[] array = new byte[81920];
		long num = 0L;
		int num2;
		while ((num2 = input.Read(array, 0, array.Length)) != 0)
		{
			token.ThrowIfCancellationRequested();
			num += num2;
			if (num > limit)
			{
				throw new InvalidDataException("Archive expanded beyond its declared length");
			}
			output.Write(array, 0, num2);
		}
		if (num != limit)
		{
			throw new InvalidDataException("Archive entry is truncated");
		}
	}
}
