using UnityEngine;

/// Shows the wrist panel only while it is actually turned towards the player's head.
/// Attach to the canvas itself.
public class RevealOverlay : MonoBehaviour
{
    [SerializeField] private Canvas panel;
    [SerializeField] private Transform head;
    [SerializeField] private float maxAngle = 55f;

    private void Update()
    {
        // A canvas is read from its -Z side, so its forward points AWAY from the eye.
        // Compare against head -> panel, not panel -> head, or the test is inverted and
        // the panel shows exactly when you cannot read it.
        Vector3 headToPanel = (transform.position - head.position).normalized;

        // enabled, not SetActive: this only stops the canvas drawing. SetActive would
        // re-run OnEnable on everything inside on every flick of the wrist.
        panel.enabled = Vector3.Angle(transform.forward, headToPanel) < maxAngle;
    }
}
