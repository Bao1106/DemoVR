using System;
using UnityEngine;

/// Static event bus (Observer pattern).
/// Systems announce here instead of holding references to each other.
/// One file to open when you ask "who reacts when a target is hit?".
public static class GameEvents
{
    public static event Action GameStarted;
    public static event Action<int> GameEnded;// final score
    public static event Action<int, int> ScoreChanged;// score, combo
    public static event Action<float> TimeChanged;// seconds left
    public static event Action<Vector3, int> TargetHit;// world pos, points

    // The "?." matters: invoking an event with zero listeners throws without it.
    public static void RaiseGameStarted() => GameStarted?.Invoke();
    public static void RaiseGameEnded(int score) => GameEnded?.Invoke(score);
    public static void RaiseScoreChanged(int s, int combo) => ScoreChanged?.Invoke(s, combo);
    public static void RaiseTimeChanged(float seconds) => TimeChanged?.Invoke(seconds);
    public static void RaiseTargetHit(Vector3 p, int pts) => TargetHit?.Invoke(p, pts);
}