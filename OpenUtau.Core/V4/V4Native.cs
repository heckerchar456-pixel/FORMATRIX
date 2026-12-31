// V4Native.cs - OpenLoidXV4 原生库 fxv4 的 P/Invoke 声明（C ABI，接口见 fxv4.h）。

using System;
using System.Runtime.InteropServices;

namespace OpenUtau.Core.V4 {

    /// <summary>fxv4 原生库的原始导入；失败统一由 <see cref="V4Client"/> 转换为 <see cref="V4Exception"/>。</summary>
    internal static class V4Native {
        internal const string LibraryName = "fxv4";

        [StructLayout(LayoutKind.Sequential)]
        internal struct RenderStruct {
            public IntPtr Samples;
            public ulong Len;
            public uint SampleRate;
            public int Generated;
            public ulong OutputStartFrame;
            public ulong SourceOffsetFrames;
            public IntPtr WarningsJson;
        }

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr fxv4_version();

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr fxv4_last_error();

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void fxv4_free_string(IntPtr text);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_archive_is_v4([MarshalAs(UnmanagedType.LPUTF8Str)] string archive);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_scan([MarshalAs(UnmanagedType.LPUTF8Str)] string root, out IntPtr json);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_install(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string archive,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string banksDir,
            out IntPtr json);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_open([MarshalAs(UnmanagedType.LPUTF8Str)] string voicePath, out ulong handle);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_close(ulong handle);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_info(ulong handle, out IntPtr json);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int fxv4_render(
            ulong handle,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string notesJson,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? language,
            ref RenderStruct output);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void fxv4_free_render(ref RenderStruct render);
    }
}
