// ============================================================================
// UsdGeomMesh → UnityEngine.Mesh.
//
//   - Polygons (tris, quads, n-gons) are fan-triangulated from the first
//     face vertex, as USD renderers do, and their winding is reversed for
//     the handedness change (see UsdConvert).
//   - Unity stores one normal / UV per vertex, so face-varying primvars split
//     points. Face-vertices of one point that carry the same normal and UV
//     values share a Unity vertex (VARCO3D writes smooth normals per
//     face-vertex, which would otherwise triple the vertex count).
//   - Skin weights (primvars:skel:jointIndices / jointWeights) follow their
//     point; the 4 largest influences are kept and renormalized.
//   - Tangents are always generated: USD carries none and normal maps need
//     them (without, normal maps render blotchy).
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal static class UsdMeshBuilder
    {
        /// <summary>Skin data resolved for one mesh: per-point influences already in skeleton joint order.</summary>
        internal sealed class SkinInput
        {
            public int[] JointIndices;    // per point (or constant), elementSize entries each
            public float[] JointWeights;
            public int ElementSize;
            public bool Constant;         // one set of influences for every point
            public int[] JointMap;        // mesh-local joint index → skeleton joint index (null = identity)
        }

        /// <summary>
        /// Build a Unity mesh from a Mesh prim. Returns null (with a warning
        /// in <paramref name="warnings"/>) when the prim has no usable geometry.
        /// </summary>
        public static Mesh Build(UsdPrim prim, UsdConvert convert, SkinInput skin, List<string> warnings)
        {
            float[] points = prim.Attr("points")?.Floats;
            int[] faceIndices = prim.Attr("faceVertexIndices")?.Ints;
            int[] faceCounts = prim.Attr("faceVertexCounts")?.Ints;
            if (points == null || faceIndices == null || faceCounts == null || points.Length < 3)
            {
                warnings.Add($"Mesh '{prim.Path}' has no points / faces — skipped.");
                return null;
            }

            int pointCount = points.Length / 3;
            int fvCount = faceIndices.Length;

            Primvar normals = Primvar.Find(prim, "primvars:normals", 3) ?? Primvar.Find(prim, "normals", 3);
            Primvar uvs = Primvar.Find(prim, "primvars:st", 2) ?? Primvar.Find(prim, "primvars:UVMap", 2);
            if (normals != null && !normals.Validate(pointCount, faceCounts.Length, fvCount, prim, warnings)) normals = null;
            if (uvs != null && !uvs.Validate(pointCount, faceCounts.Length, fvCount, prim, warnings)) uvs = null;

            bool leftHanded = prim.Attr("orientation")?.String == "leftHanded";

            // ---- Vertex welding: chain of Unity vertices per USD point ----
            var vertPoint = new List<int>(pointCount + pointCount / 2);
            var vertNormal = new List<int>(vertPoint.Capacity);   // value index into normals, -1 = none
            var vertUv = new List<int>(vertPoint.Capacity);
            var firstVert = new int[pointCount];
            for (int i = 0; i < pointCount; i++) firstVert[i] = -1;
            var nextVert = new List<int>(vertPoint.Capacity);
            var fvToVert = new int[fvCount];

            int fv = 0;
            for (int face = 0; face < faceCounts.Length; face++)
            {
                int n = faceCounts[face];
                for (int k = 0; k < n; k++, fv++)
                {
                    if (fv >= fvCount) throw new UsdParseException($"Mesh '{prim.Path}': faceVertexCounts exceed faceVertexIndices");
                    int p = faceIndices[fv];
                    if ((uint)p >= (uint)pointCount) throw new UsdParseException($"Mesh '{prim.Path}': point index {p} out of range");

                    int ni = normals?.ValueIndex(p, face, fv) ?? -1;
                    int ui = uvs?.ValueIndex(p, face, fv) ?? -1;

                    int v = firstVert[p];
                    int last = -1;
                    while (v >= 0)
                    {
                        if ((ni == vertNormal[v] || (normals != null && normals.SameValue(ni, vertNormal[v]))) &&
                            (ui == vertUv[v] || (uvs != null && uvs.SameValue(ui, vertUv[v]))))
                            break;
                        last = v;
                        v = nextVert[v];
                    }
                    if (v < 0)
                    {
                        v = vertPoint.Count;
                        vertPoint.Add(p);
                        vertNormal.Add(ni);
                        vertUv.Add(ui);
                        nextVert.Add(-1);
                        if (last >= 0) nextVert[last] = v; else firstVert[p] = v;
                    }
                    fvToVert[fv] = v;
                }
            }
            if (fv != fvCount)
                warnings.Add($"Mesh '{prim.Path}': {fvCount - fv} face-vertex indices are not used by any face.");

            // ---- Triangles (fan, reversed winding) ----
            int triCount = 0;
            foreach (int n in faceCounts) if (n >= 3) triCount += n - 2;
            var triangles = new int[triCount * 3];
            int t = 0, start = 0, degenerate = 0;
            foreach (int n in faceCounts)
            {
                if (n < 3) { degenerate++; start += n; continue; }
                int a = fvToVert[start];
                for (int k = 1; k < n - 1; k++)
                {
                    int b = fvToVert[start + k], c = fvToVert[start + k + 1];
                    // Right-handed CCW → after the Z reflection the order must be
                    // reversed; an authored leftHanded orientation cancels that.
                    if (leftHanded) { triangles[t++] = a; triangles[t++] = b; triangles[t++] = c; }
                    else { triangles[t++] = a; triangles[t++] = c; triangles[t++] = b; }
                }
                start += n;
            }
            if (degenerate > 0)
                warnings.Add($"Mesh '{prim.Path}': {degenerate} face(s) with fewer than 3 vertices skipped.");

            // ---- Vertex attributes ----
            int vertCount = vertPoint.Count;
            var positions = new Vector3[vertCount];
            for (int v = 0; v < vertCount; v++)
            {
                int p = vertPoint[v] * 3;
                positions[v] = convert.Point(points[p], points[p + 1], points[p + 2]);
            }

            var mesh = new Mesh
            {
                name = prim.Name,
                indexFormat = vertCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.vertices = positions;

            if (normals != null)
            {
                var nrm = new Vector3[vertCount];
                float[] vals = normals.Values;
                for (int v = 0; v < vertCount; v++)
                {
                    int i = vertNormal[v] * 3;
                    nrm[v] = convert.Direction(vals[i], vals[i + 1], vals[i + 2]).normalized;
                }
                mesh.normals = nrm;
            }

            if (uvs != null)
            {
                var uv = new Vector2[vertCount];
                float[] vals = uvs.Values;
                for (int v = 0; v < vertCount; v++)
                {
                    int i = vertUv[v] * 2;
                    uv[v] = new Vector2(vals[i], vals[i + 1]);
                }
                mesh.uv = uv;
            }

            mesh.SetTriangles(triangles, 0, calculateBounds: true);
            if (normals == null) mesh.RecalculateNormals();
            if (uvs != null) mesh.RecalculateTangents();

            if (skin != null) ApplySkin(mesh, skin, vertPoint, pointCount, prim, warnings);

            return mesh;
        }

        // ----------------------------------------------------------------
        // Skinning
        // ----------------------------------------------------------------

        private static void ApplySkin(Mesh mesh, SkinInput skin, List<int> vertPoint, int pointCount, UsdPrim prim,
            List<string> warnings)
        {
            int es = Math.Max(1, skin.ElementSize);
            int expected = skin.Constant ? es : pointCount * es;
            if (skin.JointIndices == null || skin.JointWeights == null ||
                skin.JointIndices.Length < expected || skin.JointWeights.Length < expected)
            {
                warnings.Add($"Mesh '{prim.Path}': joint influences do not match the point count — not skinned.");
                return;
            }

            var weights = new BoneWeight[vertPoint.Count];
            var idx = new int[es];
            var w = new float[es];
            for (int v = 0; v < weights.Length; v++)
            {
                int baseIndex = skin.Constant ? 0 : vertPoint[v] * es;
                for (int k = 0; k < es; k++)
                {
                    int j = skin.JointIndices[baseIndex + k];
                    idx[k] = skin.JointMap != null && (uint)j < (uint)skin.JointMap.Length ? skin.JointMap[j] : j;
                    w[k] = skin.JointWeights[baseIndex + k];
                }
                weights[v] = TopFour(idx, w, es);
            }
            mesh.boneWeights = weights;
        }

        /// <summary>Four largest influences, renormalized (Unity's per-vertex limit).</summary>
        private static BoneWeight TopFour(int[] idx, float[] w, int count)
        {
            Span<int> bi = stackalloc int[4] { 0, 0, 0, 0 };
            Span<float> bw = stackalloc float[4] { 0, 0, 0, 0 };
            for (int k = 0; k < count; k++)
            {
                float weight = w[k];
                if (!(weight > 0) || idx[k] < 0) continue;
                for (int s = 0; s < 4; s++)
                {
                    if (weight > bw[s])
                    {
                        for (int m = 3; m > s; m--) { bw[m] = bw[m - 1]; bi[m] = bi[m - 1]; }
                        bw[s] = weight;
                        bi[s] = idx[k];
                        break;
                    }
                }
            }
            float sum = bw[0] + bw[1] + bw[2] + bw[3];
            if (sum <= 0) return new BoneWeight { boneIndex0 = 0, weight0 = 1 };
            return new BoneWeight
            {
                boneIndex0 = bi[0], weight0 = bw[0] / sum,
                boneIndex1 = bi[1], weight1 = bw[1] / sum,
                boneIndex2 = bi[2], weight2 = bw[2] / sum,
                boneIndex3 = bi[3], weight3 = bw[3] / sum,
            };
        }

        // ----------------------------------------------------------------
        // Primvar lookup
        // ----------------------------------------------------------------

        /// <summary>A float primvar with its interpolation and optional indices.</summary>
        private sealed class Primvar
        {
            public string Name;
            public float[] Values;
            public int Width;
            public int[] Indices;
            public string Interpolation;

            public static Primvar Find(UsdPrim prim, string name, int width)
            {
                UsdAttribute attr = prim.Attr(name);
                float[] values = attr?.Floats;
                if (values == null || values.Length < width) return null;
                return new Primvar
                {
                    Name = name,
                    Values = values,
                    Width = width,
                    Indices = prim.Attr(name + ":indices")?.Ints,
                    // "normals" without metadata is per-vertex by schema.
                    Interpolation = attr.Interpolation ?? "vertex",
                };
            }

            public bool Validate(int points, int faces, int faceVerts, UsdPrim prim, List<string> warnings)
            {
                int count = Indices?.Length ?? Values.Length / Width;
                int expected;
                switch (Interpolation)
                {
                    case "constant": expected = 1; break;
                    case "uniform": expected = faces; break;
                    case "vertex":
                    case "varying": expected = points; break;
                    case "faceVarying": expected = faceVerts; break;
                    default:
                        warnings.Add($"Mesh '{prim.Path}': unknown interpolation '{Interpolation}' on {Name} — ignored.");
                        return false;
                }
                if (count < expected)
                {
                    warnings.Add($"Mesh '{prim.Path}': {Name} has {count} {Interpolation} values, expected {expected} — ignored.");
                    return false;
                }
                if (Indices != null)
                {
                    int valueCount = Values.Length / Width;
                    foreach (int i in Indices)
                        if ((uint)i >= (uint)valueCount)
                        {
                            warnings.Add($"Mesh '{prim.Path}': {Name}:indices out of range — ignored.");
                            return false;
                        }
                }
                return true;
            }

            public int ValueIndex(int point, int face, int faceVertex)
            {
                int element;
                switch (Interpolation)
                {
                    case "constant": element = 0; break;
                    case "uniform": element = face; break;
                    case "faceVarying": element = faceVertex; break;
                    default: element = point; break;
                }
                return Indices != null ? Indices[element] : element;
            }

            public bool SameValue(int a, int b)
            {
                if (a < 0 || b < 0) return a == b;
                int ia = a * Width, ib = b * Width;
                for (int k = 0; k < Width; k++)
                    if (Values[ia + k] != Values[ib + k]) return false;
                return true;
            }
        }
    }
}
