using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core;
using OpenUtau.Core.OpenSv;
using OpenUtau.Core.OpenOv;
using OpenUtauMobile.Services.SingerPlugins;
using SharpCompress.Archives;
using SharpCompress.Readers;

namespace OpenUtauMobile.Services
{
    /// <summary>OpenSV、Omnivocal、V6、OpenLoidXV4、Std、Vocaloid 的单文件安装入口；不使用编码向导。</summary>
    internal static class EngineSingerInstallers
    {
        internal static bool Handles(string id) => id is "builtin:opensv" or "builtin:omnivocal"
            or "builtin:v6" or "builtin:v4" or "builtin:std" or "builtin:vocaloid";

        internal static async Task InstallAsync(string id, string source, IProgress<(double Percent, string Message)> progress,
            CancellationToken token)
        {
            switch (id)
            {
                case "builtin:opensv":
                    await SingerDiscoveryService.Instance.MaintainAsync(async () =>
                    {
                        progress.Report((-1, Path.GetFileName(source)));
                        var voices = await Task.Run(() => SfpkInstaller.Preview(source, token), token);
                        if (voices.Count == 0) throw new InvalidDataException("No voices found in the package.");
                        await SfpkInstaller.InstallAsync(voices, null,
                            new Progress<string>(message => progress.Report((-1, message))), token);
                    });
                    break;
                case "builtin:omnivocal":
                    await InstallFolderAsync(source, progress, token,
                        root => IsOmnivocalRoot(root) || File.Exists(Path.Combine(root, "omnivocal.yaml")),
                        "Omnivocal voice needs omnivocal.yaml with models/, or definition/ and model/ folders.", (root, name) =>
                        {
                            string destination = OpenOvSinger.VoicesPath;
                            Directory.CreateDirectory(destination);
                            if (File.Exists(Path.Combine(root, "omnivocal.yaml")))
                                CopyDirectory(root, Path.Combine(destination, name));
                            else
                                OpenOV.VoiceImporter.Import(root, destination);
                        });
                    break;
                case "builtin:v6":
                    await InstallFolderAsync(source, progress, token,
                        root => File.Exists(Path.Combine(root, "v6.yaml")),
                        "VOCALOID6 voice needs v6.yaml (and character.txt / bank.json) in its folder.", CopyToSingers);
                    break;
                case "builtin:v4":
                    await InstallFolderAsync(source, progress, token,
                        root => File.Exists(Path.Combine(root, "voicebank.json"))
                            || (Directory.EnumerateFiles(root, "*.ddi").Any() && Directory.EnumerateFiles(root, "*.ddb").Any()),
                        "VOCALOID4 bank needs voicebank.json, or a .ddi and a .ddb in the same folder (zip/rar).", (root, name) =>
                            CopyDirectory(root, Path.Combine(PathManager.Inst.SingersInstallPath, OpenUtau.Core.V4.V4Singer.FolderName, name)));
                    break;
                case "builtin:std":
                    throw new NotSupportedException("Synthesizer V Std installation needs the Windows Creator CLI (utau2svdc2.exe), which cannot run on Android.");
                case "builtin:vocaloid":
                    await InstallFolderAsync(source, progress, token,
                        root => Directory.EnumerateFiles(root, "*.ddi").Any() && Directory.EnumerateFiles(root, "*.ddb").Any(),
                        "VOCALOID2-4 bank needs a .ddi and a .ddb in the same folder (zip/rar).", (root, name) =>
                            CopyDirectory(root, Path.Combine(PathManager.Inst.SingersInstallPath, OpenUtau.Core.VocaloidLocal.VocaloidLocalSinger.FolderName, name)));
                    break;
                default:
                    throw new InvalidOperationException("Unknown installer: " + id);
            }
        }

        private static bool IsOmnivocalRoot(string root) =>
            Directory.Exists(Path.Combine(root, "definition")) && Directory.Exists(Path.Combine(root, "model"));

        private static void CopyToSingers(string root, string name)
        {
            string destination = Path.Combine(PathManager.Inst.SingersInstallPath, name);
            CopyDirectory(root, destination);
        }

        /// <summary>解包到临时目录，定位声库根目录并校验，再在目录锁内发布。</summary>
        private static async Task InstallFolderAsync(string source, IProgress<(double Percent, string Message)> progress,
            CancellationToken token, Func<string, bool> isRoot, string invalidMessage, Action<string, string> publish)
        {
            string workspace = Path.GetFullPath(Path.Combine(PathManager.Inst.CachePath, "EngineSingerInstall", Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(workspace);
                await Task.Run(() => Extract(source, workspace, progress, token), token);
                string? root = FindRoot(workspace, isRoot);
                if (root == null) throw new InvalidDataException(invalidMessage);
                string name = string.Equals(Path.GetFullPath(root), workspace, StringComparison.Ordinal)
                    ? Path.GetFileNameWithoutExtension(source)
                    : Path.GetFileName(root);
                token.ThrowIfCancellationRequested();
                progress.Report((80, name));
                await SingerDiscoveryService.Instance.MaintainAsync(() => Task.Run(() => publish(root, name), token));
                progress.Report((100, name));
            }
            finally
            {
                try { if (Directory.Exists(workspace)) Directory.Delete(workspace, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static string? FindRoot(string workspace, Func<string, bool> isRoot)
        {
            if (isRoot(workspace)) return workspace;
            return Directory.EnumerateDirectories(workspace, "*", SearchOption.AllDirectories)
                .OrderBy(path => path.Length).FirstOrDefault(isRoot);
        }

        private static void Extract(string source, string workspace, IProgress<(double Percent, string Message)> progress, CancellationToken token)
        {
            using FileStream input = File.OpenRead(source);
            using IArchive archive = ArchiveFactory.OpenArchive(input, new ReaderOptions());
            string prefix = Path.TrimEndingDirectorySeparator(workspace) + Path.DirectorySeparatorChar;
            var entries = archive.Entries.Where(entry => !entry.IsDirectory).ToList();
            for (int index = 0; index < entries.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                string key = (entries[index].Key ?? "").Replace('\\', '/');
                if (key.Length == 0) continue;
                string path = Path.GetFullPath(Path.Combine(workspace, key));
                if (Path.IsPathRooted(key) || !path.StartsWith(prefix, StringComparison.Ordinal))
                    throw new IOException("Archive entry escapes the install folder: " + key);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using Stream stream = entries[index].OpenEntryStream();
                using FileStream output = File.Create(path);
                stream.CopyTo(output);
                progress.Report((index * 70d / Math.Max(1, entries.Count), key));
            }
        }

        private static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.EnumerateFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            foreach (string directory in Directory.EnumerateDirectories(from))
                CopyDirectory(directory, Path.Combine(to, Path.GetFileName(directory)));
        }
    }
}
