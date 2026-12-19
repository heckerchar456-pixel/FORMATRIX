using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Classic {
    public static class ClassicSingerLoader {
        static USinger AdjustSingerType(Voicebank v) {
            switch (v.SingerType) {
                case USingerType.Enunu:
                    return new Core.Enunu.EnunuSinger(v) as USinger;
                case USingerType.DiffSinger:
                    return new Core.DiffSinger.DiffSingerSinger(v) as USinger;
                case USingerType.Voicevox:
                    return new Core.Voicevox.VoicevoxSinger(v) as USinger;
                case USingerType.Neutrino:
                    return new Core.Neutrino.NeutrinoSinger(v) as USinger;
                default:
                    // VOCALOID6 音源与经典音源共用 character.txt，通过 v6.yaml 区分。
                    var bankDir = System.IO.Path.GetDirectoryName(v.File);
                    if (bankDir != null && System.IO.File.Exists(System.IO.Path.Combine(bankDir, "v6.yaml"))) {
                        return new Core.V6.V6Singer(v) as USinger;
                    }
                    return new ClassicSinger(v) as USinger;
            }
        }
        public static IEnumerable<USinger> FindAllSingers() {
            List<USinger> singers = new List<USinger>();
            foreach (var path in PathManager.Inst.SingersPaths) {
                var loader = new VoicebankLoader(path);
                singers.AddRange(loader.SearchAll()
                    .Select(AdjustSingerType));
            }
            return singers;
        }
    }
}
