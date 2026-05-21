using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper
{
    /// <summary>
    /// Extracts embedded frontend assets (Resources/Web/**) onto disk so WebView2's
    /// SetVirtualHostNameToFolderMapping can serve them. Idempotent: skips unpacking
    /// when the manifest hash matches the previous run.
    /// </summary>
    public static class WebResourceUnpacker
    {
        private const string ResourcePrefix = "com.insanitydesign.MarkdownViewerPlusPlus.Core.Resources.Web.";

        public static void UnpackTo(string targetRoot)
        {
            if (string.IsNullOrEmpty(targetRoot)) throw new ArgumentNullException(nameof(targetRoot));

            var asm = typeof(WebResourceUnpacker).Assembly;
            var allNames = asm.GetManifestResourceNames();
            var manifestNew = ComputeManifest(asm, allNames);

            var manifestPath = Path.Combine(targetRoot, ".manifest");
            if (Directory.Exists(targetRoot) && File.Exists(manifestPath))
            {
                var manifestExisting = File.ReadAllText(manifestPath);
                if (manifestExisting == manifestNew) return;
            }

            Directory.CreateDirectory(targetRoot);

            foreach (var name in allNames)
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                var relative = name.Substring(ResourcePrefix.Length);
                var diskPath = ResourceNameToDiskPath(targetRoot, relative);

                Directory.CreateDirectory(Path.GetDirectoryName(diskPath));
                using (var src = asm.GetManifestResourceStream(name))
                using (var dst = File.Create(diskPath))
                {
                    src.CopyTo(dst);
                }
            }

            File.WriteAllText(manifestPath, manifestNew);
        }

        /// <summary>
        /// Resource names use '.' as both directory separator and extension marker.
        /// Convention: the last '.' is the file extension; all preceding '.' are directory separators.
        /// File and directory names therefore may not contain '.' (other than the extension).
        /// </summary>
        private static string ResourceNameToDiskPath(string root, string relative)
        {
            var lastDot = relative.LastIndexOf('.');
            if (lastDot < 0) return Path.Combine(root, relative);
            var ext = relative.Substring(lastDot);
            var stem = relative.Substring(0, lastDot);
            var diskPath = stem.Replace('.', Path.DirectorySeparatorChar) + ext;
            return Path.Combine(root, diskPath);
        }

        private static string ComputeManifest(Assembly asm, string[] names)
        {
            var sb = new StringBuilder();
            sb.Append(asm.GetName().Version).Append('\n');
            foreach (var n in names)
            {
                if (!n.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                using (var s = asm.GetManifestResourceStream(n))
                {
                    sb.Append(n).Append('|').Append(s.Length).Append('\n');
                }
            }
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                return Convert.ToBase64String(hash);
            }
        }
    }
}
