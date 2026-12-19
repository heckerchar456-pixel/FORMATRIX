using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace OpenUtau.Core.OpenSv;

internal static class OpenSvPackageArchive
{
	public static ZipArchive Open(Stream source)
	{
		Stream stream = source;
		try
		{
			Span<byte> buffer = stackalloc byte[8];
			if (source.Length >= buffer.Length)
			{
				source.ReadExactly(buffer);
				if (((ReadOnlySpan<byte>)buffer.Slice(0, 4)).SequenceEqual("SVPK"u8))
				{
					long num = 8L + (long)BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice(4));
					if (num > source.Length - 4)
					{
						throw new InvalidDataException("Truncated SVPK header");
					}
					source.Position = num;
					source.ReadExactly(buffer.Slice(0, 4));
					if (!((ReadOnlySpan<byte>)buffer.Slice(0, 4)).SequenceEqual("PK\u0003\u0004"u8))
					{
						throw new InvalidDataException("SVPK header is not followed by a ZIP archive");
					}
					source.Position = num;
					stream = new FileStream(Path.Combine(Path.GetTempPath(), $"opensv-{Guid.NewGuid():N}.zip"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
					source.CopyTo(stream);
					source.Dispose();
				}
			}
			stream.Position = 0L;
			return new ZipArchive(stream, ZipArchiveMode.Read);
		}
		catch
		{
			if (stream != source)
			{
				stream.Dispose();
			}
			source.Dispose();
			throw;
		}
	}
}
