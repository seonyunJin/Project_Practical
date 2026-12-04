// ============================================================================
// Built-in USDZ importer: USD layer → GameObject hierarchy + saved assets.
//
// The hierarchy mirrors the prims under the default prim:
//
//   {short}                 ← default prim ("root": SkelRoot / Xform)
//   ├ skel                  ← Skeleton
//   │  └ Root / Hips / ...  ← joints
//   └ mesh_0                ← Mesh (SkinnedMeshRenderer when bound to a skeleton)
//
// Prims without a scene presence (Material, Shader, SkelAnimation) create no
// GameObject. Unsupported prim types are reported and skipped.
//
// Assets written through UsdzOutput: {short}_Mesh.asset, {short}_Mat.mat and
// its textures. The Generic clip is returned in memory — the caller decides
// whether it is saved (Generic rig) or only used for the Humanoid bake.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdBuildResult
    {
        public GameObject Root;
        /// <summary>Generic clip (not saved yet), or null for a static asset.</summary>
        public AnimationClip GenericClip;
        public readonly List<string> Warnings = new List<string>();
    }

    internal static class UsdSceneBuilder
    {
        private static readonly HashSet<string> GroupTypes = new HashSet<string> { "", "Xform", "Scope", "SkelRoot" };
        private static readonly HashSet<string> NonSceneTypes = new HashSet<string>
            { "Material", "Shader", "NodeGraph", "SkelAnimation", "GeomSubset" };

        /// <summary>
        /// Build the asset's GameObject tree in <paramref name="scene"/> and save
        /// its meshes / materials / textures into <paramref name="output"/>.
        /// Throws UsdParseException when the layer is outside the supported profile.
        /// </summary>
        public static UsdBuildResult Build(UsdzArchive archive, Scene scene, LitTarget litTarget, UsdzOutput output)
        {
            UsdLayer layer = archive.Layer;
            if (layer.CompositionArcs.Count > 0)
                throw new UsdParseException("composition (" + string.Join(", ", layer.CompositionArcs) +
                                            ") is not supported — the USDZ must be a single flattened layer");

            UsdPrim rootPrim = FindDefaultPrim(layer);
            if (rootPrim == null)
                throw new UsdParseException("the layer has no prims");

            var result = new UsdBuildResult();
            var convert = new UsdConvert(layer);

            var root = new GameObject(output.ShortName);
            SceneManager.MoveGameObjectToScene(root, scene);
            result.Root = root;
            ApplyXform(rootPrim, root.transform, convert, result.Warnings);

            // 1. Hierarchy (groups, skeletons); meshes are collected and built
            //    once every skeleton exists.
            var skeletons = new Dictionary<string, UsdSkeleton>(StringComparer.Ordinal);
            var meshes = new List<(UsdPrim prim, GameObject go)>();
            foreach (UsdPrim child in rootPrim.Children)
                BuildPrim(child, root.transform, convert, skeletons, meshes, result.Warnings);

            // 2. Meshes, skinning, materials.
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            int meshIndex = 0;
            foreach ((UsdPrim prim, GameObject go) in meshes)
            {
                UsdSkeleton skel = FindBoundSkeleton(prim, layer, skeletons);
                UsdMeshBuilder.SkinInput skin = skel != null ? UsdSkelBuilder.SkinFor(prim, skel, result.Warnings) : null;
                Mesh mesh = UsdMeshBuilder.Build(prim, convert, skin, result.Warnings);
                if (mesh == null) continue;

                string meshName = meshes.Count == 1 ? $"{output.ShortName}_Mesh" : $"{output.ShortName}_Mesh_{meshIndex}";
                meshIndex++;
                mesh.name = meshName;

                Renderer renderer;
                if (skin != null)
                {
                    SkinnedMeshRenderer smr = UsdSkelBuilder.AttachSkinnedMesh(go, mesh, skel, prim, convert);
                    // Saved after bindposes are set; SaveAsset may return the existing asset (rebuild).
                    smr.sharedMesh = output.SaveAsset(mesh, $"{meshName}.asset");
                    renderer = smr;
                }
                else
                {
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = output.SaveAsset(mesh, $"{meshName}.asset");
                    renderer = go.AddComponent<MeshRenderer>();
                }

                string materialPath = FindBinding(prim, "material:binding");
                if (materialPath == null)
                {
                    result.Warnings.Add($"Mesh '{prim.Path}' has no material binding.");
                    continue;
                }
                if (!materials.TryGetValue(materialPath, out Material mat))
                {
                    UsdPrim matPrim = layer.FindPrim(materialPath);
                    if (matPrim == null)
                    {
                        result.Warnings.Add($"Material '{materialPath}' bound to '{prim.Path}' does not exist.");
                    }
                    else
                    {
                        // VARCO3D assets carry a single material; the suffix only
                        // covers the unexpected multi-material case.
                        string matName = materials.Count == 0 ? $"{output.ShortName}_Mat" : $"{output.ShortName}_Mat_{materials.Count}";
                        mat = UsdMaterialBuilder.Build(matPrim, archive, litTarget, output, matName, result.Warnings);
                    }
                    materials[materialPath] = mat;
                }
                if (mat != null) renderer.sharedMaterial = mat;
            }

            // 3. Animation: the first skeleton with an animation source.
            foreach (UsdSkeleton skel in skeletons.Values)
            {
                string animPath = FindBinding(skel.Prim, "skel:animationSource");
                UsdPrim anim = animPath != null ? layer.FindPrim(animPath) : null;
                if (anim == null || anim.TypeName != "SkelAnimation") continue;

                if (result.GenericClip != null)
                {
                    result.Warnings.Add($"Only one animated skeleton is supported — '{skel.Prim.Path}' animation ignored.");
                    continue;
                }
                result.GenericClip = UsdSkelBuilder.BuildClip(anim, skel, root.transform, layer, convert,
                    $"{output.ShortName}_Anim", result.Warnings);
            }

            return result;
        }

        private static UsdPrim FindDefaultPrim(UsdLayer layer)
        {
            string name = layer.GetString("defaultPrim");
            if (name != null)
            {
                UsdPrim prim = layer.FindPrim("/" + name.TrimStart('/'));
                if (prim != null) return prim;
            }
            return layer.RootPrims.FirstOrDefault(p => p.Specifier == "def");
        }

        private static void BuildPrim(UsdPrim prim, Transform parent, UsdConvert convert,
            Dictionary<string, UsdSkeleton> skeletons, List<(UsdPrim, GameObject)> meshes, List<string> warnings)
        {
            if (prim.Specifier != "def") return;                  // over / class: not part of the scene
            if (NonSceneTypes.Contains(prim.TypeName)) return;

            if (prim.TypeName == "Skeleton")
            {
                UsdSkeleton skel = UsdSkelBuilder.BuildSkeleton(prim, parent, convert, warnings);
                if (skel != null)
                {
                    ApplyXform(prim, skel.Root, convert, warnings);
                    skeletons[prim.Path] = skel;
                }
                return;
            }

            if (prim.TypeName == "Mesh")
            {
                var go = new GameObject(prim.Name);
                go.transform.SetParent(parent, false);
                ApplyXform(prim, go.transform, convert, warnings);
                meshes.Add((prim, go));
                foreach (UsdPrim child in prim.Children)
                    BuildPrim(child, go.transform, convert, skeletons, meshes, warnings);
                return;
            }

            if (!GroupTypes.Contains(prim.TypeName))
            {
                warnings.Add($"Prim '{prim.Path}' of type '{prim.TypeName}' is not supported — skipped.");
                return;
            }

            var group = new GameObject(prim.Name);
            group.transform.SetParent(parent, false);
            ApplyXform(prim, group.transform, convert, warnings);
            foreach (UsdPrim child in prim.Children)
                BuildPrim(child, group.transform, convert, skeletons, meshes, warnings);
        }

        // ----------------------------------------------------------------
        // Bindings (inherited down the namespace, as in UsdSkel / UsdShade)
        // ----------------------------------------------------------------

        private static string FindBinding(UsdPrim prim, string rel)
        {
            for (UsdPrim p = prim; p != null; p = p.Parent)
            {
                string target = p.RelTarget(rel);
                if (target != null) return target;
            }
            return null;
        }

        private static UsdSkeleton FindBoundSkeleton(UsdPrim mesh, UsdLayer layer, Dictionary<string, UsdSkeleton> skeletons)
        {
            string path = FindBinding(mesh, "skel:skeleton");
            if (path != null && skeletons.TryGetValue(path, out UsdSkeleton skel)) return skel;
            // Joint influences but no explicit binding: a lone skeleton under the same SkelRoot.
            if (path == null && mesh.Attr("primvars:skel:jointIndices") != null && skeletons.Count == 1)
                return skeletons.Values.First();
            return null;
        }

        // ----------------------------------------------------------------
        // Xform ops
        // ----------------------------------------------------------------

        private static void ApplyXform(UsdPrim prim, Transform t, UsdConvert convert, List<string> warnings)
        {
            string[] order = prim.Attr("xformOpOrder")?.Strings;
            if (order == null || order.Length == 0) return;

            Matrix4x4 m = Matrix4x4.identity;
            foreach (string entry in order)
            {
                if (entry == "!resetXformStack!") continue;
                bool invert = entry.StartsWith("!invert!", StringComparison.Ordinal);
                string opName = invert ? entry.Substring("!invert!".Length) : entry;
                UsdAttribute attr = prim.Attr(opName);
                if (attr == null)
                {
                    warnings.Add($"'{prim.Path}': xform op '{opName}' has no value — ignored.");
                    continue;
                }
                if (!TryOpMatrix(opName, attr, out Matrix4x4 op))
                {
                    warnings.Add($"'{prim.Path}': xform op '{opName}' is not supported — ignored.");
                    continue;
                }
                m *= invert ? op.inverse : op;
            }

            UsdConvert.Decompose(convert.Conjugate(m), out Vector3 p, out Quaternion r, out Vector3 s);
            t.localPosition = p;
            t.localRotation = r;
            t.localScale = s;
        }

        /// <summary>One xform op as a USD-space column-vector matrix.</summary>
        private static bool TryOpMatrix(string opName, UsdAttribute attr, out Matrix4x4 m)
        {
            m = Matrix4x4.identity;
            string kind = opName.StartsWith("xformOp:", StringComparison.Ordinal)
                ? opName.Substring("xformOp:".Length).Split(':')[0]
                : "";
            float[] f = attr.Floats ?? (attr.Doubles != null ? Array.ConvertAll(attr.Doubles, x => (float)x) : null);
            if (f == null) return false;

            switch (kind)
            {
                case "translate":
                    if (f.Length < 3) return false;
                    m = Matrix4x4.Translate(new Vector3(f[0], f[1], f[2]));
                    return true;
                case "scale":
                    if (f.Length < 3) return false;
                    m = Matrix4x4.Scale(new Vector3(f[0], f[1], f[2]));
                    return true;
                case "orient":
                    if (f.Length < 4) return false;
                    m = Matrix4x4.Rotate(new Quaternion(f[1], f[2], f[3], f[0]).normalized);
                    return true;
                case "rotateX": m = Rot(Vector3.right, f[0]); return true;
                case "rotateY": m = Rot(Vector3.up, f[0]); return true;
                case "rotateZ": m = Rot(Vector3.forward, f[0]); return true;
                case "transform":
                    if (attr.Doubles == null || attr.Doubles.Length < 16) return false;
                    for (int r = 0; r < 4; r++)
                        for (int c = 0; c < 4; c++)
                            m[r, c] = (float)attr.Doubles[c * 4 + r];
                    return true;
                default:
                    // rotateXYZ, rotateZYX, ...: first letter is applied first.
                    if (kind.Length == 9 && kind.StartsWith("rotate", StringComparison.Ordinal) && f.Length >= 3)
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            char axis = kind[6 + i];
                            int component = axis - 'X';
                            if (component < 0 || component > 2) return false;
                            Vector3 dir = component == 0 ? Vector3.right : component == 1 ? Vector3.up : Vector3.forward;
                            m = Rot(dir, f[component]) * m;
                        }
                        return true;
                    }
                    return false;
            }
        }

        /// <summary>Right-hand rotation in USD space (the same formula as Unity's AngleAxis matrix).</summary>
        private static Matrix4x4 Rot(Vector3 axis, float degrees) => Matrix4x4.Rotate(Quaternion.AngleAxis(degrees, axis));
    }
}
