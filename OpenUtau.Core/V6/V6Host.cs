using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUtau.Core.V6;

public sealed class V6Host : IDisposable
{
	private readonly V6Config config;

	private readonly string packageDirectory;

	private readonly string bundleDirectory;

	private readonly string dataDirectory;

	private readonly int? npIdx;

	private readonly SemaphoreSlim requestLock = new SemaphoreSlim(1, 1);

	private Process? process;

	private StreamWriter? stdin;

	private StreamReader? stdout;

	private Task<string>? stderrTask;

	private Task<string?>? pendingRead;

	private int staleResponses;

	private long nextId;

	private bool disposed;

	private static readonly ConcurrentDictionary<string, V6Host> pool;

	public static bool UseWine => !OperatingSystem.IsWindows();

	public string NativeDirectory => Resolve(config.native_directory, Path.Combine(Resolve(config.host_directory, Path.Combine(bundleDirectory, "host")), "runtime", "win-x64"));

	private int CheckTimeoutMs => (config.timeout_seconds + 30) * 1000;

	private int FirstStartTimeoutMs => Math.Max(180000, (config.timeout_seconds + 30) * 1000);

	static V6Host()
	{
		pool = new ConcurrentDictionary<string, V6Host>();
		AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
		{
			ShutdownAll();
		};
	}

	public V6Host(V6Config config, string packageDirectory, string bundleDirectory, string dataDirectory, int? npIdx = null)
	{
		this.config = config;
		this.packageDirectory = packageDirectory;
		this.bundleDirectory = bundleDirectory;
		this.dataDirectory = dataDirectory;
		this.npIdx = npIdx;
	}

	public static V6Host Get(V6Config config, string packageDirectory, string bundleDirectory, string dataDirectory, int? npIdx = null)
	{
		string key = string.Join('\0', new string[11]
		{
			packageDirectory,
			bundleDirectory,
			dataDirectory,
			config.host_directory ?? "",
			config.native_directory ?? "",
			config.dotnet ?? "",
			config.wine ?? "",
			config.wine_prefix ?? "",
			config.model_directory ?? "",
			config.expression_library ?? "",
			npIdx?.ToString() ?? ""
		});
		return pool.GetOrAdd(key, (string _) => new V6Host(config, packageDirectory, bundleDirectory, dataDirectory, npIdx));
	}

	public static void ShutdownAll()
	{
		foreach (V6Host value in pool.Values)
		{
			value.Dispose();
		}
		pool.Clear();
	}

	public static void Invalidate(string packageDirectory)
	{
		string value = packageDirectory + "\0";
		foreach (KeyValuePair<string, V6Host> item in pool)
		{
			if (item.Key.StartsWith(value, StringComparison.Ordinal) && pool.TryRemove(item.Key, out V6Host value2))
			{
				value2.Dispose();
			}
		}
	}

	private string Resolve(string? value, string fallback)
	{
		if (!string.IsNullOrWhiteSpace(value))
		{
			return Path.GetFullPath(ExpandHome(value), packageDirectory);
		}
		return Path.GetFullPath(fallback);
	}

	public static string ModelDirectory(V6Config config, string packageDirectory)
	{
		if (!string.IsNullOrWhiteSpace(config.model_directory))
		{
			return Path.GetFullPath(ExpandHome(config.model_directory), packageDirectory);
		}
		return packageDirectory;
	}

