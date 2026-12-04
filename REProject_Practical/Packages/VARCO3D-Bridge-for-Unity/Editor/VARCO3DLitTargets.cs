// ============================================================================
// Pipeline Lit material targets used by the USDZ importer (UsdMaterialBuilder).
//
//   Built-in → Standard
//   URP      → Universal Render Pipeline/Lit
//   HDRP     → HDRP/Lit
//
// Packed metallic / smoothness map (one texture per material):
//   Standard / URP: {short}_MetallicSmoothness.png  R = metallic, G = B = 0, A = smoothness
//   HDRP:           {short}_MaskMap.png  R = metallic, G = AO (1), B = detail mask (1),
//                   A = smoothness
//   smoothness = 1 - roughness; packed maps are linear.
// Occlusion is dropped on purpose: the AO channel of VARCO3D ORM maps is
// practically white.
// ============================================================================

using UnityEngine;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>Pipeline-specific part of a Lit material build.</summary>
    internal abstract class LitTarget
    {
        public abstract string ShaderName { get; }
        /// <summary>Short name for UI and logs.</summary>
        public abstract string DisplayName { get; }
        /// <summary>File name suffix of the packed metallic / smoothness map.</summary>
        public abstract string PackedSuffix { get; }

        public abstract Color32 Pack(byte metallic, byte smoothness);
        public abstract void ApplyBaseColor(Material mat, Texture tex, Color color);
        public abstract void ApplyNormal(Material mat, Texture tex);
        public abstract void ApplyPacked(Material mat, Texture2D packed);
        public abstract void ApplyConstants(Material mat, float metallic, float smoothness);
        /// <summary>Final keyword / pass setup after all properties are set.</summary>
        public virtual void Finish(Material mat) { }

        /// <summary>Lit target for <paramref name="pipeline"/>, or null if it has none.</summary>
        public static LitTarget For(RenderPipelineType pipeline)
        {
            switch (pipeline)
            {
                case RenderPipelineType.BuiltIn: return StandardLitTarget.Instance;
                case RenderPipelineType.URP: return UrpLitTarget.Instance;
                case RenderPipelineType.HDRP: return HdrpLitTarget.Instance;
                default: return null;
            }
        }
    }

    /// <summary>Built-in render pipeline Standard shader (metallic workflow).</summary>
    internal sealed class StandardLitTarget : LitTarget
    {
        public static readonly StandardLitTarget Instance = new StandardLitTarget();

        public override string ShaderName => "Standard";
        public override string DisplayName => "Standard";
        public override string PackedSuffix => "MetallicSmoothness";

        public override Color32 Pack(byte metallic, byte smoothness)
            => new Color32(metallic, 0, 0, smoothness);

        public override void ApplyBaseColor(Material mat, Texture tex, Color color)
        {
            if (tex != null) mat.SetTexture("_MainTex", tex);
            mat.SetColor("_Color", color);
        }

        public override void ApplyNormal(Material mat, Texture tex)
        {
            mat.SetTexture("_BumpMap", tex);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }

        public override void ApplyPacked(Material mat, Texture2D packed)
        {
            mat.SetTexture("_MetallicGlossMap", packed);
            mat.EnableKeyword("_METALLICGLOSSMAP");
            // With a map, Standard reads metallic from R and scales A by _GlossMapScale.
            mat.SetFloat("_GlossMapScale", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f); // 0 = metallic map alpha
        }


        public override void ApplyConstants(Material mat, float metallic, float smoothness)
        {
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Glossiness", smoothness);
        }
    }

    /// <summary>
    /// Universal Render Pipeline/Lit. Keywords are set by hand: URP/Lit's
    /// keyword set for this subset is small and stable, and it avoids an
    /// assembly reference to URP's editor code.
    /// </summary>
    internal sealed class UrpLitTarget : LitTarget
    {
        public static readonly UrpLitTarget Instance = new UrpLitTarget();

        public override string ShaderName => "Universal Render Pipeline/Lit";
        public override string DisplayName => "URP/Lit";
        public override string PackedSuffix => "MetallicSmoothness";

        public override Color32 Pack(byte metallic, byte smoothness)
            => new Color32(metallic, 0, 0, smoothness);

        public override void ApplyBaseColor(Material mat, Texture tex, Color color)
        {
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTexture("_MainTex", tex); // legacy alias URP keeps in sync
            }
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
        }

        public override void ApplyNormal(Material mat, Texture tex)
        {
            mat.SetTexture("_BumpMap", tex);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }

        public override void ApplyPacked(Material mat, Texture2D packed)
        {
            mat.SetTexture("_MetallicGlossMap", packed);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            // With a map, URP ignores _Metallic and uses _Smoothness as a
            // multiplier on the map's alpha.
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f); // 0 = metallic map alpha
        }


        public override void ApplyConstants(Material mat, float metallic, float smoothness)
        {
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
        }
    }

    /// <summary>
    /// HDRP/Lit. Keywords and passes are rebuilt by HDRP's own
    /// HDShaderUtils.ResetMaterialKeywords when HDRP is installed.
    ///
    /// VARCO3D_HDRP is defined by the asmdef's versionDefines only when the
    /// HDRP package is present, so this block compiles only in HDRP projects.
    /// </summary>
    internal sealed class HdrpLitTarget : LitTarget
    {
        public static readonly HdrpLitTarget Instance = new HdrpLitTarget();

        public override string ShaderName => "HDRP/Lit";
        public override string DisplayName => "HDRP/Lit";
        public override string PackedSuffix => "MaskMap";

        // G = ambient occlusion and B = detail mask must be white: occlusion is
        // dropped by design, and AO = 0 would remove all indirect lighting.
        public override Color32 Pack(byte metallic, byte smoothness) => new Color32(metallic, 255, 255, smoothness);

        public override void ApplyBaseColor(Material mat, Texture tex, Color color)
        {
            if (tex != null)
            {
                mat.SetTexture("_BaseColorMap", tex);
                mat.SetTexture("_MainTex", tex); // hidden legacy alias
            }
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
        }

        public override void ApplyNormal(Material mat, Texture tex)
        {
            mat.SetTexture("_NormalMap", tex);
            mat.SetFloat("_NormalScale", 1f);
            mat.SetFloat("_NormalMapSpace", 0f); // tangent space
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        }

        public override void ApplyPacked(Material mat, Texture2D packed)
        {
            mat.SetTexture("_MaskMap", packed);
            mat.EnableKeyword("_MASKMAP");
            // With a mask map HDRP remaps each channel into [min, max] and
            // ignores _Metallic / _Smoothness; keep the full range.
            mat.SetFloat("_MetallicRemapMin", 0f);
            mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f);
            mat.SetFloat("_SmoothnessRemapMax", 1f);
            mat.SetFloat("_AORemapMin", 0f);
            mat.SetFloat("_AORemapMax", 1f);
        }

        public override void ApplyConstants(Material mat, float metallic, float smoothness)
        {
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
        }

        public override void Finish(Material mat)
        {
#if VARCO3D_HDRP
            UnityEditor.Rendering.HighDefinition.HDShaderUtils.ResetMaterialKeywords(mat);
#endif
        }
    }
}
