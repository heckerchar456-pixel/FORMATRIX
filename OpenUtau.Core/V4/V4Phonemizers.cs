// V4Phonemizers.cs - OpenLoidXV4 的音素器（V4Phone）：自动 / 日语 / 英语 / 中文。
// 歌词到音素的转换由原生引擎完成；音素器只负责把歌词和语言 ID 交给渲染器。
// 语言 ID 沿用 V6 的约定：0 日语、1 英语、4 中文；null 表示由引擎根据歌词与声库自动判断。

using System;
using System.Collections.Generic;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core.V4 {

    public abstract class V4Phonemizer : Phonemizer {
        private static readonly HashSet<string> restLyrics = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "R", "rest", "sil", "pau", "sp",
        };

        /// <summary>该音素器的默认语言 ID；音符上单独指定的语言优先。</summary>
        protected abstract int? DefaultLanguageId { get; }

        public override void SetSinger(USinger singer) { }

        public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevs) {
            string lyric = (notes[0].lyric ?? string.Empty).Trim();
            if (lyric.Length == 0 || restLyrics.Contains(lyric)) {
                return new Result { phonemes = [] };
            }
            return new Result {
                phonemes = [new Phoneme { phoneme = lyric, languageId = notes[0].languageId ?? DefaultLanguageId }],
            };
        }
    }

    [Phonemizer("V4Phone Auto", "V4", null, null)]
    public sealed class V4AutoPhonemizer : V4Phonemizer {
        protected override int? DefaultLanguageId => null;
    }

    [Phonemizer("V4Phone Japanese", "V4 JA", null, "JA")]
    public sealed class V4JapanesePhonemizer : V4Phonemizer {
        protected override int? DefaultLanguageId => 0;
    }

    [Phonemizer("V4Phone English", "V4 EN", null, "EN")]
    public sealed class V4EnglishPhonemizer : V4Phonemizer {
        protected override int? DefaultLanguageId => 1;
    }

    [Phonemizer("V4Phone Chinese", "V4 ZH", null, "ZH")]
    public sealed class V4ChinesePhonemizer : V4Phonemizer {
        protected override int? DefaultLanguageId => 4;
    }
}
