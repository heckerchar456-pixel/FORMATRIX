using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenUtau.Core.V6;

public static class V6Speakers
{
	private sealed record Row(string label, int? pitch, string[]? voices);

	private sealed record Table(string[] models, Row[] rows);

	private sealed record Catalog(Table[] tables);

	private static readonly Lazy<Catalog> catalog = new Lazy<Catalog>(() =>
	{
		using Stream utf8Json = typeof(V6Speakers).Assembly.GetManifestResourceStream("V6Speakers.json");
		return JsonSerializer.Deserialize<Catalog>(utf8Json);
	});

	private static Table? Find(V6Registration registration)
	{
		return catalog.Value.tables.FirstOrDefault((Table table) => Enumerable.Contains(table.models, registration.TimbreModel));
	}

	public static IReadOnlyList<V6Speaker> Available(V6Singer singer)
	{
		Table table = Find(singer.Registration);
		if (table == null)
		{
			return Array.Empty<V6Speaker>();
		}
		return table.rows.Select((Row row, int index) => new V6Speaker(index, Describe(index, row))).ToList();
	}

	private static string Describe(int index, Row row)
	{
		string text = (string.IsNullOrEmpty(row.label) ? $"Row {index}" : $"{index}: {row.label}");
		if (row.voices != null)
		{
			return text + " (" + string.Join(", ", row.voices) + ")";
		}
		return text;
	}

	public static int NPIdx(V6Singer singer, int row)
	{
		V6Registration registration = singer.Registration;
		if (row == registration.TimbreRow)
		{
			return registration.NPIdx;
		}
		Table table = Find(registration) ?? throw new InvalidDataException(registration.TimbreModel + " has no known speakers.");
		if (row < 0 || row >= table.rows.Length)
		{
			throw new InvalidDataException($"{registration.TimbreModel} has no speaker row {row}.");
		}
		return row | ((table.rows[row].pitch ?? registration.PitchRow) << 8);
	}
}