	public static string ExpandHome(string path)
	{
		if (!(path == "~") && !path.StartsWith("~/") && !path.StartsWith("~\\"))
		{
			return path;
		}
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Substring(1).TrimStart(new char[2] { '/', '\\' }));
	}

	public static string WinePath(string path)
	{
		return "Z:" + Path.GetFullPath(path).Replace('/', '\\');
	}

	public static string HostPath(string path)
	{
		if (!UseWine)
		{
			return Path.GetFullPath(path);
		}
		return WinePath(path);
	}

	/// <summary>
	/// 外部 V6 宿主进程是否可在当前平台运行（与 <see cref="CreateStartInfo"/> 的平台检查一致）。
	/// 不支持时只能使用进程内的 LOCAL 渲染器。
	/// </summary>
	public static bool HostSupported => OperatingSystem.IsWindows()
		? RuntimeInformation.ProcessArchitecture == Architecture.X64
		: OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

	public ProcessStartInfo CreateStartInfo()
	{
		if (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture != Architecture.X64)
		{
			throw new PlatformNotSupportedException("V6 rendering requires Windows x64.");
		}
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
		{
			throw new PlatformNotSupportedException("V6 rendering requires Windows, Linux, or macOS.");
		}
		string text = Resolve(config.host_directory, Path.Combine(bundleDirectory, "host"));
		string nativeDirectory = NativeDirectory;
		string text2 = Resolve(config.dotnet, Path.Combine(bundleDirectory, "dotnet", "dotnet.exe"));
		string text3 = Resolve(config.wine, Path.Combine(bundleDirectory, "wine", "bin", "wine"));
		RequireFile(Path.Combine(text, "V6Renderer.dll"));
		RequireFile(text2);
		string[] array = new string[4] { "VDM.dll", "VSM.dll", "DSE.dll", "S5API.dll" };
		foreach (string path in array)
		{
			RequireFile(Path.Combine(nativeDirectory, path));
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = (UseWine ? text3 : text2),
			WorkingDirectory = text,
			UseShellExecute = false,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		if (UseWine)
		{
			RequireFile(text3);
			string text4 = Resolve(config.wine_prefix, Path.Combine(dataDirectory, "V6", "prefix"));
			Directory.CreateDirectory(text4);
			processStartInfo.Environment["WINEPREFIX"] = text4;
			processStartInfo.Environment["WINEARCH"] = "win64";
			processStartInfo.Environment["WINEDEBUG"] = "-all";
			processStartInfo.ArgumentList.Add(HostPath(text2));
		}
		processStartInfo.ArgumentList.Add(HostPath(Path.Combine(text, "V6Renderer.dll")));
		processStartInfo.ArgumentList.Add("--server");
		processStartInfo.ArgumentList.Add("--native-dir");
		processStartInfo.ArgumentList.Add(HostPath(nativeDirectory));
		string text5 = ModelDirectory(config, packageDirectory);
		processStartInfo.ArgumentList.Add("--model-dir");
		processStartInfo.ArgumentList.Add(HostPath(text5));
		processStartInfo.ArgumentList.Add("--catalog");
		processStartInfo.ArgumentList.Add(HostPath(CatalogPath()));
		processStartInfo.ArgumentList.Add("--expression-library");
		processStartInfo.ArgumentList.Add(HostPath(Resolve(config.expression_library, Path.Combine(text5, "Explib"))));
		return processStartInfo;
	}

	private string CatalogPath()
	{
		string text = Path.Combine(packageDirectory, "bank.json");
		int? num = npIdx;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			JsonNode jsonNode = JsonNode.Parse(File.ReadAllText(text));
			jsonNode["Components\\" + config.bank_id]["NPIdx"] = valueOrDefault;
			string text2 = Path.Combine(dataDirectory, "V6", "speakers");
			Directory.CreateDirectory(text2);
			string value = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(packageDirectory))).Substring(0, 16);
			string text3 = Path.Combine(text2, $"{value}-{valueOrDefault}.json");
			File.WriteAllText(text3, jsonNode.ToJsonString());
			return text3;
		}
		return text;
	}

	public Task CheckAsync(CancellationToken cancellation)
	{
		return SendAsync(new
		{
			op = "check",
			bankId = config.bank_id
		}, CheckTimeoutMs, cancellation);
	}

	public Task RenderAsync(string phrasePath, string outputPath, string? pitchPath, string? featuresPath, CancellationToken cancellation)
	{
		return SendAsync(new
		{
			op = "render",
			bankId = config.bank_id,
			phrase = HostPath(phrasePath),
			output = HostPath(outputPath),
			pitchOutput = ((pitchPath == null) ? null : HostPath(pitchPath)),
			features = ((featuresPath == null) ? null : HostPath(featuresPath)),
			timeoutSeconds = config.timeout_seconds
		}, (config.timeout_seconds + 30) * 1000, cancellation);
	}

	private async Task SendAsync(object request, int timeoutMs, CancellationToken cancellation)
	{
		await requestLock.WaitAsync(cancellation);
		try
		{
			await EnsureStartedAsync(cancellation);
			while (staleResponses > 0)
			{
				if (await ReadLineWithTimeoutAsync(timeoutMs, cancellation) == null)
				{
					DisposeProcess();
					throw new TimeoutException("V6 host did not drain a canceled request.");
				}
				staleResponses--;
			}
			long id = Interlocked.Increment(ref nextId);
			string value = JsonSerializer.Serialize(request).TrimEnd('}') + $",\"id\":{id}}}";
			await stdin.WriteLineAsync(value);
			await stdin.FlushAsync();
			while (true)
			{
				string text = await ReadLineWithTimeoutAsync(timeoutMs, cancellation);
				if (text == null)
				{
					break;
				}
				JsonDocument jsonDocument;
				try
				{
					jsonDocument = JsonDocument.Parse(text);
				}
				catch (JsonException)
				{
					continue;
				}
				using (jsonDocument)
				{
					JsonElement rootElement = jsonDocument.RootElement;
					if (!rootElement.TryGetProperty("id", out var value2) || value2.GetInt64() != id)
					{
						continue;
					}
					if (!rootElement.TryGetProperty("ok", out var value3) || !value3.GetBoolean())
					{
						string text2 = (rootElement.TryGetProperty("error", out var value4) ? (value4.GetString() ?? "unknown error") : "unknown error");
						throw new InvalidOperationException("V6 host error: " + text2);
					}
					return;
				}
			}
			staleResponses++;
			throw new TimeoutException("V6 host timed out.");
		}
		catch (OperationCanceledException)
		{
			staleResponses++;
			throw;
		}
		finally
		{
			requestLock.Release();
		}
	}

	private async Task EnsureStartedAsync(CancellationToken cancellation)
	{
		Process process = this.process;
		if (process != null && !process.HasExited && stdin != null && stdout != null)
		{
			return;
		}
		DisposeProcess();
		ProcessStartInfo startInfo = CreateStartInfo();
		this.process = new Process
		{
			StartInfo = startInfo
		};
		this.process.Start();
		stdin = this.process.StandardInput;
		stdout = this.process.StandardOutput;
		stderrTask = this.process.StandardError.ReadToEndAsync();
		string readyLine = null;
		DateTime startDeadline = DateTime.UtcNow.AddMilliseconds(FirstStartTimeoutMs);
		while (DateTime.UtcNow < startDeadline && this.process != null && !this.process.HasExited)
		{
			int val = (int)Math.Max(100.0, (startDeadline - DateTime.UtcNow).TotalMilliseconds);
			string text = await ReadLineWithTimeoutAsync(Math.Min(val, 5000), cancellation);
			if (text != null)
			{
				if (text.Contains("\"ready\""))
				{
					readyLine = text;
					break;
				}
			}
			else if (this.process == null || this.process.HasExited)
			{
				break;
			}
		}
		if (readyLine == null)
		{
			try
			{
				await stderrTask.WaitAsync(TimeSpan.FromSeconds(1L));
			}
			catch
			{
			}
			string text2 = (stderrTask.IsCompleted ? stderrTask.Result : "");
			DisposeProcess();
			throw new InvalidOperationException("V6 host failed to start: " + text2);
		}
		staleResponses = 0;
	}

	private async Task<string?> ReadLineWithTimeoutAsync(int timeoutMs, CancellationToken cancellation)
	{
		if (pendingRead == null)
		{
			pendingRead = stdout.ReadLineAsync();
		}
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		timeout.CancelAfter(timeoutMs);
		try
		{
			string result = await pendingRead.WaitAsync(timeout.Token);
			pendingRead = null;
			return result;
		}
		catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
		{
			return null;
		}
	}

	private void DisposeProcess()
	{
		pendingRead = null;
		if (process != null)
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			process.Dispose();
			process = null;
		}
		stdin = null;
		stdout = null;
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		try
		{
			Process process = this.process;
			if (process != null && !process.HasExited && stdin != null)
			{
				stdin.WriteLine("{\"id\":0,\"op\":\"shutdown\"}");
				stdin.Flush();
				this.process.WaitForExit(3000);
			}
		}
		catch
		{
		}
		DisposeProcess();
		requestLock.Dispose();
	}

	private static void RequireFile(string path)
	{
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("V6 runtime file is missing. Prepare the V6 bundle before rendering.", path);
		}
	}
}
