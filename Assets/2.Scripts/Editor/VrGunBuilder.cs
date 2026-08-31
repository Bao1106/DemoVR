using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// One-click conversion of the Low Poly Shooter Pack (Built-in RP, FPS) into
/// URP + VR-ready grabbable weapon prefabs.
///
/// Run the two menu items in order. Both are destructive-ish, so commit first.
/// </summary>
static class VrGunBuilder
{
    const string PackRoot = "Assets/4.ThirdParties/Infima Games/Low Poly Shooter Pack - Free Sample";
    const string OutFolder = "Assets/1.Assets/Prefabs";

    static readonly (string source, string output)[] Weapons =
    {
        (PackRoot + "/Prefabs/Weapons/P_LPSP_WEP_AR_01.prefab",      OutFolder + "/P_VRGun_AR.prefab"),
        (PackRoot + "/Prefabs/Weapons/P_LPSP_WEP_Handgun_03.prefab", OutFolder + "/P_VRGun_Handgun.prefab"),
    };

    // ------------------------------------------------------------------ 1. MATERIALS

    [MenuItem("Tools/DemoVR/1 - Convert LPSP materials to URP", priority = 1)]
    static void ConvertMaterialsToUrp()
    {
        if (!AssetDatabase.IsValidFolder(PackRoot))
        {
            Debug.LogError($"[VrGunBuilder] Pack not found at:\n{PackRoot}");
            return;
        }

        Object[] materials = AssetDatabase.FindAssets("t:Material", new[] { PackRoot })
            .Select(guid => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(mat => mat != null)
            .Cast<Object>()
            .ToArray();

        if (materials.Length == 0)
        {
            Debug.LogWarning("[VrGunBuilder] No materials found in the pack.");
            return;
        }

        // Reuse Unity's own upgrader instead of swapping shader GUIDs by hand: it also
        // remaps properties (_Color -> _BaseColor, _MainTex -> _BaseMap, metallic/specular
        // workflow, keywords). A raw shader swap keeps the material but loses all of that.
        Object[] previousSelection = Selection.objects;
        Selection.objects = materials;

        bool ran = EditorApplication.ExecuteMenuItem(
            "Edit/Rendering/Materials/Convert Selected Built-in Materials to URP");

        Selection.objects = previousSelection;

        if (!ran)
        {
            Debug.LogError("[VrGunBuilder] URP converter menu item not found. " +
                           "Convert manually: Window > Rendering > Render Pipeline Converter.");
            return;
        }

        Debug.Log($"[VrGunBuilder] Sent {materials.Length} materials through the URP upgrader. " +
                  "Eyeball the ones in Art/Materials/Effects - particle blend modes sometimes need a nudge.");
    }

    // ------------------------------------------------------------------ 2. PREFABS

    [MenuItem("Tools/DemoVR/2 - Build VR gun prefabs", priority = 2)]
    static void BuildVrGuns()
    {
        EnsureFolder(OutFolder);

        foreach ((string source, string output) in Weapons)
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (sourcePrefab == null)
            {
                Debug.LogWarning($"[VrGunBuilder] Source prefab missing, skipped:\n{source}");
                continue;
            }

            Build(sourcePrefab, output);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    static void Build(GameObject sourcePrefab, string outputPath)
    {
        GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);

        // Unpack completely: the weapon has nested attachment prefabs we need to edit.
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // A prefab root belongs at the origin, and it makes the collider maths below exact.
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.name = Path.GetFileNameWithoutExtension(outputPath);

        Harvest(root, out WeaponData data);
        StripInfimaScripts(root);

        Transform gripSocket = FindDeep(root.transform, "SOCKET_Grip");
        Transform muzzle = BuildMuzzlePoint(root, data.MuzzleSocket, gripSocket);
        Transform attach = BuildAttachPoint(root, gripSocket);

        SetupPhysics(root, out BoxCollider box);
        if (gripSocket == null) attach.localPosition = box.center;

        SetupAudio(root);
        SetupGrab(root, attach);
        SetupGun(root, muzzle, data);

        PrefabUtility.SaveAsPrefabAsset(root, outputPath);
        Object.DestroyImmediate(root);

        Debug.Log($"[VrGunBuilder] Built {outputPath}", AssetDatabase.LoadAssetAtPath<GameObject>(outputPath));
    }

    // ------------------------------------------------------------------ HARVEST

    struct WeaponData
    {
        public Transform MuzzleSocket;
        public Transform EjectionSocket;
        public GameObject CasingPrefab;
        public GameObject FlashParticlesPrefab;
        public GameObject FlashLightPrefab;
        public AudioClip FireClip;
        public Vector3 FlashLightOffset;
        public int FlashParticleCount;
        public float FlashLightDuration;
        public int RoundsPerMinute;
        public int HitMask;
        public float MaxDistance;
        public bool Automatic;
    }

    /// Read everything worth keeping out of the pack's own components BEFORE deleting them.
    /// Done through SerializedObject rather than typed references so this tool still compiles
    /// after you delete the pack.
    static void Harvest(GameObject root, out WeaponData data)
    {
        data = new WeaponData
        {
            FlashParticleCount = 5,
            FlashLightDuration = 0.03f,
            RoundsPerMinute = 600,
            HitMask = ~0,
            MaxDistance = 60f,
        };

        foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null || !IsInfima(behaviour)) continue;

            var serialized = new SerializedObject(behaviour);

            switch (behaviour.GetType().Name)
            {
                case "Weapon":
                    data.EjectionSocket = Ref<Transform>(serialized, "socketEjection") ?? data.EjectionSocket;
                    data.CasingPrefab = Ref<GameObject>(serialized, "prefabCasing") ?? data.CasingPrefab;
                    data.RoundsPerMinute = Int(serialized, "roundsPerMinutes", data.RoundsPerMinute);
                    data.HitMask = Int(serialized, "mask", data.HitMask);
                    data.MaxDistance = Float(serialized, "maximumDistance", data.MaxDistance);
                    data.Automatic = Bool(serialized, "automatic", data.Automatic);
                    break;

                case "Muzzle":
                    data.MuzzleSocket = Ref<Transform>(serialized, "socket") ?? data.MuzzleSocket;
                    data.FireClip = Ref<AudioClip>(serialized, "audioClipFire") ?? data.FireClip;
                    data.FlashParticlesPrefab = Ref<GameObject>(serialized, "prefabFlashParticles") ?? data.FlashParticlesPrefab;
                    data.FlashLightPrefab = Ref<GameObject>(serialized, "prefabFlashLight") ?? data.FlashLightPrefab;
                    data.FlashParticleCount = Int(serialized, "flashParticlesCount", data.FlashParticleCount);
                    data.FlashLightDuration = Float(serialized, "flashLightDuration", data.FlashLightDuration);
                    data.FlashLightOffset = Vector3Value(serialized, "flashLightOffset", data.FlashLightOffset);
                    break;
            }
        }

