// ============================================================================
// Humanoid Avatar + Humanoid clip baking for USDZ rigs.
//
// The USDZ importer produces a Generic skeleton and no Avatar. FBX users
// expect "Rig > Humanoid", so the Avatar is built with AvatarBuilder and the
// USDZ's Generic clips are re-baked into Humanoid (muscle-space) clips.
//
// A Generic clip played on an Animator with a Humanoid Avatar does not
// reproduce the motion, so "Humanoid Avatar + Generic clip" is never
// emitted — if baking fails, the whole asset falls back to Generic.
//
// Implementation notes:
//   1. Sampling must run on an instance WITHOUT an Animator. SampleAnimation
//      on a GameObject that has a Humanoid Animator does not move the bones.
//   2. Humanoid clips split root motion out of the pose; "Bake Into Pose"
//      (loopBlend*) + keepOriginal* keeps the original travel.
//   3. Finger muscle curve property names differ from HumanTrait.MuscleName.
//   4. The Avatar rest pose must face +Z. See AlignRestPoseToFacePlusZ.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NCAI.VARCO3D.Bridge
{
    internal sealed class HumanoidResult
    {
        public Avatar Avatar;
        public AnimationClip[] Clips;
    }

    internal static class VARCO3DHumanoidBuilder
    {
        // ----------------------------------------------------------------
        // Bone mapping: Unity HumanBodyBones name → VARCO3D rig bone name.
        //
        // VARCO3D rigs use Mixamo-style body names without a namespace prefix
        // (with an extra "Root" bone above Hips) and Biped-style finger names.
        // Add a second table here if the service starts emitting another rig
        // convention — structural auto-mapping is intentionally out of scope.
        // ----------------------------------------------------------------
        private static readonly Dictionary<string, string> BodyMap = new Dictionary<string, string>
        {
            { "Hips", "Hips" },
            { "Spine", "Spine" }, { "Chest", "Spine1" }, { "UpperChest", "Spine2" },
            { "Neck", "Neck" }, { "Head", "Head" },
            { "LeftShoulder", "LeftShoulder" }, { "LeftUpperArm", "LeftArm" },
            { "LeftLowerArm", "LeftForeArm" }, { "LeftHand", "LeftHand" },
            { "RightShoulder", "RightShoulder" }, { "RightUpperArm", "RightArm" },
            { "RightLowerArm", "RightForeArm" }, { "RightHand", "RightHand" },
            { "LeftUpperLeg", "LeftUpLeg" }, { "LeftLowerLeg", "LeftLeg" },
            { "LeftFoot", "LeftFoot" }, { "LeftToes", "LeftToeBase" },
            { "RightUpperLeg", "RightUpLeg" }, { "RightLowerLeg", "RightLeg" },
            { "RightFoot", "RightFoot" }, { "RightToes", "RightToeBase" },
        };

        // Max muscle change per frame before a bake is rejected. See BakeClip.
        private const float MaxMuscleJumpPerFrame = 1.0f;

        private static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Little" };
        private static readonly string[] FingerSegments = { "Proximal", "Intermediate", "Distal" };

        private static Dictionary<string, string> BuildBoneMap()
        {
            var map = new Dictionary<string, string>(BodyMap);
            // Biped fingers: Finger{0-4} = thumb..little, suffix ""/1/2 = proximal..distal.
            foreach (var side in new[] { ("Left", "L"), ("Right", "R") })
                for (int f = 0; f < FingerNames.Length; f++)
                    for (int s = 0; s < FingerSegments.Length; s++)
                        map[$"{side.Item1} {FingerNames[f]} {FingerSegments[s]}"] =
                            $"HandLoRA_Bip01_{side.Item2}_Finger{f}{(s == 0 ? "" : s.ToString())}";
            return map;
        }

        // ----------------------------------------------------------------
        // Entry point
        // ----------------------------------------------------------------

        /// <summary>
        /// Try to build a Humanoid Avatar for <paramref name="model"/> and bake
        /// <paramref name="genericClips"/> to Humanoid. Saves the Avatar and clips
        /// as assets in <paramref name="output"/> on success. Returns null (and
        /// leaves no assets behind) when the rig is not humanoid or anything
        /// fails — the caller then falls back to Generic.
        /// </summary>
        public static HumanoidResult TryBuild(GameObject model, AnimationClip[] genericClips,
            UsdzOutput output, Scene workScene)
        {
            string shortName = output.ShortName;
            GameObject rig = null;
            Avatar avatar = null;
            var bakedClips = new List<AnimationClip>();
            var savedPaths = new List<string>();

            try
            {
                // A plain (unpacked) copy with no Animator — required for
                // SampleAnimation to move the bones (note 1). Lives in the caller's
                // preview scene, never in the user's scene.
                rig = Object.Instantiate(model);
                // Bone names (root included) are what the Avatar binds by.
                rig.name = model.name;
                SceneManager.MoveGameObjectToScene(rig, workScene);
                Animator stray = rig.GetComponent<Animator>();
                if (stray != null) Object.DestroyImmediate(stray);

                Transform[] all = rig.GetComponentsInChildren<Transform>(true);
                if (!TryResolveBones(all, out Dictionary<string, Transform> human, out string reason))
                {
                    Debug.Log($"{VARCO3DConstants.LogPrefix} Rig is not humanoid ({reason}) — using Generic.");
                    return null;
                }

                // Every bone at one point: the source skeleton is degenerate.
                // Reported separately from a non-humanoid rig.
                if (IsSkeletonCollapsed(human))
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Rig skeleton is degenerate (all humanoid bones " +
                                     "are at the same position — the source asset's skeleton data looks corrupt) — using Generic.");
                    return null;
                }

                // Capture the true bind pose BEFORE the facing alignment below —
                // baking must sample the rig in its real orientation.
                var restPositions = all.Select(t => t.localPosition).ToArray();
                var restRotations = all.Select(t => t.localRotation).ToArray();
                var restScales = all.Select(t => t.localScale).ToArray();

                if (!AlignRestPoseToFacePlusZ(rig, human, out reason))
                {
                    Debug.Log($"{VARCO3DConstants.LogPrefix} Rig is not humanoid ({reason}) — using Generic.");
                    return null;
                }

                avatar = BuildAvatar(rig, all, human);
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Humanoid Avatar build failed — using Generic.");
                    DestroyIfAlive(avatar);
                    return null;
                }
                avatar.name = $"{shortName}_Avatar";

                // Bake everything in memory first; only write assets once all
                // clips succeeded, so a failure never leaves partial output.
                // RestorePose also undoes the facing alignment.
                for (int i = 0; i < genericClips.Length; i++)
                {
                    RestorePose(all, restPositions, restRotations, restScales);
                    string clipName = genericClips.Length == 1 || i == 0
                        ? $"{shortName}_Humanoid"
                        : $"{shortName}_Humanoid_{i}";
                    bakedClips.Add(BakeClip(rig, avatar, genericClips[i], clipName));
                }

                // SaveAsset may return the existing (overwritten) object on rebuild,
                // so keep the returned references.
                avatar = output.SaveAsset(avatar, $"{avatar.name}.asset");
                savedPaths.Add(AssetDatabase.GetAssetPath(avatar));

                for (int i = 0; i < bakedClips.Count; i++)
                {
                    bakedClips[i] = output.SaveAsset(bakedClips[i], $"{bakedClips[i].name}.anim");
                    savedPaths.Add(AssetDatabase.GetAssetPath(bakedClips[i]));
                }

                Debug.Log($"{VARCO3DConstants.LogPrefix} Humanoid Avatar created, {bakedClips.Count} clip(s) baked.");
                return new HumanoidResult { Avatar = avatar, Clips = bakedClips.ToArray() };
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Humanoid setup failed, falling back to Generic: {e.Message}");
                foreach (string path in savedPaths)
                    AssetDatabase.DeleteAsset(path);
                // Objects that were never saved still live in memory.
                if (savedPaths.Count == 0) DestroyIfAlive(avatar);
                foreach (AnimationClip clip in bakedClips)
                    if (clip != null && !AssetDatabase.Contains(clip)) Object.DestroyImmediate(clip);
                return null;
            }
            finally
            {
                if (rig != null) Object.DestroyImmediate(rig);
            }
        }

        // ----------------------------------------------------------------
        // Humanoid detection (rig structure)
        // ----------------------------------------------------------------

        /// <summary>
        /// Resolve mapped bones by name, then verify (1) every required human
        /// bone exists and (2) the parent/child structure matches Unity's human
        /// hierarchy — guards against a rig that merely reuses some names.
        /// </summary>
        private static bool TryResolveBones(Transform[] all, out Dictionary<string, Transform> human, out string reason)
        {
            human = new Dictionary<string, Transform>();
            reason = null;

            var byName = new Dictionary<string, Transform>();
            var duplicates = new HashSet<string>();
            foreach (Transform t in all)
            {
                if (byName.ContainsKey(t.name)) duplicates.Add(t.name);
                else byName[t.name] = t;
            }

            foreach (KeyValuePair<string, string> kv in BuildBoneMap())
            {
                if (!byName.TryGetValue(kv.Value, out Transform bone)) continue;  // optional bones may be absent
                if (duplicates.Contains(kv.Value))
                {
                    // Avatars bind by transform name — ambiguous names cannot be mapped.
                    reason = $"duplicate bone name '{kv.Value}'";
                    return false;
                }
                human[kv.Key] = bone;
            }

            for (int i = 0; i < HumanTrait.BoneCount; i++)
            {
                if (HumanTrait.RequiredBone(i) && !human.ContainsKey(HumanTrait.BoneName[i]))
                {
                    reason = $"missing required bone '{HumanTrait.BoneName[i]}'";
                    return false;
                }
            }

            foreach (KeyValuePair<string, Transform> kv in human)
            {
                // Walk up Unity's human hierarchy to the nearest mapped ancestor
                // (skipping optional bones that this rig does not have).
                int parent = HumanTrait.GetParentBone(Array.IndexOf(HumanTrait.BoneName, kv.Key));
                while (parent >= 0 && !human.ContainsKey(HumanTrait.BoneName[parent]))
                    parent = HumanTrait.GetParentBone(parent);
                if (parent < 0) continue;

                Transform expectedAncestor = human[HumanTrait.BoneName[parent]];
                if (!kv.Value.IsChildOf(expectedAncestor) || kv.Value == expectedAncestor)
                {
                    reason = $"'{kv.Value.name}' is not under '{expectedAncestor.name}'";
                    return false;
                }
            }

            return true;
        }

        // Minimum spread between mapped bones for a usable skeleton.
        private const float CollapsedSkeletonExtent = 1e-4f;

        /// <summary>
        /// True when all mapped bones share (almost) one world position.
        /// </summary>
        private static bool IsSkeletonCollapsed(Dictionary<string, Transform> human)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (Transform bone in human.Values)
            {
                min = Vector3.Min(min, bone.position);
                max = Vector3.Max(max, bone.position);
            }
            return (max - min).magnitude < CollapsedSkeletonExtent;
        }

        /// <summary>
        /// Unity Humanoid derives joint axes assuming the rest pose faces +Z.
        /// VARCO3D bind poses face -Z, which otherwise makes knee bend and thigh
        /// twist resolve incorrectly. Only the Avatar's rest description is
        /// rotated (via the top-most transform above Hips); the mesh, the source
        /// clips and the prefab keep their original orientation.
        /// </summary>
        private static bool AlignRestPoseToFacePlusZ(GameObject rig, Dictionary<string, Transform> human, out string reason)
        {
            reason = null;
            Transform hips = human["Hips"];
            Vector3 right = human["RightUpperLeg"].position - human["LeftUpperLeg"].position;
            right.y = 0f;
            if (right.sqrMagnitude < 1e-8f)
            {
                reason = "cannot determine facing (upper legs overlap)";
                return false;
            }

            // Left-handed: right × up = forward.
            Vector3 forward = Vector3.Cross(right.normalized, Vector3.up);
            float yaw = Vector3.SignedAngle(forward, Vector3.forward, Vector3.up);
            if (Mathf.Abs(yaw) < 0.01f) return true;

            Transform top = hips;
            while (top.parent != null && top.parent != rig.transform)
                top = top.parent;
            top.RotateAround(rig.transform.position, Vector3.up, yaw);
            return true;
        }

        private static Avatar BuildAvatar(GameObject rig, Transform[] all, Dictionary<string, Transform> human)
        {
            var description = new HumanDescription
            {
                human = human.Select(kv => new HumanBone
                {
                    humanName = kv.Key,
                    boneName = kv.Value.name,
                    limit = new HumanLimit { useDefaultValues = true },
                }).ToArray(),
                // Rest pose = the USDZ bind pose (close to a T-pose), so no
                // T-pose enforcement is needed.
                skeleton = all.Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = t.localRotation,
                    scale = t.localScale,
                }).ToArray(),
                // Unity's ModelImporter defaults.
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };
            return AvatarBuilder.BuildHumanAvatar(rig, description);
        }

        // ----------------------------------------------------------------
        // Clip baking
        // ----------------------------------------------------------------

        private static AnimationClip BakeClip(GameObject rig, Avatar avatar, AnimationClip source, string clipName)
        {
            float frameRate = source.frameRate > 0 ? source.frameRate : 30f;
            int frameCount = Mathf.Max(1, Mathf.RoundToInt(source.length * frameRate));
            int muscleCount = HumanTrait.MuscleCount;

            var muscleCurves = new AnimationCurve[muscleCount];
            for (int i = 0; i < muscleCount; i++) muscleCurves[i] = new AnimationCurve();
            var rootT = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            var rootQ = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };

            var pose = new HumanPose();
            var previous = new float[muscleCount];
            using (var handler = new HumanPoseHandler(avatar, rig.transform))
            {
                for (int f = 0; f <= frameCount; f++)
                {
                    float time = Mathf.Min(f / frameRate, source.length);
                    source.SampleAnimation(rig, time);
                    handler.GetHumanPose(ref pose);

                    for (int i = 0; i < muscleCount; i++)
                    {
                        float value = pose.muscles[i];
                        if (float.IsNaN(value))
                            throw new InvalidOperationException($"NaN muscle value at {time:F3}s");
                        // A jump this large between consecutive frames means the Avatar's
                        // joint axes do not match the rig. Fall back to Generic.
                        if (f > 0 && Mathf.Abs(value - previous[i]) > MaxMuscleJumpPerFrame)
                            throw new InvalidOperationException(
                                $"muscle '{HumanTrait.MuscleName[i]}' jumps {Mathf.Abs(value - previous[i]):F2} at {time:F3}s " +
                                "(avatar axes do not match the rig)");
                        previous[i] = value;
                        muscleCurves[i].AddKey(time, value);
                    }
                    rootT[0].AddKey(time, pose.bodyPosition.x);
                    rootT[1].AddKey(time, pose.bodyPosition.y);
                    rootT[2].AddKey(time, pose.bodyPosition.z);
                    rootQ[0].AddKey(time, pose.bodyRotation.x);
                    rootQ[1].AddKey(time, pose.bodyRotation.y);
                    rootQ[2].AddKey(time, pose.bodyRotation.z);
                    rootQ[3].AddKey(time, pose.bodyRotation.w);
                }
            }

            var clip = new AnimationClip { name = clipName, frameRate = frameRate };
            for (int i = 0; i < muscleCount; i++)
                SetAnimatorCurve(clip, ToMuscleProperty(HumanTrait.MuscleName[i]), muscleCurves[i]);
            SetAnimatorCurve(clip, "RootT.x", rootT[0]);
            SetAnimatorCurve(clip, "RootT.y", rootT[1]);
            SetAnimatorCurve(clip, "RootT.z", rootT[2]);
            SetAnimatorCurve(clip, "RootQ.x", rootQ[0]);
            SetAnimatorCurve(clip, "RootQ.y", rootQ[1]);
            SetAnimatorCurve(clip, "RootQ.z", rootQ[2]);
            SetAnimatorCurve(clip, "RootQ.w", rootQ[3]);

            if (!clip.humanMotion)
                throw new InvalidOperationException("baked clip is not recognized as humanoid motion");

            // Note 2: bake root motion into the pose so the clip plays like
            // the original USDZ animation with applyRootMotion off. Users who
            // want game-style root motion can untick these in the .anim inspector.
            AnimationClipSettings sourceSettings = AnimationUtility.GetAnimationClipSettings(source);
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = sourceSettings.loopTime;
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            return clip;
        }

        private static void SetAnimatorCurve(AnimationClip clip, string property, AnimationCurve curve)
            => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), curve);

        /// <summary>
        /// Note 3: HumanTrait.MuscleName uses "Left Thumb 1 Stretched" while
        /// clip curves expect "LeftHand.Thumb.1 Stretched". Body muscles are
        /// identical in both forms.
        /// </summary>
        private static string ToMuscleProperty(string muscleName)
        {
            foreach (string side in new[] { "Left", "Right" })
                foreach (string finger in FingerNames)
                {
                    string prefix = $"{side} {finger} ";
                    if (muscleName.StartsWith(prefix, StringComparison.Ordinal))
                        return $"{side}Hand.{finger}.{muscleName.Substring(prefix.Length)}";
                }
            return muscleName;
        }

        // ----------------------------------------------------------------
        // Helpers
        // ----------------------------------------------------------------

        private static void RestorePose(Transform[] all, Vector3[] positions, Quaternion[] rotations, Vector3[] scales)
        {
            for (int i = 0; i < all.Length; i++)
            {
                all[i].localPosition = positions[i];
                all[i].localRotation = rotations[i];
                all[i].localScale = scales[i];
            }
        }

        private static void DestroyIfAlive(Object obj)
        {
            if (obj != null) Object.DestroyImmediate(obj);
        }
    }
}
