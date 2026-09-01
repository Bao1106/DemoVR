using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Builds the shooting range out of the Low Poly Shooter Pack's grid modules.
/// Idempotent: run it again and it rebuilds from scratch, so tweak the constants
/// below and re-run instead of dragging things around by hand.
///
/// The player stands at the world origin looking down +Z.
/// </summary>
static class RangeBuilder
{
    const string DemoPrefabs = "Assets/4.ThirdParties/Infima Games/Low Poly Shooter Pack - Free Sample/Prefabs/Demo";
    const string RootName = "Range";

    // Room footprint in metres. Deep enough that the farthest target (6 m out at 40 deg)
    // still sits well inside the far wall.
    const float MinX = -5f, MaxX = 5f;
    const float MinZ = -3f, MaxZ = 9f;

    // The player is kept behind the firing line - both realistic for a range and
    // it stops them teleporting into a target that is about to pop up.
    const float FiringLineZ = 1.5f;
    const float WallInset = 1f;

    const float MinWallHeight = 3f;

    /// Spawn points as (angle from forward, distance, height).
    /// Brief: 5-6 points, 3-6 m away, 1.0-1.8 m high. Mixed on purpose so the player
    /// has to swing left/right and change how high they hold the gun.
    static readonly (float angle, float distance, float height)[] Spawns =
    {
        (-38f, 3.2f, 1.15f),
        (-20f, 4.6f, 1.70f),
        ( -6f, 5.8f, 1.35f),
        (  9f, 3.6f, 1.00f),
        ( 24f, 5.0f, 1.55f),
        ( 40f, 6.0f, 1.25f),
    };

    [MenuItem("Tools/DemoVR/3 - Build shooting range", priority = 3)]
    static void Build()
    {
        GameObject floorPrefab = Load("P_Grid_Floor");
        GameObject wallPrefab = Load("P_Grid_Wall");
        if (floorPrefab == null || wallPrefab == null) return;

        // Rebuild from scratch every time - no half-updated leftovers.
        GameObject existing = GameObject.Find(RootName);
        if (existing != null) Object.DestroyImmediate(existing);

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Shooting Range");

        Bounds floorBounds = Measure(floorPrefab);
        Bounds wallBounds = Measure(wallPrefab);

        int floorCount = BuildFloor(floorPrefab, floorBounds, Child(root, "Floor"));
        int wallCount = BuildWalls(wallPrefab, wallBounds, Child(root, "Walls"));
        BuildTeleportSurface(Child(root, "TeleportSurface"));
        BuildSpawnPoints(Child(root, "SpawnPoints"));
        SetupLight();

        MarkStatic(root.transform.Find("Floor").gameObject);
        MarkStatic(root.transform.Find("Walls").gameObject);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = root;

        Debug.Log($"[RangeBuilder] Range built: {floorCount} floor tiles, {wallCount} wall segments, " +
                  $"{Spawns.Length} spawn points. Floor and walls are marked Static.\n" +
                  "Next: delete the placeholder 'Ground' and 'Cube' from the scene (the new floor has its " +
                  "own Teleportation Area), then drag the SpawnPoints into TargetSpawner.", root);
    }

    // ------------------------------------------------------------------ PIECES

