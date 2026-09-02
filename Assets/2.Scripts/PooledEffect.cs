using UnityEngine;

/// <summary>
/// A spawn-and-forget effect that returns itself to a pool instead of being destroyed.
///
/// Replaces the pack's CasingScript / ImpactScript. Both of those call Destroy on a
/// timer, and CasingScript puts its launch impulse in Awake - which only runs the first
/// time a pooled object is created, so every casing after the first would leave the gun
/// with no force at all.
///
/// Everything that has to happen per reuse lives in OnEnable, which the pool triggers
/// on every Get.
/// </summary>
[DisallowMultipleComponent]
public class PooledEffect : MonoBehaviour
{
    [Tooltip("Seconds before this returns itself to the pool.")]
    [SerializeField] float lifetime = 1f;

    [Header("Launch — casings only, leave at zero for impacts")]
    [SerializeField] Vector2 forceX;
    [SerializeField] Vector2 forceY;
    [SerializeField] Vector2 forceZ;
    [SerializeField] float maxTorque;

    [Header("Audio")]
    [SerializeField] AudioSource audioSource;
    [SerializeField] AudioClip[] clips;
    [SerializeField] Vector2 soundDelay;

    /// The pool subscribes to this. Never Destroy one of these directly.
    public System.Action<PooledEffect> Finished;

    Rigidbody body;
    ParticleSystem[] particles;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        particles = GetComponentsInChildren<ParticleSystem>(true);
    }

    void OnEnable()
    {
        if (body != null)
        {
            // A reused body still carries the last life's velocity. Clear it, or the
            // second casing inherits the first one's spin and flies off sideways.
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;

            body.AddRelativeForce(new Vector3(
                Random.Range(forceX.x, forceX.y),
                Random.Range(forceY.x, forceY.y),
                Random.Range(forceZ.x, forceZ.y)));

            if (maxTorque > 0f)
                body.AddRelativeTorque(
                    Random.Range(-maxTorque, maxTorque),
                    Random.Range(-maxTorque, maxTorque),
                    Random.Range(-maxTorque, maxTorque));
        }

        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].Clear(false);
            particles[i].Play(false);
        }

        if (audioSource != null && clips != null && clips.Length > 0)
        {
            audioSource.clip = clips[Random.Range(0, clips.Length)];
            float delay = Random.Range(soundDelay.x, soundDelay.y);
            // PlayDelayed instead of the pack's coroutine: "new WaitForSeconds" is an
            // allocation, and this component exists precisely to stop allocating.
            if (delay > 0f) audioSource.PlayDelayed(delay);
            else audioSource.Play();
        }

        Invoke(nameof(Finish), lifetime);
    }

    // A pending Invoke would otherwise fire during this object's NEXT life.
    void OnDisable() => CancelInvoke();

    void Finish() => Finished?.Invoke(this);
}
