using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Turns the pack's casing and impact prefabs into poolable ones: strips
/// CasingScript / ImpactScript (both call Destroy, and CasingScript launches in Awake),
/// and moves their tuned values onto PooledEffect.
///
/// Reads the old scripts through SerializedObject so this file never has to compile
/// against the pack.
/// </summary>
static class PooledEffectBuilder
{
    const string Pack = "Assets/4.ThirdParties/Infima Games/Low Poly Shooter Pack - Free Sample/Prefabs";
    const string Out = "Assets/1.Assets/Prefabs";

    [MenuItem("Tools/DemoVR/5 - Build pooled effect prefabs", priority = 5)]
    static void Build()
    {
        GameObject casing = Convert($"{Pack}/Casings/P_LPSP_Casing_Big.prefab", $"{Out}/P_Casing.prefab", isCasing: true);
        GameObject impact = Convert($"{Pack}/Effects/Impacts/P_IMP_Concrete.prefab", $"{Out}/P_Impact.prefab", isCasing: false);

        int rewired = 0;
        foreach (string gunPath in new[] { $"{Out}/P_VRGun_AR.prefab", $"{Out}/P_VRGun_Handgun.prefab" })
        {
            var gun = AssetDatabase.LoadAssetAtPath<GameObject>(gunPath);
            if (gun == null) continue;
            var vrGun = gun.GetComponent<VRGun>();
            if (vrGun == null) continue;

            var so = new SerializedObject(vrGun);
            if (casing != null) so.FindProperty("casingPrefab").objectReferenceValue = casing;
            if (impact != null) so.FindProperty("impactPrefab").objectReferenceValue = impact;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(gun);
            rewired++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[PooledEffectBuilder] casing={(casing == null ? "FAILED" : casing.name)} " +
                  $"impact={(impact == null ? "FAILED" : impact.name)} | rewired {rewired} gun prefab(s).");
    }

    static GameObject Convert(string sourcePath, string outPath, bool isCasing)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
        if (source == null) { Debug.LogError($"[PooledEffectBuilder] not found:\n{sourcePath}"); return null; }

        var root = (GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Harvest the old script before deleting it.
        var old = FindPackScript(root, isCasing ? "CasingScript" : "ImpactScript");
        float lifetime = isCasing ? 1f : 4f;
        Vector2 fx = Vector2.zero, fy = Vector2.zero, fz = Vector2.zero;
        float torque = 0f;
        AudioSource src = null;
        var clips = new List<AudioClip>();

        if (old != null)
        {
            var so = new SerializedObject(old);
            if (isCasing)
            {
                fx = new Vector2(F(so, "minimumXForce"), F(so, "maximumXForce"));
                fy = new Vector2(F(so, "minimumYForce"), F(so, "maximumYForce"));
                fz = new Vector2(F(so, "minimumZForce"), F(so, "maximumZForce"));
                torque = F(so, "maximumRotation");
                lifetime = F(so, "despawnTime");
                src = so.FindProperty("audioSource")?.objectReferenceValue as AudioSource;
                Collect(so, "casingSounds", clips);
            }
            else
            {
                // The pack keeps impacts for 10 s. At 600 rpm that is a hundred live
                // objects with an AudioSource and three particle systems each; 4 s still
                // reads as a bullet hole and caps the pool at a sane size.
                src = so.FindProperty("audioSource")?.objectReferenceValue as AudioSource;
                Collect(so, "impactSounds", clips);
            }
            Object.DestroyImmediate(old, true);
        }

        if (src == null) src = root.GetComponentInChildren<AudioSource>(true);

        var fxComp = root.AddComponent<PooledEffect>();
        var fso = new SerializedObject(fxComp);
        fso.FindProperty("lifetime").floatValue = lifetime;
        fso.FindProperty("forceX").vector2Value = fx;
        fso.FindProperty("forceY").vector2Value = fy;
        fso.FindProperty("forceZ").vector2Value = fz;
        fso.FindProperty("maxTorque").floatValue = torque;
        fso.FindProperty("audioSource").objectReferenceValue = src;
        fso.FindProperty("soundDelay").vector2Value = isCasing ? new Vector2(0.25f, 0.85f) : Vector2.zero;

        var arr = fso.FindProperty("clips");
        arr.arraySize = clips.Count;
        for (int i = 0; i < clips.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        fso.ApplyModifiedPropertiesWithoutUndo();

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, outPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    static Component FindPackScript(GameObject root, string typeName)
    {
        foreach (var c in root.GetComponentsInChildren<Component>(true))
            if (c != null && c.GetType().Name == typeName) return c;
        return null;
    }

    static float F(SerializedObject so, string name)
    {
        var p = so.FindProperty(name);
        return p == null ? 0f : p.floatValue;
    }

    static void Collect(SerializedObject so, string name, List<AudioClip> into)
    {
        var p = so.FindProperty(name);
        if (p == null || !p.isArray) return;
        for (int i = 0; i < p.arraySize; i++)
            if (p.GetArrayElementAtIndex(i).objectReferenceValue is AudioClip c) into.Add(c);
    }
}