    static int BuildFloor(GameObject prefab, Bounds bounds, Transform parent)
    {
        float tileX = bounds.size.x, tileZ = bounds.size.z;
        int nx = Mathf.CeilToInt((MaxX - MinX) / tileX);
        int nz = Mathf.CeilToInt((MaxZ - MinZ) / tileZ);

        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < nz; j++)
            {
                // Top face of the floor sits exactly on y = 0.
                var center = new Vector3(
                    MinX + tileX * (i + 0.5f),
                    -bounds.size.y * 0.5f,
                    MinZ + tileZ * (j + 0.5f));

                Place(prefab, center, Quaternion.identity, bounds, parent, $"Floor_{i}_{j}");
            }
        }

        return nx * nz;
    }

    static int BuildWalls(GameObject prefab, Bounds bounds, Transform parent)
    {
        // Work out which way the wall faces from its own bounds rather than assuming.
        bool thinInZ = bounds.size.z <= bounds.size.x;
        Quaternion alongX = thinInZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
        Quaternion alongZ = thinInZ ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;

        float segment = Mathf.Max(bounds.size.x, bounds.size.z);
        float thickness = Mathf.Min(bounds.size.x, bounds.size.z);
        float height = bounds.size.y;
        int rows = Mathf.Max(1, Mathf.CeilToInt(MinWallHeight / height));

        int count = 0;
        int alongXCount = Mathf.CeilToInt((MaxX - MinX) / segment);
        int alongZCount = Mathf.CeilToInt((MaxZ - MinZ) / segment);

        for (int row = 0; row < rows; row++)
        {
            float y = height * (row + 0.5f);

            for (int i = 0; i < alongXCount; i++)
            {
                float x = MinX + segment * (i + 0.5f);
                Place(prefab, new Vector3(x, y, MinZ - thickness * 0.5f), alongX, bounds, parent, $"Wall_S_{row}_{i}");
                Place(prefab, new Vector3(x, y, MaxZ + thickness * 0.5f), alongX, bounds, parent, $"Wall_N_{row}_{i}");
                count += 2;
            }

            for (int j = 0; j < alongZCount; j++)
            {
                float z = MinZ + segment * (j + 0.5f);
                Place(prefab, new Vector3(MinX - thickness * 0.5f, y, z), alongZ, bounds, parent, $"Wall_W_{row}_{j}");
                Place(prefab, new Vector3(MaxX + thickness * 0.5f, y, z), alongZ, bounds, parent, $"Wall_E_{row}_{j}");
                count += 2;
            }
        }

        return count;
    }

    /// One flat collider instead of a Teleportation Area per floor tile: one interactable
    /// for the Interaction Manager to process instead of a dozen.
    static void BuildTeleportSurface(Transform surface)
    {
        float sizeX = (MaxX - MinX) - WallInset * 2f;
        float minZ = MinZ + WallInset;
        float sizeZ = FiringLineZ - minZ;

        BoxCollider box = surface.gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3((MinX + MaxX) * 0.5f, -0.01f, minZ + sizeZ * 0.5f);
        box.size = new Vector3(sizeX, 0.02f, sizeZ);

        // Teleport layer only. Left on Default, the plain Ray Interactor also matches this
        // interactable, so pressing grip while the ray touches the floor teleports
        // instead of grabbing. The Teleport Interactor is the only one on layer 31.
        var area = surface.gameObject.AddComponent<TeleportationArea>();
        area.interactionLayers = InteractionLayerMask.GetMask("Teleport");
    }

    static void BuildSpawnPoints(Transform parent)
    {
        Texture2D icon = EditorGUIUtility.IconContent("sv_label_6").image as Texture2D;

        for (int i = 0; i < Spawns.Length; i++)
        {
            (float angle, float distance, float height) = Spawns[i];
            float rad = angle * Mathf.Deg2Rad;

            var point = new GameObject($"SpawnPoint_{i + 1}");
            point.transform.SetParent(parent, false);
            point.transform.position = new Vector3(
                Mathf.Sin(rad) * distance,
                height,
                Mathf.Cos(rad) * distance);

            // Targets face the shooter, not down the range.
            Vector3 toPlayer = new Vector3(-point.transform.position.x, 0f, -point.transform.position.z);
            point.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);

            // Empty GameObjects are invisible in the Scene view - give them a label icon.
            if (icon != null) EditorGUIUtility.SetIconForObject(point, icon);
        }
    }

    /// Reuse the Directional Light already in the scene instead of adding a second one:
    /// every extra realtime light is another pass, and on Quest that is expensive.
    static void SetupLight()
    {
        Light sun = Object.FindObjectsOfType<Light>(true).FirstOrDefault(l => l.type == LightType.Directional);

        if (sun == null)
        {
            var go = new GameObject("Directional Light");
            Undo.RegisterCreatedObjectUndo(go, "Build Shooting Range");
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
        }

        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        sun.intensity = 1.1f;
        sun.color = new Color(1f, 0.97f, 0.91f);
        sun.shadows = LightShadows.Hard;   // soft shadows are off in the URP asset anyway
    }

    // ------------------------------------------------------------------ HELPERS

    static GameObject Load(string name)
    {
        string path = $"{DemoPrefabs}/{name}.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) Debug.LogError($"[RangeBuilder] Prefab not found:\n{path}");
        return prefab;
    }

    static Transform Child(GameObject root, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        return go.transform;
    }

    /// World bounds of a prefab placed at the origin with no rotation, so
    /// bounds.center doubles as the offset from the pivot to the visual centre.
    static Bounds Measure(GameObject prefab)
    {
        var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Renderer[] renderers = temp.GetComponentsInChildren<Renderer>(true)
            .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer)
            .ToArray();

        Bounds bounds = renderers.Length > 0
            ? renderers[0].bounds
            : new Bounds(Vector3.zero, Vector3.one);

        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

        Object.DestroyImmediate(temp);
        return bounds;
    }

    static void Place(GameObject prefab, Vector3 boundsCenter, Quaternion rotation,
                      Bounds localBounds, Transform parent, string name)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.rotation = rotation;
        // Offset by the rotated pivot-to-centre vector so the piece lands where we asked.
        go.transform.position = boundsCenter - rotation * localBounds.center;
        go.name = name;
    }

    static void MarkStatic(GameObject go)
    {
        const StaticEditorFlags flags = StaticEditorFlags.ContributeGI
                                      | StaticEditorFlags.OccluderStatic
                                      | StaticEditorFlags.OccludeeStatic
                                      | StaticEditorFlags.BatchingStatic
                                      | StaticEditorFlags.ReflectionProbeStatic;

        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
    }
}
