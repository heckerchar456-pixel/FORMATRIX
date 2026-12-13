using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;

namespace OpenUtau.Core.OpenSv;

internal static class DnniContainer
{
	private const long MaximumBytes = 536870912L;

	private const uint Magic = 2143944959u;

	private static readonly byte[] Version3Key = Convert.FromHexString("9ACE85BF9F6E4CDE2F5AD2FFF38BEBCF8E85368749F294E9EF99C1D7542812FE");

	internal static byte[] ReadHeader(Stream stream)
	{
		if (stream.CanSeek && (stream.Length - stream.Position < 28 || stream.Length - stream.Position > 536870912))
		{
			throw new InvalidDataException("DNNI model is outside the supported size range");
		}
		try
		{
			byte[] array = new byte[20];
			stream.ReadExactly(array.AsSpan(0, 8));
			if (BinaryPrimitives.ReadUInt32LittleEndian(array) != 2143944959)
			{
				throw new InvalidDataException("Invalid DNNI signature");
			}
			uint num = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(4));
			switch (num)
			{
			case 1u:
			case 2u:
				stream.ReadExactly(array.AsSpan(8));
				ValidateHeader(array);
				return array;
			default:
				throw new InvalidDataException($"Unknown DNNI version {num}");
			case 3u:
			{
				byte[] array2 = new byte[16];
				stream.ReadExactly(array2);
				using Aes aes = Aes.Create();
				aes.Key = Version3Key;
				aes.IV = array2;
				aes.Mode = CipherMode.CBC;
				aes.Padding = PaddingMode.PKCS7;
				using ICryptoTransform transform = aes.CreateDecryptor();
				using CryptoStream cryptoStream = new CryptoStream(stream, transform, CryptoStreamMode.Read, leaveOpen: true);
				cryptoStream.ReadExactly(array);
				ValidateHeader(array);
				byte[] array3 = new byte[81920];
				long num2 = array.Length;
				int num3;
				while ((num3 = cryptoStream.Read(array3)) != 0)
				{
					num2 += num3;
					if (num2 > 536870888)
					{
						throw new InvalidDataException("DNNI model exceeds the supported size limit");
					}
				}
				if (num2 < 28)
				{
					throw new InvalidDataException("Decrypted DNNI model is truncated");
				}
				return array;
			}
			}
		}
		catch (CryptographicException innerException)
		{
			throw new InvalidDataException("Invalid DNNI v3 encrypted payload or padding", innerException);
		}
		catch (EndOfStreamException innerException2)
		{
			throw new InvalidDataException("Truncated DNNI model header or encrypted payload", innerException2);
		}
	}

	private static void ValidateHeader(ReadOnlySpan<byte> header)
	{
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(4));
		uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(8));
		bool flag = BinaryPrimitives.ReadUInt32LittleEndian(header) != 2143944959;
		if (!flag)
		{
			flag = num - 1 > 1;
		}
		bool flag2 = flag;
		if (!flag2)
		{
			flag2 = (num2 != 2143961343 && num2 != 2143961599) || 1 == 0;
		}
		if (flag2)
		{
			throw new InvalidDataException("Invalid decrypted DNNI model header");
		}
	}
}
