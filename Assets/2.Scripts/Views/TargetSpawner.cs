using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

/// Spawns targets from a pool. Instantiate/Destroy at runtime means GC spikes,
/// and a GC spike in VR is a dropped frame the player feels in their stomach.
public class TargetSpawner : MonoBehaviour
{
    [SerializeField] private GameObject targetPrefab;
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField] private float spawnInterval = 0.8f;
    [SerializeField] private int maxAlive = 8;

    private ObjectPool<Target> pool;
    private readonly List<Target> alive = new();
    private float nextSpawn;

    private void Awake()
    {
        pool = new ObjectPool<Target>(
            createFunc: CreateTarget,
            actionOnGet: t => t.gameObject.SetActive(true),
            actionOnRelease: t => t.gameObject.SetActive(false),
            actionOnDestroy: t => Destroy(t.gameObject),
            collectionCheck: true,   // throws if you release the same object twice
            defaultCapacity: 12,
            maxSize: 32);
    }

    private void OnEnable()  => GameEvents.GameEnded += OnGameEnded;
    private void OnDisable() => GameEvents.GameEnded -= OnGameEnded;

    private Target CreateTarget()
    {
        GameObject g = Instantiate(targetPrefab, transform);
        Target t = g.transform.Find("Target").GetComponent<Target>();
        Debug.LogError("Create Target Successful");
        t.Finished += OnTargetFinished;   // subscribe ONCE, at creation, not on every Get
        return t;
    }

    private void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || !gm.IsRunning) return;
        if (Time.time < nextSpawn || alive.Count >= maxAlive) return;

        nextSpawn = Time.time + spawnInterval;
        Spawn();
    }

    private void Spawn()
    {
        Transform p = spawnPoints[Random.Range(0, spawnPoints.Length)];
        Target t = pool.Get();
        t.transform.SetPositionAndRotation(p.position, p.rotation);  // one call, not two
        alive.Add(t);
        Debug.LogError("Spawn Target Successful");
    }

    private void OnTargetFinished(Target t)
    {
        if (!alive.Remove(t)) return;   // already released - ignore
        pool.Release(t);
    }

    private void OnGameEnded(int index)
    {
        // Walk backwards: Release() triggers callbacks that mutate the list.
        for (int i = alive.Count - 1; i >= 0; i--) pool.Release(alive[i]);
        alive.Clear();
    }
}