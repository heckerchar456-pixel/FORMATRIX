// OpenUtau.Core/DefaultLoid/DefaultLoidSinger.cs
// DefaultLoid: cantante integrado (preinstalado), sin archivos de banco.
//   Nombre: DefaultLoid · Edad: 16 · Personalidad: Default · Modo: NPC

using System;
using System.Collections.Generic;
using System.Text;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.DefaultLoid {

    public sealed class DefaultLoidSinger : USinger {

        public const string SingerId = "OpenLoid.DefaultLoid";

        private static readonly Dictionary<string, string> localizedNames = new Dictionary<string, string>();
        private static readonly List<string> errors = new List<string>();
        private static readonly string[] searchTerms = { "DefaultLoid", "Default", "NPC", "Flame", "OpenLoid" };

        public DefaultLoidSinger() {
            found = true;
            loaded = true;
        }

        public override string Id => SingerId;
        public override string Name => "DefaultLoid";
        public override Dictionary<string, string> LocalizedNames => localizedNames;
        public override IList<string> SearchTerms => searchTerms;
        public override USingerType SingerType => EngineSingerTypes.DefaultLoid;
        public override string BasePath => string.Empty;
        public override string Author => "OpenLoid-Flame";
        public override string Voice => "Flame";
        public override string Location => string.Empty;
        public override string Web => string.Empty;
        public override string Version => "1.0";
        public override string OtherInfo => "Age: 16\nPersonality: Default\nMode: NPC";
        public override IList<string> Errors => errors;

        public override string Avatar => string.Empty;
        public override byte[] AvatarData => DefaultLoidArt.Avatar;
        public override string Portrait => string.Empty;
        public override float PortraitOpacity => 0.67f;
        public override int PortraitHeight => 0;
        public override byte[] LoadPortrait() => DefaultLoidArt.Sprite;
        public override string Sample => string.Empty;
        public override Encoding TextFileEncoding => Encoding.UTF8;

        public override string DefaultPhonemizer => "OpenUtau.Core.DefaultLoid.DefaultLoidSpanishPhonemizer";

        public override IList<USubbank> Subbanks => Array.Empty<USubbank>();
        public override IList<UOto> Otos => emptyOtos;

        public override bool TryGetOto(string phoneme, out UOto oto) {
            oto = default!;
            if (!DefaultLoidPhonemeSet.Contains(phoneme)) return false;
            oto = UOto.OfDummy(phoneme);
            return true;
        }

        public override Dictionary<string, UOto> GetSuggestions(string text, bool isAlias) {
            var result = new Dictionary<string, UOto>();
            foreach (string symbol in DefaultLoidPhonemeSet.AllSymbols) {
                if (!string.IsNullOrEmpty(text) && symbol.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (TryGetOto(symbol, out UOto oto)) result[symbol] = oto;
                if (result.Count >= 40) break;
            }
            return result;
        }

        public static System.Collections.Generic.IEnumerable<USinger> FindAll() {
            yield return new DefaultLoidSinger();
        }
    }
}
