using UnityEngine;

/// The only class that knows both the model and the view.
/// Gameplay talks to it through GameEvents; it never talks back.
public class HudController : MonoBehaviour
{
    [SerializeField] private HudView view;

    private readonly ScoreModel model = new ScoreModel();

    private void OnEnable()
    {
        GameEvents.GameStarted += OnGameStarted;
        GameEvents.ScoreChanged += OnScoreChanged;
        GameEvents.TimeChanged += OnTimeChanged;
        GameEvents.GameEnded += OnGameEnded;
    }

    // Mirror of OnEnable. Miss one line here and you get ghost listeners.
    private void OnDisable()
    {
        GameEvents.GameStarted -= OnGameStarted;
        GameEvents.ScoreChanged -= OnScoreChanged;
        GameEvents.TimeChanged -= OnTimeChanged;
        GameEvents.GameEnded -= OnGameEnded;
    }

    private void OnGameStarted() 
    {
        model.RoundOver = false; 
        view.Render(model);
    }

    private void OnScoreChanged(int score, int combo)
    {
        model.Score = score; 
        model.Combo = combo; 
        view.Render(model);
    }

    private void OnTimeChanged(float seconds)
    {
        model.TimeLeft = seconds; 
        view.Render(model);
    }

    private void OnGameEnded(int finalScore)
    {
        model.RoundOver = true; 
        view.Render(model);
    }
}