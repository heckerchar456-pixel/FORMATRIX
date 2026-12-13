using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenUtau.Core.OpenSv;

internal static class LegacyVoiceMetadata
{
	private static readonly byte[] Key = Convert.FromHexString("9ACE85BF9F6E4CDE2F5AD2FFF38BEBCF8E85368749F294E9EF99C1D7542812FE");

	internal static ReadOnlyMemory<byte> Decode(ReadOnlyMemory<byte> bytes)
	{
		if (bytes.Length < 196 || !bytes.Span.Slice(192, 4).SequenceEqual("SVDB"u8))
		{
			return bytes;
		}
		if (bytes.Length < 232 || bytes.Length > 4194500)
		{
			throw new InvalidDataException("Invalid legacy voice metadata size");
		}
		try
		{
			using Aes aes = Aes.Create();
			aes.Key = Key;
			JsonObject jsonObject = JsonNode.Parse(aes.DecryptCbc(bytes.Span.Slice(212, bytes.Length - 216), bytes.Span.Slice(196, 16)))?.AsObject() ?? throw new InvalidDataException("Empty legacy voice metadata");
			(string, string)[] array = new (string, string)[6]
			{
				("base_model", "acoustic"),
				("pitch_model", "vocoder"),
				("timing_model", "duration"),
				("f0_model", "f0"),
				("pitch", "f0_style"),
				("timing", "duration_style")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (key, propertyName) = array[i];
				if (jsonObject.Remove(key, out JsonNode value) && !jsonObject.ContainsKey(propertyName))
				{
					jsonObject[propertyName] = value;
				}
			}
			return JsonSerializer.SerializeToUtf8Bytes(jsonObject);
		}
		catch (CryptographicException innerException)
		{
			throw new InvalidDataException("Invalid encrypted voice metadata", innerException);
		}
	}
}
