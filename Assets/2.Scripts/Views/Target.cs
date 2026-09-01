using System;
using UnityEngine;

/// Pop-up range target built on the pack's P_LPSP_DMG_Target prefab.
/// That prefab drives its flap with the legacy Animation component and two loose
/// clips (targetUp / targetDown) - not an Animator - so there is no SetTrigger here.
[RequireComponent(typeof(Collider))]
public class Target : MonoBehaviour, IShootable
{
    [SerializeField] private int points = 10;
    [SerializeField] private float lifeTime = 4f;       // despawn if never hit
    [SerializeField] private float deathDelay = 0.4f;    // let the flap finish falling

    [Header("Wired from the pack prefab")]
    [SerializeField] private Animation anim;
    [SerializeField] private AnimationClip targetUp;
    [SerializeField] private AnimationClip targetDown;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip upSound;
    [SerializeField] private AudioClip downSound;

    /// The spawner listens to this to put us back in the pool.
    public event Action<Target> Finished;

    private float despawnAt;
    private bool alive;

    // Runs every time the pool hands this object out - this is our "constructor".
    private void OnEnable()
    {
        alive = true;
        despawnAt = Time.time + lifeTime;
        Play(targetUp, upSound);
    }

    // A pending Invoke on a pooled object would fire during its NEXT life. Kill it.
    private void OnDisable() => CancelInvoke();

    private void Update()
    {
        if (alive && Time.time >= despawnAt) Finish();
    }

    /// IShootable - VRGun calls this when its raycast lands here.
    public void Hit(Vector3 point, Vector3 normal)
    {
        if (!alive) return;      // two shots in one frame must not score twice
        alive = false;

        Play(targetDown, downSound);

        if (GameManager.Instance != null)
            GameManager.Instance.RegisterHit(point, points);

        Invoke(nameof(Finish), deathDelay);
    }

    private void Play(AnimationClip clip, AudioClip sound)
    {
        if (anim != null && clip != null)
        {
            anim.clip = clip;
            anim.Play();
        }

        if (audioSource != null && sound != null)
        {
            audioSource.clip = sound;
            audioSource.Play();
        }
    }

    private void Finish()
    {
        alive = false;
        Finished?.Invoke(this);
    }
}