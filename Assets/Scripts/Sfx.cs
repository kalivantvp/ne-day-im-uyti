using UnityEngine;

namespace NeDayImUyti
{
    public static class Sfx
    {
        public static AudioClip Music;
        public static AudioClip Swing, Hit, Kill, Spawn, Escape, Hover, Click, Pause, Combo, Star, Win, Lose;

        const string KeyMusic = "ndiu_vol_music";
        const string KeySfx = "ndiu_vol_sfx";
        const float MusicBaseVolume = 0.55f;

        static AudioSource s_MusicSource;
        static AudioSource s_UiSource;
        static bool s_Initialized;
        static float s_MusicVolume = 0.7f;
        static float s_SfxVolume = 0.85f;
        static bool s_MusicDucked;

        public static float MusicVolume
        {
            get { return s_MusicVolume; }
            set
            {
                s_MusicVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeyMusic, s_MusicVolume);
                PlayerPrefs.Save();
                UpdateMusicVolume();
            }
        }

        public static float SfxVolume
        {
            get { return s_SfxVolume; }
            set
            {
                s_SfxVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeySfx, s_SfxVolume);
                PlayerPrefs.Save();
            }
        }

        public static void Init()
        {
            if (s_Initialized) return;
            s_Initialized = true;

            s_MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusic, 0.7f));
            s_SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfx, 0.85f));

            Music = Resources.Load<AudioClip>("Audio/music_horror");
            Swing = Resources.Load<AudioClip>("Audio/sfx_axe_swing");
            Hit = Resources.Load<AudioClip>("Audio/sfx_axe_hit");
            Kill = Resources.Load<AudioClip>("Audio/sfx_animal_kill");
            Spawn = Resources.Load<AudioClip>("Audio/sfx_animal_spawn");
            Escape = Resources.Load<AudioClip>("Audio/sfx_animal_escape");
            Hover = Resources.Load<AudioClip>("Audio/sfx_ui_hover");
            Click = Resources.Load<AudioClip>("Audio/sfx_ui_click");
            Pause = Resources.Load<AudioClip>("Audio/sfx_pause");
            Combo = Resources.Load<AudioClip>("Audio/sfx_combo");
            Star = Resources.Load<AudioClip>("Audio/sfx_star");
            Win = Resources.Load<AudioClip>("Audio/sfx_win");
            Lose = Resources.Load<AudioClip>("Audio/sfx_lose");

            EnsureHost();
            StartMusic();
        }

        static void EnsureHost()
        {
            if (s_MusicSource != null && s_UiSource != null) return;

            var host = new GameObject("AudioHost");
            Object.DontDestroyOnLoad(host);

            s_MusicSource = host.AddComponent<AudioSource>();
            s_MusicSource.loop = true;
            s_MusicSource.playOnAwake = false;
            s_MusicSource.spatialBlend = 0f;

            s_UiSource = host.AddComponent<AudioSource>();
            s_UiSource.loop = false;
            s_UiSource.playOnAwake = false;
            s_UiSource.spatialBlend = 0f;
        }

        public static void StartMusic()
        {
            EnsureHost();
            if (Music == null || s_MusicSource == null) return;
            if (s_MusicSource.clip != Music) s_MusicSource.clip = Music;
            UpdateMusicVolume();
            if (!s_MusicSource.isPlaying) s_MusicSource.Play();
        }

        public static void SetMusicDucked(bool ducked)
        {
            s_MusicDucked = ducked;
            UpdateMusicVolume();
        }

        static void UpdateMusicVolume()
        {
            if (s_MusicSource == null) return;
            s_MusicSource.volume = s_MusicVolume * MusicBaseVolume * (s_MusicDucked ? 0.65f : 1f);
        }

        public static void Play(AudioClip clip, Vector3 pos, float volume = 1f)
        {
            if (clip == null) return;
            float v = volume * s_SfxVolume;
            if (v <= 0.001f) return;
            AudioSource.PlayClipAtPoint(clip, pos, v);
        }

        public static void PlayUi(AudioClip clip, float volume = 0.85f)
        {
            if (clip == null) return;
            float v = volume * s_SfxVolume;
            if (v <= 0.001f) return;
            EnsureHost();
            if (s_UiSource != null) s_UiSource.PlayOneShot(clip, v);
        }
    }
}
