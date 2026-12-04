// ============================================================================
// UsdSkel → Unity bones, skinning and a Generic AnimationClip.
//
// Skeleton: one GameObject per joint, nested by the joint paths ("Root",
// "Root/Hips", ...) under the Skeleton prim's GameObject and named after the
// last path element. Local transforms come from restTransforms (or, when
// absent, from bindTransforms made parent-relative).
//
// Skinning: Unity skins with bone.localToWorld × bindpose; USD with
// jointWorld × inverse(bindTransform) × geomBindTransform. With the mesh and
// the skeleton both directly under the same parent (VARCO3D layout),
//   bindpose[i] = inverse(bindTransforms[i]) × geomBindTransform.
//
// Animation: SkelAnimation translations / rotations / scales become
// m_LocalPosition / m_LocalRotation / m_LocalScale curves on the joint
// GameObjects. Keys are linear (USD interpolates samples linearly) and are
// shifted so the clip starts at the stage's startTimeCode. Sample times that
// are a float-rounding away from a whole frame (62.999996) are snapped.
// A joint's position or scale curves are omitted when they never leave the
// rest value; otherwise all three components are written (see BuildClip).
// Rotation curves are always written.
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdSkeleton
    {
        public UsdPrim Prim;
        public Transform Root;          // GameObject of the Skeleton prim
        public string[] JointPaths;     // USD joint paths, skeleton order
        public Transform[] Joints;      // skeleton order
        public Matrix4x4[] BindWorld;   // Unity space, skeleton-relative
        public Vector3[] RestPosition;
        public Quaternion[] RestRotation;
        public Vector3[] RestScale;
    }

    internal static class UsdSkelBuilder
    {
        // Distance to a whole frame below which a sample time is snapped to it.
        private const double FrameSnap = 1e-3;

        public static UsdSkeleton BuildSkeleton(UsdPrim prim, Transform parent, UsdConvert convert, List<string> warnings)
        {
            string[] joints = prim.Attr("joints")?.Strings;
            if (joints == null || joints.Length == 0)
            {
                warnings.Add($"Skeleton '{prim.Path}' has no joints — skipped.");
                return null;
            }

            double[] bind = prim.Attr("bindTransforms")?.Doubles;
            double[] rest = prim.Attr("restTransforms")?.Doubles;
            if (bind != null && bind.Length < joints.Length * 16) bind = null;
            if (rest != null && rest.Length < joints.Length * 16) rest = null;
            if (bind == null)
                warnings.Add($"Skeleton '{prim.Path}' has no bindTransforms — using the rest pose as bind pose.");

            var go = new GameObject(prim.Name);
            go.transform.SetParent(parent, false);

            var skel = new UsdSkeleton
            {
                Prim = prim,
                Root = go.transform,
                JointPaths = joints,
                Joints = new Transform[joints.Length],
                BindWorld = new Matrix4x4[joints.Length],
                RestPosition = new Vector3[joints.Length],
                RestRotation = new Quaternion[joints.Length],
                RestScale = new Vector3[joints.Length],
            };

            var byPath = new Dictionary<string, int>(StringComparer.Ordinal);
            var parentIndex = new int[joints.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                string path = joints[i];
                int slash = path.LastIndexOf('/');
                string name = slash >= 0 ? path.Substring(slash + 1) : path;
                parentIndex[i] = slash >= 0 && byPath.TryGetValue(path.Substring(0, slash), out int pi) ? pi : -1;
                if (slash >= 0 && parentIndex[i] < 0)
                    warnings.Add($"Skeleton '{prim.Path}': parent of joint '{path}' is not listed before it — attached to the skeleton root.");
                byPath[path] = i;

                var jointGo = new GameObject(name);
                jointGo.transform.SetParent(parentIndex[i] >= 0 ? skel.Joints[parentIndex[i]] : go.transform, false);
                skel.Joints[i] = jointGo.transform;
            }

            // World (skeleton-space) bind matrices.
            var restWorld = new Matrix4x4[joints.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                Matrix4x4 local = rest != null
                    ? convert.Matrix(rest, i * 16)
                    : (bind != null
                        ? (parentIndex[i] >= 0
                            ? convert.Matrix(bind, parentIndex[i] * 16).inverse * convert.Matrix(bind, i * 16)
                            : convert.Matrix(bind, i * 16))
                        : Matrix4x4.identity);
                restWorld[i] = parentIndex[i] >= 0 ? restWorld[parentIndex[i]] * local : local;
                skel.BindWorld[i] = bind != null ? convert.Matrix(bind, i * 16) : restWorld[i];

                UsdConvert.Decompose(local, out Vector3 p, out Quaternion r, out Vector3 s);
                skel.Joints[i].localPosition = p;
                skel.Joints[i].localRotation = r;
                skel.Joints[i].localScale = s;
                skel.RestPosition[i] = p;
                skel.RestRotation[i] = r;
                skel.RestScale[i] = s;
            }
            return skel;
        }

        // ----------------------------------------------------------------
        // Skinned mesh
        // ----------------------------------------------------------------

        /// <summary>Skin input for <paramref name="meshPrim"/> bound to <paramref name="skel"/>.</summary>
        public static UsdMeshBuilder.SkinInput SkinFor(UsdPrim meshPrim, UsdSkeleton skel, List<string> warnings)
        {
            UsdAttribute indices = meshPrim.Attr("primvars:skel:jointIndices");
            UsdAttribute weights = meshPrim.Attr("primvars:skel:jointWeights");
            if (indices?.Ints == null || weights?.Floats == null)
            {
                warnings.Add($"Mesh '{meshPrim.Path}' is bound to a skeleton but has no joint influences — not skinned.");
                return null;
            }

            int[] map = null;
            string[] meshJoints = meshPrim.Attr("skel:joints")?.Strings;
            if (meshJoints != null)
            {
                var index = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < skel.JointPaths.Length; i++) index[skel.JointPaths[i]] = i;
                map = new int[meshJoints.Length];
                for (int i = 0; i < meshJoints.Length; i++)
                {
                    if (!index.TryGetValue(meshJoints[i], out map[i]))
                    {
                        warnings.Add($"Mesh '{meshPrim.Path}': skel:joints entry '{meshJoints[i]}' is not in the skeleton.");
                        map[i] = 0;
                    }
                }
            }

            return new UsdMeshBuilder.SkinInput
            {
                JointIndices = indices.Ints,
                JointWeights = weights.Floats,
                ElementSize = indices.ElementSize,
                Constant = indices.Interpolation == "constant",
                JointMap = map,
            };
        }

        /// <summary>Attach <paramref name="mesh"/> to <paramref name="go"/> as a skinned mesh of <paramref name="skel"/>.</summary>
        public static SkinnedMeshRenderer AttachSkinnedMesh(GameObject go, Mesh mesh, UsdSkeleton skel, UsdPrim meshPrim,
            UsdConvert convert)
        {
            Matrix4x4 geomBind = Matrix4x4.identity;
            double[] gb = meshPrim.Attr("primvars:skel:geomBindTransform")?.Doubles;
            if (gb != null && gb.Length >= 16) geomBind = convert.Matrix(gb, 0);

            var bindposes = new Matrix4x4[skel.Joints.Length];
            for (int i = 0; i < bindposes.Length; i++)
                bindposes[i] = skel.BindWorld[i].inverse * geomBind;
            mesh.bindposes = bindposes;

            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = skel.Joints;
            smr.rootBone = skel.Root;
            // Animated characters travel (root motion up to several meters):
            // bounds relative to the skeleton root are refreshed by Unity from
            // the bones at runtime only when updateWhenOffscreen is on, so
            // pad the static bounds instead of paying for per-frame updates.
            Bounds b = mesh.bounds;
            b.Expand(b.size.magnitude * 0.5f);
            smr.localBounds = b;
            return smr;
        }

        // ----------------------------------------------------------------
        // Animation
        // ----------------------------------------------------------------

        /// <summary>
        /// Generic clip for <paramref name="anim"/> applied to <paramref name="skel"/>.
        /// Curve paths are relative to <paramref name="animatorRoot"/>.
        /// Returns null when the animation drives none of the skeleton's joints.
        /// </summary>
        public static AnimationClip BuildClip(UsdPrim anim, UsdSkeleton skel, Transform animatorRoot, UsdLayer layer,
            UsdConvert convert, string clipName, List<string> warnings)
        {
            string[] animJoints = anim.Attr("joints")?.Strings;
            if (animJoints == null || animJoints.Length == 0)
            {
                warnings.Add($"SkelAnimation '{anim.Path}' has no joints — no clip.");
                return null;
            }

            double fps = layer.GetDouble("timeCodesPerSecond", 24);
            if (!(fps > 0)) fps = 24;
            double start = layer.GetDouble("startTimeCode", double.NaN);

            var jointIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < skel.JointPaths.Length; i++) jointIndex[skel.JointPaths[i]] = i;

            UsdAttribute tAttr = anim.Attr("translations");
            UsdAttribute rAttr = anim.Attr("rotations");
            UsdAttribute sAttr = anim.Attr("scales");

            // Union of sample times over the three attributes (VARCO3D writes
            // the same times for all three).
            var times = new SortedSet<double>();
            foreach (UsdAttribute a in new[] { tAttr, rAttr, sAttr })
                if (a != null && a.HasSamples)
                    foreach (double t in a.SampleTimes) times.Add(Snap(t));
            if (times.Count == 0)
            {
                // Only defaults: a static pose. Still a valid one-key clip.
                times.Add(double.IsNaN(start) ? 0 : start);
            }
            if (double.IsNaN(start)) start = times.Min;

            double[] keyTimes = new double[times.Count];
            times.CopyTo(keyTimes);
            int keyCount = keyTimes.Length;

            // Per joint and key: Unity-space local TRS.
            int jointCount = animJoints.Length;
            var pos = new Vector3[jointCount, keyCount];
            var rot = new Quaternion[jointCount, keyCount];
            var scl = new Vector3[jointCount, keyCount];
            var target = new int[jointCount];
            for (int j = 0; j < jointCount; j++)
            {
                if (!jointIndex.TryGetValue(animJoints[j], out target[j]))
                {
                    target[j] = -1;
                    warnings.Add($"SkelAnimation '{anim.Path}': joint '{animJoints[j]}' is not in skeleton '{skel.Prim.Path}' — ignored.");
                }
            }

            // Rest transform in USD space, used for a component the animation
            // does not author (USD falls back to the rest transform).
            var restT = new Vector3[jointCount];
            var restQ = new float[jointCount][];
            var restS = new Vector3[jointCount];
            for (int j = 0; j < jointCount; j++)
                if (target[j] >= 0)
                    UsdTrsOfRest(skel, target[j], convert, out restT[j], out restQ[j], out restS[j]);

            for (int k = 0; k < keyCount; k++)
            {
                float[] tv = Sample(tAttr, keyTimes[k]);
                float[] rv = Sample(rAttr, keyTimes[k]);
                float[] sv = Sample(sAttr, keyTimes[k]);
                for (int j = 0; j < jointCount; j++)
                {
                    int ji = target[j];
                    if (ji < 0) continue;
                    Vector3 rt = restT[j], rs = restS[j];
                    float[] rq = restQ[j];
                    Vector3 t = tv != null && tv.Length >= (j + 1) * 3 ? new Vector3(tv[j * 3], tv[j * 3 + 1], tv[j * 3 + 2]) : rt;
                    Vector3 s = sv != null && sv.Length >= (j + 1) * 3 ? new Vector3(sv[j * 3], sv[j * 3 + 1], sv[j * 3 + 2]) : rs;
                    float qw, qx, qy, qz;
                    if (rv != null && rv.Length >= (j + 1) * 4)
                    {
                        qw = rv[j * 4]; qx = rv[j * 4 + 1]; qy = rv[j * 4 + 2]; qz = rv[j * 4 + 3];
                    }
                    else
                    {
                        qw = rq[0]; qx = rq[1]; qy = rq[2]; qz = rq[3];
                    }
                    convert.Trs(t, qw, qx, qy, qz, s, out pos[j, k], out rot[j, k], out scl[j, k]);
                    // Quaternion continuity: q and -q are the same rotation, but
                    // curves interpolate components — keep consecutive keys in one hemisphere.
                    if (k > 0 && Quaternion.Dot(rot[j, k - 1], rot[j, k]) < 0)
                        rot[j, k] = new Quaternion(-rot[j, k].x, -rot[j, k].y, -rot[j, k].z, -rot[j, k].w);
                }
            }

            var clipTimes = new float[keyCount];
            for (int k = 0; k < keyCount; k++)
                clipTimes[k] = (float)((keyTimes[k] - start) / fps);

            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            var values = new float[keyCount];
            for (int j = 0; j < jointCount; j++)
            {
                int ji = target[j];
                if (ji < 0) continue;
                string path = AnimationUtility.CalculateTransformPath(skel.Joints[ji], animatorRoot);

                // Position and scale are written as complete x/y/z sets or not at
                // all: Unity plays a missing component of a partly animated vector
                // as 0, not as the rest value.
                bool posMoves = false, sclMoves = false;
                for (int k = 0; k < keyCount && !(posMoves && sclMoves); k++)
                {
                    posMoves |= !NearlyEqual(pos[j, k], skel.RestPosition[ji]);
                    sclMoves |= !NearlyEqual(scl[j, k], skel.RestScale[ji]);
                }
                if (posMoves)
                    for (int c = 0; c < 3; c++)
                    {
                        for (int k = 0; k < keyCount; k++) values[k] = pos[j, k][c];
                        AddCurve(bindings, curves, path, "m_LocalPosition." + "xyz"[c], clipTimes, values);
                    }
                for (int c = 0; c < 4; c++)
                {
                    for (int k = 0; k < keyCount; k++) values[k] = rot[j, k][c];
                    AddCurve(bindings, curves, path, "m_LocalRotation." + "xyzw"[c], clipTimes, values);
                }
                if (sclMoves)
                    for (int c = 0; c < 3; c++)
                    {
                        for (int k = 0; k < keyCount; k++) values[k] = scl[j, k][c];
                        AddCurve(bindings, curves, path, "m_LocalScale." + "xyz"[c], clipTimes, values);
                    }
            }

            if (bindings.Count == 0)
            {
                warnings.Add($"SkelAnimation '{anim.Path}' drives no joint of '{skel.Prim.Path}' — no clip.");
                return null;
            }

            var clip = new AnimationClip { name = clipName, frameRate = (float)fps };
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private const float ConstantEpsilon = 1e-6f;

        private static bool NearlyEqual(Vector3 a, Vector3 b)
            => Mathf.Abs(a.x - b.x) <= ConstantEpsilon && Mathf.Abs(a.y - b.y) <= ConstantEpsilon &&
               Mathf.Abs(a.z - b.z) <= ConstantEpsilon;

        /// <summary>
        /// Add a linear curve. The caller decides which properties to write and
        /// always writes a vector as a complete set of components.
        /// </summary>
        private static void AddCurve(List<EditorCurveBinding> bindings, List<AnimationCurve> curves, string path,
            string property, float[] times, float[] values)
        {
            var keys = new Keyframe[times.Length];
            for (int k = 0; k < times.Length; k++)
            {
                float inSlope = k > 0 ? Slope(times, values, k - 1, k) : 0f;
                float outSlope = k < times.Length - 1 ? Slope(times, values, k, k + 1) : 0f;
                if (k == 0) inSlope = outSlope;
                if (k == times.Length - 1) outSlope = inSlope;
                keys[k] = new Keyframe(times[k], values[k], inSlope, outSlope);
            }
            bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), property));
            curves.Add(new AnimationCurve(keys));
        }

        private static float Slope(float[] t, float[] v, int a, int b)
        {
            float dt = t[b] - t[a];
            return dt > 1e-9f ? (v[b] - v[a]) / dt : 0f;
        }

        /// <summary>Snap a time code that is float noise away from a whole frame.</summary>
        private static double Snap(double t)
        {
            double r = Math.Round(t);
            return Math.Abs(t - r) < FrameSnap ? r : t;
        }

        /// <summary>
        /// Value of a sampled array attribute at <paramref name="time"/>:
        /// the exact sample, linear interpolation between the neighbours
        /// (quaternions: per component then renormalized — samples are dense),
        /// or the default when there are no samples.
        /// </summary>
        private static float[] Sample(UsdAttribute attr, double time)
        {
            if (attr == null) return null;
            if (!attr.HasSamples) return attr.Default as float[];

            List<double> ts = attr.SampleTimes;
            int n = ts.Count;
            if (time <= Snap(ts[0])) return attr.SampleValues[0] as float[];
            if (time >= Snap(ts[n - 1])) return attr.SampleValues[n - 1] as float[];

            int hi = 1;
            while (hi < n && Snap(ts[hi]) < time) hi++;
            double t0 = Snap(ts[hi - 1]), t1 = Snap(ts[hi]);
            var a = attr.SampleValues[hi - 1] as float[];
            var b = attr.SampleValues[hi] as float[];
            if (Math.Abs(t1 - time) < 1e-9) return b;
            if (a == null || b == null || a.Length != b.Length) return a;

            float u = (float)((time - t0) / (t1 - t0));
            var r = new float[a.Length];
            for (int i = 0; i < r.Length; i++) r[i] = a[i] + (b[i] - a[i]) * u;
            return r;
        }

        /// <summary>
        /// The joint's rest transform in USD space (inverse of the conversion),
        /// used when an animation omits a component.
        /// </summary>
        private static void UsdTrsOfRest(UsdSkeleton skel, int joint, UsdConvert convert,
            out Vector3 t, out float[] q, out Vector3 s)
        {
            // Undo the Z reflection / axis change on the Unity rest values.
            Matrix4x4 unity = Matrix4x4.TRS(skel.RestPosition[joint], skel.RestRotation[joint], skel.RestScale[joint]);
            Matrix4x4 usd = convert.Unconjugate(unity);
            UsdConvert.Decompose(usd, out t, out Quaternion r, out s);
            q = new[] { r.w, r.x, r.y, r.z };
        }
    }
}
