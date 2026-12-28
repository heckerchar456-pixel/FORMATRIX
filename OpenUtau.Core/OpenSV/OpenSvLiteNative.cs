using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace OpenUtau.Core.OpenSv;

/// <summary>
/// Bridge to the OPENSV-LITE plugin (.oudep, loader "OpenSvLiteNative"). The plugin ships its own
/// native library built from native/opensv with OPENSV_LITE=ON: same C ABI as opensv_native, but it
/// renders Lite voicebanks (no neural vocoder) with a classical harmonic+noise vocoder and rule-based
/// duration/pitch. The stock library refuses Lite voices with an OPENSV_LITE_REQUIRED error, which
/// OpenSvNative uses to route here.
/// </summary>
internal static unsafe class OpenSvLiteNative {
    public const string LoaderName = "OpenSvLiteNative";
    public const string Marker = "OPENSV_LITE_REQUIRED";

    const string MissingMessage = "This is a Lite voicebank. Install the OPENSV-LITE plugin from Downloadable dependencies to use it.";

    static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
    static readonly ConcurrentDictionary<string, bool> LiteVoices = new ConcurrentDictionary<string, bool>();
    static readonly object LoadLock = new object();

    static nint library;
    static string? libraryPath;
    static delegate* unmanaged[Cdecl]<int> apiVersion;
    static delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int, nint> create;
    static delegate* unmanaged[Cdecl]<nint, void> destroy;
    static delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, nint, nint> execute;
    static delegate* unmanaged[Cdecl]<nint, nint> resultJson;
    static delegate* unmanaged[Cdecl]<nint, nint> resultSamples;
    static delegate* unmanaged[Cdecl]<nint, int> resultCount;
    static delegate* unmanaged[Cdecl]<nint, double> resultRate;
    static delegate* unmanaged[Cdecl]<nint, void> resultFree;

    static nint cachedVoice;
    static string? cachedPath;

    public static bool IsLiteVoice(string configurationPath) => LiteVoices.ContainsKey(configurationPath);

    public static void MarkLite(string configurationPath) => LiteVoices[configurationPath] = true;

    public static string? InstalledLibraryPath() {
        try {
            return PackageManager.Inst.GetInstalledEntrypoints()
                .FirstOrDefault(e => e.Entrypoint.loader == LoaderName && File.Exists(e.EntrypointPath))
                ?.EntrypointPath;
        } catch (Exception) {
            return null;
        }
    }

    static void EnsureLoaded() {
        var path = InstalledLibraryPath();
        if (path == null) {
            throw new InvalidOperationException(MissingMessage);
        }
        lock (LoadLock) {
            if (library != 0 && libraryPath == path) {
                return;
            }
            // A different install (updated plugin) replaces the library; drop the old voice first.
            if (cachedVoice != 0) {
                destroy(cachedVoice);
                cachedVoice = 0;
                cachedPath = null;
            }
            library = NativeLibrary.Load(path);
            libraryPath = path;
            apiVersion = (delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "opensv_api_version");
            create = (delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int, nint>)NativeLibrary.GetExport(library, "opensv_create");
            destroy = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(library, "opensv_destroy");
            execute = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, nint, nint>)NativeLibrary.GetExport(library, "opensv_execute");
            resultJson = (delegate* unmanaged[Cdecl]<nint, nint>)NativeLibrary.GetExport(library, "opensv_result_json");
            resultSamples = (delegate* unmanaged[Cdecl]<nint, nint>)NativeLibrary.GetExport(library, "opensv_result_samples");
            resultCount = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(library, "opensv_result_count");
            resultRate = (delegate* unmanaged[Cdecl]<nint, double>)NativeLibrary.GetExport(library, "opensv_result_rate");
            resultFree = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(library, "opensv_result_free");
            if (apiVersion() != 3) {
                throw new InvalidOperationException("The OPENSV-LITE plugin uses an unsupported OpenSV API version. Update the plugin.");
            }
        }
    }

    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    [UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    static int IsCancelled(nint context) {
        try {
            return ((CancellationToken)GCHandle.FromIntPtr(context).Target!).IsCancellationRequested ? 1 : 0;
        } catch {
            return 1;
        }
    }

    public static OpenSvNative.NativeResult Execute(OpenSvSinger singer, string operation, object request, CancellationToken cancellation = default) {
        Gate.Wait(cancellation);
        try {
            cancellation.ThrowIfCancellationRequested();
            EnsureLoaded();
            if (cachedVoice == 0 || cachedPath != singer.ConfigurationPath) {
                var error = new byte[4096];
                nint handle;
                fixed (byte* voice = Utf8(singer.ConfigurationPath))
                fixed (byte* models = Utf8(singer.ModelDirectory ?? string.Empty))
                fixed (byte* err = error) {
                    handle = create(voice, models, err, error.Length);
                }
                if (handle == 0) {
                    throw new InvalidDataException(Encoding.UTF8.GetString(error).TrimEnd('\0'));
                }
                if (cachedVoice != 0) {
                    destroy(cachedVoice);
                }
                cachedVoice = handle;
                cachedPath = singer.ConfigurationPath;
            }
            var token = GCHandle.Alloc(cancellation);
            nint result;
            try {
                fixed (byte* op = Utf8(operation))
                fixed (byte* json = Utf8(JsonSerializer.Serialize(request))) {
                    result = execute(cachedVoice, op, json,
                        (nint)(delegate* unmanaged[Cdecl]<nint, int>)&IsCancelled, GCHandle.ToIntPtr(token));
                }
            } finally {
                token.Free();
            }
            if (result == 0) {
                throw new InvalidOperationException("OPENSV-LITE returned an empty response");
            }
            try {
                var document = JsonDocument.Parse(Marshal.PtrToStringUTF8(resultJson(result))!);
                if (cancellation.IsCancellationRequested) {
                    document.Dispose();
                    cancellation.ThrowIfCancellationRequested();
                }
                if (document.RootElement.TryGetProperty("error", out var message)) {
                    var text = message.GetString();
                    document.Dispose();
                    throw new InvalidDataException(text);
                }
                int count = resultCount(result);
                var samples = new float[count];
                if (count > 0) {
                    Marshal.Copy(resultSamples(result), samples, 0, count);
                }
                return new OpenSvNative.NativeResult(document, samples, resultRate(result));
            } finally {
                resultFree(result);
            }
        } finally {
            Gate.Release();
        }
    }
}
