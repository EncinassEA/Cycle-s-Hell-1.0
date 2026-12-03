using UnityEngine;
using UnityEngine.SceneManagement;
using CyclesHell.AI;
using CyclesHell.Survival;
using CyclesHell.UI;

namespace CyclesHell.Audio
{
    /// <summary>
    /// Controlador dinámico de audios personalizados de terror en Audio_Core (propagado a los 5 niveles):
    /// - chaseMusicClip ("persecucion"): fade-in rápido (0.4s) al entrar cualquier enemigo en CHASE/ATTACK;
    ///   fade-out suave (1.8s) al perder persecución.
    /// - screamClips[] ("gritos", "grito1", "grito2", "grito3"): gritos variados sin repetir dos veces seguidas
    ///   para jumpscares, detección súbita, ataques y gritos 3D lejanos en túneles/celdas (~35-60s).
    /// - finaleCreditsClip ("final"): música épica para la huida final en Nivel 5 y créditos.
    /// Incluye respaldo procedural automático (cero NullReferenceException si algún clip está vacío).
    /// </summary>
    public class DynamicHorrorAudio : MonoBehaviour
    {
        public static DynamicHorrorAudio Instance { get; private set; }

        [Header("Audios Personalizados (Auto-vinculados desde Assets/Audio y Assets/Sonido)")]
        [Tooltip("Música de persecución 2D en loop (ej. persecucion.mp3)")]
        public AudioClip chaseMusicClip;

        [Tooltip("Lista de gritos variados sin repetir seguidos (ej. gritos.mp3, grito2.mp3)")]
        public AudioClip[] screamClips;

        [Tooltip("Canción final para cinemática de escape en Nivel 5 y Creditos.unity (ej. final.mp3)")]
        public AudioClip finaleCreditsClip;

        [Header("Mezcla y Tiempos de Fade")]
        [SerializeField, Range(0f, 1f)] private float chaseTargetVolume = 0.78f;
        [SerializeField] private float chaseFadeInDuration = 0.4f;
        [SerializeField] private float chaseFadeOutDuration = 1.8f;
        [SerializeField, Range(0f, 1f)] private float intenseScreamVolume = 0.88f;
        [SerializeField, Range(0f, 1f)] private float distantScreamVolume = 0.65f;
        [SerializeField] private float screamCooldownSeconds = 2.0f;

        [Header("Gritos 3D Lejanos en Túneles y Celdas")]
        [SerializeField] private bool enableAmbientDistantScreams = true;
        [SerializeField] private float minDistantScreamInterval = 35f;
        [SerializeField] private float maxDistantScreamInterval = 60f;

        private AudioSource chaseSource;
        private AudioSource scream2DSource;
        private AudioSource scream3DSource;
        private AudioSource finaleSource;

        private AudioClip fallbackChaseClip;
        private AudioClip fallbackScreamClip;
        private AudioClip fallbackFinaleClip;

        private EnemyAI[] cachedEnemies;
        private float enemyScanTimer;
        private Transform playerTransform;
        private PlayerHealth playerHealth;

        private bool forcedChaseActive;
        private bool finaleModeActive;
        private float finaleTargetVol = 0.78f;
        private float finaleFadeSpeed = 0.6f;

        private int lastScreamIndex = -1;
        private float lastIntenseScreamTime = -10f;
        private float nextDistantScreamTimer;

        public bool HasCustomChaseClip => chaseMusicClip != null;
        public bool IsFinalePlaying => finaleModeActive;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (chaseMusicClip == null) fallbackChaseClip = CreateFallbackChaseClip();
            if (!HasAnyValidScreamClip()) fallbackScreamClip = CreateFallbackScreamClip();
            if (finaleCreditsClip == null) fallbackFinaleClip = CreateFallbackFinaleClip();

            chaseSource = CreateChildSource("Dynamic_ChaseMusic", loop: true, spatialBlend: 0f);
            chaseSource.clip = chaseMusicClip != null ? chaseMusicClip : fallbackChaseClip;
            chaseSource.volume = 0f;

            scream2DSource = CreateChildSource("Dynamic_Scream2D", loop: false, spatialBlend: 0f);

            scream3DSource = CreateChildSource("Dynamic_Scream3D", loop: false, spatialBlend: 1f);
            scream3DSource.rolloffMode = AudioRolloffMode.Logarithmic;
            scream3DSource.minDistance = 4.0f;
            scream3DSource.maxDistance = 38.0f;

            finaleSource = CreateChildSource("Dynamic_FinaleMusic", loop: true, spatialBlend: 0f);
            finaleSource.clip = finaleCreditsClip != null ? finaleCreditsClip : fallbackFinaleClip;
            finaleSource.volume = 0f;

            nextDistantScreamTimer = Random.Range(minDistantScreamInterval, maxDistantScreamInterval);
        }

