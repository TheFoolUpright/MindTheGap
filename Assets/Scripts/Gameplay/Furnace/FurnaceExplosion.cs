using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

public sealed class FurnaceExplosion : MonoBehaviour
{
    [SerializeField] private ExplorerStunController explorer;
    [SerializeField] private FurnaceBurstEffect effectPrefab;
    [SerializeField] private Material fallbackParticleMaterial;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip explosionClip;
    [SerializeField, Range(0f, 1f)] private float hapticAmplitude = 0.65f;

    private FurnaceBurstEffect effect;
    private float busyUntil;

    public bool IsBusy => Time.unscaledTime < busyUntil || (explorer != null && explorer.IsStunned);

    public void Play(Vector3 position, Vector3 outward)
    {
        if (!isActiveAndEnabled || IsBusy)
            return;

        float recovery = explorer != null ? explorer.Duration : 3f;
        busyUntil = Time.unscaledTime + Mathf.Max(recovery, 0.25f);

        if (effect == null)
            effect = effectPrefab != null
                ? Instantiate(effectPrefab, transform)
                : FurnaceBurstEffect.Build("Furnace Burst", transform, fallbackParticleMaterial);
        effect.Play(position, outward);

        if (explosionClip != null)
        {
            if (audioSource != null)
                audioSource.PlayOneShot(explosionClip);
            else
                AudioSource.PlayClipAtPoint(explosionClip, position);
        }

        if (hapticAmplitude > 0f)
            HapticsUtility.SendHapticImpulse(hapticAmplitude, 0.17f, HapticsUtility.Controller.Both);
        if (explorer != null)
            explorer.TryStun(position);
    }
}
