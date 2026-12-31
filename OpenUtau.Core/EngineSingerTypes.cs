using OpenUtau.Core.Ustx;

namespace OpenUtau.Core {
    /// <summary>
    /// 扩展歌手引擎使用的 <see cref="USingerType"/> 取值。
    /// 这些值以常量强制转换方式声明，避免改动 Ustx 下的枚举定义（保持 USTX 兼容）。
    /// </summary>
    public static class EngineSingerTypes {
        /// <summary>OpenSV 引擎。</summary>
        public const USingerType OpenSv = (USingerType)0x10;

        /// <summary>OpenOv 引擎。</summary>
        public const USingerType OpenOv = (USingerType)0x11;

        /// <summary>VOCALOID6 引擎。</summary>
        public const USingerType V6 = (USingerType)0x12;

        /// <summary>OpenLoidXV4 引擎：VOCALOID4 声库，由原生库 fxv4 渲染。</summary>
        public const USingerType V4 = (USingerType)0x17;

        /// <summary>经典 VOCALOID 引擎（桥接）。</summary>
        public const USingerType Vocaloid = (USingerType)0x14;

        /// <summary>SynthV 离线标准引擎。</summary>
        public const USingerType SynthVStd = (USingerType)0x15;

        /// <summary>DefaultLoid：内置的源滤波合成歌手，不需要安装文件。</summary>
        public const USingerType DefaultLoid = (USingerType)0x16;
    }
}
