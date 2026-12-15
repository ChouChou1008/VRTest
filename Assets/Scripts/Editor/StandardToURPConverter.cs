using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Built-in "Standard" 셰이더를 쓰는 머티리얼(URP에서 분홍색으로 깨짐)을
/// "Universal Render Pipeline/Lit"으로 변환하고 텍스처/색/금속성/투명도/발광 값을 옮긴다.
/// </summary>
public static class StandardToURPConverter
{
    const string LitShaderName = "Universal Render Pipeline/Lit";

    [MenuItem("Tools/Fix Materials/Convert Standard → URP Lit (전체 프로젝트)")]
    public static void ConvertAll()
    {
        Shader lit = Shader.Find(LitShaderName);
        if (lit == null)
        {
            Debug.LogError($"[StandardToURP] '{LitShaderName}' 셰이더를 찾을 수 없습니다.");
            return;
        }

        var converted = new List<string>();
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                EditorUtility.DisplayProgressBar("Standard → URP Lit", path, (float)i / guids.Length);

                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                string sn = mat.shader.name;
                if (sn != "Standard" && sn != "Standard (Specular setup)") continue;

                Convert(mat, lit);
                EditorUtility.SetDirty(mat);
                converted.Add(path);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[StandardToURP] {converted.Count}개 머티리얼 변환 완료\n" + string.Join("\n", converted));
    }

    static void Convert(Material mat, Shader lit)
    {
        // 변환 전 값 읽기
        Texture mainTex   = GetTex(mat, "_MainTex");
        Vector2 scale     = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
        Vector2 offset    = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
        Color   color     = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
        Texture bump      = GetTex(mat, "_BumpMap");
        float   bumpScale = GetFloat(mat, "_BumpScale", 1f);
        Texture metalTex  = GetTex(mat, "_MetallicGlossMap");
        float   metallic  = GetFloat(mat, "_Metallic", 0f);
        float   gloss     = GetFloat(mat, "_Glossiness", 0.5f);
        float   glossScl  = GetFloat(mat, "_GlossMapScale", 1f);
        float   smoothCh  = GetFloat(mat, "_SmoothnessTextureChannel", 0f);
        Texture occl      = GetTex(mat, "_OcclusionMap");
        float   occlStr   = GetFloat(mat, "_OcclusionStrength", 1f);
        Texture emisTex   = GetTex(mat, "_EmissionMap");
        Color   emisCol   = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
        bool    emission  = mat.IsKeywordEnabled("_EMISSION");
        float   mode      = GetFloat(mat, "_Mode", 0f); // 0 Opaque, 1 Cutout, 2 Fade, 3 Transparent
        float   cutoff    = GetFloat(mat, "_Cutoff", 0.5f);
        bool    specHL    = GetFloat(mat, "_SpecularHighlights", 1f) > 0.5f;
        bool    envRefl   = GetFloat(mat, "_GlossyReflections", 1f) > 0.5f;

        mat.shader = lit;
        mat.shaderKeywords = new string[0];

        // 기본 값
        mat.SetTexture("_BaseMap", mainTex);
        mat.SetTextureScale("_BaseMap", scale);
        mat.SetTextureOffset("_BaseMap", offset);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_WorkflowMode", 1f); // Metallic
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", metalTex != null ? glossScl : gloss);
        mat.SetFloat("_SmoothnessTextureChannel", smoothCh);
        mat.SetFloat("_SpecularHighlights", specHL ? 1f : 0f);
        mat.SetFloat("_EnvironmentReflections", envRefl ? 1f : 0f);
        if (!specHL) mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        if (!envRefl) mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

        if (metalTex != null)
        {
            mat.SetTexture("_MetallicGlossMap", metalTex);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        if (smoothCh > 0.5f) mat.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");

        if (bump != null)
        {
            mat.SetTexture("_BumpMap", bump);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (occl != null)
        {
            mat.SetTexture("_OcclusionMap", occl);
            mat.SetFloat("_OcclusionStrength", occlStr);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        // 발광
        if (emission)
        {
            mat.SetTexture("_EmissionMap", emisTex);
            mat.SetColor("_EmissionColor", emisCol);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }

        // 서피스 타입
        mat.SetFloat("_Cull", (float)CullMode.Back);
        mat.SetFloat("_AlphaClip", mode == 1f ? 1f : 0f);
        mat.SetFloat("_Cutoff", cutoff);
        if (mode >= 2f)
        {
            bool premultiply = mode == 3f; // Standard "Transparent" == Premultiply
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", premultiply ? 1f : 0f);
            mat.SetFloat("_SrcBlend", premultiply ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (premultiply) mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetShaderPassEnabled("DepthOnly", true);
            mat.SetShaderPassEnabled("ShadowCaster", true);
            if (mode == 1f)
            {
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = -1; // 셰이더 기본값
            }
        }
    }

    static Texture GetTex(Material m, string p) => m.HasProperty(p) ? m.GetTexture(p) : null;
    static float GetFloat(Material m, string p, float d) => m.HasProperty(p) ? m.GetFloat(p) : d;
}
