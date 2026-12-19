using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenUtau.Core.V7;

public static class V7Host
{
	private static string? cachedExecutablePath;

	public static string ExecutablePath
	{
		get
		{
			if (cachedExecutablePath != null && File.Exists(cachedExecutablePath))
			{
				return cachedExecutablePath;
			}
			string environmentVariable = Environment.GetEnvironmentVariable("OPENV7_RENDER");
			if (!string.IsNullOrEmpty(environmentVariable) && File.Exists(environmentVariable))
			{
				return cachedExecutablePath = environmentVariable;
			}
			string baseDirectory = AppContext.BaseDirectory;
			string[] array = new string[5]
			{
				Path.Combine(baseDirectory, "openv7_render.exe"),
				Path.Combine(baseDirectory, "OpenV7", "openv7_render.exe"),
				null,
				null,
				null
			};
			InlineArray5<string> buffer = default;
			buffer[0] = baseDirectory;
			buffer[1] = "runtimes";
			buffer[2] = "win-x64";
			buffer[3] = "native";
			buffer[4] = "openv7_render.exe";
			array[2] = Path.Combine(buffer);
			array[3] = "C:\\Users\\kana\\.gemini\\antigravity\\scratch\\OpenV7\\build\\openv7_render.exe";
			array[4] = "C:\\Users\\kana\\Desktop\\OpenUtau-Studio\\OpenV7\\openv7_render.exe";
			string[] array2 = array;
			string[] array3 = array2;
			foreach (string path in array3)
			{
				if (File.Exists(path))
				{
					return cachedExecutablePath = path;
				}
			}
			return cachedExecutablePath = array2[0];
		}
	}

	public static async Task RenderAsync(string voicebankDirectory, string scoreJsonPath, string outputWavPath, string? voiceType = null, int? speaker = null, int? nativeLanguage = null, string? f0JsonPath = null, CancellationToken cancellationToken = default(CancellationToken))
	{
		string executablePath = ExecutablePath;
		if (!File.Exists(executablePath))
		{
			throw new FileNotFoundException("openv7_render.exe not found at '" + executablePath + "'. Please ensure OpenV7 is installed.");
		}
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder2);
		handler.AppendLiteral("\"");
		handler.AppendFormatted(voicebankDirectory);
		handler.AppendLiteral("\" \"");
		handler.AppendFormatted(scoreJsonPath);
		handler.AppendLiteral("\" \"");
		handler.AppendFormatted(outputWavPath);
		handler.AppendLiteral("\"");
		stringBuilder3.Append(ref handler);
		if (!string.IsNullOrWhiteSpace(voiceType))
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder2);
			handler.AppendLiteral(" --voice-type \"");
			handler.AppendFormatted(voiceType);
			handler.AppendLiteral("\"");
			stringBuilder4.Append(ref handler);
		}
		if (speaker.HasValue)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
			handler.AppendLiteral(" --speaker ");
			handler.AppendFormatted(speaker.Value);
			stringBuilder5.Append(ref handler);
		}
		if (nativeLanguage.HasValue)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
			handler.AppendLiteral(" --native-language ");
			handler.AppendFormatted(nativeLanguage.Value);
			stringBuilder6.Append(ref handler);
		}
		if (!string.IsNullOrWhiteSpace(f0JsonPath))
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
			handler.AppendLiteral(" --f0 \"");
			handler.AppendFormatted(f0JsonPath);
			handler.AppendLiteral("\"");
			stringBuilder7.Append(ref handler);
		}
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = executablePath,
			Arguments = stringBuilder.ToString(),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		};
		Process process = new Process
		{
			StartInfo = startInfo
		};
		try
		{
			StringBuilder errorBuilder = new StringBuilder();
			StringBuilder outputBuilder = new StringBuilder();
			process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					errorBuilder.AppendLine(e.Data);
				}
			};
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					outputBuilder.AppendLine(e.Data);
				}
			};
			try
			{
				process.Start();
				process.BeginErrorReadLine();
				process.BeginOutputReadLine();
				using (cancellationToken.Register(() =>
				{
					try
					{
						if (!process.HasExited)
						{
							process.Kill();
						}
					}
					catch
					{
					}
				}))
				{
					await process.WaitForExitAsync(cancellationToken);
				}
				if (process.ExitCode != 0)
				{
					string value = errorBuilder.ToString().Trim();
					if (string.IsNullOrEmpty(value))
					{
						value = outputBuilder.ToString().Trim();
					}
					throw new InvalidOperationException($"openv7_render failed with exit code {process.ExitCode}: {value}");
				}
				if (!File.Exists(outputWavPath))
				{
					throw new FileNotFoundException("openv7_render succeeded but output WAV was not created at '" + outputWavPath + "'.");
				}
			}
			catch (OperationCanceledException)
			{
				try
				{
					if (!process.HasExited)
					{
						process.Kill();
					}
				}
				catch
				{
				}
				throw;
			}
		}
		finally
		{
			if (process != null)
			{
				((IDisposable)process).Dispose();
			}
		}
	}
}