        private void Start()
        {
            RefreshSceneRefs();
            GameSettingsManager.ApplySavedSettings();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (fallbackChaseClip != null) Destroy(fallbackChaseClip);
            if (fallbackScreamClip != null) Destroy(fallbackScreamClip);
            if (fallbackFinaleClip != null) Destroy(fallbackFinaleClip);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Modo canción final (cinemática de Nivel 5)
            if (finaleModeActive)
            {
                if (chaseSource != null && chaseSource.volume > 0.001f)
                {
                    chaseSource.volume = Mathf.MoveTowards(chaseSource.volume, 0f, dt / Mathf.Max(0.2f, chaseFadeOutDuration));
                    if (chaseSource.volume <= 0.001f && chaseSource.isPlaying) chaseSource.Pause();
                }

                if (finaleSource != null)
                {
                    if (!finaleSource.isPlaying && finaleSource.clip != null) finaleSource.Play();
                    finaleSource.volume = Mathf.MoveTowards(finaleSource.volume, finaleTargetVol, dt * finaleFadeSpeed);
                }
                return;
            }

            bool paused = Time.timeScale <= 0.001f;
            bool dead = playerHealth != null && playerHealth.IsDead;

            enemyScanTimer -= dt;
            if (enemyScanTimer <= 0f)
            {
                enemyScanTimer = 1.5f;
                RefreshSceneRefs();
            }

            bool anyEnemyChasing = forcedChaseActive;
            if (!anyEnemyChasing && !paused && !dead && cachedEnemies != null)
            {
                for (int i = 0; i < cachedEnemies.Length; i++)
                {
                    EnemyAI e = cachedEnemies[i];
                    if (e != null && e.gameObject.activeInHierarchy && e.IsChasing)
                    {
                        anyEnemyChasing = true;
                        break;
                    }
                }
            }

            // Fade-in rápido (0.4s) al entrar en persecución, fade-out suave (1.8s) al escapar
            if (chaseSource != null)
            {
                float targetVol = (!paused && !dead && anyEnemyChasing) ? chaseTargetVolume : 0f;
                if (targetVol > 0.001f && !chaseSource.isPlaying && chaseSource.clip != null)
                {
                    chaseSource.Play();
                }

                float fadeDur = targetVol > chaseSource.volume
                    ? Mathf.Max(0.05f, chaseFadeInDuration)
                    : Mathf.Max(0.10f, chaseFadeOutDuration);
                float maxStep = (chaseTargetVolume / fadeDur) * dt;
                chaseSource.volume = Mathf.MoveTowards(chaseSource.volume, targetVol, maxStep);

                if (chaseSource.volume <= 0.001f && targetVol <= 0.001f && chaseSource.isPlaying)
                {
                    chaseSource.Pause();
                }
            }

            // Atenuar ligeramente ambiente de HorrorAudioManager mientras suena la persecución personalizada
            if (HorrorAudioManager.Instance != null)
            {
                float chaseNorm = chaseSource != null ? Mathf.Clamp01(chaseSource.volume / Mathf.Max(0.05f, chaseTargetVolume)) : 0f;
                HorrorAudioManager.Instance.SetExternalAmbientDuck(Mathf.Lerp(1f, 0.35f, chaseNorm));
            }

            // Gritos 3D lejanos aleatorios en túneles y celdas (~35-60s)
            if (!paused && !dead && !anyEnemyChasing && enableAmbientDistantScreams && IsTunnelOrCellScene())
            {
                bool introBlocked = StoryObjectiveManager.Instance != null &&
                                    (StoryObjectiveManager.Instance.IsIntroActive || StoryObjectiveManager.Instance.IsVictoryActive);
                if (!introBlocked)
                {
                    nextDistantScreamTimer -= Time.deltaTime;
                    if (nextDistantScreamTimer <= 0f)
                    {
                        nextDistantScreamTimer = Random.Range(minDistantScreamInterval, maxDistantScreamInterval);
                        PlayRandomDistant3DScreamAroundPlayer();
                    }
                }
            }
        }

        public void ForceChaseMusic(bool active)
        {
            forcedChaseActive = active;
            if (active) finaleModeActive = false;
        }

        public void PlayFinaleMusic(float fadeInSeconds = 1.6f, float volume = 0.78f)
        {
            forcedChaseActive = false;
            finaleModeActive = true;
            finaleTargetVol = Mathf.Clamp01(volume);
            finaleFadeSpeed = finaleTargetVol / Mathf.Max(0.15f, fadeInSeconds);

            if (HorrorAudioManager.Instance != null)
            {
                HorrorAudioManager.Instance.SetExternalAmbientDuck(0f);
            }

            if (finaleSource != null)
            {
                finaleSource.clip = finaleCreditsClip != null ? finaleCreditsClip : fallbackFinaleClip;
                if (finaleSource.clip != null && !finaleSource.isPlaying)
                {
                    finaleSource.volume = 0f;
                    finaleSource.Play();
                }
            }
        }

        public void PlayIntenseScream(float volumeMultiplier = 1f, bool ignoreCooldown = false)
        {
            if (scream2DSource == null) return;
            if (!ignoreCooldown && Time.unscaledTime - lastIntenseScreamTime < screamCooldownSeconds) return;

            AudioClip clip = GetNextScreamClip();
            if (clip == null) return;

            lastIntenseScreamTime = Time.unscaledTime;
            scream2DSource.pitch = Random.Range(0.95f, 1.06f);
            scream2DSource.PlayOneShot(clip, Mathf.Clamp01(intenseScreamVolume * volumeMultiplier));
        }

