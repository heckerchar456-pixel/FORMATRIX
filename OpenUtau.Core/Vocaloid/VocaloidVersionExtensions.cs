namespace OpenUtau.Core.Vocaloid;

public static class VocaloidVersionExtensions
{
	public static string GetDisplayName(this VocaloidVersion version)
	{
		return version switch
		{
			VocaloidVersion.Vocaloid2 => "VOCALOID2", 
			VocaloidVersion.Vocaloid3 => "VOCALOID3", 
			VocaloidVersion.Vocaloid4 => "VOCALOID4", 
			VocaloidVersion.Vocaloid5 => "VOCALOID5", 
			_ => "VOCALOID", 
		};
	}

	public static bool SupportsCrossSynthesis(this VocaloidVersion version)
	{
		return version >= VocaloidVersion.Vocaloid4;
	}

	public static bool SupportsGrowl(this VocaloidVersion version)
	{
		return version >= VocaloidVersion.Vocaloid4;
	}

	public static bool SupportsEVEC(this VocaloidVersion version)
	{
		return version >= VocaloidVersion.Vocaloid4;
	}

	public static string GetPreferredProjectExtension(this VocaloidVersion version)
	{
		return version switch
		{
			VocaloidVersion.Vocaloid2 => ".vsq", 
			VocaloidVersion.Vocaloid3 => ".vsqx", 
			VocaloidVersion.Vocaloid4 => ".vsqx", 
			VocaloidVersion.Vocaloid5 => ".vpr", 
			_ => ".vsqx", 
		};
	}
}
