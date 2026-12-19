using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.OpenSv;
using OpenUtau.Core.Util;

namespace OpenUtau.Core;

public static class StdOfflinePackages
{
	public sealed record InstalledVoice(string Name, string Path);

	public static string VoicesPath => Path.Combine(SingletonBase<PathManager>.Inst.SingersPath, "SynthV STD");

	public static async Task<InstalledVoice?> TryInstall(string package, string creatorCli, string root)
	{
		if (!Path.GetExtension(package).Equals(".svpk", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		using ZipArchive archive = OpenSvPackageArchive.Open(File.OpenRead(package));
		ZipArchiveEntry entry = archive.GetEntry("voice.nofs");
		ZipArchiveEntry entry2 = archive.GetEntry("package-config");
		bool flag = entry == null || entry2 == null || entry2.Length > 65536;
		if (!flag)
		{
			long length = entry.Length;
			bool flag2 = ((length < 16 || length > 1073741824) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return null;
		}
		using JsonDocument json = JsonDocument.Parse(entry2.Open());
		if (!json.RootElement.TryGetProperty("productName", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string name = value.GetString();
		string label = new string(name.Where((char c) =>
		{
			bool flag3 = char.IsLetterOrDigit(c);
			if (!flag3)
			{
				bool flag4 = ((c == ' ' || c == '-' || c == '_') ? true : false);
				flag3 = flag4;
			}
			return flag3;
		}).Take(60).ToArray()).Trim();
		if (label.Length == 0)
		{
			label = "SynthV STD";
		}
		Directory.CreateDirectory(root);
		string staged = Path.Combine(root, Guid.NewGuid().ToString("N") + ".pending");
		try
		{
			await using (Stream input = entry.Open())
			{
				await using FileStream output = File.Create(staged);
				await input.CopyToAsync(output);
			}
			if (!(await HasStandardFrames(creatorCli, staged)))
			{
				return null;
			}
			string hash;
			await using (FileStream output = File.OpenRead(staged))
			{
				string text = Convert.ToHexString(await SHA256.HashDataAsync(output));
				hash = text.Substring(0, 16);
			}
			string directory = Path.Combine(root, label + " " + hash);
			Directory.CreateDirectory(directory);
			string target = Path.Combine(directory, "voice.nofs");
			try
			{
				File.Move(staged, target, overwrite: false);
			}
			catch (IOException ex) when (File.Exists(target))
			{
				FileStream output2 = File.OpenRead(target);
				object obj = null;
				try
				{
					if (Convert.ToHexString(await SHA256.HashDataAsync(output2)).Substring(0, 16) != hash)
					{
						ExceptionDispatchInfo.Capture((ex as Exception) ?? throw ex).Throw();
					}
				}
				catch (object obj2)
				{
					obj = obj2;
				}
				if (output2 != null)
				{
					await output2.DisposeAsync();
				}
				if (obj != null)
				{
					throw;
				}
			}
			string display = Path.Combine(directory, "std-name.json");
			string pendingDisplay = staged + ".json";
			try
			{
				await File.WriteAllTextAsync(pendingDisplay, JsonSerializer.Serialize(name));
				File.Move(pendingDisplay, display, overwrite: true);
			}
			finally
			{
				File.Delete(pendingDisplay);
			}
			return new InstalledVoice(name, target);
		}
		finally
		{
			File.Delete(staged);
		}
	}

	private static async Task<bool> HasStandardFrames(string exe, string bank)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		};
		string[] array = new string[4] { "inspect-nofs", bank, "master", "0" };
		foreach (string item in array)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		using Process process = Process.Start(processStartInfo) ?? throw new IOException("Could not start the STD bank inspector.");
		Task<string> stdout = process.StandardOutput.ReadToEndAsync();
		Task<string> stderr = process.StandardError.ReadToEndAsync();
		using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30L));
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
			throw new TimeoutException("STD bank inspection timed out.");
		}
		await stderr;
		bool flag = process.ExitCode == 0;
		if (flag)
		{
			flag = (await stdout).Contains("master/0 ph=", StringComparison.Ordinal);
		}
		return flag;
	}
}
