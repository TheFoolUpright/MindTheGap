using UnityEngine;

// Plays the furnace burst inside the deposit zone when a batch of resources is burned. The door is
// shut by then, so the burst mostly reads as its flash lighting up the area around the furnace.
[RequireComponent(typeof(FurnaceController))]
public sealed class FurnaceProcessEffects : MonoBehaviour
{
    [SerializeField] private FurnaceBurstEffect insidePrefab;
    [SerializeField] private Collider depositZone;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip processClip;

    private FurnaceController furnace;
    private FurnaceBurstEffect inside;

    private void Awake() => furnace = GetComponent<FurnaceController>();

    private void OnEnable() => furnace.ContentsProcessed += OnContentsProcessed;

    private void OnDisable() => furnace.ContentsProcessed -= OnContentsProcessed;

    private void OnContentsProcessed(int cubes, int pyramids)
    {
        if (audioSource != null && processClip != null)
            audioSource.PlayOneShot(processClip);

        if (insidePrefab == null || depositZone == null)
            return;

        if (inside == null)
            inside = Instantiate(insidePrefab, transform);
        inside.Play(depositZone.bounds.center, Vector3.up);
    }
}
