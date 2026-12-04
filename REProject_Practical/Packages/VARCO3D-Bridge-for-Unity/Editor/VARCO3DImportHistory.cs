using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>How the prefab's animation is driven.</summary>
    internal enum RigKind
    {
        Unknown = 0,
        /// <summary>No skeleton.</summary>
        Static,
        Generic,
        Humanoid,
    }

    /// <summary>
    /// What one import / rebuild produced, stored as JSON in the .usdz's
    /// importer userData (its .meta). That keeps it next to the asset, shared
    /// through version control, and moved together with the folder — without
    /// adding a file of our own to the user's project.
    /// </summary>
    [Serializable]
    internal sealed class ImportRecord
    {
        // Marks the userData as ours; anything else found there is left alone.
        public string varco3d = "1";
        // Round-trip UTC timestamps ("o" format).
        public string importedAt;
        public string rebuiltAt;
        public string rig;
        public string[] warnings = Array.Empty<string>();

        public RigKind Rig => Enum.TryParse(rig, out RigKind kind) ? kind : RigKind.Unknown;

        public static ImportRecord Load(string usdzPath)
        {
            string json = AssetImporter.GetAtPath(usdzPath)?.userData;
            if (string.IsNullOrEmpty(json) || !json.Contains("\"varco3d\"")) return null;
            try
            {
                ImportRecord record = JsonUtility.FromJson<ImportRecord>(json);
                return record != null && record.varco3d == "1" ? record : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Write to the .usdz's .meta. Never throws: the record is only for the
        /// history list, so failing to write it must not fail the import.
        /// </summary>
        public static void Save(string usdzPath, ImportRecord record)
        {
            try
            {
                AssetImporter importer = AssetImporter.GetAtPath(usdzPath);
                if (importer == null) return;
                string existing = importer.userData;
                if (!string.IsNullOrEmpty(existing) && !existing.Contains("\"varco3d\""))
                {
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} {usdzPath}: importer userData is used by " +
                                     "something else — import details not recorded.");
                    return;
                }
                importer.userData = JsonUtility.ToJson(record);
                importer.SaveAndReimport();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Could not record import details for {usdzPath}: {e.Message}");
            }
        }

        public static string Now() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

        public static DateTime? ParseTime(string value)
            => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t)
                ? t.ToUniversalTime()
                : (DateTime?)null;
    }

    /// <summary>One import folder under Assets/VARCO3DImports/, as listed in the window.</summary>
    internal sealed class ImportEntry
    {
        public string Folder;
        public string ShortName;
        public string UsdzPath;
        /// <summary>Null when the folder has no prefab (failed build, or an import from v1.1.0).</summary>
        public string PrefabPath;
        public DateTime ImportedAtUtc;
        public DateTime? RebuiltAtUtc;
        public RigKind Rig;
        public string[] Warnings = Array.Empty<string>();

        /// <summary>The asset a click selects and a drag places: the prefab, or the .usdz without one.</summary>
        public string MainPath => PrefabPath ?? UsdzPath;
    }

    /// <summary>
    /// Builds the window's import list by scanning the import folders. The
    /// folders are the source of truth, so assets pulled from version control
    /// and imports made by older plugin versions are listed too; the
    /// ImportRecord only adds details. Folders without a .usdz (e.g. FBX
    /// imports from older plugin versions) are skipped.
    /// </summary>
    internal static class VARCO3DImportHistory
    {
        public static List<ImportEntry> Scan()
        {
            var entries = new List<ImportEntry>();
            string root = UsdzOutput.ToAbsolutePath(VARCO3DConstants.ImportFolder);
            if (!Directory.Exists(root)) return entries;

            foreach (string dir in Directory.GetDirectories(root))
            {
                string usdzFile = Directory.GetFiles(dir, "*.usdz").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault();
                if (usdzFile == null) continue;

                string folder = $"{VARCO3DConstants.ImportFolder}/{Path.GetFileName(dir)}";
                string shortName = VARCO3DUsdzImporter.ToShortName(Path.GetFileNameWithoutExtension(usdzFile));
                string prefabPath = $"{folder}/{shortName}.prefab";
                var entry = new ImportEntry
                {
                    Folder = folder,
                    ShortName = shortName,
                    UsdzPath = $"{folder}/{Path.GetFileName(usdzFile)}",
                    PrefabPath = File.Exists(Path.Combine(dir, shortName + ".prefab")) ? prefabPath : null,
                };

                ImportRecord record = ImportRecord.Load(entry.UsdzPath);
                if (record != null)
                {
                    entry.ImportedAtUtc = ImportRecord.ParseTime(record.importedAt) ?? Directory.GetCreationTimeUtc(dir);
                    entry.RebuiltAtUtc = ImportRecord.ParseTime(record.rebuiltAt);
                    entry.Rig = record.Rig;
                    entry.Warnings = record.warnings ?? Array.Empty<string>();
                }
                else
                {
                    // No record (older plugin version): the folder is created at
                    // import time, and the rig follows from the files present.
                    entry.ImportedAtUtc = Directory.GetCreationTimeUtc(dir);
                    entry.Rig = File.Exists(Path.Combine(dir, shortName + "_Avatar.asset")) ? RigKind.Humanoid
                        : File.Exists(Path.Combine(dir, shortName + "_Controller.controller")) ? RigKind.Generic
                        : RigKind.Unknown;
                }
                entries.Add(entry);
            }

            return entries.OrderByDescending(e => e.ImportedAtUtc).ToList();
        }
    }
}
