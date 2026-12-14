using System;
using UnityEngine;
using UnityEngine.Audio;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-200)]
public sealed class GameAudioManager : MonoBehaviour
{
    [Serializable]
    private sealed class SfxEntry
    {
        public string id = string.Empty;
        public AudioClip clip = null;
        [Range(0f, 1f)] public float volume = 1f;
    }

    [Header("2D Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    [Header("SFX")]
    [Tooltip("Clips and volume multipliers. World sounds keep their own AudioSources. Set Volume to 0 to mute an entry.")]
    [SerializeField] private SfxEntry[] sfxList = Array.Empty<SfxEntry>();

    private static GameAudioManager instance;
    private static AudioMixer mixer;

    private const string MusicKey = "MindTheGap.MusicVolume";
    private const string SfxKey = "MindTheGap.SfxVolume";
    public static float SavedMusicVolume => PlayerPrefs.GetFloat(MusicKey, 1f);
    public static float SavedSfxVolume => PlayerPrefs.GetFloat(SfxKey, 1f);

    // Let the manager placed in MainMenuScene register first.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
            return;

        var prefab = Resources.Load<GameObject>(nameof(GameAudioManager));
#if UNITY_EDITOR
        // Support starting Play Mode directly in a role scene.
        if (prefab == null)
            prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Managers/GameAudioManager.prefab");
#endif
        if (prefab == null)
        {
            Debug.LogError("GameAudioManager: missing manager in the startup scene.");
            return;
        }

        Instantiate(prefab).name = prefab.name;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        if (instance != this)
            return;

        if (musicSource == null || musicSource.outputAudioMixerGroup == null)
        {
            Debug.LogError("GameAudioManager: assign the Music source and its mixer group.", this);
            return;
        }

        // The music source and the Options sliders must use the same mixer.
        mixer = musicSource.outputAudioMixerGroup.audioMixer;
        SetMusicVolume(SavedMusicVolume);
        SetSfxVolume(SavedSfxVolume);

        if (musicSource.clip == null)
        {
            Debug.LogError("GameAudioManager: assign the main theme on the Music AudioSource.", this);
            return;
        }

        musicSource.Play();
    }

    public static void SetMusicVolume(float value)
    {
        if (mixer != null)
            mixer.SetFloat("MusicVolume", ToDecibels(value));
    }

    public static void SetSfxVolume(float value)
    {
        if (mixer == null)
            return;

        float decibels = ToDecibels(value);
        mixer.SetFloat("WorldSfxVolume", decibels);
        mixer.SetFloat("UIVolume", decibels);
        mixer.SetFloat("AmbienceVolume", decibels);
    }

    public static void SaveVolumes(float music, float sfx)
    {
        PlayerPrefs.SetFloat(MusicKey, music);
        PlayerPrefs.SetFloat(SfxKey, sfx);
        PlayerPrefs.Save();
    }

    private static float ToDecibels(float value)
    {
        return 20f * Mathf.Log10(Mathf.Clamp(value, 0.0001f, 1f));
    }

    // Keep the prefab clip as a fallback for missing or unassigned entries.
    public static AudioClip ResolveSfx(string id, AudioClip fallback, out float gain)
    {
        gain = 1f;
        if (instance == null || string.IsNullOrWhiteSpace(id))
            return fallback;

        foreach (var sound in instance.sfxList)
        {
            if (sound == null || sound.id != id)
                continue;

            gain = Mathf.Clamp01(sound.volume);
            if (sound.clip != null)
                return sound.clip;
            break;
        }

        return fallback;
    }

    public static bool PlaySfx(string id)
    {
        return PlaySfx(id, null, null);
    }

    // A one-shot uses exactly one source. Only use the shared source as a fallback.
    public static bool PlaySfx(string id, AudioSource source, AudioClip fallback)
    {
        if (source == null && instance != null)
            source = instance.sfxSource;

        AudioClip clip = ResolveSfx(id, fallback, out float gain);
        if (source == null || !source.isActiveAndEnabled || clip == null || gain <= 0f)
            return false;

        source.PlayOneShot(clip, gain);
        return true;
    }

    private void Preview(string id)
    {
        if (Application.isPlaying && instance == this)
            PlaySfx(id);
    }

    [ContextMenu("Preview SFX/Bag")] private void PreviewBag() => Preview("Bag");
    [ContextMenu("Preview SFX/PickUp")] private void PreviewPickUp() => Preview("PickUp");
    [ContextMenu("Preview SFX/Drop")] private void PreviewDrop() => Preview("Drop");
    [ContextMenu("Preview SFX/Cutter")] private void PreviewCutter() => Preview("Cutter");
    [ContextMenu("Preview SFX/EnemyStatic")] private void PreviewEnemyStatic() => Preview("EnemyStatic");
    [ContextMenu("Preview SFX/EnemyStaticFill")] private void PreviewEnemyFill() => Preview("EnemyStaticFill");
    [ContextMenu("Preview SFX/FurnaceProcess")] private void PreviewProcess() => Preview("FurnaceProcess");
    [ContextMenu("Preview SFX/FurnaceFailure")] private void PreviewFailure() => Preview("FurnaceFailure");
    [ContextMenu("Preview SFX/FurnaceLatch")] private void PreviewLatch() => Preview("FurnaceLatch");

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            mixer = null;
        }
    }
}
