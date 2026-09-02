using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Converts the pack's "Legacy Shaders/Particles/*" materials to URP.
///
/// Why this has to exist: Unity's own converter
/// (Edit > Rendering > Materials > Convert Selected Built-in Materials to URP)
/// skips them without a warning. URP 14.0.11 registers particle upgraders by exact
/// shader name in UniversalRenderPipelineMaterialUpgrader.cs:201-203 -
///     "Particles/Standard Surface", "Particles/Standard Unlit",
///     "Particles/VertexLit Blended", "Mobile/Particles/VertexLit Blended"
/// The pack's materials report "Legacy Shaders/Particles/Additive" and
/// "Legacy Shaders/Particles/VertexLit Blended". String compare fails, nothing runs,
/// nothing is logged - which is why they look fine in the editor and still cost you
/// an SRP Batcher break on device.
///
/// Idempotent: materials already on a URP shader are left alone.
/// </summary>
static class EffectMaterialUpgrader
{
    const string EffectsFolder =
        "Assets/4.ThirdParties/Infima Games/Low Poly Shooter Pack - Free Sample/Art/Materials/Effects";

    /// Unlit, not Lit. These are 0.1-0.4s transparent quads with heavy overdraw;
    /// per-pixel lighting on them is the single most expensive thing you can do to a
    /// mobile tile renderer, and nobody can tell at 600 rounds per minute.
    const string TargetShader = "Universal Render Pipeline/Particles/Unlit";

    /// The legacy particle shaders end their combiner with "texture * primary DOUBLE" -
    /// a 2x gain baked into fixed-function. URP/Particles/Unlit has no such factor, so
    /// without this every converted effect comes out half as bright.
    /// This is the knob to turn if the muzzle flash looks off. It is art, not maths.
    const float LegacyTintGain = 2f;

    [MenuItem("Tools/DemoVR/4 - Fix legacy particle materials (URP)", priority = 4)]
    static void Convert()
    {
        Shader urp = Shader.Find(TargetShader);
        if (urp == null)
        {
            Debug.LogError($"[EffectMaterialUpgrader] Shader not found: {TargetShader}");
            return;
        }

        var converted = new List<string>();
        var skipped = new List<string>();

        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { EffectsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null)
                continue;

            string from = mat.shader.name;
            string name = Path.GetFileNameWithoutExtension(path);

            if (!from.StartsWith("Legacy Shaders/Particles/") && !from.StartsWith("Mobile/Particles/"))
            {
                skipped.Add($"{name,-20} already on {from}");
                continue;
            }

            // Read before the swap. Once the shader changes, _MainTex and _TintColor
            // are no longer properties of the material and GetTexture/GetColor return null.
            Texture main = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            Color tint = mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor") : Color.white;
            Vector2 scale = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
            Vector2 offset = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
            bool additive = from.Contains("Additive");

            mat.shader = urp;

            if (main != null)
            {
                mat.SetTexture("_BaseMap", main);
                mat.SetTextureScale("_BaseMap", scale);
                mat.SetTextureOffset("_BaseMap", offset);
            }
            else
            {
                // Not a conversion failure: the free sample ships materials pointing at
                // textures that only exist in the paid pack, so the reference is already dead.
                Debug.LogWarning($"[EffectMaterialUpgrader] {name}: no _MainTex to carry over, _BaseMap left empty.", mat);
            }

            mat.SetColor("_BaseColor", new Color(
                tint.r * LegacyTintGain,
                tint.g * LegacyTintGain,
                tint.b * LegacyTintGain,
                Mathf.Clamp01(tint.a * LegacyTintGain)));

            mat.SetFloat("_Surface", 1f);                   // SurfaceType.Transparent
            mat.SetFloat("_Blend", additive ? 2f : 0f);     // BaseShaderGUI.BlendMode: Alpha=0, Additive=2

            // Let URP derive the eight downstream values (keywords, _SrcBlend/_DstBlend,
            // _ZWrite, render queue, RenderType tag) from _Surface/_Blend rather than
            // setting them by hand and getting one of them subtly wrong.
            BaseShaderGUI.SetupMaterialBlendMode(mat);

            EditorUtility.SetDirty(mat);
            converted.Add($"{name,-20} {from}  ->  {(additive ? "Additive" : "Alpha")}");
        }

        AssetDatabase.SaveAssets();

        Debug.Log($"[EffectMaterialUpgrader] Converted {converted.Count} material(s) to {TargetShader}:\n" +
                  string.Join("\n", converted) +
                  (skipped.Count > 0 ? $"\n\nLeft alone ({skipped.Count}):\n" + string.Join("\n", skipped) : ""));
    }
}
