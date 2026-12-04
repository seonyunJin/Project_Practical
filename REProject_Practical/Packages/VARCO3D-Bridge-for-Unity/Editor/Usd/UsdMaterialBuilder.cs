// ============================================================================
// UsdPreviewSurface → pipeline Lit material (Standard / URP/Lit / HDRP/Lit).
//
// Reads the Material prim's surface shader and follows each input either to
// a constant or to a UsdUVTexture node (file, output channel, scale / bias).
// Converted inputs:
//   diffuseColor          → base map (original image bytes, sRGB) or color
//   normal                → normal map (original image bytes)
//   metallic / roughness  → one packed map (see VARCO3DLitTargets), each input
//                           read from its connected channel (VARCO3D ORM image:
//                           roughness = g, metallic = b)
//   occlusion             → ignored on purpose: the AO channel of VARCO3D ORM
//                           maps is practically white
// Other inputs (opacity, emissive, clearcoat, ...) are reported and ignored —
// the VARCO3D exporter does not write them.
//
// Texture files are written next to the prefab ({short}_BaseColor.png, ...)
// through UsdzOutput, so a rebuild overwrites them in place (GUID kept).
// Max texture size follows the source image (up to 8192) — Unity's default
// of 2048 would silently downscale the 4K VARCO3D textures.
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal static class UsdMaterialBuilder
    {
        private enum TextureKind { Color, Normal, Data }

        /// <summary>A shader input: constant value, or a channel of a texture file.</summary>
        private sealed class Input
        {
            public bool Connected;
            public ZipArchiveEntry File;
            public string FilePath;
            public int Channel;            // 0..3 = r, g, b, a; -1 = rgb
            public Vector4 Scale = Vector4.one;
            public Vector4 Bias = Vector4.zero;
            public float[] Constant;       // when not connected
        }

        private static readonly HashSet<string> HandledInputs = new HashSet<string>
        {
            "inputs:diffuseColor", "inputs:normal", "inputs:metallic", "inputs:roughness",
            // Accepted with no effect: occlusion is dropped by design (see above);
            // ior / useSpecularWorkflow do not apply to a metallic-workflow Lit material.
            "inputs:occlusion", "inputs:ior", "inputs:useSpecularWorkflow",
        };

        /// <summary>
        /// Build and save a Lit material for <paramref name="materialPrim"/>.
        /// Returns null when the pipeline has no Lit target or the shader is missing.
        /// </summary>
        public static Material Build(UsdPrim materialPrim, UsdzArchive archive, LitTarget target, UsdzOutput output,
            string matName, List<string> warnings)
        {
            Shader shader = target != null ? Shader.Find(target.ShaderName) : null;
            if (shader == null)
            {
                warnings.Add(target == null
                    ? "The active render pipeline is not Built-in, URP or HDRP — materials were not created."
                    : $"Shader '{target.ShaderName}' not found — materials were not created.");
                return null;
            }

            UsdPrim surface = FindSurface(materialPrim, archive.Layer, warnings);
            var mat = new Material(shader) { name = matName };
            string prefix = output.ShortName;

            if (surface == null)
            {
                target.ApplyBaseColor(mat, null, new Color(0.18f, 0.18f, 0.18f));
                target.ApplyConstants(mat, 0f, 0.5f);
                target.Finish(mat);
                return output.SaveAsset(mat, $"{matName}.mat");
            }

            foreach (UsdAttribute attr in surface.Attributes.Values)
                if (attr.Name.StartsWith("inputs:", StringComparison.Ordinal) && !HandledInputs.Contains(attr.Name))
                    warnings.Add($"Material '{materialPrim.Path}': input '{attr.Name}' is not supported and was ignored.");

            Input diffuse = ResolveInput(surface, "inputs:diffuseColor", archive, new[] { 0.18f, 0.18f, 0.18f }, warnings);
            Input normal = ResolveInput(surface, "inputs:normal", archive, null, warnings);
            Input metallic = ResolveInput(surface, "inputs:metallic", archive, new[] { 0f }, warnings);
            Input roughness = ResolveInput(surface, "inputs:roughness", archive, new[] { 0.5f }, warnings);

            // Base color: a connected texture replaces the constant (UsdPreviewSurface
            // semantics), so the tint is white with a map.
            Texture2D baseTex = diffuse.File != null
                ? CopyTexture(diffuse.File, output, $"{prefix}_BaseColor", TextureKind.Color)
                : null;
            Color baseColor = baseTex != null
                ? Color.white
                : new Color(Comp(diffuse.Constant, 0, 0.18f), Comp(diffuse.Constant, 1, 0.18f), Comp(diffuse.Constant, 2, 0.18f));
            target.ApplyBaseColor(mat, baseTex, baseColor);

            if (normal.File != null)
            {
                Texture2D normalTex = CopyTexture(normal.File, output, $"{prefix}_Normal", TextureKind.Normal);
                if (normalTex != null) target.ApplyNormal(mat, normalTex);
            }

            bool anyPacked = metallic.File != null || roughness.File != null;
            Texture2D packed = anyPacked ? BuildPacked(target, metallic, roughness, output, warnings) : null;
            if (packed != null)
                target.ApplyPacked(mat, packed);
            else
            {
                target.ApplyConstants(mat, Comp(metallic.Constant, 0, 0f), 1f - Comp(roughness.Constant, 0, 0.5f));
            }

            target.Finish(mat);
            // On rebuild this returns the existing .mat with the new content.
            return output.SaveAsset(mat, $"{matName}.mat");
        }

        // ----------------------------------------------------------------
        // Shader graph resolution
        // ----------------------------------------------------------------

        private static UsdPrim FindSurface(UsdPrim materialPrim, UsdLayer layer, List<string> warnings)
        {
            UsdAttribute output = materialPrim.Attr("outputs:surface");
            string target = output?.Connections != null && output.Connections.Count > 0 ? output.Connections[0] : null;
            UsdPrim shader = target != null ? layer.FindPrim(PrimPathOf(target)) : null;
            if (shader == null)
            {
                // No connection: take the first UsdPreviewSurface child.
                foreach (UsdPrim child in materialPrim.Children)
                    if (child.Attr("info:id")?.String == "UsdPreviewSurface") { shader = child; break; }
            }

            if (shader == null)
            {
                warnings.Add($"Material '{materialPrim.Path}' has no UsdPreviewSurface — using a default grey material.");
                return null;
            }
            string id = shader.Attr("info:id")?.String;
            if (id != "UsdPreviewSurface")
            {
                warnings.Add($"Material '{materialPrim.Path}': surface shader '{id}' is not UsdPreviewSurface — using a default grey material.");
                return null;
            }
            return shader;
        }

        private static Input ResolveInput(UsdPrim surface, string name, UsdzArchive archive, float[] fallback,
            List<string> warnings)
        {
            var input = new Input { Constant = fallback };
            UsdAttribute attr = surface.Attr(name);
            if (attr == null) return input;

            if (attr.Connections == null || attr.Connections.Count == 0)
            {
                if (attr.Value is float[] f && f.Length > 0) input.Constant = f;
                else if (attr.Value is double[] d && d.Length > 0) input.Constant = Array.ConvertAll(d, x => (float)x);
                return input;
            }

            string connection = attr.Connections[0];
            UsdPrim source = archive.Layer.FindPrim(PrimPathOf(connection));
            string sourceOutput = OutputNameOf(connection);
            if (source == null || source.Attr("info:id")?.String != "UsdUVTexture")
            {
                warnings.Add($"Shader input '{surface.Path}.{name}' is connected to an unsupported node — using its default.");
                return input;
            }

            string file = source.Attr("inputs:file")?.String;
            ZipArchiveEntry entry = archive.Resolve(file);
            if (entry == null)
            {
                warnings.Add($"Texture '{file}' ({surface.Path}.{name}) is not in the USDZ — using the default value.");
                return input;
            }

            // inputs:st is not followed: VARCO3D leaves it unconnected and every
            // texture uses the mesh's primvars:st (the Lit shaders sample UV0).
            input.Connected = true;
            input.File = entry;
            input.FilePath = file;
            input.Channel = ChannelOf(sourceOutput);
            input.Scale = Vec4(source.Attr("inputs:scale"), Vector4.one);
            input.Bias = Vec4(source.Attr("inputs:bias"), Vector4.zero);
            return input;
        }

        private static string PrimPathOf(string propertyPath)
        {
            int dot = propertyPath.LastIndexOf('.');
            return dot > 0 ? propertyPath.Substring(0, dot) : propertyPath;
        }

        private static string OutputNameOf(string propertyPath)
        {
            int dot = propertyPath.LastIndexOf('.');
            return dot > 0 ? propertyPath.Substring(dot + 1) : "";
        }

        private static int ChannelOf(string output)
        {
            switch (output)
            {
                case "outputs:r": return 0;
                case "outputs:g": return 1;
                case "outputs:b": return 2;
                case "outputs:a": return 3;
                default: return -1; // rgb
            }
        }

        private static Vector4 Vec4(UsdAttribute attr, Vector4 fallback)
        {
            float[] f = attr?.Floats;
            return f != null && f.Length >= 4 ? new Vector4(f[0], f[1], f[2], f[3]) : fallback;
        }

        private static float Comp(float[] values, int i, float fallback)
            => values != null && values.Length > i ? values[i] : fallback;

        // ----------------------------------------------------------------
        // Textures
        // ----------------------------------------------------------------

        /// <summary>Write the original image bytes and import with settings for its role.</summary>
        private static Texture2D CopyTexture(ZipArchiveEntry entry, UsdzOutput output, string baseName, TextureKind kind)
        {
            string ext = Path.GetExtension(entry.FullName).ToLowerInvariant();
            string texPath = output.PathFor($"{baseName}{ext}");
            using (Stream input = entry.Open())
            using (FileStream dest = File.Create(UsdzOutput.ToAbsolutePath(texPath)))
                input.CopyTo(dest);
            return ImportTexture(texPath, kind);
        }

        private static Texture2D ImportTexture(string texPath, TextureKind kind)
        {
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter importer)
            {
                importer.textureType = kind == TextureKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                // Data maps must stay linear; color maps are sRGB.
                importer.sRGBTexture = kind == TextureKind.Color;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.GetSourceTextureWidthAndHeight(out int w, out int h);
                importer.maxTextureSize = MaxSizeFor(Math.Max(w, h));
                importer.SaveAndReimport();
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Failed to import texture '{texPath}'.");
            return tex;
        }

        /// <summary>Smallest importer max size (power of two, 32..8192) that keeps the full resolution.</summary>
        private static int MaxSizeFor(int size)
        {
            int max = 32;
            while (max < size && max < 8192) max *= 2;
            return Math.Max(max, 2048); // never below Unity's default
        }

        /// <summary>
        /// Pack metallic and smoothness (1 - roughness) into the target's map.
        /// An input without a texture uses its constant.
        /// Returns null (caller falls back to constants) on failure.
        /// </summary>
        private static Texture2D BuildPacked(LitTarget target, Input metallic, Input roughness,
            UsdzOutput output, List<string> warnings)
        {
            var decoded = new Dictionary<ZipArchiveEntry, Texture2D>();
            try
            {
                Texture2D mImg = Decode(metallic, decoded, warnings);
                Texture2D rImg = Decode(roughness, decoded, warnings);
                if ((metallic.File != null && mImg == null) || (roughness.File != null && rImg == null))
                    return null;

                Texture2D sizeRef = mImg != null ? mImg : rImg;
                int width = sizeRef.width, height = sizeRef.height;
                if (mImg != null && rImg != null && (mImg.width != rImg.width || mImg.height != rImg.height))
                {
                    warnings.Add("Metallic and roughness maps differ in size — using constant metallic / smoothness.");
                    return null;
                }

                var m = new ChannelReader(metallic, mImg, 0f);
                var r = new ChannelReader(roughness, rImg, 0.5f);

                var pixels = new Color32[width * height];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = target.Pack(ToByte(m.Read(i)), ToByte(1f - r.Read(i)));

                var packed = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                byte[] png;
                try
                {
                    packed.SetPixels32(pixels);
                    png = packed.EncodeToPNG();
                }
                finally
                {
                    Object.DestroyImmediate(packed);
                }

                string texPath = output.PathFor($"{output.ShortName}_{target.PackedSuffix}.png");
                File.WriteAllBytes(UsdzOutput.ToAbsolutePath(texPath), png);
                return ImportTexture(texPath, TextureKind.Data);
            }
            finally
            {
                foreach (Texture2D t in decoded.Values)
                    if (t != null) Object.DestroyImmediate(t);
            }
        }

        /// <summary>Decode a connected input's image once per file (ORM feeds both inputs).</summary>
        private static Texture2D Decode(Input input, Dictionary<ZipArchiveEntry, Texture2D> cache, List<string> warnings)
        {
            if (input.File == null) return null;
            if (cache.TryGetValue(input.File, out Texture2D cached)) return cached;

            // linear: true — these are data maps; values must not be converted.
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!tex.LoadImage(UsdzArchive.ReadAll(input.File), false))
            {
                Object.DestroyImmediate(tex);
                tex = null;
                warnings.Add($"Failed to decode '{input.FilePath}' — using constant metallic / smoothness.");
            }
            cache[input.File] = tex;
            return tex;
        }

        private static byte ToByte(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

        /// <summary>value = pixel[channel] * scale[channel] + bias[channel], or the constant.</summary>
        private readonly struct ChannelReader
        {
            private readonly Color32[] _pixels;
            private readonly int _channel;
            private readonly float _scale;
            private readonly float _bias;
            private readonly float _constant;

            public ChannelReader(Input input, Texture2D image, float fallback)
            {
                _constant = input.Constant != null && input.Constant.Length > 0 ? input.Constant[0] : fallback;
                _pixels = image != null ? image.GetPixels32() : null;
                int channel = input.Channel < 0 ? 0 : input.Channel;
                // Single-channel decodes keep the value in one channel (see LoadImage formats).
                if (image != null)
                {
                    if (image.format == TextureFormat.R8 || image.format == TextureFormat.R16) channel = 0;
                    else if (image.format == TextureFormat.Alpha8) channel = 3;
                }
                _channel = channel;
                _scale = input.Scale[channel];
                _bias = input.Bias[channel];
            }

            public float Read(int index)
            {
                if (_pixels == null) return _constant;
                Color32 c = _pixels[index];
                byte raw = _channel == 0 ? c.r : _channel == 1 ? c.g : _channel == 2 ? c.b : c.a;
                return raw / 255f * _scale + _bias;
            }
        }
    }
}
