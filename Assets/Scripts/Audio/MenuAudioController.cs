using UnityEngine;
using CyclesHell.UI;

namespace CyclesHell.Audio
{
    /// <summary>
    /// Controlador de audio 2D del Menú Principal de "Cycle's Hell" (VHS 2004).
    /// - Expone campos públicos en el Inspector para arrastrar clips propios (.wav/.mp3/.ogg).
    /// - Si algún clip está vacío, genera respaldos procedurales limpios (viento nocturno + drone grave +
    ///   susurro VHS de 12s en loop, tick de hover, clic mecánico y arranque de cinta).
    /// - Garantiza cursor visible/desbloqueado y Time.timeScale = 1f al entrar al Menú Principal.
    /// </summary>
    public class MenuAudioController : MonoBehaviour
    {
        public static MenuAudioController Instance { get; private set; }

        [Header("Audios Opcionales (Arrastra aquí tus clips propios)")]
        public AudioClip ambientMenuClip;
        public AudioClip hoverSfxClip;
        public AudioClip clickSfxClip;
        public AudioClip playStartSfxClip;

        [Header("Niveles")]
        [SerializeField, Range(0f, 1f)] private float ambientVolume = 0.50f;
        [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.42f;
        [SerializeField, Range(0f, 1f)] private float clickVolume = 0.62f;
        [SerializeField, Range(0f, 1f)] private float playStartVolume = 0.85f;

        private AudioSource ambientSource;
        private AudioSource sfxSource;

        private AudioClip genAmbient;
        private AudioClip genHover;
        private AudioClip genClick;
        private AudioClip genPlayStart;

        private void Awake()
        {
            Instance = this;

            // Garantizar siempre estado limpio al entrar/regresar al Menú Principal
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameSettingsManager.ApplySavedSettings();

            ambientSource = gameObject.AddComponent<AudioSource>();
            ambientSource.playOnAwake = false;
            ambientSource.loop = true;
            ambientSource.spatialBlend = 0f;
            ambientSource.volume = ambientVolume;

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;

            AudioClip amb = ambientMenuClip != null ? ambientMenuClip : (genAmbient = CreateNightAmbientLoopClip());
            if (hoverSfxClip == null) genHover = CreateHoverTickClip();
            if (clickSfxClip == null) genClick = CreateMechanicalClickClip();
            if (playStartSfxClip == null) genPlayStart = CreatePlayStartTapeClip();

            ambientSource.clip = amb;
        }

        private void Start()
        {
            if (ambientSource != null && ambientSource.clip != null && !ambientSource.isPlaying)
            {
                if (ambientSource.clip.loadState == AudioDataLoadState.Unloaded)
                {
                    ambientSource.clip.LoadAudioData();
                }
                ambientSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (genAmbient != null) Destroy(genAmbient);
            if (genHover != null) Destroy(genHover);
            if (genClick != null) Destroy(genClick);
            if (genPlayStart != null) Destroy(genPlayStart);
        }

        public void PlayHoverSfx()
        {
            AudioClip clip = hoverSfxClip != null ? hoverSfxClip : genHover;
            if (sfxSource != null && clip != null)
            {
                sfxSource.pitch = Random.Range(0.96f, 1.05f);
                sfxSource.PlayOneShot(clip, hoverVolume);
            }
        }

        public void PlayClickSfx()
        {
            AudioClip clip = clickSfxClip != null ? clickSfxClip : genClick;
            if (sfxSource != null && clip != null)
            {
                sfxSource.pitch = 1f;
                sfxSource.PlayOneShot(clip, clickVolume);
            }
        }

        public void PlayStartGameSfx()
        {
            AudioClip clip = playStartSfxClip != null ? playStartSfxClip : genPlayStart;
            if (sfxSource != null && clip != null)
            {
                sfxSource.pitch = 1f;
                sfxSource.PlayOneShot(clip, playStartVolume);
            }
        }

        public void FadeOutAmbient(float factor)
        {
            if (ambientSource != null)
            {
                ambientSource.volume = ambientVolume * Mathf.Clamp01(factor);
            }
        }

        private static AudioClip CreateNightAmbientLoopClip()
        {
            const int sr = 22050;
            const float dur = 12.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 4082004u;
            float lp1 = 0f, lp2 = 0f, hissLp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur; // 0..1 seamless periodic wrap

                // Drone sombrío grave (múltiplos enteros de 1/dur para loop perfecto sin clics)
                float w1 = Mathf.Sin(2f * Mathf.PI * 42f * t) * 0.24f;
                float w2 = Mathf.Sin(2f * Mathf.PI * 63f * t + Mathf.Sin(2f * Mathf.PI * (2f / dur) * t) * 0.6f) * 0.14f;
                float subPulse = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * (1f / dur) * t);

                // Viento nocturno filtrado paso-bajo con ráfagas lentas
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;
                lp1 = lp1 * 0.945f + white * 0.055f;
                lp2 = lp2 * 0.92f + lp1 * 0.08f;
                float gust = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (2f / dur) * t + 0.9f));
                float wind = lp2 * 2.8f * gust;

                // Susurro muy sutil de cinta VHS antigua
                hissLp = hissLp * 0.62f + white * 0.38f;
                float tapeHiss = hissLp * 0.045f + Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.025f;

                // Suavizado micro en extremos para loop 100% libre de pop
                float edge = Mathf.Clamp01(Mathf.Min(u * 40f, (1f - u) * 40f));
                data[i] = Mathf.Clamp(((w1 + w2) * subPulse + wind + tapeHiss) * (0.85f + 0.15f * edge), -0.88f, 0.88f);
            }

            AudioClip c = AudioClip.Create("Procedural_MenuNightAmbient", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateHoverTickClip()
        {
            const int sr = 22050;
            const float dur = 0.065f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 112233u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float env = Mathf.Exp(-t * 95f);
                float tick = (Mathf.Sin(2f * Mathf.PI * 1350f * t) * 0.45f + w * 0.55f) * env;
                data[i] = Mathf.Clamp(tick, -0.85f, 0.85f);
            }
            AudioClip c = AudioClip.Create("Procedural_MenuHoverTick", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateMechanicalClickClip()
        {
            const int sr = 22050;
            const float dur = 0.14f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 778899u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float clack = Mathf.Exp(-t * 48f) * (Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.55f + w * 0.60f);
                float latch = (t > 0.035f) ? Mathf.Exp(-(t - 0.035f) * 65f) * Mathf.Sin(2f * Mathf.PI * 780f * t) * 0.35f : 0f;
                data[i] = Mathf.Clamp(clack + latch, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("Procedural_MenuMechanicalClick", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreatePlayStartTapeClip()
        {
            const int sr = 22050;
            const float dur = 0.95f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 9042004u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.72f + w * 0.28f;

                // Golpe grave cinematográfico + motor de cinta VHS arrancando + ráfaga estática
                float boom = Mathf.Exp(-t * 4.2f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(74f, 34f, Mathf.Min(1f, t * 2f)) * t) * 0.85f;
                float tapeStatic = (t > 0.06f && t < 0.65f) ? Mathf.Exp(-(t - 0.06f) * 4.5f) * (w * 0.32f + lp * 0.45f) : 0f;
                float whir = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 310f, t / dur) * t) * Mathf.Exp(-t * 2.2f) * 0.16f;
                data[i] = Mathf.Clamp(boom + tapeStatic + whir, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("Procedural_MenuPlayStart", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
