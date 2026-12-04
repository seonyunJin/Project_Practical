using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>UI language preference. Stored per user; see <see cref="VARCO3DLoc"/>.</summary>
    internal enum VARCO3DLanguage
    {
        Auto = 0,
        English = 1,
        Korean = 2,
    }

    /// <summary>
    /// Localized strings for the VARCO3D window and progress messages.
    ///
    /// Scope: user-facing editor UI only. Menu paths ([MenuItem] attributes are
    /// compile-time constants) and Console logs (kept English for support /
    /// bug reports) are intentionally NOT localized.
    ///
    /// The language is a per-user preference stored in EditorPrefs, not in
    /// VARCO3DSettings: those live in ProjectSettings/ and are shared by the
    /// whole team through version control, so a teammate's choice would
    /// overwrite everyone else's.
    ///
    /// Tables are C# dictionaries (VARCO3DLoc.En.cs / VARCO3DLoc.Ko.cs) so the
    /// package needs no runtime file lookup. English is the source of truth and
    /// the fallback for any key missing from another table.
    /// </summary>
    internal static partial class VARCO3DLoc
    {
        private const string PrefKey = "NCAI.VARCO3D.Bridge.Language";

        /// <summary>Raised after the preference changes; open windows rebuild their UI.</summary>
        public static event Action LanguageChanged;

        private static VARCO3DLanguage? _preference;

        // Keys already reported as missing, so a missing key warns once per
        // domain reload instead of on every 500 ms window refresh.
        private static readonly HashSet<string> ReportedMissing = new HashSet<string>();

        public static VARCO3DLanguage Preference
        {
            get
            {
                if (_preference == null)
                {
                    int stored = EditorPrefs.GetInt(PrefKey, (int)VARCO3DLanguage.Auto);
                    _preference = Enum.IsDefined(typeof(VARCO3DLanguage), stored)
                        ? (VARCO3DLanguage)stored
                        : VARCO3DLanguage.Auto;
                }
                return _preference.Value;
            }
            set
            {
                if (_preference == value) return;
                _preference = value;
                EditorPrefs.SetInt(PrefKey, (int)value);
                LanguageChanged?.Invoke();
            }
        }

        /// <summary>The language actually used, with Auto resolved from the OS language.</summary>
        public static VARCO3DLanguage Effective
        {
            get
            {
                VARCO3DLanguage pref = Preference;
                if (pref != VARCO3DLanguage.Auto) return pref;
                return Application.systemLanguage == SystemLanguage.Korean
                    ? VARCO3DLanguage.Korean
                    : VARCO3DLanguage.English;
            }
        }

        /// <summary>
        /// Display name of a language option. Languages are shown in their own
        /// language so a user who switched by mistake can still find their way back.
        /// </summary>
        public static string LanguageDisplayName(VARCO3DLanguage language)
        {
            switch (language)
            {
                case VARCO3DLanguage.English: return "English";
                case VARCO3DLanguage.Korean: return "한국어";
                default: return T("language.auto");
            }
        }

        public static string T(string key)
        {
            if (Effective == VARCO3DLanguage.Korean && Ko.TryGetValue(key, out string ko))
                return ko;
            if (En.TryGetValue(key, out string en))
                return en;

            if (ReportedMissing.Add(key))
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Missing localization key '{key}'.");
            return key;
        }

        /// <summary>
        /// Formatted lookup. A translated format string with a bad placeholder
        /// would throw FormatException and break the window, so fall back to
        /// the English format in that case.
        /// </summary>
        public static string T(string key, params object[] args)
        {
            string format = T(key);
            try
            {
                return string.Format(format, args);
            }
            catch (FormatException)
            {
                if (En.TryGetValue(key, out string en) && en != format)
                {
                    try { return string.Format(en, args); }
                    catch (FormatException) { }
                }
                return format;
            }
        }

        // ----------------------------------------------------------------
        // Table validation (developer aid)
        // ----------------------------------------------------------------

        private static readonly Regex Placeholder = new Regex(@"\{(\d+)(?:[,:][^}]*)?\}");

        /// <summary>
        /// Runs after every domain reload and warns in the Console when the
        /// Korean table drifts from the English one: missing / extra keys or
        /// mismatched {n} placeholders. Silent when the tables agree.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void ValidateTables()
        {
            var problems = new List<string>();

            foreach (KeyValuePair<string, string> pair in En)
            {
                if (!Ko.TryGetValue(pair.Key, out string ko))
                {
                    problems.Add($"ko: missing '{pair.Key}'");
                    continue;
                }
                string enArgs = PlaceholderSignature(pair.Value);
                string koArgs = PlaceholderSignature(ko);
                if (enArgs != koArgs)
                    problems.Add($"ko: placeholders differ for '{pair.Key}' (en: [{enArgs}], ko: [{koArgs}])");
            }
            foreach (string key in Ko.Keys)
            {
                if (!En.ContainsKey(key))
                    problems.Add($"ko: unknown key '{key}' (not in en)");
            }

            if (problems.Count > 0)
            {
                Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Localization table issues ({problems.Count}):\n  " +
                                 string.Join("\n  ", problems));
            }
        }

        private static string PlaceholderSignature(string format)
        {
            var indices = new SortedSet<int>();
            foreach (Match m in Placeholder.Matches(format))
                indices.Add(int.Parse(m.Groups[1].Value));
            return string.Join(",", indices);
        }
    }
}
