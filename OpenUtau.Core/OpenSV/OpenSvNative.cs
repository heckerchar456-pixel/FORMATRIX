using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace OpenUtau.Core.OpenSv;

public static class OpenSvNative
{
	public sealed record NativeResult(JsonDocument Document, float[] Samples, double SampleRate) : IDisposable
	{
		public void Dispose()
		{
			Document.Dispose();
		}
	}

	public sealed class VoiceHandle : SafeHandleZeroOrMinusOneIsInvalid
	{
		public VoiceHandle(nint value)
			: base(ownsHandle: true)
		{
			SetHandle(value);
		}

		protected override bool ReleaseHandle()
		{
			opensv_destroy(handle);
			return true;
		}
	}

	private const string Library = "opensv_native";

	private static readonly SemaphoreSlim Gate;

	private static VoiceHandle? CachedVoice;

	private static string? CachedIdentity;

	static OpenSvNative()
	{
		Gate = new SemaphoreSlim(1);
		if (OperatingSystem.IsIOS())
		{
			NativeLibrary.SetDllImportResolver(typeof(OpenSvNative).Assembly, (string name, Assembly assembly, DllImportSearchPath? searchPath) => (name == "opensv_native") ? NativeLibrary.GetMainProgramHandle() : IntPtr.Zero);
		}
	}

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern int opensv_api_version();

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint opensv_create([MarshalAs(UnmanagedType.LPUTF8Str)] string voice, [MarshalAs(UnmanagedType.LPUTF8Str)] string models, byte[] error, int capacity);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern void opensv_destroy(nint handle);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint opensv_execute(VoiceHandle handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string operation, [MarshalAs(UnmanagedType.LPUTF8Str)] string json, nint cancel, nint context);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint opensv_result_json(nint result);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint opensv_result_samples(nint result);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern int opensv_result_count(nint result);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern double opensv_result_rate(nint result);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern void opensv_result_free(nint result);

	[DllImport("opensv_native", CallingConvention = CallingConvention.Cdecl)]
	private static extern nint opensv_inspect([MarshalAs(UnmanagedType.LPUTF8Str)] string voice);

	internal static JsonDocument Inspect(string path)
	{
		if (opensv_api_version() != 3)
		{
			throw new InvalidOperationException("Rebuild the OpenSV native library (API v3)");
		}
		nint num = opensv_inspect(path);
		if (num == IntPtr.Zero)
		{
			throw new InvalidDataException("OpenSV returned empty voice metadata");
		}
		try
		{
			JsonDocument jsonDocument = JsonDocument.Parse(Marshal.PtrToStringUTF8(opensv_result_json(num)));
			if (jsonDocument.RootElement.TryGetProperty("error", out var value))
			{
				string? message = value.GetString() ?? "Invalid voice metadata";
				jsonDocument.Dispose();
				throw new InvalidDataException(message);
			}
			return jsonDocument;
		}
		finally
		{
			opensv_result_free(num);
		}
	}

	[UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvCdecl) })]
	private static int IsCancelled(nint context)
	{
		try
		{
			return ((CancellationToken)GCHandle.FromIntPtr(context).Target).IsCancellationRequested ? 1 : 0;
		}
		catch
		{
			return 1;
		}
	}

	public unsafe static NativeResult Execute(OpenSvSinger singer, string operation, object request, CancellationToken cancellation = default(CancellationToken))
	{
		if (OpenSvLiteNative.IsLiteVoice(singer.ConfigurationPath))
		{
			return OpenSvLiteNative.Execute(singer, operation, request, cancellation);
		}
		Gate.Wait(cancellation);
		try
		{
			cancellation.ThrowIfCancellationRequested();
			string text = singer.ConfigurationPath + singer.Identity + string.Join(";", singer.Models.Select((KeyValuePair<string, string> m) =>
			{
				string text2 = singer.ResolvedModelPath(m.Key, m.Value);
				FileInfo fileInfo = new FileInfo(text2);
				return fileInfo.Exists ? $"{text2}:{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}" : text2;
			}));
			if (CachedIdentity != text || CachedVoice == null || CachedVoice.IsInvalid)
			{
				string[] array = singer.FindMissingModels().ToArray();
				if (array.Length != 0)
				{
					throw new FileNotFoundException("OpenSV model files are missing:\n" + string.Join("\n", array));
				}
				byte[] array2 = new byte[4096];
				try
				{
					if (opensv_api_version() != 3)
					{
						throw new InvalidOperationException("Unsupported OpenSV native API version; rebuild the native engine with parameter support");
					}
					nint num = opensv_create(singer.ConfigurationPath, singer.ModelDirectory, array2, array2.Length);
					if (num == IntPtr.Zero)
					{
						string createError = Encoding.UTF8.GetString(array2).TrimEnd('\0');
						if (createError.StartsWith("OPENSV_LITE_REQUIRED"))
						{
							// Lite voicebank (no neural vocoder): rendered by the OPENSV-LITE plugin.
							OpenSvLiteNative.MarkLite(singer.ConfigurationPath);
							return OpenSvLiteNative.Execute(singer, operation, request, cancellation);
						}
						throw new InvalidDataException(createError);
					}
					CachedVoice?.Dispose();
					CachedVoice = new VoiceHandle(num);
					CachedIdentity = text;
				}
				catch (DllNotFoundException innerException)
				{
					throw new InvalidOperationException("The OpenSV native library is missing for this platform. Build native/opensv and package opensv_native with the app.", innerException);
				}
			}
			GCHandle value = GCHandle.Alloc(cancellation);
			nint num2;
			try
			{
				num2 = opensv_execute(CachedVoice, operation, JsonSerializer.Serialize(request), (nint)(delegate* unmanaged[Cdecl]<nint, int>)(&IsCancelled), GCHandle.ToIntPtr(value));
			}
			finally
			{
				value.Free();
			}
			if (num2 == IntPtr.Zero)
			{
				throw new InvalidOperationException("OpenSV returned an empty response");
			}
			try
			{
				JsonDocument jsonDocument = JsonDocument.Parse(Marshal.PtrToStringUTF8(opensv_result_json(num2)));
				if (cancellation.IsCancellationRequested)
				{
					jsonDocument.Dispose();
					cancellation.ThrowIfCancellationRequested();
				}
				if (jsonDocument.RootElement.TryGetProperty("error", out var value2))
				{
					string? message = value2.GetString();
					jsonDocument.Dispose();
					throw new InvalidDataException(message);
				}
				int num3 = opensv_result_count(num2);
				float[] array3 = new float[num3];
				if (num3 > 0)
				{
					Marshal.Copy(opensv_result_samples(num2), array3, 0, num3);
				}
				return new NativeResult(jsonDocument, array3, opensv_result_rate(num2));
			}
			finally
			{
				opensv_result_free(num2);
			}
		}
		finally
		{
			Gate.Release();
		}
	}
}
