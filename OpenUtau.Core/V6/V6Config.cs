using System.IO;

namespace OpenUtau.Core.V6;

public sealed class V6Config
{
	public int format_version = 1;

	public string bank_id = string.Empty;

	public int language_id;

	public string? host_directory;

	public string? native_directory;

	public string? dotnet;

	public string? wine;

	public string? wine_prefix;

	public string? model_directory;

	public string? expression_library;

	public string? vxbeta_vocoder;

	public int timeout_seconds = 600;

	public void Validate()
	{
		if (format_version != 1)
		{
			throw new InvalidDataException($"Unsupported V6 package version {format_version}.");
		}
		if (string.IsNullOrWhiteSpace(bank_id))
		{
			throw new InvalidDataException("v6.yaml requires bank_id.");
		}
		int num = language_id;
		if ((uint)num > 1u && num != 4)
		{
			throw new InvalidDataException("V6 language_id must be 0 (JP), 1 (EN), or 4 (ZH).");
		}
		if (timeout_seconds < 1 || timeout_seconds > 3600)
		{
			throw new InvalidDataException("V6 timeout_seconds must be 1 through 3600.");
		}
	}
}
