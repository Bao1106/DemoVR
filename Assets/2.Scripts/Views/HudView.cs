using System;
using TMPro;
using UnityEngine;

/// Knows how to DRAW the HUD and nothing else.
/// No gameplay rules, no event subscriptions - a designer can rebuild this
/// prefab from scratch without touching gameplay code.
public class HudView : MonoBehaviour
{
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text comboText;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private GameObject gameOverPanel;

    // Cache the last drawn values. Every SetText marks the canvas dirty and
    // forces a mesh rebuild - and in VR that rebuild is paid for twice.
    private int lastScore = -1;
    private int lastCombo = -1; 
    private int lastSeconds = -1;

    private void Start()
    {
        scoreText.SetText("Score: {0}", 0);
        comboText.SetText("Combo: x{0}", 0);
        timeText.SetText("Time: {0}s", 0);
    }

    public void Render(ScoreModel m)
    {
        if (m.Score != lastScore)
        {
            lastScore = m.Score;
            scoreText.SetText("Score: {0}", m.Score);   // zero-alloc overload: no "..." + score
        }

        if (m.Combo != lastCombo)
        {
            lastCombo = m.Combo;
            comboText.SetText("Combo: x{0}", m.Combo);
        }

        // Time changes every frame but the DISPLAY only changes once per second.
        int seconds = Mathf.CeilToInt(m.TimeLeft);
        if (seconds != lastSeconds)
        {
            lastSeconds = seconds;
            timeText.SetText("Time: {0}s", seconds);
        }

        if (gameOverPanel.activeSelf != m.RoundOver)
            gameOverPanel.SetActive(m.RoundOver);
    }
}