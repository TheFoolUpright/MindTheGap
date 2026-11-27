using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

public sealed class FurnaceExplosion : MonoBehaviour
{
    [SerializeField] private ExplorerStunController explorer;
    [SerializeField] private ParticleSystem burst;
    [SerializeField] private ParticleSystem sparks;
    [SerializeField] private ParticleSystem smoke;
    [SerializeField] private Material fallbackParticleMaterial;
    [SerializeField] private Light flash;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip explosionClip;
    [SerializeField, Min(0.01f)] private float flashDuration = 0.22f;
    [SerializeField, Min(0f)] private float flashIntensity = 3f;
    [SerializeField, Range(0f, 1f)] private float hapticAmplitude = 0.65f;

    private float flashUntil;
    private float busyUntil;
    private bool flashing;

    public bool IsBusy => Time.unscaledTime < busyUntil || (explorer != null && explorer.IsStunned);

    public void Play(Vector3 position, Vector3 outward)
    {
        if (!isActiveAndEnabled || IsBusy)
            return;

        float recovery = explorer != null ? explorer.Duration : 3f;
        busyUntil = Time.unscaledTime + Mathf.Max(recovery, flashDuration);
        EnsureEffects(position, outward);
        burst.Play();
        sparks.Play();
        smoke.Play();

        flash.intensity = flashIntensity;
        flash.enabled = true;
        flashUntil = Time.unscaledTime + flashDuration;
        flashing = true;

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

    private void Update()
    {
        if (!flashing)
            return;

        float remaining = Mathf.Clamp01((flashUntil - Time.unscaledTime) / flashDuration);
        flash.intensity = flashIntensity * remaining;
        if (remaining <= 0f)
        {
            flash.enabled = false;
            flashing = false;
        }
    }

    private void OnDisable()
    {
        if (flashing && flash != null)
            flash.enabled = false;
        flashing = false;
    }

    private void EnsureEffects(Vector3 position, Vector3 outward)
    {
        if (burst == null)
            burst = CreateBurst("Furnace Burst", position, outward, new Color(1f, 0.33f, 0.04f), 18,
                new Vector2(0.13f, 0.24f), new Vector2(1f, 2.2f), new Vector2(0.12f, 0.3f), 0f);
        if (sparks == null)
            sparks = CreateBurst("Furnace Sparks", position, outward, new Color(1f, 0.8f, 0.12f), 25,
                new Vector2(0.015f, 0.04f), new Vector2(1.4f, 3f), new Vector2(0.25f, 0.5f), 0.65f);
        if (smoke == null)
            smoke = CreateBurst("Furnace Smoke", position, outward, new Color(0.28f, 0.21f, 0.31f), 13,
                new Vector2(0.16f, 0.28f), new Vector2(0.3f, 0.8f), new Vector2(0.5f, 1f), -0.18f);
        if (flash == null)
        {
            var flashObject = new GameObject("Furnace Flash");
            flashObject.transform.SetParent(transform);
            flashObject.transform.position = position;
            flash = flashObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 2.5f;
            flash.color = new Color(1f, 0.55f, 0.13f);
        }
    }

    private ParticleSystem CreateBurst(string effectName, Vector3 position, Vector3 outward, Color color,
        short count, Vector2 size, Vector2 speed, Vector2 lifetime, float gravity)
    {
        var effect = new GameObject(effectName);
        effect.SetActive(false);
        effect.transform.SetParent(transform);
        effect.transform.SetPositionAndRotation(position, Quaternion.LookRotation(outward));
        var particles = effect.AddComponent<ParticleSystem>();
        var main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.startColor = color;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.gravityModifier = gravity;
        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.08f;
        if (fallbackParticleMaterial != null)
            effect.GetComponent<ParticleSystemRenderer>().sharedMaterial = fallbackParticleMaterial;
        effect.SetActive(true);
        return particles;
    }
}
