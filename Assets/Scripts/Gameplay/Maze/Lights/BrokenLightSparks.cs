using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

// Sparks, a brief flash and electrical sounds for a broken maze light.
// Put this on the light's cracked-lens object (ExplorerLight's Broken Indicator):
// ExplorerLight turns that object on only while the light is Broken, so the
// effect starts when the light is overloaded and stops when the maze refreshes.
// The spark particles, flash light and audio sources are built in code.
public class BrokenLightSparks : MonoBehaviour
{
    [Header("Timing")]
    [Tooltip("Seconds between spark bursts (random in this range).")]
    [SerializeField] private Vector2 burstInterval = new Vector2(1.5f, 5f);

    [Tooltip("Chance that a burst is followed quickly by a second one.")]
    [SerializeField, Range(0f, 1f)] private float doubleBurstChance = 0.35f;

    [Header("Sparks")]
    [SerializeField] private Material sparkMaterial;
    [SerializeField] private Vector2Int sparksPerBurst = new Vector2Int(8, 20);
    [SerializeField] private Vector2 sparkSpeed = new Vector2(1.2f, 3.2f);
    [SerializeField] private Color sparkColor = new Color(1f, 0.85f, 0.5f);

    [Header("Flash")]
    [Tooltip("A short light flash with each burst.")]
    [SerializeField] private bool flash = true;
    [SerializeField] private Color flashColor = new Color(1f, 0.8f, 0.55f);
    [SerializeField] private float flashIntensity = 3f;
    [SerializeField] private float flashRange = 2.5f;

    [Header("Audio")]
    [Tooltip("One is picked at random for each burst.")]
    [SerializeField] private AudioClip[] sparkClips;
    [SerializeField, Range(0f, 1f)] private float sparkVolume = 0.8f;

    [Tooltip("Quiet looping electrical buzz while the light is broken.")]
    [SerializeField] private AudioClip buzzClip;
    [SerializeField] private AudioMixerGroup audioOutput;
    [SerializeField, Range(0f, 1f)] private float buzzVolume = 0.25f;

    [SerializeField] private float audioMaxDistance = 12f;

    private ParticleSystem sparks;
    private Light flashLight;
    private AudioSource sparkAudio;
    private AudioSource buzzAudio;
    private Coroutine loop;

    private void Awake()
    {
        BuildSparks();
        if (flash) BuildFlash();
        sparkAudio = MakeAudioSource(false);
        buzzAudio = MakeAudioSource(true);
    }

    private void OnEnable()
    {
        if (buzzAudio != null && buzzClip != null)
        {
            buzzAudio.clip = buzzClip;
            buzzAudio.volume = buzzVolume;
            buzzAudio.time = Random.Range(0f, buzzClip.length); // copies don't buzz in sync
            buzzAudio.Play();
        }
        loop = StartCoroutine(SparkLoop());
    }

    private void OnDisable()
    {
        if (loop != null) StopCoroutine(loop);
        loop = null;
        if (buzzAudio != null) buzzAudio.Stop();
        if (sparkAudio != null) sparkAudio.Stop();
        if (flashLight != null) flashLight.enabled = false;
        if (sparks != null) sparks.Clear();
    }

    private IEnumerator SparkLoop()
    {
        // Burst straight away so the overload is obvious.
        yield return new WaitForSeconds(Random.Range(0.05f, 0.3f));
        while (true)
        {
            yield return Burst();
            if (Random.value < doubleBurstChance)
            {
                yield return new WaitForSeconds(Random.Range(0.12f, 0.35f));
                yield return Burst();
            }
            yield return new WaitForSeconds(Random.Range(burstInterval.x, burstInterval.y));
        }
    }

    private IEnumerator Burst()
    {
        if (sparks != null)
            sparks.Emit(Random.Range(sparksPerBurst.x, sparksPerBurst.y + 1));

        if (sparkAudio != null && sparkClips != null && sparkClips.Length > 0)
        {
            AudioClip clip = sparkClips[Random.Range(0, sparkClips.Length)];
            if (clip != null)
            {
                sparkAudio.pitch = Random.Range(0.85f, 1.15f);
                sparkAudio.PlayOneShot(clip, sparkVolume);
            }
        }

        if (flashLight != null)
        {
            flashLight.intensity = flashIntensity * Random.Range(0.6f, 1f);
            flashLight.enabled = true;
            yield return new WaitForSeconds(Random.Range(0.03f, 0.08f));
            flashLight.enabled = false;
        }
    }

    private void BuildSparks()
    {
        var go = new GameObject("Sparks");
        go.transform.SetParent(transform, false);
        sparks = go.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = sparks.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(sparkSpeed.x, sparkSpeed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.028f);
        main.startColor = sparkColor;
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;

        var emission = sparks.emission;
        emission.rateOverTime = 0f;

        // Cone aimed down from the lens (the shape's +Z is rotated to -Y).
        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 55f;
        shape.radius = 0.08f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // White-hot, cooling to orange, then gone.
        var colour = sparks.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(sparkColor, 0.25f),
                new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f),
            },
            new[] {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(1f, 0.6f),
                new GradientAlphaKey(0f, 1f),
            });
        colour.color = gradient;

        var size = sparks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        // Bounce off the floor and walls a little.
        var collision = sparks.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.quality = ParticleSystemCollisionQuality.Low;
        collision.bounce = 0.3f;
        collision.dampen = 0.4f;
        collision.lifetimeLoss = 0.2f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.04f;
        renderer.lengthScale = 1.5f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (sparkMaterial != null) renderer.sharedMaterial = sparkMaterial;
    }

    private void BuildFlash()
    {
        var go = new GameObject("Spark Flash");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, -0.1f, 0f);
        flashLight = go.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = flashColor;
        flashLight.range = flashRange;
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;
    }

    private AudioSource MakeAudioSource(bool looping)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.outputAudioMixerGroup = audioOutput;
        source.playOnAwake = false;
        source.loop = looping;
        source.spatialBlend = 1f; // 3D: heard from the light's position
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1f;
        source.maxDistance = audioMaxDistance;
        source.dopplerLevel = 0f;
        return source;
    }

    [ContextMenu("Preview Burst")]
    private void PreviewBurst()
    {
        if (Application.isPlaying && isActiveAndEnabled) StartCoroutine(Burst());
    }
}
