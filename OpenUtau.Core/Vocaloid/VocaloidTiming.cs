using System;
using System.Linq;
using OpenUtau.Api;

namespace OpenUtau.Core.Vocaloid;

internal static class VocaloidTiming
{
	internal static Phonemizer.Phoneme[] PackByNote(Phonemizer.Phoneme[] phones, int notePosition, int noteEnd)
	{
		IGrouping<int, Phonemizer.Phoneme>[] array = (from phone in phones
			group phone by phone.scorePosition.GetValueOrDefault(notePosition) into @group
			orderby @group.Key
			select @group).ToArray();
		Phonemizer.Phoneme[] array2 = new Phonemizer.Phoneme[array.Length];
		for (int num = 0; num < array.Length; num++)
		{
			IGrouping<int, Phonemizer.Phoneme> grouping = array[num];
			Phonemizer.Phoneme phoneme = grouping.First();
			phoneme.phoneme = string.Join(" ", from phone in grouping
				select phone.phoneme into symbol
				where !string.IsNullOrWhiteSpace(symbol)
				select symbol);
			phoneme.error = grouping.Select((Phonemizer.Phoneme phone) => phone.error).FirstOrDefault((Exception error) => error != null);
			phoneme.scorePosition = grouping.Key;
			phoneme.position = grouping.Key;
			phoneme.end = ((num + 1 < array.Length) ? array[num + 1].Key : noteEnd);
			array2[num] = phoneme;
		}
		return array2;
	}
}
