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

    [Header("Music (2D Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    [Header("SFX")]
    [Tooltip("call GameAudioManager.PlaySfx(id).")]
    [SerializeField] private SfxEntry[] sfxList = Array.Empty<SfxEntry>();

    private static GameAudioManager instance;

    // Run once per player, including Play Mode started directly in a role scene.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
            return;

        var prefab = Resources.Load<GameObject>(nameof(GameAudioManager));
        if (prefab == null)
        {
            Debug.LogError("GameAudioManager: missing Resources/GameAudioManager.prefab.");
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

        // Restore the same preferences as MainMenu even when that scene is skipped.
        // Set mixer parameters in Start, before starting the first audible sample.
        AudioMixer mixer = musicSource.outputAudioMixerGroup.audioMixer;
        float musicDb = ReadDecibels("MindTheGap.MusicVolume");
        float sfxDb = ReadDecibels("MindTheGap.SfxVolume");
        mixer.SetFloat("MusicVolume", musicDb);
        mixer.SetFloat("WorldSfxVolume", sfxDb);
        mixer.SetFloat("UIVolume", sfxDb);
        mixer.SetFloat("AmbienceVolume", sfxDb);

        if (musicSource.clip == null)
        {
            Debug.LogError("GameAudioManager: assign the main theme on the Music AudioSource.", this);
            return;
        }

        musicSource.Play();
    }

    private static float ReadDecibels(string key)
    {
        float value = PlayerPrefs.GetFloat(key, 1f);
        return 20f * Mathf.Log10(Mathf.Clamp(value, 0.0001f, 1f));
    }

    public static bool PlaySfx(string id)
    {
        if (instance == null || instance.sfxSource == null || string.IsNullOrWhiteSpace(id))
            return false;

        foreach (var sound in instance.sfxList)
        {
            if (sound == null || sound.id != id || sound.clip == null)
                continue;

            instance.sfxSource.PlayOneShot(sound.clip, sound.volume);
            return true;
        }

        return false;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
