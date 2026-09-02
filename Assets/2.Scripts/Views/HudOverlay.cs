using System.Text;
using TMPro;
using Unity.Profiling;
using UnityEngine;

/// In-headset perf overlay: frame time, fps, draw calls, GC per frame.
/// ProfilerRecorder counters only exist in the Editor and Development Builds -
/// in a release build the numbers read 0, which is expected.
public class HudOverlay : MonoBehaviour
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private float refreshInterval = 0.5f;

    private ProfilerRecorder drawCalls, setPassCalls, gcAlloc;
    private readonly StringBuilder sb = new(128);
    private float smoothedMs, nextRefresh;

    private void OnEnable()
    {
        drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        setPassCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
    }

    // These wrap native handles. Not disposing them leaks.
    private void OnDisable()
    {
        drawCalls.Dispose();
        setPassCalls.Dispose();
        gcAlloc.Dispose();
    }

    private void Update()
    {
        // unscaledDeltaTime: Time.deltaTime lies if you ever touch timeScale.
        float ms = Time.unscaledDeltaTime * 1000f;
        smoothedMs = smoothedMs <= 0f ? ms : Mathf.Lerp(smoothedMs, ms, 0.1f);

        // Refresh the text twice a second: readable, and no canvas rebuild per frame.
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + refreshInterval;

        sb.Clear();
        sb.Append(smoothedMs.ToString("F1")).Append(" ms   ")
            .Append(Mathf.RoundToInt(1000f / smoothedMs)).Append(" fps\n")
            .Append("draw ").Append(drawCalls.LastValue)
            .Append("   setpass ").Append(setPassCalls.LastValue).Append('\n')
            .Append("gc ").Append(gcAlloc.LastValue / 1024).Append(" KB/frame");

        label.SetText(sb);   // TMP takes a StringBuilder directly - no ToString()
    }
}