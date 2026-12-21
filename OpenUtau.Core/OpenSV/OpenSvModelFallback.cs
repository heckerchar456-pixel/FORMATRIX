using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OpenUtau.Core.OpenSv {
    /// <summary>
    /// 可作为模型来源的已安装声库。
    /// </summary>
    internal sealed record OpenSvModelDonor(string[] Languages, IReadOnlyDictionary<string, string> Models);

    /// <summary>
    /// 有些声库包只携带自己的 acoustic 模型，duration、f0、vocoder 由其他声库共享。
    /// 共享模型不在模型库中时，借用另一个已完整安装的声库的同族模型，
    /// 并在独立的覆盖目录中以该声库 info.nofs 所引用的文件名建立链接，不改动模型库本身。
    /// </summary>
    internal static class OpenSvModelFallback {
        // acoustic 是声库自身的音色，不能借用。
        static readonly string[] BorrowableFamilies = { "duration", "f0", "vocoder" };

        /// <summary>
        /// 构建包含全部四个模型的覆盖目录。
        /// 声库的 acoustic 不存在、模型已齐全、信息文件未声明全部四族，或没有合适的来源声库时返回 null。
        /// </summary>
        internal static string? TryBuild(
            string configurationPath,
            string modelsPath,
            IReadOnlyDictionary<string, string> models,
            IReadOnlyCollection<string>? languages,
            IEnumerable<OpenSvModelDonor> donors) {
            if (!OpenSvSinger.Families.All(models.ContainsKey) || !Exists(modelsPath, "acoustic", models)) {
                return null;
            }
            string[] missing = BorrowableFamilies.Where(family => !Exists(modelsPath, family, models)).ToArray();
            if (missing.Length == 0) {
                return null;
            }
            // 同一个来源声库提供全部缺失的族，保证 vocoder、duration、f0 彼此配套。
            OpenSvModelDonor? donor = donors
                .Where(d => missing.All(family => Exists(modelsPath, family, d.Models)))
                .OrderByDescending(d => languages != null && d.Languages.Intersect(languages, StringComparer.OrdinalIgnoreCase).Any())
                .FirstOrDefault();
            if (donor == null) {
                return null;
            }
            string overlay = OverlayDirectory(configurationPath, modelsPath);
            foreach (string family in OpenSvSinger.Families) {
                string source = missing.Contains(family)
                    ? OpenSvSinger.ModelPath(family, donor.Models[family], modelsPath)
                    : OpenSvSinger.ModelPath(family, models[family], modelsPath);
                Link(Path.Combine(overlay, family, models[family] + ".dnni"), source);
            }
            return overlay;
        }

        static bool Exists(string modelsPath, string family, IReadOnlyDictionary<string, string> models) {
            return models.TryGetValue(family, out string? id) && File.Exists(OpenSvSinger.ModelPath(family, id, modelsPath));
        }

        static string OverlayDirectory(string configurationPath, string modelsPath) {
            string root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(modelsPath)) ?? modelsPath;
            string voice = Path.GetFileName(Path.GetDirectoryName(configurationPath)) ?? "voice";
            string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(configurationPath)))[..12];
            string name = string.Concat(voice.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(root, "fallback", name + "-" + hash);
        }

        static void Link(string target, string source) {
            var info = new FileInfo(target);
            if (info.LinkTarget != null || info.Exists) {
                // 链接仍指向当前来源，或复制出的文件大小一致，则无需重建；失效或过期的链接先删除。
                if (info.LinkTarget == source && File.Exists(source)) {
                    return;
                }
                if (info.LinkTarget == null && info.Length == new FileInfo(source).Length) {
                    return;
                }
                info.Delete();
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try {
                File.CreateSymbolicLink(target, source);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) {
                // 无法创建符号链接的文件系统（如 FAT 存储卡）改为复制。
                File.Copy(source, target, true);
            }
        }
    }
}
