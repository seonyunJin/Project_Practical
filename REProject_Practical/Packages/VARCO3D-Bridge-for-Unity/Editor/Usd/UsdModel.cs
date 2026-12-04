// ============================================================================
// In-memory model of one USD layer, as read by UsdaParser.
//
// Scope: what the VARCO3D exporter writes — a single flat layer. Composition
// (references, payloads, variants, sublayers) is not modelled; the parser
// records the arc names it saw so the importer can refuse such files with a
// clear message instead of silently importing part of them.
//
// Value representation (UsdAttribute.Default and time sample values):
//   numeric types   → float[] / int[] / double[], flattened. Scalars and
//                     tuples are arrays too (float → length 1, float3 → 3,
//                     matrix4d → 16, point3f[] → 3 * count).
//   bool            → int[] (0 / 1)
//   string / token / asset → string, or string[] for arrays
//   None (blocked)  → null
// No UnityEngine dependency.
// ============================================================================

using System;
using System.Collections.Generic;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdParseException : Exception
    {
        public UsdParseException(string message) : base(message) { }
    }

    /// <summary>Storage class of an attribute's value, derived from its USD type name.</summary>
    internal enum UsdValueKind { Float, Double, Int, String, Unknown }

    internal sealed class UsdLayer
    {
        public readonly Dictionary<string, object> Metadata = new Dictionary<string, object>();
        public readonly List<UsdPrim> RootPrims = new List<UsdPrim>();
        /// <summary>Composition arcs found anywhere ("references", "payload", "variantSet", ...).</summary>
        public readonly HashSet<string> CompositionArcs = new HashSet<string>();

        private Dictionary<string, UsdPrim> _byPath;

        public string GetString(string key, string fallback = null)
            => Metadata.TryGetValue(key, out object v) && v is string s ? s : fallback;

        public double GetDouble(string key, double fallback)
            => Metadata.TryGetValue(key, out object v) && v is double d ? d : fallback;

        public UsdPrim FindPrim(string path)
        {
            if (_byPath == null)
            {
                _byPath = new Dictionary<string, UsdPrim>(StringComparer.Ordinal);
                foreach (UsdPrim root in RootPrims)
                    foreach (UsdPrim p in root.SelfAndDescendants())
                        _byPath[p.Path] = p;
            }
            return path != null && _byPath.TryGetValue(path, out UsdPrim prim) ? prim : null;
        }
    }

    internal sealed class UsdPrim
    {
        public string Specifier;   // def / over / class
        public string TypeName;    // may be empty
        public string Name;
        public string Path;
        public UsdPrim Parent;
        public readonly List<UsdPrim> Children = new List<UsdPrim>();
        public readonly Dictionary<string, object> Metadata = new Dictionary<string, object>();
        public readonly Dictionary<string, UsdAttribute> Attributes =
            new Dictionary<string, UsdAttribute>(StringComparer.Ordinal);
        public readonly Dictionary<string, List<string>> Relationships =
            new Dictionary<string, List<string>>(StringComparer.Ordinal);

        public IEnumerable<UsdPrim> SelfAndDescendants()
        {
            yield return this;
            foreach (UsdPrim child in Children)
                foreach (UsdPrim p in child.SelfAndDescendants())
                    yield return p;
        }

        public UsdAttribute Attr(string name)
            => Attributes.TryGetValue(name, out UsdAttribute a) ? a : null;

        /// <summary>First target of a relationship, or null.</summary>
        public string RelTarget(string name)
            => Relationships.TryGetValue(name, out List<string> t) && t.Count > 0 ? t[0] : null;

        /// <summary>apiSchemas metadata contains <paramref name="schema"/>.</summary>
        public bool HasApiSchema(string schema)
        {
            if (!Metadata.TryGetValue("apiSchemas", out object v)) return false;
            if (v is List<object> list)
                foreach (object o in list)
                    if (o is string s && s == schema) return true;
            return false;
        }

        public override string ToString() => $"{Specifier} {TypeName} {Path}";
    }

    internal sealed class UsdAttribute
    {
        public string Name;
        public string TypeName;
        public bool IsArray;
        public bool IsUniform;
        public UsdValueKind Kind;

        public bool HasDefault;
        public object Default;

        /// <summary>Sorted by time (the parser keeps file order; USD files are written sorted).</summary>
        public List<double> SampleTimes;
        public List<object> SampleValues;

        public List<string> Connections;
        public readonly Dictionary<string, object> Metadata = new Dictionary<string, object>();

        public bool HasSamples => SampleTimes != null && SampleTimes.Count > 0;

        public string Interpolation
            => Metadata.TryGetValue("interpolation", out object v) && v is string s ? s : null;

        public int ElementSize
            => Metadata.TryGetValue("elementSize", out object v) && v is double d ? (int)d : 1;

        /// <summary>Default value, or the first time sample when there is no default.</summary>
        public object Value => HasDefault ? Default : HasSamples ? SampleValues[0] : null;

        public float[] Floats => Value as float[];
        public int[] Ints => Value as int[];
        public double[] Doubles => Value as double[];
        public string String => Value as string;
        public string[] Strings => Value as string[];

        /// <summary>Single float of a scalar float / double / int attribute.</summary>
        public bool TryGetScalar(out float value)
        {
            switch (Value)
            {
                case float[] f when f.Length > 0: value = f[0]; return true;
                case double[] d when d.Length > 0: value = (float)d[0]; return true;
                case int[] i when i.Length > 0: value = i[0]; return true;
                default: value = 0; return false;
            }
        }

        public static UsdValueKind KindOf(string typeName)
        {
            switch (typeName)
            {
                case "string":
                case "token":
                case "asset":
                    return UsdValueKind.String;
                case "bool":
                case "int": case "int2": case "int3": case "int4":
                case "uint": case "int64": case "uint64": case "uchar":
                    return UsdValueKind.Int;
                case "double": case "double2": case "double3": case "double4":
                case "matrix2d": case "matrix3d": case "matrix4d":
                case "timecode": case "frame4d":
                case "quatd": case "point3d": case "vector3d": case "normal3d":
                case "color3d": case "color4d": case "texCoord2d": case "texCoord3d":
                    return UsdValueKind.Double;
                case "float": case "float2": case "float3": case "float4":
                case "half": case "half2": case "half3": case "half4":
                case "quatf": case "quath":
                case "point3f": case "point3h": case "vector3f": case "vector3h":
                case "normal3f": case "normal3h": case "color3f": case "color3h":
                case "color4f": case "color4h": case "texCoord2f": case "texCoord2h":
                case "texCoord3f": case "texCoord3h":
                    return UsdValueKind.Float;
                default:
                    return UsdValueKind.Unknown;
            }
        }
    }
}
