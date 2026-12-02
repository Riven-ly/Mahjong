using DG.Tweening;
using MahjongGame.View;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    private const float MahjongSfxVolume = 0.85f;
    private const float MahjongVoiceVolume = 0.9f;

    public static AudioManager Instance;

    public AudioSource BGM;
    public AudioSource SceneSingleMusic;
    public AudioSource MahjongCell;
    public AudioSource MahjongCell2;
    public AudioSource SceneLoopMusic;
    public AudioSource btnMusic;

    public List<AudioClip> audioClips;

    [Header("Mahjong Gameplay Audio")]
    [SerializeField] private AudioClip mahjongTileTap;
    [SerializeField] private AudioClip mahjongTileLocked;
    [SerializeField] private AudioClip mahjongMatchSound;
    [SerializeField] private AudioClip mahjongComboStage1; // Combo 2
    [SerializeField] private AudioClip mahjongComboStage2; // Combo 3
    [SerializeField] private AudioClip mahjongComboStage3; // Combo 4
    [SerializeField] private AudioClip mahjongComboStage4; // Combo 5
    [SerializeField] private AudioClip mahjongComboStage5; // Combo 6 and higher
    [SerializeField] private AudioClip mahjongFullComboSound;
    [SerializeField] private AudioClip mahjongSlotFullSound;
    [SerializeField] private AudioClip mahjongRoundWinSound;
    [SerializeField] private AudioClip mahjongShuffleSound;
    [SerializeField] private AudioClip[] mahjongPraiseVoices = System.Array.Empty<AudioClip>();

    private Dictionary<string, AudioClip> sceneMusics;

    private float bgmVolume = 0.5f;
    private bool isMusic = true;
    private bool isSound = true;
    private AudioSource mahjongSfxSource;
    private AudioSource mahjongPraiseSource;
    private void Awake()
    {
        Instance = this;
    }
    private void Start()
    {
        sceneMusics = new Dictionary<string, AudioClip>();
        foreach (var audioClip in audioClips)
        {
            sceneMusics.Add(audioClip.name, audioClip);
        }
        PlayBGM("bgm");
    }

    public void PlayBGM(string name)
    {
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        BGM.clip = audioClip;
        BGM.Play();
        BGM.volume = bgmVolume;
    }
    public void StopBGM()
    {
        BGM.Stop();
    }

    public void PlayBtnMusic()
    {
        btnMusic.Play();
    }

    public void PlaySceneLoopMusic(string name)
    {
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        SceneLoopMusic.clip = audioClip;
        SceneLoopMusic.Play();
    }
    public void StopSceneLoopMusic()
    {
        SceneLoopMusic.Stop();
    }
    public void PlaySceneSingleMusic(string name, float customV = 1f)
    {
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        SceneSingleMusic.clip = audioClip;
        SceneSingleMusic.Play();
        float volume = isSound ? customV : 0f;
        SceneSingleMusic.volume = volume;
    }
    public void PlayMahjongCellMusic(string name)
    {
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        MahjongCell.clip = audioClip;
        MahjongCell.Play();
    }
    public void PlayMahjongCellMusic2(string name)
    {
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        MahjongCell2.clip = audioClip;
        MahjongCell2.Play();
    }

    public void PlayMahjongTileTap()
    {
        PlayMahjongInputSound(mahjongTileTap, "cardselect", 0.9f);
    }

    public void PlayMahjongTileLocked()
    {
        PlayMahjongInputSound(mahjongTileLocked, "cardShake", 0.85f);
    }

    private void PlayMahjongInputSound(AudioClip clip, string existingClip, float volume)
    {
        if (clip != null)
        {
            PlayMahjongSfx(clip, 1f, volume);
            return;
        }

        if (!isSound || MahjongCell == null)
            return;

        AudioClip sound = GetAudioClip(existingClip);
        if (sound != null)
            MahjongCell.PlayOneShot(sound, volume);
    }

    public void PlayMahjongMatchFeedback(int combo)
    {
        if (!isSound)
            return;

        AudioClip comboClip = GetMahjongComboClip(combo);
        AudioClip baseMatch = mahjongMatchSound != null ? mahjongMatchSound : GetAudioClip("xiaochu");
        float pitch = comboClip != null ? 1f + Mathf.Min(combo - 2, 6) * 0.03f : 1f;
        PlayMahjongSfx(comboClip != null ? comboClip : baseMatch, pitch, 0.95f);

        bool milestone = combo >= 5 && combo % 5 == 0;
        if (milestone)
            PlayMahjongSfx(mahjongFullComboSound, 1f, 0.85f);

        if (milestone || (combo >= 3 && combo % 3 == 0))
            PlayRandomMahjongPraise();
    }

    public void PlayMahjongFullComboFeedback()
    {
        PlayMahjongSfx(mahjongFullComboSound, 1f, 0.95f);
    }

    public void PlayMahjongSlotFullFeedback()
    {
        PlayMahjongSfx(mahjongSlotFullSound, 1f, 0.95f);
    }

    public void PlayMahjongShuffleFeedback()
    {
        if (!isSound)
            return;

        if (mahjongShuffleSound == null)
        {
            mahjongShuffleSound = Resources.Load<AudioClip>("Mahjong/mahjong_refresh_1");
            if (mahjongShuffleSound == null)
            {
                Debug.LogError("Missing Mahjong shuffle clip at Resources/Mahjong/mahjong_refresh_1.", this);
                return;
            }
        }

        PlayMahjongSfx(mahjongShuffleSound, 1f, 0.90f);
    }

    public void PlayMahjongRoundWon()
    {
        if (mahjongRoundWinSound != null)
            PlayMahjongSfx(mahjongRoundWinSound, 1f, 1f);
        else
            PlaySceneSingleMusic("gamewin");
    }

    public void StopMahjongComboFeedback()
    {
        if (mahjongSfxSource != null)
            mahjongSfxSource.Stop();
        if (mahjongPraiseSource != null)
            mahjongPraiseSource.Stop();
    }

    private AudioClip GetMahjongComboClip(int combo)
    {
        return combo switch
        {
            <= 1 => null,
            2 => mahjongComboStage1,
            3 => mahjongComboStage2,
            4 => mahjongComboStage3,
            5 => mahjongComboStage4,
            _ => mahjongComboStage5
        };
    }

    private void PlayMahjongSfx(AudioClip clip, float pitch, float volume)
    {
        if (!isSound || clip == null)
            return;

        AudioSource source = GetMahjongFeedbackSource(ref mahjongSfxSource, MahjongSfxVolume);
        source.pitch = pitch;
        source.PlayOneShot(clip, volume);
    }

    private void PlayRandomMahjongPraise()
    {
        if (mahjongPraiseVoices == null)
            return;

        int validCount = 0;
        foreach (AudioClip clip in mahjongPraiseVoices)
        {
            if (clip != null)
                validCount++;
        }

        if (validCount == 0)
            return;

        int selected = Random.Range(0, validCount);
        foreach (AudioClip clip in mahjongPraiseVoices)
        {
            if (clip != null && selected-- == 0)
            {
                GetMahjongFeedbackSource(ref mahjongPraiseSource, MahjongVoiceVolume).PlayOneShot(clip, 0.9f);
                return;
            }
        }
    }

    private AudioSource GetMahjongFeedbackSource(ref AudioSource source, float volume)
    {
        if (source == null)
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = volume;
            source.outputAudioMixerGroup = MahjongCell2 != null ? MahjongCell2.outputAudioMixerGroup : null;
        }

        return source;
    }

    private AudioClip GetAudioClip(string name)
    {
        AudioClip audioClip = null;
        if (sceneMusics != null && sceneMusics.TryGetValue(name, out audioClip))
        {
            audioClip = sceneMusics[name];
        }
        return audioClip;
    }

    public void MusicState(bool isOpen)
    {
        isMusic = isOpen;
        BGM.volume = isOpen ? bgmVolume : 0f;
    }

    public void SoundState(bool isOpen)
    {
        isSound = isOpen;
        if (!isOpen)
            StopMahjongComboFeedback();

        float volume = isOpen ? 1f : 0f;
        SceneSingleMusic.volume = volume;
        SceneLoopMusic.volume = volume;
        btnMusic.volume = volume;
        MahjongCell.volume = volume;
        MahjongCell2.volume = volume;
    }

    public void SetAudioSource(AudioSource audioSource, string name, float customV = 1f)
    {
        if (!isSound) return;
        AudioClip audioClip = GetAudioClip(name);
        if (audioClip == null) return;
        audioSource.Stop();
        audioSource.clip = audioClip;
        float volume = isSound ? customV : 0f;
        audioSource.volume = volume;
        audioSource.Play();
    }

    public void BGMRecover()
    {
        float vS = isMusic ? bgmVolume : 0f;
        BGM.DOFade(vS, 0.5f);
    }
    public void BGMLitter()
    {
        float vS = isMusic ? 0.3f : 0f;
        BGM.volume = vS;
    }
}
