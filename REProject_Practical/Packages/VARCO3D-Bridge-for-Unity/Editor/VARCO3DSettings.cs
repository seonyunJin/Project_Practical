using UnityEditor;
using UnityEngine;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// Project-scoped bridge settings, persisted to
    /// ProjectSettings/VARCO3DBridgeSettings.asset.
    ///
    /// ProjectSettings/ is committed to version control in a standard Unity
    /// project, so the whole team shares the same values. That is intentional:
    /// these options change which assets the bridge generates (avatars,
    /// placement), and mixed per-user values would leave the project with
    /// inconsistent results.
    ///
    /// ScriptableSingleton keeps the instance alive across domain reloads and
    /// loads it lazily from the file on first access. Fields removed from this
    /// class are simply ignored when an older settings file is read.
    /// </summary>
    [FilePath("ProjectSettings/VARCO3DBridgeSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class VARCO3DSettings : ScriptableSingleton<VARCO3DSettings>
    {
        [SerializeField] private bool placeInScene = true;

        // Rig / Animation
        [SerializeField] private bool createHumanoidAvatar = true;

        // Rebuild Prefab from USDZ. Off by default: trashed files may have been
        // edited by the user or referenced from elsewhere.
        [SerializeField] private bool cleanupUnusedOnRebuild = false;

        public bool PlaceInScene { get => placeInScene; set => Set(ref placeInScene, value); }
        public bool CreateHumanoidAvatar { get => createHumanoidAvatar; set => Set(ref createHumanoidAvatar, value); }
        public bool CleanupUnusedOnRebuild { get => cleanupUnusedOnRebuild; set => Set(ref cleanupUnusedOnRebuild, value); }

        private void Set(ref bool field, bool value)
        {
            if (field == value) return;
            field = value;
            // saveAsText: keeps the file diff-friendly in version control.
            Save(true);
        }
    }

    /// <summary>
    /// Effective import options for one import. Captured once when an import
    /// starts so that toggling options in the window mid-import cannot produce
    /// a half-old / half-new result.
    /// </summary>
    internal readonly struct ImportOptions
    {
        public readonly bool PlaceInScene;
        public readonly bool CreateHumanoidAvatar;
        /// <summary>Active pipeline at import start; selects the Lit target.</summary>
        public readonly RenderPipelineType Pipeline;

        private ImportOptions(bool placeInScene, bool createHumanoidAvatar, RenderPipelineType pipeline)
        {
            PlaceInScene = placeInScene;
            CreateHumanoidAvatar = createHumanoidAvatar;
            Pipeline = pipeline;
        }

        /// <summary>A rebuild never places anything in the scene.</summary>
        public static ImportOptions FromSettings(VARCO3DSettings s, RenderPipelineType pipeline, bool rebuild = false)
            => new ImportOptions(!rebuild && s.PlaceInScene, s.CreateHumanoidAvatar, pipeline);

        public static ImportOptions Current()
            => FromSettings(VARCO3DSettings.instance, VARCO3DRenderPipeline.Detect());

        /// <summary>Options for rebuilding the prefab of an existing .usdz.</summary>
        public static ImportOptions ForRebuild()
            => FromSettings(VARCO3DSettings.instance, VARCO3DRenderPipeline.Detect(), rebuild: true);

        public override string ToString()
            => $"placeInScene={PlaceInScene}, humanoid={CreateHumanoidAvatar}, pipeline={Pipeline}";
    }
}
