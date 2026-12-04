using System.Collections.Generic;

namespace NCAI.VARCO3D.Bridge
{
    internal static partial class VARCO3DLoc
    {
        /// <summary>
        /// English — source of truth and fallback. Add every new key here first,
        /// then to VARCO3DLoc.Ko.cs (ValidateTables warns when they drift).
        /// {n} placeholders are string.Format arguments.
        /// </summary>
        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            // Connection
            ["section.connection"] = "Connection",
            ["status.connected"] = "Connected (port {0})",
            ["status.disconnected"] = "Disconnected",
            ["button.connect"] = "Connect VARCO3D",
            ["button.disconnect"] = "Disconnect",
            // {0} = port number.
            ["hint.portInUse"] =
                "Port {0} is already in use. VARCO3D may be connected in another Unity Editor — " +
                "disconnect it there, then connect here again.",
            // {0} = port number. Port held, but nothing answers (leaked socket).
            ["hint.portStale"] =
                "Port {0} is held by a connection that does not respond, most likely left over from an " +
                "earlier session of this or another Unity Editor. Restart that Unity Editor to release it.",

            // Import list
            ["section.history"] = "Imported Assets",
            // Tooltip of the section title, one gesture per line.
            ["history.usage"] =
                "Click: select\n" +
                "Shift / Ctrl + click: select multiple\n" +
                "Double-click / Enter: open the prefab\n" +
                "Drag: place in the Scene or Hierarchy\n" +
                "Row buttons (on hover): Rebuild Prefab, Show in Explorer, Delete\n" +
                "Delete key: delete",
            ["history.empty"] = "Nothing imported yet. Assets you send to Unity from VARCO3D appear here.",
            ["history.noPrefab"] = "No prefab — use Rebuild Prefab to create it",
            ["history.rig.humanoid"] = "Humanoid",
            ["history.rig.generic"] = "Generic",
            ["history.rig.static"] = "Static mesh",
            // Last line of the warning tooltip. {0} = number of warnings not shown.
            ["history.moreWarnings"] = "… and {0} more",
            // Last line of the warning tooltip.
            ["history.copyWarningsHint"] = "Click to copy all warnings.",
            ["history.menu.rebuild"] = "Rebuild Prefab",
            ["history.menu.revealWindows"] = "Show in Explorer",
            ["history.menu.revealMac"] = "Reveal in Finder",
            ["history.menu.revealOther"] = "Open Containing Folder",
            ["history.menu.delete"] = "Delete",
            // Delete confirmation. {0} = number of assets, {1} = folder list.
            ["dialog.delete.title"] = "Delete imported assets?",
            ["dialog.delete.message"] =
                "{0} asset folder(s) will be moved to the trash:\n\n{1}\n\n" +
                "Objects already placed in scenes lose their prefab.",
            // Last line of the folder list. {0} = number of folders not listed.
            ["dialog.delete.more"] = "… and {0} more",
            ["dialog.delete.ok"] = "Delete",
            ["dialog.cancel"] = "Cancel",

            // Options
            ["section.options"] = "Options",
            ["option.placeInScene"] = "Place in scene on import",
            ["option.placeInScene.tooltip"] =
                "Instantiate each newly imported asset in the active scene. Rebuild Prefab never places anything.",
            ["hint.builtInMaterial.unsupported"] =
                "The active render pipeline is not Built-in, URP or HDRP: imported assets get no material.",
            ["option.createHumanoid"] = "Create Humanoid Avatar",
            ["option.createHumanoid.tooltip"] =
                "For humanoid rigs, create a Humanoid Avatar and bake the animation clips to " +
                "Humanoid. Non-humanoid rigs fall back to Generic automatically.",
            ["option.cleanupUnused"] = "Clean up unused files on prefab rebuild",
            ["option.cleanupUnused.tooltip"] =
                "When rebuilding a prefab, move files of the previous prefab that the new one no longer uses " +
                "(e.g., the Avatar after turning Create Humanoid Avatar off) to the trash. " +
                "When off, they are kept and listed in the Console.",
            // {0} = current index (1-based), {1} = total.
            ["progress.rebuild"] = "Rebuilding prefab ({0}/{1})",

            // ⋮ menu
            ["link.openWeb"] = "Open VARCO3D",
            ["link.openGuide"] = "Open User Guide",

            // Language
            ["language.label"] = "Language",
            ["language.auto"] = "Auto (System)",
        };
    }
}
