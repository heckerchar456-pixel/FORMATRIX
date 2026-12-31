// V4Client.cs - OpenLoidXV4 的托管封装：JSON 模型、异常、引擎句柄与缓存。
// 原生库只在 Android 的 jniLibs 中提供；其余平台找不到库时 V4 视为不可用，不影响其他引擎。

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace OpenUtau.Core.V4 {

    public sealed class V4Exception : Exception {
        public int Code { get; }
        public V4Exception(int code, string message) : base(message) { Code = code; }
    }

    internal sealed record V4Bank(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("bank_id")] string BankId,
        [property: JsonPropertyName("folder")] string Folder,
        [property: JsonPropertyName("root")] string Root,
        [property: JsonPropertyName("voice_path")] string VoicePath,
        [property: JsonPropertyName("ddb_path")] string DdbPath,
        [property: JsonPropertyName("ddi_path")] string DdiPath,
        [property: JsonPropertyName("profile")] string? Profile,
        [property: JsonPropertyName("portrait")] string? Portrait);

    internal sealed record V4InstallResult(
        [property: JsonPropertyName("already_installed")] bool AlreadyInstalled,
        [property: JsonPropertyName("voices")] List<V4Bank> Voices);

    internal sealed record V4EngineInfo(
        [property: JsonPropertyName("sample_rate")] int SampleRate,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("bank_id")] string BankId,
        [property: JsonPropertyName("languages")] List<string> Languages);

    /// <summary>送入引擎的一个音符；可选字段为空时不写入 JSON，由引擎使用默认值。</summary>
    internal sealed record V4Note(
        [property: JsonPropertyName("lyric")] string Lyric,
        [property: JsonPropertyName("pitch")] int Pitch,
        [property: JsonPropertyName("start_seconds")] double StartSeconds,
        [property: JsonPropertyName("end_seconds")] double EndSeconds,
        [property: JsonPropertyName("velocity")] int? Velocity = null,
        [property: JsonPropertyName("pitch_curve")] float[][]? PitchCurve = null);

    internal sealed record V4Rendered(
        float[] Samples,
        int SampleRate,
        bool Generated,
        // Samples[0] 在时间轴上的帧位置（采样率为 SampleRate），工程起点附近可能为负。
        long AudioStartFrame,
        IReadOnlyList<string> Warnings);

    internal static class V4Client {
        private static readonly JsonSerializerOptions json = new() {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        private static bool? available;

        /// <summary>原生库是否可加载；结果缓存，找不到库时为 false。</summary>
        public static bool IsAvailable {
            get {
                if (available is null) {
                    try {
                        V4Native.fxv4_version();
                        available = true;
                    } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) {
                        available = false;
                    }
                }
                return available.Value;
            }
        }

        public static List<V4Bank> Scan(string root) {
            Check(V4Native.fxv4_scan(root, out IntPtr text));
            return Deserialize<List<V4Bank>>(TakeString(text)) ?? [];
        }

        public static bool ArchiveIsV4(string archive) => V4Native.fxv4_archive_is_v4(archive) == 1;

        internal static string TakeString(IntPtr pointer) {
            try {
                return Marshal.PtrToStringUTF8(pointer) ?? string.Empty;
            } finally {
                if (pointer != IntPtr.Zero) V4Native.fxv4_free_string(pointer);
            }
        }

        internal static T? Deserialize<T>(string text) => JsonSerializer.Deserialize<T>(text, json);

        internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, json);

        internal static void Check(int status) {
            if (status == 0) return;
            string message = Marshal.PtrToStringUTF8(V4Native.fxv4_last_error()) ?? string.Empty;
            throw new V4Exception(status, string.IsNullOrEmpty(message) ? $"fxv4 error {status}" : message);
        }
    }

    /// <summary>已打开的声库。原生层线程安全；渲染在此串行化，避免多线程同时占满 CPU。</summary>
    internal sealed class V4Engine : IDisposable {
        private static readonly SemaphoreSlim renderGate = new(1, 1);
        private readonly ulong handle;
        private bool disposed;

        public V4EngineInfo Info { get; }

        private V4Engine(ulong handle, V4EngineInfo info) {
            this.handle = handle;
            Info = info;
        }

        public static V4Engine Open(string voicePath) {
            V4Client.Check(V4Native.fxv4_open(voicePath, out ulong handle));
            try {
                V4Client.Check(V4Native.fxv4_info(handle, out IntPtr text));
                var info = V4Client.Deserialize<V4EngineInfo>(V4Client.TakeString(text))
                    ?? throw new V4Exception(2, "fxv4_info returned empty JSON");
                return new V4Engine(handle, info);
            } catch {
                V4Native.fxv4_close(handle);
                throw;
            }
        }

        public V4Rendered Render(IReadOnlyList<V4Note> notes, string? language, CancellationToken cancellation) {
            ObjectDisposedException.ThrowIf(disposed, this);
            string notesJson = V4Client.Serialize(notes);
            renderGate.Wait(cancellation);
            var native = new V4Native.RenderStruct();
            try {
                cancellation.ThrowIfCancellationRequested();
                V4Client.Check(V4Native.fxv4_render(handle, notesJson, language, ref native));
                if (native.Len > int.MaxValue) {
                    throw new V4Exception(2, $"rendered phrase too large ({native.Len} samples)");
                }
                var samples = new float[(int)native.Len];
                if (samples.Length > 0) Marshal.Copy(native.Samples, samples, 0, samples.Length);
                List<string> warnings = native.WarningsJson == IntPtr.Zero
                    ? []
                    : V4Client.Deserialize<List<string>>(Marshal.PtrToStringUTF8(native.WarningsJson) ?? "[]") ?? [];
                long audioStart = checked((long)native.OutputStartFrame - (long)native.SourceOffsetFrames);
                return new V4Rendered(samples, (int)native.SampleRate, native.Generated != 0, audioStart, warnings);
            } finally {
                V4Native.fxv4_free_render(ref native);
                renderGate.Release();
            }
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            V4Native.fxv4_close(handle);
        }
    }

    /// <summary>每个声库路径只保留一个原生引擎；打开昂贵、复用便宜。</summary>
    internal static class V4EngineCache {
        private static readonly ConcurrentDictionary<string, Lazy<V4Engine>> engines = new(StringComparer.Ordinal);

        public static V4Engine Get(string voicePath) =>
            engines.GetOrAdd(voicePath,
                path => new Lazy<V4Engine>(() => V4Engine.Open(path), LazyThreadSafetyMode.PublicationOnly)).Value;

        public static void Evict(string voicePath) {
            if (engines.TryRemove(voicePath, out var lazy) && lazy.IsValueCreated) lazy.Value.Dispose();
        }
    }
}
