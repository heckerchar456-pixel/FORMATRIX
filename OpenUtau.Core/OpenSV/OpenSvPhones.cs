using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenUtau.Core.OpenSv;

public static class OpenSvPhones
{
	public sealed record Phone(string Name, string Type, string Token)
	{
		public bool IsNucleus
		{
			get
			{
				string type = Type;
				if (type == "vowel" || type == "diphthong")
				{
					return true;
				}
				return false;
			}
		}
	}

	private static readonly Lazy<Dictionary<string, Dictionary<string, Phone>>> Sets = new Lazy<Dictionary<string, Dictionary<string, Phone>>>(() =>
	{
		using Stream utf8Json = typeof(OpenSvPhones).Assembly.GetManifestResourceStream("OpenSV.phones.json");
		using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
		return jsonDocument.RootElement.EnumerateArray().ToDictionary((JsonElement set) => set.GetProperty("name").GetString().Split('-')[0], (JsonElement set) => set.GetProperty("phonemes").EnumerateArray().ToDictionary((JsonElement p) => p.GetProperty("name").GetString(), (JsonElement p) => new Phone(p.GetProperty("name").GetString(), p.GetProperty("type").GetString(), p.GetProperty("token").GetString())));
	});

	private static readonly Dictionary<string, string> Codes = new Dictionary<string, string>
	{
		["english"] = "en",
		["japanese"] = "ja",
		["mandarin"] = "zh",
		["cantonese"] = "yue",
		["spanish"] = "es",
		["korean"] = "ko"
	};

	public static IReadOnlyDictionary<string, Phone> Get(string language)
	{
		if (!Sets.Value.TryGetValue(language, out Dictionary<string, Phone> value))
		{
			throw new NotSupportedException("OpenSV phoneme set '" + language + "' is unavailable");
		}
		return value;
	}

	public static string Alias(string language, string phone)
	{
		return Codes.GetValueOrDefault(language, language) + "/" + phone;
	}

	public static (string Language, string Symbol) DecodeAlias(string alias, string defaultLanguage)
	{
		int slash = alias.IndexOf('/');
		if (slash > 0)
		{
			string key = Codes.FirstOrDefault((KeyValuePair<string, string> p) => p.Value == alias.Substring(0, slash)).Key;
			if (key != null)
			{
				return (Language: key, Symbol: alias.Substring(slash + 1));
			}
		}
		int num = alias.IndexOf(':');
		if (num <= 0 || !Sets.Value.ContainsKey(alias.Substring(0, num)))
		{
			return (Language: defaultLanguage, Symbol: alias);
		}
		return (Language: alias.Substring(0, num), Symbol: alias.Substring(num + 1));
	}
}
