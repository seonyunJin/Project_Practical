// ============================================================================
// USDZ import pipeline.
//
// Receives .usdz downloads from VARCO3D and turns them into an editable
// prefab next to the original file. Usd/UsdSceneBuilder parses the USDZ
// itself and writes plain Unity assets (mesh, Lit material, textures, clip),
// so no USD package is needed.
//
//   Assets/VARCO3DImports/{short}/
//   ├ {full name}.usdz                ← original, untouched (full UUID kept for traceability)
//   ├ {short}.prefab                  ← prefab
//   ├ {short}_Mesh.asset              ← mesh
//   ├ {short}_Mat.mat                 ← Lit material
//   ├ {short}_{Role}.png              ← textures (original bytes from the zip) / packed map
//   ├ {short}_Anim.anim               ← Generic clip (Generic rigs)
//   ├ {short}_Avatar.asset            ← Humanoid rig
//   ├ {short}_Humanoid.anim           ← Humanoid clip baked from the USDZ clip
//   └ {short}_Controller.controller   ← when the USDZ has animation
//
// {short} = first 8 characters when the asset name is a UUID, else the full
// sanitized name.
//
// Rebuild (RebuildPrefabs): re-runs the prefab step on a .usdz that is
// already in the project, with the current options. Derived files are
// overwritten in place (see UsdzOutput) so existing references survive, and
// files the previous build produced but this one no longer does are reported
// or, when the user opts in, moved to the OS trash.
//
// Each import / rebuild stores an ImportRecord (rig, warnings, time) in the
// .usdz's .meta for the window's import list (VARCO3DImportHistory).
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using System.Diagnostics;
using NCAI.VARCO3D.Bridge.Usd;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// USDZ → project (+ scene) pipeline. Runs on the main thread via VARCO3DImporter.
    /// </summary>
    public static class VARCO3DUsdzImporter
    {
        public static void Import(ImportTask task)
        {
            // Snapshot options once — toggling them mid-import must not mix results.
            ImportOptions options = ImportOptions.Current();

            try
            {
                string fullName = SanitizeName(task.AssetName);
                string shortName = ToShortName(task.AssetName);

                // 1. Collision-free folder under Assets/VARCO3DImports/ ({short}, {short}_1, ...).
                string assetDir = ResolveAssetDir(shortName);
                Directory.CreateDirectory(ToAbsolutePath(assetDir));

                // 2. Copy the .usdz into Assets/ and import it synchronously. It
                //    stays a plain file: the source for Rebuild.
                string usdzPath = $"{assetDir}/{fullName}.usdz";
                File.Copy(task.FilePath, ToAbsolutePath(usdzPath), overwrite: true);
                AssetDatabase.ImportAsset(usdzPath, ImportAssetOptions.ForceSynchronousImport);

                string capturedName = task.AssetName;
                var output = new UsdzOutput(assetDir, shortName, overwrite: false);

                BuildOutcome built = BuildPrefab(usdzPath, output, options);
                ImportRecord.Save(usdzPath, new ImportRecord
                {
                    importedAt = ImportRecord.Now(),
                    rig = built.Rig.ToString(),
                    warnings = built.Warnings.ToArray(),
                });
                if (built.Prefab == null)
                {
                    EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(usdzPath));
                    return;
                }
                if (options.PlaceInScene) PlaceInScene(built.Prefab, capturedName);
                else EditorGUIUtility.PingObject(built.Prefab);
                Debug.Log($"{VARCO3DConstants.LogPrefix} USDZ import complete: {capturedName}");
            }
            catch (Exception e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} USDZ import failed for '{task.AssetName}': {e.Message}\n{e.StackTrace}");
            }
            finally
            {
                // Remove the temp download regardless of outcome — Assets/ now owns its copy.
                try
                {
                    if (!string.IsNullOrEmpty(task.FilePath) && File.Exists(task.FilePath))
                        File.Delete(task.FilePath);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Temp cleanup warning: {e.Message}");
                }
            }
        }

        // ----------------------------------------------------------------
        // Prefab build (shared by import and rebuild)
        // ----------------------------------------------------------------

        /// <summary>Result of one prefab build, recorded for the import list.</summary>
        private sealed class BuildOutcome
        {
            /// <summary>Null when the build failed (error logged).</summary>
            public GameObject Prefab;
            public RigKind Rig = RigKind.Unknown;
            /// <summary>Warnings and errors of this build, without the log prefix.</summary>
            public readonly List<string> Warnings = new List<string>();
        }

        /// <summary>
        /// Parse the .usdz and save the prefab ({short}.prefab) with its mesh,
        /// material, textures and animation. The GameObjects are assembled in
        /// an isolated preview scene, so the user's scene is never touched.
        /// </summary>
        private static BuildOutcome BuildPrefab(string usdzPath, UsdzOutput output, ImportOptions options)
        {
            var outcome = new BuildOutcome();
            // Everything this build warns about — including what other steps
            // log (e.g. the Humanoid fallback) — also goes to the import list.
            // Errors keep their first line only (no stack trace).
            bool capture = true;
            Application.LogCallback onLog = (message, stackTrace, type) =>
            {
                if (!capture || type == LogType.Log
                    || !message.StartsWith(VARCO3DConstants.LogPrefix, StringComparison.Ordinal)) return;
                string text = message.Substring(VARCO3DConstants.LogPrefix.Length).Trim();
                if (type != LogType.Warning) text = text.Split('\n')[0];
                outcome.Warnings.Add(text);
            };
            Application.logMessageReceived += onLog;

            Stopwatch timer = Stopwatch.StartNew();
            Scene workScene = EditorSceneManager.NewPreviewScene();
            try
            {
                UsdBuildResult built;
                using (UsdzArchive archive = UsdzArchive.Open(ToAbsolutePath(usdzPath)))
                    built = UsdSceneBuilder.Build(archive, workScene, LitTarget.For(options.Pipeline), output);

                if (built.Warnings.Count > 0)
                {
                    // One Console entry for the list, one record entry per warning.
                    outcome.Warnings.AddRange(built.Warnings);
                    capture = false;
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} {usdzPath}: {built.Warnings.Count} warning(s):\n  " +
                                     string.Join("\n  ", built.Warnings));
                    capture = true;
                }

                AnimationClip[] clips = built.GenericClip != null
                    ? new[] { built.GenericClip }
                    : Array.Empty<AnimationClip>();
                try
                {
                    outcome.Rig = SetupAnimation(built.Root, clips, output, options, workScene);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Animator setup failed: {e.Message}");
                }

                // Rebuild: saving over the existing .prefab keeps its GUID, so
                // scene instances and other references pick up the new content.
                string prefabPath = output.PathFor($"{output.ShortName}.prefab");
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(built.Root, prefabPath, out bool success);
                if (!success)
                {
                    Debug.LogError($"{VARCO3DConstants.LogPrefix} Could not save prefab '{prefabPath}'.");
                    return outcome;
                }
                Debug.Log($"{VARCO3DConstants.LogPrefix} Prefab built in {timer.ElapsedMilliseconds / 1000f:F1}s: {prefabPath}");
                outcome.Prefab = prefab;
                return outcome;
            }
            catch (UsdParseException e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Cannot import '{usdzPath}': {e.Message}");
                return outcome;
            }
            catch (Exception e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Prefab creation failed for '{usdzPath}': {e.Message}\n{e.StackTrace}");
                return outcome;
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                EditorSceneManager.ClosePreviewScene(workScene);
            }
        }

        // ----------------------------------------------------------------
        // Rebuild from a .usdz already in the project
        // ----------------------------------------------------------------

        /// <summary>
        /// True when <paramref name="assetPath"/> is an existing .usdz under
        /// Assets/ (Packages/ is read-only).
        /// </summary>
        internal static bool IsRebuildable(string assetPath)
            => !string.IsNullOrEmpty(assetPath)
               && assetPath.StartsWith("Assets/", StringComparison.Ordinal)
               && assetPath.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase)
               && File.Exists(ToAbsolutePath(assetPath));

        /// <summary>
        /// Rebuild the prefab of each .usdz with the current options. Nothing is
        /// placed in the scene. Output goes next to each .usdz ({short}.prefab,
        /// {short}_*), overwriting the previous build in place. Returns the
        /// built prefabs.
        /// </summary>
        internal static List<GameObject> RebuildPrefabs(IList<string> usdzPaths, bool cleanupUnused)
        {
            // One snapshot for the whole batch, as for a normal import.
            ImportOptions options = ImportOptions.ForRebuild();
            Debug.Log($"{VARCO3DConstants.LogPrefix} Rebuilding {usdzPaths.Count} prefab(s): {options}, cleanup={cleanupUnused}");

            var prefabs = new List<GameObject>();
            try
            {
                for (int i = 0; i < usdzPaths.Count; i++)
                {
                    if (usdzPaths.Count > 1)
                        EditorUtility.DisplayProgressBar("VARCO3D",
                            VARCO3DLoc.T("progress.rebuild", i + 1, usdzPaths.Count),
                            (float)i / usdzPaths.Count);
                    try
                    {
                        GameObject prefab = RebuildPrefab(usdzPaths[i], options, cleanupUnused);
                        if (prefab != null) prefabs.Add(prefab);
                    }
                    catch (Exception e)
                    {
                        // One broken asset must not stop the rest of the batch.
                        Debug.LogError($"{VARCO3DConstants.LogPrefix} Prefab rebuild failed for '{usdzPaths[i]}': {e.Message}\n{e.StackTrace}");
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (prefabs.Count > 1) Selection.objects = prefabs.ToArray<Object>();
            if (prefabs.Count > 0) EditorGUIUtility.PingObject(prefabs[prefabs.Count - 1]);
            return prefabs;
        }

        private static GameObject RebuildPrefab(string usdzPath, ImportOptions options, bool cleanupUnused)
        {
            if (!IsRebuildable(usdzPath))
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Not a rebuildable .usdz under Assets/: {usdzPath}");
                return null;
            }

            string assetDir = Path.GetDirectoryName(usdzPath).Replace('\\', '/');
            // Same naming as the original import: the .usdz keeps the full name,
            // derived files use the short one.
            string shortName = ToShortName(Path.GetFileNameWithoutExtension(usdzPath));
            var output = new UsdzOutput(assetDir, shortName, overwrite: true);

            // Snapshot BEFORE building — the prefab is overwritten in place, so
            // afterwards its dependencies are already the new ones.
            List<string> previous = CollectPreviousOutputs($"{assetDir}/{shortName}.prefab", output);

            BuildOutcome built = BuildPrefab(usdzPath, output, options);

            // Keep the original import time; a record from an older plugin
            // version does not exist yet, so the folder time stands in.
            ImportRecord record = ImportRecord.Load(usdzPath) ?? new ImportRecord
            {
                importedAt = Directory.GetCreationTimeUtc(ToAbsolutePath(assetDir))
                    .ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            };
            record.rebuiltAt = ImportRecord.Now();
            if (built.Prefab != null) record.rig = built.Rig.ToString();
            record.warnings = built.Warnings.ToArray();
            ImportRecord.Save(usdzPath, record);

            GameObject prefab = built.Prefab;
            if (prefab == null)
            {
                // Leave the previous files alone: nothing replaced them.
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Prefab rebuild failed: {usdzPath}");
                return null;
            }

            HandleUnusedOutputs(previous.Where(p => !output.Written.Contains(p)).ToList(), cleanupUnused);
            Debug.Log($"{VARCO3DConstants.LogPrefix} Prefab rebuilt: {AssetDatabase.GetAssetPath(prefab)}");
            return prefab;
        }

        /// <summary>
        /// Files of the previous build = what the existing prefab references
        /// (materials → textures, Animator → Avatar / Controller → clips),
        /// limited to {Dir}/{short}_* so nothing the user placed elsewhere or
        /// named differently is ever considered. Name patterns alone would also
        /// match unrelated files that happen to share the prefix.
        /// References are followed on the loaded objects, not with
        /// AssetDatabase.GetDependencies: that reads the files on disk, which
        /// lag behind until the assets are saved — after a rebuild the
        /// controller's new clip is not listed yet, so a second rebuild before
        /// a save would miss it.
        /// </summary>
        private static List<string> CollectPreviousOutputs(string prefabPath, UsdzOutput output)
        {
            Object prefab = AssetDatabase.LoadMainAssetAtPath(prefabPath);
            if (prefab == null)
                return new List<string>();

            string prefix = output.ShortName + "_";
            return EditorUtility.CollectDependencies(new[] { prefab })
                .Where(o => o != null)
                .Select(AssetDatabase.GetAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(p => !string.Equals(p, prefabPath, StringComparison.OrdinalIgnoreCase)
                            && !p.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetDirectoryName(p)?.Replace('\\', '/'), output.Dir,
                                StringComparison.OrdinalIgnoreCase)
                            && Path.GetFileName(p).StartsWith(prefix, StringComparison.Ordinal))
                .ToList();
        }

        /// <summary>
        /// Trash (recoverable from the OS trash, unlike DeleteAsset) or just
        /// report files the rebuild no longer uses. Off by default: the user
        /// may have edited them (e.g., a tweaked .mat) or referenced them elsewhere.
        /// </summary>
        private static void HandleUnusedOutputs(List<string> unused, bool cleanupUnused)
        {
            if (unused.Count == 0) return;

            string list = string.Join("\n  ", unused);
            if (!cleanupUnused)
            {
                Debug.Log($"{VARCO3DConstants.LogPrefix} {unused.Count} file(s) from the previous build are no " +
                          $"longer used by the prefab (enable \"Clean up unused files\" to remove them):\n  {list}");
                return;
            }

            var failed = new List<string>();
            if (!AssetDatabase.MoveAssetsToTrash(unused.ToArray(), failed))
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Could not move to trash:\n  {string.Join("\n  ", failed)}");
            Debug.Log($"{VARCO3DConstants.LogPrefix} Moved {unused.Count - failed.Count} unused file(s) to the trash:\n  {list}");
        }

        // ----------------------------------------------------------------
        // Animator
        // ----------------------------------------------------------------

        /// <summary>
        /// Decide Humanoid vs Generic and attach an Animator to the prefab root.
        ///   - Humanoid rig (and option on): Humanoid Avatar + baked Humanoid clips.
        ///     Any failure falls back to Generic inside VARCO3DHumanoidBuilder.
        ///   - Generic: no Avatar, the source clips (transform curves).
        /// <paramref name="genericClips"/> are in memory: saved when the Generic
        /// path uses them, dropped when they were only the input of the Humanoid
        /// bake. Without an Animator the asset would freeze in its bind pose.
        /// </summary>
        private static RigKind SetupAnimation(GameObject instance, AnimationClip[] genericClips,
            UsdzOutput output, ImportOptions options, Scene workScene)
        {
            bool hasRig = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Any(s => s.bones != null && s.bones.Length > 0);

            Avatar avatar = null;
            AnimationClip[] clips = genericClips;
            if (hasRig && options.CreateHumanoidAvatar)
            {
                HumanoidResult humanoid = VARCO3DHumanoidBuilder.TryBuild(instance, genericClips, output, workScene);
                if (humanoid != null)
                {
                    avatar = humanoid.Avatar;
                    clips = humanoid.Clips;
                    foreach (AnimationClip clip in genericClips)
                        Object.DestroyImmediate(clip);
                }
            }

            if (avatar == null)
            {
                // SaveAsset may return the existing (overwritten) clip on rebuild.
                for (int i = 0; i < clips.Length; i++)
                    clips[i] = output.SaveAsset(clips[i], $"{clips[i].name}.anim");
            }

            RigKind rig = avatar != null ? RigKind.Humanoid : hasRig ? RigKind.Generic : RigKind.Static;

            // Static mesh, or a Generic rig without animation: nothing to drive.
            if (avatar == null && clips.Length == 0) return rig;

            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.avatar = avatar;
            // Root motion is baked into the Humanoid pose (see HumanoidBuilder),
            // so the asset moves like the original USDZ animation with this off.
            animator.applyRootMotion = false;

            if (clips.Length == 0) return rig;  // Humanoid rig without clips: Avatar only, for retargeting.

            AnimatorController controller = output.CreateController($"{output.ShortName}_Controller.controller");
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimatorState state = stateMachine.AddState(clips[i].name);
                state.motion = clips[i];
                if (i == 0) stateMachine.defaultState = state;
            }
            animator.runtimeAnimatorController = controller;
            return rig;
        }

        // ----------------------------------------------------------------
        // Scene placement
        // ----------------------------------------------------------------

        private static void PlaceInScene(GameObject prefab, string displayName)
        {
            try
            {
                var sceneObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                if (sceneObject == null)
                {
                    Debug.LogError($"{VARCO3DConstants.LogPrefix} Failed to instantiate {prefab.name}");
                    return;
                }

                sceneObject.name = displayName;
                sceneObject.transform.position = Vector3.zero;
                sceneObject.transform.rotation = Quaternion.identity;

                // Stand on ground: shift Y so the bounds' bottom sits at Y=0.
                Renderer[] renderers = sceneObject.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds bounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                        bounds.Encapsulate(renderers[i].bounds);

                    if (bounds.size != Vector3.zero)
                        sceneObject.transform.position = new Vector3(0, -bounds.min.y, 0);
                }

                // Editor-standard UX: register Undo so Ctrl+Z removes the imported
                // GameObject. Select and ping for visibility.
                Undo.RegisterCreatedObjectUndo(sceneObject, $"Import {displayName}");
                Selection.activeGameObject = sceneObject;
                EditorGUIUtility.PingObject(sceneObject);

                EditorSceneManager.MarkSceneDirty(sceneObject.scene);
            }
            catch (Exception e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} USDZ scene placement failed: {e.Message}");
            }
        }

        // ----------------------------------------------------------------
        // Naming / path helpers
        // ----------------------------------------------------------------

        /// <summary>
        /// VARCO3D sends UUID asset names; the first group (8 hex chars) is used
        /// as the short name. Collisions are harmless (the folder gets _1).
        /// Non-UUID names are kept whole.
        /// </summary>
        internal static string ToShortName(string assetName)
        {
            if (Guid.TryParseExact(assetName, "D", out _))
                return assetName.Substring(0, 8);
            return SanitizeName(assetName);
        }

        /// <summary>
        /// Pick a free directory under Assets/VARCO3DImports/: the bare name
        /// first, then _1, _2, ...
        /// </summary>
        private static string ResolveAssetDir(string baseName)
        {
            string candidate = $"{VARCO3DConstants.ImportFolder}/{baseName}";
            if (!Directory.Exists(ToAbsolutePath(candidate)))
                return candidate;

            for (int i = 1; i < 10000; i++)
            {
                candidate = $"{VARCO3DConstants.ImportFolder}/{baseName}_{i}";
                if (!Directory.Exists(ToAbsolutePath(candidate)))
                    return candidate;
            }
            // Practically unreachable — fall back to a timestamp suffix.
            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            return $"{VARCO3DConstants.ImportFolder}/{baseName}_{ts}";
        }

        private static string ToAbsolutePath(string assetPath) => UsdzOutput.ToAbsolutePath(assetPath);

        private static string SanitizeName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in invalid)
                name = name.Replace(c, '_');
            return name;
        }
    }

    /// <summary>
    /// Where the files derived from one USDZ go ({Dir}/{ShortName}*), and how
    /// they are written.
    ///   - Import (Overwrite = false): each file gets a unique path, so a new
    ///     download never touches existing assets.
    ///   - Rebuild (Overwrite = true): each file is written to its canonical
    ///     path, replacing the previous build's file IN PLACE. The file's GUID —
    ///     and every reference to it (scene instances, other prefabs) — survives;
    ///     deleting and recreating would break those references.
    /// Every path handed out is recorded in <see cref="Written"/> so a rebuild
    /// can tell which of the previous build's files it no longer produces.
    /// </summary>
    internal sealed class UsdzOutput
    {
        public readonly string Dir;
        public readonly string ShortName;
        public readonly bool Overwrite;

        private readonly HashSet<string> _written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyCollection<string> Written => _written;

        /// <summary>Project-relative asset path ("Assets/...") → absolute file path.</summary>
        public static string ToAbsolutePath(string assetPath)
            => Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));

        public UsdzOutput(string dir, string shortName, bool overwrite)
        {
            Dir = dir;
            ShortName = shortName;
            Overwrite = overwrite;
        }

        /// <summary>
        /// Asset path for <paramref name="fileName"/> in <see cref="Dir"/>. In
        /// overwrite mode the canonical path is reused, unless this build already
        /// wrote it (two outputs with one name, e.g. multi-material textures).
        /// </summary>
        public string PathFor(string fileName)
        {
            string path = $"{Dir}/{fileName}";
            if (!Overwrite || _written.Contains(path))
                path = AssetDatabase.GenerateUniqueAssetPath(path);
            _written.Add(path);
            return path;
        }

        /// <summary>
        /// Save an in-memory asset (Material, Avatar, AnimationClip). When a
        /// same-type asset already exists at the path, its content is replaced
        /// via CopySerialized and the EXISTING object is returned — callers must
        /// use the return value (<paramref name="asset"/> is destroyed then).
        /// </summary>
        public T SaveAsset<T>(T asset, string fileName) where T : Object
        {
            string path = PathFor(fileName);
            Object existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }

            if (existing.GetType() == asset.GetType())
            {
                try
                {
                    EditorUtility.CopySerialized(asset, existing);
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssetIfDirty(existing);
                    Object.DestroyImmediate(asset);
                    return (T)existing;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} In-place overwrite failed for '{path}' ({e.Message}).");
                }
            }

            // Different type, or the copy failed: replace the file. Its GUID
            // changes, so references to the old file break.
            Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Replacing '{path}' — references to the previous file will be lost.");
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>
        /// Create an empty AnimatorController, or in overwrite mode empty the
        /// existing one in place (the caller fills layer 0 again).
        /// </summary>
        public AnimatorController CreateController(string fileName)
        {
            string path = PathFor(fileName);
            Object existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing is AnimatorController controller)
            {
                ResetController(controller);
                return controller;
            }
            if (existing != null)
                AssetDatabase.DeleteAsset(path);
            return AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        /// <summary>Back to the state CreateAnimatorControllerAtPath produces: one empty layer.</summary>
        private static void ResetController(AnimatorController controller)
        {
            for (int i = controller.layers.Length - 1; i >= 1; i--)
                controller.RemoveLayer(i);
            foreach (AnimatorControllerParameter parameter in controller.parameters)
                controller.RemoveParameter(parameter);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (AnimatorStateTransition t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (AnimatorTransition t in sm.entryTransitions) sm.RemoveEntryTransition(t);
            foreach (ChildAnimatorStateMachine child in sm.stateMachines) sm.RemoveStateMachine(child.stateMachine);
            foreach (ChildAnimatorState child in sm.states) sm.RemoveState(child.state);
            EditorUtility.SetDirty(controller);
        }
    }
}