        // The pack fires 500 m down the player's camera; that number is meaningless in VR.
        data.MaxDistance = Mathf.Min(data.MaxDistance, 60f);

        if (data.MuzzleSocket == null)
            data.MuzzleSocket = FindDeep(root.transform, "SOCKET_Muzzle");
        if (data.EjectionSocket == null)
            data.EjectionSocket = FindDeep(root.transform, "SOCKET_Eject");
    }

    static void StripInfimaScripts(GameObject root)
    {
        int removed = 0;

        foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true).ToArray())
        {
            if (behaviour == null || !IsInfima(behaviour)) continue;
            Object.DestroyImmediate(behaviour);
            removed++;
        }

        // Missing scripts (e.g. leftovers from packages you don't have) would follow the
        // prefab around forever. Drop them here.
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);

        Debug.Log($"[VrGunBuilder] {root.name}: removed {removed} InfimaGames components.");
    }

    static bool IsInfima(MonoBehaviour behaviour)
    {
        string ns = behaviour.GetType().Namespace;
        return ns != null && ns.StartsWith("InfimaGames");
    }

    // ------------------------------------------------------------------ SETUP

    /// The barrel axis cannot be read off the FBX bones - the pack never used it, it fired
    /// along the player's camera. Grip -> muzzle IS the barrel line on any gun, so derive it.
    static Transform BuildMuzzlePoint(GameObject root, Transform muzzleSocket, Transform gripSocket)
    {
        var muzzle = new GameObject("MuzzlePoint").transform;
        muzzle.SetParent(root.transform, false);

        if (muzzleSocket == null)
        {
            muzzle.localPosition = Vector3.forward * 0.3f;
            Debug.LogWarning($"[VrGunBuilder] {root.name}: no SOCKET_Muzzle found, MuzzlePoint is a guess.");
            return muzzle;
        }

        Vector3 barrel = gripSocket != null
            ? muzzleSocket.position - gripSocket.position
            : muzzleSocket.position - root.transform.position;

        muzzle.position = muzzleSocket.position;
        muzzle.rotation = barrel.sqrMagnitude > 1e-8f
            ? Quaternion.LookRotation(barrel.normalized, root.transform.up)
            : root.transform.rotation;

        return muzzle;
    }

    static Transform BuildAttachPoint(GameObject root, Transform gripSocket)
    {
        var attach = new GameObject("AttachPoint").transform;
        attach.SetParent(root.transform, false);

        if (gripSocket != null) attach.position = gripSocket.position;

        // Rotation stays aligned with the gun root: the hand pose that actually feels right
        // can only be found by holding it in the headset. Tweak this transform there.
        return attach;
    }

    static void SetupPhysics(GameObject root, out BoxCollider box)
    {
        Rigidbody body = root.GetComponent<Rigidbody>();
        if (body == null) body = root.AddComponent<Rigidbody>();
        body.mass = 2.5f;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        box = root.GetComponent<BoxCollider>();
        if (box == null) box = root.AddComponent<BoxCollider>();

        // Mesh renderers only: particle renderers would blow the bounds wide open.
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true)
            .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer)
            .ToArray();

        if (renderers.Length == 0) return;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

        Vector3 scale = root.transform.lossyScale;
        box.center = root.transform.InverseTransformPoint(bounds.center);
        box.size = new Vector3(
            bounds.size.x / Mathf.Max(1e-4f, Mathf.Abs(scale.x)),
            bounds.size.y / Mathf.Max(1e-4f, Mathf.Abs(scale.y)),
            bounds.size.z / Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
    }

    static void SetupAudio(GameObject root)
    {
        AudioSource source = root.GetComponent<AudioSource>();
        if (source == null) source = root.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;      // fully 3D - a flat gunshot breaks presence instantly
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.maxDistance = 30f;
    }

    static void SetupGrab(GameObject root, Transform attach)
    {
        XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>();
        if (grab == null) grab = root.AddComponent<XRGrabInteractable>();

        // Instantaneous: a gun should feel welded to the hand, not lag behind it.
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.attachTransform = attach;
        grab.useDynamicAttach = false;
        grab.throwOnDetach = true;
        grab.retainTransformParent = true;
    }

    static void SetupGun(GameObject root, Transform muzzle, WeaponData data)
    {
        VRGun gun = root.GetComponent<VRGun>();
        if (gun == null) gun = root.AddComponent<VRGun>();

        var serialized = new SerializedObject(gun);
        SetRef(serialized, "muzzle", muzzle);
        SetRef(serialized, "animator", root.GetComponentInChildren<Animator>(true));
        SetRef(serialized, "flashParticlesPrefab", data.FlashParticlesPrefab);
        SetRef(serialized, "flashLightPrefab", data.FlashLightPrefab);
        SetRef(serialized, "fireClip", data.FireClip);
        SetRef(serialized, "ejectionSocket", data.EjectionSocket);
        SetRef(serialized, "casingPrefab", data.CasingPrefab);
        SetRef(serialized, "impactPrefab",
            AssetDatabase.LoadAssetAtPath<GameObject>(PackRoot + "/Prefabs/Effects/Impacts/P_IMP_Concrete.prefab"));

        SetInt(serialized, "flashParticleCount", data.FlashParticleCount);
        SetInt(serialized, "roundsPerMinute", data.RoundsPerMinute);
        SetInt(serialized, "hitMask", data.HitMask);
        SetFloat(serialized, "flashLightDuration", data.FlashLightDuration);
        SetFloat(serialized, "maxDistance", data.MaxDistance);
        SetVector3(serialized, "flashLightOffset", data.FlashLightOffset);
        SetBool(serialized, "automatic", data.Automatic);

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ HELPERS

    static T Ref<T>(SerializedObject so, string path) where T : Object
        => so.FindProperty(path)?.objectReferenceValue as T;

    static int Int(SerializedObject so, string path, int fallback)
        => so.FindProperty(path)?.intValue ?? fallback;

    static float Float(SerializedObject so, string path, float fallback)
        => so.FindProperty(path)?.floatValue ?? fallback;

    static bool Bool(SerializedObject so, string path, bool fallback)
        => so.FindProperty(path)?.boolValue ?? fallback;

    static Vector3 Vector3Value(SerializedObject so, string path, Vector3 fallback)
        => so.FindProperty(path)?.vector3Value ?? fallback;

    static void SetRef(SerializedObject so, string path, Object value)
    {
        SerializedProperty property = so.FindProperty(path);
        if (property != null) property.objectReferenceValue = value;
    }

    static void SetInt(SerializedObject so, string path, int value)
    {
        SerializedProperty property = so.FindProperty(path);
        if (property != null) property.intValue = value;
    }

    static void SetFloat(SerializedObject so, string path, float value)
    {
        SerializedProperty property = so.FindProperty(path);
        if (property != null) property.floatValue = value;
    }

    static void SetBool(SerializedObject so, string path, bool value)
    {
        SerializedProperty property = so.FindProperty(path);
        if (property != null) property.boolValue = value;
    }

    static void SetVector3(SerializedObject so, string path, Vector3 value)
    {
        SerializedProperty property = so.FindProperty(path);
        if (property != null) property.vector3Value = value;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;

        string[] parts = folder.Split('/');
        string path = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = path + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(path, parts[i]);
            path = next;
        }
    }
}
