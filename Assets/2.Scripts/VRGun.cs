using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// VR-ready gun built on Low Poly Shooter Pack art.
/// Replaces the pack's Weapon/Muzzle/Inventory scripts: no character rig, no ammo,
/// no screen crosshair - just grab it, pull the trigger, hitscan down the barrel.
/// All the feedback (fire animation, muzzle flash, flash light, shell casings,
/// fire sound) is the original pack content, re-wired by the prefab builder.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
[RequireComponent(typeof(AudioSource))]
public class VRGun : MonoBehaviour
{
    [Header("Ballistics")]
    [Tooltip("Barrel tip. Fires along its +Z. Built from SOCKET_Grip -> SOCKET_Muzzle.")]
    [SerializeField] private Transform muzzle;
    [SerializeField] private LayerMask hitMask = ~0;
    [SerializeField] private float maxDistance = 60f;
    [SerializeField] private int roundsPerMinute = 600;
    [SerializeField] private bool automatic = true;

    [Header("Feedback")]
    [SerializeField] private Animator animator;
    [SerializeField] private GameObject flashParticlesPrefab;
    [SerializeField] private GameObject flashLightPrefab;
    [SerializeField] private Vector3 flashLightOffset;
    [SerializeField] private int flashParticleCount = 5;
    [SerializeField] private float flashLightDuration = 0.03f;
    [SerializeField] private AudioClip fireClip;
    [SerializeField] private Transform ejectionSocket;
    [SerializeField] private GameObject casingPrefab;
    [SerializeField] private GameObject impactPrefab;

    [Header("Haptics")]
    [SerializeField] private float hapticAmplitude = 0.6f;
    [SerializeField] private float hapticDuration = 0.08f;

    // Hash once at load. Animator.Play(string) hashes on every call.
    static readonly int FireState = Animator.StringToHash("Fire");

    private XRGrabInteractable grab;
    private AudioSource audioSource;
    private ParticleSystem flashParticles;
    private Light flashLight;
    private XRBaseControllerInteractor holdingController;
    private ObjectPool<PooledEffect> casingPool;
    private ObjectPool<PooledEffect> impactPool;

    private float nextFireTime;
    private float lightOffAt;
    private bool triggerHeld;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        audioSource = GetComponent<AudioSource>();
        if (animator == null) animator = GetComponent<Animator>();

        // The pack spawns these at runtime under the muzzle socket. Keep doing that
        // so the saved prefab stays clean and the effects inherit the barrel pose.
        if (flashParticlesPrefab != null && muzzle != null)
        {
            GameObject spawned = Instantiate(flashParticlesPrefab, muzzle);
            spawned.transform.localPosition = Vector3.zero;
            spawned.transform.localEulerAngles = Vector3.zero;
            flashParticles = spawned.GetComponent<ParticleSystem>();
        }

        if (flashLightPrefab != null && muzzle != null)
        {
            GameObject spawned = Instantiate(flashLightPrefab, muzzle);
            spawned.transform.localPosition = flashLightOffset;
            spawned.transform.localEulerAngles = Vector3.zero;
            flashLight = spawned.GetComponent<Light>();
            if (flashLight != null) flashLight.enabled = false;
        }

        casingPool = BuildPool(casingPrefab, 16, 48);
        impactPool = BuildPool(impactPrefab, 24, 64);
    }

    private void OnEnable()
    {
        grab.activated.AddListener(OnActivated);
        grab.deactivated.AddListener(OnDeactivated);
        grab.selectExited.AddListener(OnReleased);
    }

    // Mirror of OnEnable. XRI events are UnityEvents: AddListener needs RemoveListener.
    private void OnDisable()
    {
        grab.activated.RemoveListener(OnActivated);
        grab.deactivated.RemoveListener(OnDeactivated);
        grab.selectExited.RemoveListener(OnReleased);
        triggerHeld = false;
    }

    private void OnActivated(ActivateEventArgs args)
    {
        triggerHeld = true;
        // Haptics belong to the hand that pulled the trigger, not to "the player".
        holdingController = args.interactorObject as XRBaseControllerInteractor;
        TryFire();
    }

    private void OnDeactivated(DeactivateEventArgs args) => triggerHeld = false;

    private void OnReleased(SelectExitEventArgs args)
    {
        triggerHeld = false;
        holdingController = null;
    }

    private void Update()
    {
        if (automatic && triggerHeld) TryFire();

        // Muzzle light is a sub-frame flash - a timer beats a coroutine here.
        if (flashLight != null && flashLight.enabled && Time.time >= lightOffAt)
            flashLight.enabled = false;
    }

    private void TryFire()
    {
        if (Time.time < nextFireTime) return;
        nextFireTime = Time.time + 60f / Mathf.Max(1, roundsPerMinute);
        Fire();
    }

    private void Fire()
    {
        if (animator != null) animator.Play(FireState, 0, 0f);
        if (flashParticles != null) flashParticles.Emit(flashParticleCount);

        if (flashLight != null)
        {
            flashLight.enabled = true;
            lightOffAt = Time.time + flashLightDuration;
        }

        if (fireClip != null) audioSource.PlayOneShot(fireClip);
        if (holdingController != null) holdingController.SendHapticImpulse(hapticAmplitude, hapticDuration);

        if (ejectionSocket != null)
            Spawn(casingPool, ejectionSocket.position, ejectionSocket.rotation);

        if (muzzle == null) return;

        // Non-alloc by design: Raycast with an out hit allocates nothing.
        if (!Physics.Raycast(muzzle.position, muzzle.forward, out RaycastHit hit,
                maxDistance, hitMask, QueryTriggerInteraction.Ignore))
            return;

        Spawn(impactPool, hit.point, Quaternion.LookRotation(hit.normal));

        // Colliders often sit on a child, so search upwards for the shootable.
        IShootable shootable = hit.collider.GetComponentInParent<IShootable>();
        if (shootable != null) shootable.Hit(hit.point, hit.normal);
    }

    /// <summary>
    /// One pool per effect prefab. The effect returns itself through PooledEffect.Finished,
    /// so nothing here has to track what is still alive.
    /// </summary>
    private ObjectPool<PooledEffect> BuildPool(GameObject prefab, int capacity, int max)
    {
        if (prefab == null) return null;

        ObjectPool<PooledEffect> pool = null;
        pool = new ObjectPool<PooledEffect>(
            createFunc: () =>
            {
                PooledEffect fx = Instantiate(prefab).GetComponent<PooledEffect>();
                // Park it inactive: Get() positions it first, then activates, so the
                // launch impulse in OnEnable fires from the right place.
                fx.gameObject.SetActive(false);
                fx.Finished += e => pool.Release(e);
                return fx;
            },
            actionOnRelease: fx => fx.gameObject.SetActive(false),
            actionOnDestroy: fx => Destroy(fx.gameObject),
            collectionCheck: true,
            defaultCapacity: capacity,
            maxSize: max);

        return pool;
    }

    /// Position before activating - OnEnable is where the impulse and the particles fire.
    private static void Spawn(ObjectPool<PooledEffect> pool, Vector3 position, Quaternion rotation)
    {
        if (pool == null) return;
        PooledEffect fx = pool.Get();
        fx.transform.SetPositionAndRotation(position, rotation);
        fx.gameObject.SetActive(true);
    }
}

/// <summary>
/// Implement this on anything the gun should score against (your Target script).
/// Keeps VRGun from depending on any particular gameplay class.
/// </summary>
public interface IShootable
{
    void Hit(Vector3 point, Vector3 normal);
}
