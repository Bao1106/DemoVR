using UnityEngine;

/// Owns the rules of a round: time, score, combo. Nothing else does.
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Round")]
    [SerializeField] float roundDuration = 60f;
    [SerializeField] float comboWindow = 2f;   // hit again within this to keep the combo
    [SerializeField] int maxCombo = 5;
    [SerializeField] bool autoStart = true;

    private float timeLeft, lastHitTime;
    private int score, combo;
    private bool running;

    public bool IsRunning => running;

    private void Awake()
    {
        // Guard, not blind assignment: two managers in a scene is a real mistake
        // and this makes it loud instead of silent.
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Second GameManager found, destroying it.", this);
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    // Never leave a dangling static pointing at a destroyed object.
    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (autoStart) StartRound();
    }

    public void StartRound()
    {
        score = 0; combo = 0; timeLeft = roundDuration; running = true;

        GameEvents.RaiseGameStarted();
        GameEvents.RaiseScoreChanged(score, combo);
        GameEvents.RaiseTimeChanged(timeLeft);
    }

    private void Update()
    {
        if (!running) return;

        timeLeft -= Time.deltaTime;
        GameEvents.RaiseTimeChanged(Mathf.Max(0f, timeLeft));

        if (timeLeft <= 0f)
        {
            running = false;
            GameEvents.RaiseGameEnded(score);
        }
    }

    /// Called by Target when a shot lands on it.
    public void RegisterHit(Vector3 worldPos, int basePoints)
    {
        if (!running) return;

        combo = (Time.time - lastHitTime <= comboWindow) ? Mathf.Min(combo + 1, maxCombo) : 1;
        lastHitTime = Time.time;

        int points = basePoints * combo;
        score += points;

        GameEvents.RaiseTargetHit(worldPos, points);
        GameEvents.RaiseScoreChanged(score, combo);
        
        Debug.Log($"Score {score}  (+{points}, combo x{combo})");
    }
}