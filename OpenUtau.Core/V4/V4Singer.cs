// V4Singer.cs - OpenLoidXV4 歌手：VOCALOID4 声库（.ddb + .ddi），由原生库 fxv4 在本机渲染。
// 声库位于 <Singers>/OpenLoidXV4/<名称>/；与 VocaloidLocal（VOCALOID2-4 旧引擎）互不干扰。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.V4 {

    public sealed class V4Singer : USinger {
        public const string FolderName = "OpenLoidXV4";
        private static readonly Dictionary<string, string> noNames = new Dictionary<string, string>();
        private readonly List<string> errors = [];
        private readonly V4Bank bank;

        internal V4Singer(V4Bank bank) {
            this.bank = bank;
            found = Directory.Exists(bank.Root) && File.Exists(bank.VoicePath);
            loaded = found;
        }

        /// <summary>交给原生引擎的路径：声库的 .ddb 文件（不是文件夹）。</summary>
        internal string VoicePath => bank.VoicePath;

        public override string Id => "v4:" + (string.IsNullOrWhiteSpace(bank.BankId) ? bank.Folder : bank.BankId);
        public override string Name => bank.Name;
        public override Dictionary<string, string> LocalizedNames => noNames;
        public override USingerType SingerType => EngineSingerTypes.V4;
        public override string BasePath => bank.Root;
        public override string Author => string.Empty;
        public override string Voice => string.Empty;
        public override string Location => bank.Root;
        public override string Web => string.Empty;
        public override string Version => "VOCALOID4";
        public override string OtherInfo => "OpenLoidXV4 · " + Path.GetFileName(bank.DdbPath);
        public override IList<string> Errors => errors;
        public override string Avatar => bank.Profile ?? string.Empty;
        public override string Portrait => bank.Portrait ?? bank.Profile ?? string.Empty;
        public override float PortraitOpacity => 0.67f;
        public override int PortraitHeight => 0;
        public override string Sample => string.Empty;
        public override string DefaultPhonemizer => typeof(V4AutoPhonemizer).FullName!;
        public override Encoding TextFileEncoding => Encoding.UTF8;
        public override IList<USubbank> Subbanks => Array.Empty<USubbank>();
        public override IList<UOto> Otos => emptyOtos;

        public override bool TryGetOto(string phoneme, out UOto oto) {
            oto = UOto.OfDummy(phoneme);
            return true;
        }

        public override void FreeMemory() => V4EngineCache.Evict(bank.VoicePath);

        public static IEnumerable<USinger> FindAll() {
            if (!V4Client.IsAvailable) yield break;
            var roots = new List<string>();
            try { roots.Add(Path.Combine(PathManager.Inst.SingersInstallPath, FolderName)); } catch (Exception e) { Log.Warning(e, "V4 root"); }
            try { roots.Add(Path.Combine(PathManager.Inst.SingersPath, FolderName)); } catch { }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots.Distinct()) {
                if (!Directory.Exists(root)) continue;
                List<V4Bank> banks;
                try {
                    banks = V4Client.Scan(root);
                } catch (V4Exception e) {
                    Log.Warning(e, "V4 scan failed: {Root}", root);
                    continue;
                }
                foreach (var bank in banks) {
                    var singer = new V4Singer(bank);
                    if (seen.Add(singer.Id)) yield return singer;
                }
            }
        }
    }
}
