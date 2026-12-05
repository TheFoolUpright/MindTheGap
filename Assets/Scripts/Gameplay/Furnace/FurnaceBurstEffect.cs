using UnityEngine;

// One-shot furnace burst (fire, sparks, smoke and a light flash). Lives on the root of the
// FurnaceBurst prefab and its variants; create them with Tools > Mind the Gap > Build Furnace Effects.
public sealed class FurnaceBurstEffect : MonoBehaviour
{
    [SerializeField] private ParticleSystem[] systems;
    [SerializeField] private Light flash;
    [SerializeField, Min(0.01f)] private float flashDuration = 0.22f;
    [SerializeField, Min(0f)] private float flashIntensity = 3f;

    private float flashUntil;
    private bool flashing;

    public void Play(Vector3 position, Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.up;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));

        foreach (var system in systems)
        {
            if (system == null || !system.gameObject.activeSelf)
                continue;
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            system.Play(false);
        }

        if (flash != null && flashIntensity > 0f)
        {
            flash.intensity = flashIntensity;
            flash.enabled = true;
            flashUntil = Time.unscaledTime + flashDuration;
            flashing = true;
        }
    }

    private void Update()
    {
        if (!flashing)
            return;

        float remaining = Mathf.Clamp01((flashUntil - Time.unscaledTime) / flashDuration);
        flash.intensity = flashIntensity * remaining * remaining;
        if (remaining <= 0f)
        {
            flash.enabled = false;
            flashing = false;
        }
    }

    private void OnDisable()
    {
        if (flash != null)
            flash.enabled = false;
        flashing = false;
    }

    // Builds the default effect in code. Used by the editor menu to author the prefab and as a
    // runtime fallback when no prefab is assigned.
    public static FurnaceBurstEffect Build(string name, Transform parent, Material material)
    {
        var root = new GameObject(name);
        root.SetActive(false);
        if (parent != null)
            root.transform.SetParent(parent, false);

        var effect = root.AddComponent<FurnaceBurstEffect>();
        effect.systems = new[]
        {
            CreateSystem("Burst", root.transform, material, 18, new Vector2(0.13f, 0.24f),
                new Vector2(1f, 2.2f), new Vector2(0.12f, 0.3f), 0f,
                new Color(1f, 0.85f, 0.35f), new Color(1f, 0.33f, 0.04f), 0.2f),
            CreateSystem("Sparks", root.transform, material, 25, new Vector2(0.015f, 0.04f),
                new Vector2(1.4f, 3f), new Vector2(0.25f, 0.5f), 0.65f,
                new Color(1f, 0.95f, 0.6f), new Color(1f, 0.6f, 0.1f), 0.4f),
            CreateSystem("Smoke", root.transform, material, 13, new Vector2(0.16f, 0.28f),
                new Vector2(0.3f, 0.8f), new Vector2(0.5f, 1f), -0.18f,
                new Color(0.35f, 0.28f, 0.36f), new Color(0.2f, 0.17f, 0.22f), 2f),
        };

        var flashObject = new GameObject("Flash");
        flashObject.transform.SetParent(root.transform, false);
        effect.flash = flashObject.AddComponent<Light>();
        effect.flash.type = LightType.Point;
        effect.flash.range = 2.5f;
        effect.flash.color = new Color(1f, 0.55f, 0.13f);
        effect.flash.shadows = LightShadows.None;
        effect.flash.enabled = false;

        root.SetActive(true);
        return effect;
    }

    private static ParticleSystem CreateSystem(string name, Transform parent, Material material, short count,
        Vector2 size, Vector2 speed, Vector2 lifetime, float gravity, Color startColor, Color endColor,
        float endSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var particles = go.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = startColor;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = gravity;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });

        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.08f;

        var colour = particles.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colour.color = gradient;

        var sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, endSize));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        if (material != null)
            renderer.sharedMaterial = material;
        return particles;
    }
}