        public void PlayDistant3DScream(Vector3 worldPosition, float volumeMultiplier = 1f)
        {
            if (scream3DSource == null) return;
            AudioClip clip = GetNextScreamClip();
            if (clip == null) return;

            scream3DSource.transform.position = worldPosition;
            scream3DSource.pitch = Random.Range(0.86f, 1.02f);
            scream3DSource.PlayOneShot(clip, Mathf.Clamp01(distantScreamVolume * volumeMultiplier));
        }

        public AudioClip GetNextScreamClip()
        {
            if (!HasAnyValidScreamClip())
            {
                return fallbackScreamClip;
            }

            int validCount = 0;
            for (int i = 0; i < screamClips.Length; i++)
            {
                if (screamClips[i] != null) validCount++;
            }
            if (validCount == 0) return fallbackScreamClip;

            if (validCount == 1)
            {
                for (int i = 0; i < screamClips.Length; i++)
                {
                    if (screamClips[i] != null)
                    {
                        lastScreamIndex = i;
                        return screamClips[i];
                    }
                }
            }

            // Elegir un grito aleatorio garantizando que NO se repita el anterior
            int chosen = -1;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                int idx = Random.Range(0, screamClips.Length);
                if (screamClips[idx] != null && idx != lastScreamIndex)
                {
                    chosen = idx;
                    break;
                }
            }

            if (chosen < 0)
            {
                for (int i = 0; i < screamClips.Length; i++)
                {
                    if (screamClips[i] != null && i != lastScreamIndex)
                    {
                        chosen = i;
                        break;
                    }
                }
            }

            if (chosen >= 0)
            {
                lastScreamIndex = chosen;
                return screamClips[chosen];
            }

            return fallbackScreamClip;
        }

        private void PlayRandomDistant3DScreamAroundPlayer()
        {
            if (playerTransform == null) RefreshSceneRefs();
            Vector3 origin = playerTransform != null ? playerTransform.position : transform.position;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(11f, 20f);
            Vector3 pos = origin + new Vector3(Mathf.Cos(angle) * dist, 1.4f, Mathf.Sin(angle) * dist);
            PlayDistant3DScream(pos, 0.85f);
        }

        private bool IsTunnelOrCellScene()
        {
            string n = SceneManager.GetActiveScene().name;
            return n.Contains("Nivel_03") || n.Contains("Nivel_04") || n.Contains("Nivel_05") || n.Contains("PruebaCamara");
        }

        private void RefreshSceneRefs()
        {
            cachedEnemies = FindObjectsByType<EnemyAI>();
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null)
                {
                    playerTransform = p.transform;
                    playerHealth = p.GetComponent<PlayerHealth>();
                }
            }
        }

        private bool HasAnyValidScreamClip()
        {
            if (screamClips == null || screamClips.Length == 0) return false;
            for (int i = 0; i < screamClips.Length; i++)
                if (screamClips[i] != null) return true;
            return false;
        }

        private AudioSource CreateChildSource(string childName, bool loop, float spatialBlend)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = spatialBlend;
            src.volume = 1f;
            return src;
        }

        // Respaldos procedurales seguros por si algún clip se vacía en el Inspector
        private static AudioClip CreateFallbackChaseClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 192837u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float beat = t % 0.375f;
                float kick = Mathf.Exp(-beat * 15f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(100f, 38f, beat / 0.375f) * beat) * 0.72f;
                float drone = (Mathf.Sin(2f * Mathf.PI * 110f * t) + Mathf.Sin(2f * Mathf.PI * 116.5f * t)) * 0.22f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                data[i] = Mathf.Clamp(kick + drone + w * 0.10f * Mathf.Exp(-beat * 20f), -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("Procedural_DynamicChaseFallback", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateFallbackScreamClip()
        {
            const int sr = 22050;
            const float dur = 1.25f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 456789u;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                float env = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-u * 0.9f);
                float f = Mathf.Lerp(740f, 360f, u) + Mathf.Sin(2f * Mathf.PI * 24f * t) * 52f;
                phase += (2f * Mathf.PI * f) / sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * 0.45f + Mathf.Sign(Mathf.Sin(phase * 1.5f)) * 0.18f + w * 0.30f) * env, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("Procedural_ScreamFallback", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateFallbackFinaleClip()
        {
            const int sr = 22050;
            const float dur = 10.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float chord = Mathf.Sin(2f * Mathf.PI * 146.83f * t) * 0.25f
                            + Mathf.Sin(2f * Mathf.PI * 220.00f * t) * 0.18f
                            + Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.14f;
                data[i] = Mathf.Clamp(chord * (0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 0.2f * t)), -0.85f, 0.85f);
            }
            AudioClip c = AudioClip.Create("Procedural_FinaleFallback", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
