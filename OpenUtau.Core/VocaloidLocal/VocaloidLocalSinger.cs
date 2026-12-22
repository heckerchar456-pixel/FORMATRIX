// VocaloidLocalSinger.cs - a VOCALOID2-4 bank folder (*.ddi + *.ddb) rendered on-device.
// Looked up under <Singers>/VocaloidLocal/<name>/. Separate from VocaloidSinger (Windows-registry bridge).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core.VocaloidLocal {

    public sealed class VocaloidLocalSinger : USinger {
        public const string FolderName = "VocaloidLocal";
        private static readonly Dictionary<string, string> noNames = new Dictionary<string, string>();
        private readonly List<string> errors = new List<string>();
        private readonly string directory, ddi, ddb;
        private VocaloidLocalVoice? voice;
        private readonly object gate = new object();

        public VocaloidLocalSinger(string directory, string ddi, string ddb) {
            this.directory = directory; this.ddi = ddi; this.ddb = ddb;
            found = true; loaded = true;
        }

        /// <summary>Opens the bank on first use (index parse only; audio is read per unit).</summary>
        public VocaloidLocalVoice GetVoice() {
            lock (gate) {
                if (voice != null) return voice;
                voice = new VocaloidLocalVoice(VocaloidLocalBank.Open(ddi, ddb));
                return voice;
            }
        }

        public override string Id => FolderName + ":" + System.IO.Path.GetFileName(directory);
        public override string Name => System.IO.Path.GetFileName(directory);
        public override Dictionary<string, string> LocalizedNames => noNames;
        public override USingerType SingerType => EngineSingerTypes.Vocaloid;
        public override string BasePath => directory;
        public override string Author => string.Empty;
        public override string Voice => string.Empty;
        public override string Location => directory;
        public override string Web => string.Empty;
        public override string Version => "VOCALOID2-4 (local)";
        public override string OtherInfo => "Rendered on this device from " + System.IO.Path.GetFileName(ddi);
        public override IList<string> Errors => errors;
        public override string Avatar => string.Empty;
        public override string Portrait => string.Empty;
        public override float PortraitOpacity => 0.67f;
        public override int PortraitHeight => 0;
        public override string Sample => string.Empty;
        public override string DefaultPhonemizer => "OpenUtau.Plugin.Builtin.VocaloidJapanesePhonemizer";
        public override Encoding TextFileEncoding => Encoding.UTF8;
        public override bool AllowsTrailingPhonemes => true;
        public override IList<USubbank> Subbanks => Array.Empty<USubbank>();
        public override IList<UOto> Otos => emptyOtos;

        public override bool TryGetOto(string phoneme, out UOto oto) {
            oto = UOto.OfDummy(phoneme);
            return true;
        }

        public override void FreeMemory() { }

        public static IEnumerable<USinger> FindAll() {
            var roots = new List<string>();
            try { roots.Add(System.IO.Path.Combine(PathManager.Inst.SingersInstallPath, FolderName)); } catch (Exception e) { Log.Warning(e, "VocaloidLocal root"); }
            try { roots.Add(System.IO.Path.Combine(PathManager.Inst.SingersPath, FolderName)); } catch { }
            foreach (string root in roots.Distinct()) {
                if (!Directory.Exists(root)) continue;
                foreach (string dir in Directory.EnumerateDirectories(root)) {
                    string? ddiFile = Directory.EnumerateFiles(dir, "*.ddi").FirstOrDefault();
                    string? ddbFile = Directory.EnumerateFiles(dir, "*.ddb").FirstOrDefault();
                    if (ddiFile != null && ddbFile != null) yield return new VocaloidLocalSinger(dir, ddiFile, ddbFile);
                }
            }
        }
    }
}
