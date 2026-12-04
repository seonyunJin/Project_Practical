// ============================================================================
// Read access to a .usdz package: the root layer and the files it references.
//
// A .usdz is an uncompressed zip whose FIRST file is the root layer (USDZ
// spec). VARCO3D packages hold one model.usda plus its textures. Binary
// layers (.usdc, "PXR-USDC" magic) are rejected with a clear message — the
// built-in importer reads text layers only.
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdzArchive : IDisposable
    {
        private readonly ZipArchive _zip;

        /// <summary>Path of the root layer inside the archive ("model.usda").</summary>
        public readonly string RootLayerPath;
        public readonly UsdLayer Layer;

        private UsdzArchive(ZipArchive zip, string rootLayerPath, UsdLayer layer)
        {
            _zip = zip;
            RootLayerPath = rootLayerPath;
            Layer = layer;
        }

        /// <summary>Open and parse. Throws UsdParseException (or IO errors) on failure.</summary>
        public static UsdzArchive Open(string absolutePath)
        {
            ZipArchive zip = ZipFile.OpenRead(absolutePath);
            try
            {
                ZipArchiveEntry root = zip.Entries.FirstOrDefault(e => IsLayer(e.FullName));
                if (root == null)
                    throw new UsdParseException("the USDZ contains no USD layer");

                byte[] bytes = ReadAll(root);
                if (bytes.Length >= 8 && bytes[0] == 'P' && bytes[1] == 'X' && bytes[2] == 'R' && bytes[3] == '-')
                    throw new UsdParseException(
                        $"'{root.FullName}' is a binary USD (usdc) layer — only text (usda) layers are supported");

                UsdLayer layer = UsdaParser.Parse(bytes);
                return new UsdzArchive(zip, root.FullName, layer);
            }
            catch
            {
                zip.Dispose();
                throw;
            }
        }

        private static bool IsLayer(string name)
            => name.EndsWith(".usda", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".usdc", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".usd", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Resolve an asset path authored in the root layer (relative to the
        /// layer's folder, "./" allowed) to an archive entry, or null.
        /// </summary>
        public ZipArchiveEntry Resolve(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return null;
            string path = assetPath.Replace('\\', '/');
            // "package.usdz[inner/path]" form: keep the inner part.
            int bracket = path.IndexOf('[');
            if (bracket >= 0 && path.EndsWith("]", StringComparison.Ordinal))
                path = path.Substring(bracket + 1, path.Length - bracket - 2);

            string layerDir = Path.GetDirectoryName(RootLayerPath)?.Replace('\\', '/') ?? "";
            string combined = Normalize(path.StartsWith("/", StringComparison.Ordinal)
                ? path.TrimStart('/')
                : (layerDir.Length > 0 ? layerDir + "/" : "") + path);

            return _zip.Entries.FirstOrDefault(e => string.Equals(Normalize(e.FullName), combined, StringComparison.Ordinal))
                   ?? _zip.Entries.FirstOrDefault(e => string.Equals(Normalize(e.FullName), combined,
                       StringComparison.OrdinalIgnoreCase));
        }

        private static string Normalize(string path)
        {
            var parts = new List<string>();
            foreach (string part in path.Replace('\\', '/').Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                parts.Add(part);
            }
            return string.Join("/", parts);
        }

        public static byte[] ReadAll(ZipArchiveEntry entry)
        {
            var bytes = new byte[entry.Length];
            using (Stream input = entry.Open())
            {
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = input.Read(bytes, read, bytes.Length - read);
                    if (n == 0) break;
                    read += n;
                }
                if (read != bytes.Length)
                    throw new IOException($"short read on '{entry.FullName}'");
            }
            return bytes;
        }

        public void Dispose() => _zip.Dispose();
    }
}
