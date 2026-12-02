using System.Collections.Generic;
using UnityEngine;
using CyclesHell.Dialogue;
using CyclesHell.Interaction;
using CyclesHell.UI;

namespace CyclesHell.AI
{
    /// <summary>
    /// Sistema de comentarios reactivos en tiempo real para Romario (compañero activo):
    /// - Se conecta al DialogueSystem existente sin congelar al jugador ni interrumpir diálogos en curso.
    /// - Reacciona al inicio de escena, exploración periódica (28-45s sin repetir seguido),
    ///   peligro cercano (enemigo en CHASE o <12m) y hallazgo de pistas o pasos secretos.
    /// - Incluye arreglo público voiceClips[] y AudioSource 3D en Romario para arrastrar voces grabadas reales,
    ///   con un sutil efecto sonoro de comunicación/alerta de respaldo.
    /// </summary>
    public class CompanionBanter : MonoBehaviour
    {
        [Header("Identidad y Voz (Arrastra aquí clips de voz reales de Romario)")]
        [SerializeField] private string speakerName = "ROMARIO";
        public AudioClip[] voiceClips;
        [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.82f;

        [Header("Línea Inicial al Entrar al Escenario")]
        [SerializeField] private bool speakOnSceneStart = true;
        [TextArea(2, 3)]
        [SerializeField] private string introLine = "Por fin llegamos... esta cabaña me da muy mala espina. Vamos a buscar a Oswaldo y a Eclud.";
        [SerializeField] private float introDelayAfterControl = 2.0f;

        [Header("Comentarios de Exploración (28s - 45s sin repetir)")]
        [SerializeField] private float minBanterInterval = 28f;
        [SerializeField] private float maxBanterInterval = 45f;
        [SerializeField] private string[] explorationLines =
        {
            "¡Eh, eh! ¡Aquí hay algo! ¿Lo viste?",
            "Escuché pasos arriba... no te separes de mí.",
            "Siento que alguien nos está viendo desde afuera...",
            "Revisa bien los cuartos, tienen que haber dejado alguna pista."
        };

        [Header("Reacción al Peligro (Enemigo en CHASE o < 12m)")]
        [SerializeField] private float dangerDetectRadius = 12.0f;
        [SerializeField] private float dangerCooldown = 16.0f;
        [SerializeField] private string[] dangerLines =
        {
            "¡Cuidado, ahí viene! ¡Dale con el flash morado!",
            "¡Corre, corre! ¡No voltees!"
        };

        [Header("Reacción a Pistas y Pasos Secretos")]
        [SerializeField] private string[] discoveryLines =
        {
            "¡Bien! Mira eso, vamos por buen camino.",
            "¡Lo encontraste! Sigamos revisando antes de que algo nos alcance."
        };

        private AllyFollower allyFollower;
        private AudioSource voiceAudioSource;
        private AudioClip fallbackCueClip;

        private bool introSpoken;
        private float introWaitTimer;
        private float nextBanterTime;
        private float dangerCooldownTimer;
        private float discoveryCooldownTimer;

        private int lastExplorationIdx = -1;
        private int lastDangerIdx = -1;
        private int lastDiscoveryIdx = -1;
        private int lastVoiceIdx = -1;

        private int lastKnownCluesCount;
        private bool secretDoorWasOpen;
        private SecretBookshelfDoor trackedSecretDoor;
        private float scanTimer;

        private void Awake()
        {
            allyFollower = GetComponent<AllyFollower>();

            voiceAudioSource = GetComponent<AudioSource>();
            if (voiceAudioSource == null) voiceAudioSource = gameObject.AddComponent<AudioSource>();
            voiceAudioSource.playOnAwake = false;
            voiceAudioSource.loop = false;
            voiceAudioSource.spatialBlend = 0.85f;
            voiceAudioSource.minDistance = 2.5f;
            voiceAudioSource.maxDistance = 24f;
            voiceAudioSource.rolloffMode = AudioRolloffMode.Linear;

            fallbackCueClip = CreateSubtleVoiceCueClip();
        }

        private void Start()
        {
            if (StoryObjectiveManager.Instance != null)
            {
                lastKnownCluesCount = StoryObjectiveManager.Instance.CluesFound;
            }
            trackedSecretDoor = FindAnyObjectByType<SecretBookshelfDoor>();
            if (trackedSecretDoor != null)
            {
                secretDoorWasOpen = trackedSecretDoor.IsOpen;
            }

            introWaitTimer = introDelayAfterControl;
            ScheduleNextExplorationBanter();
        }

        private void OnDestroy()
        {
            if (fallbackCueClip != null) Destroy(fallbackCueClip);
        }

        private void Update()
        {
            if (Time.timeScale <= 0.001f) return;

            // Esperar a que termine cualquier cinemática o intro VHS
            if (StoryObjectiveManager.Instance != null && StoryObjectiveManager.Instance.IsIntroActive)
            {
                introWaitTimer = introDelayAfterControl;
                return;
            }

            float dt = Time.deltaTime;
            if (dangerCooldownTimer > 0f) dangerCooldownTimer -= dt;
            if (discoveryCooldownTimer > 0f) discoveryCooldownTimer -= dt;

            // 1. Línea de entrada inicial al comenzar a explorar
            if (speakOnSceneStart && !introSpoken && !string.IsNullOrWhiteSpace(introLine))
            {
                introWaitTimer -= dt;
                if (introWaitTimer <= 0f)
                {
                    if (TrySpeak(introLine, 5.2f, allowOverride: false))
                    {
                        introSpoken = true;
                        ScheduleNextExplorationBanter();
                    }
                }
                return;
            }

            // 2. Reacción al encontrar pistas o abrir el paso secreto
            CheckDiscoveries();

            // 3. Reacción al peligro (enemigo en CHASE o < 12m)
            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.45f;
                CheckDanger();
            }

            // 4. Comentarios aleatorios de exploración cada 28 - 45s sin repetir seguido
            if (Time.time >= nextBanterTime)
            {
                string line = PickNonRepeating(explorationLines, ref lastExplorationIdx);
                if (!string.IsNullOrWhiteSpace(line) && TrySpeak(line, 4.4f, allowOverride: false))
                {
                    ScheduleNextExplorationBanter();
                }
                else
                {
                    // Si había otro diálogo activo, reintentar en unos segundos sin interrumpirlo
                    nextBanterTime = Time.time + 6.0f;
                }
            }
        }

        private void CheckDiscoveries()
        {
            if (discoveryCooldownTimer > 0f) return;

            bool discovered = false;

            if (StoryObjectiveManager.Instance != null)
            {
                int nowClues = StoryObjectiveManager.Instance.CluesFound;
                if (nowClues > lastKnownCluesCount)
                {
                    lastKnownCluesCount = nowClues;
                    discovered = true;
                }
            }

            if (!secretDoorWasOpen && trackedSecretDoor != null && trackedSecretDoor.IsOpen)
            {
                secretDoorWasOpen = true;
                discovered = true;
            }

            if (discovered)
            {
                string line = PickNonRepeating(discoveryLines, ref lastDiscoveryIdx);
                if (!string.IsNullOrWhiteSpace(line) && TrySpeak(line, 4.2f, allowOverride: false))
                {
                    discoveryCooldownTimer = 8.0f;
                    ScheduleNextExplorationBanter();
                }
            }
        }

        private void CheckDanger()
        {
            if (dangerCooldownTimer > 0f) return;

            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Exclude);
            for (int i = 0; i < enemies.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDormant || enemy.IsFleeing) continue;

                bool inChase = enemy.IsChasing;
                bool veryClose = enemy.DistanceToPlayer <= dangerDetectRadius;

                if (inChase || veryClose)
                {
                    string line = PickNonRepeating(dangerLines, ref lastDangerIdx);
                    if (!string.IsNullOrWhiteSpace(line) && TrySpeak(line, 3.8f, allowOverride: false))
                    {
                        dangerCooldownTimer = dangerCooldown;
                        ScheduleNextExplorationBanter();
                    }
                    break;
                }
            }
        }

        public void SuppressIntroLine()
        {
            introSpoken = true;
            ScheduleNextExplorationBanter();
        }

        public bool TrySpeak(string message, float duration = 4.4f, bool allowOverride = false)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;

            DialogueSystem ds = DialogueSystem.Instance;
            if (ds == null) ds = FindAnyObjectByType<DialogueSystem>();
            if (ds == null) return false;

            if (!allowOverride && ds.IsDialogueActive) return false;

            ds.ShowQuickLine(speakerName, message, duration);

            if (allyFollower != null)
            {
                allyFollower.LookAtPlayerForSpeech(duration);
            }

            PlayVoiceOrCue();
            return true;
        }

        private void PlayVoiceOrCue()
        {
            if (voiceAudioSource == null) return;

            AudioClip chosen = null;
            if (voiceClips != null && voiceClips.Length > 0)
            {
                List<int> valid = new List<int>();
                for (int i = 0; i < voiceClips.Length; i++)
                {
                    if (voiceClips[i] != null) valid.Add(i);
                }
                if (valid.Count > 0)
                {
                    int pick = valid[Random.Range(0, valid.Count)];
                    if (valid.Count > 1 && pick == lastVoiceIdx)
                    {
                        pick = valid[(valid.IndexOf(pick) + 1) % valid.Count];
                    }
                    lastVoiceIdx = pick;
                    chosen = voiceClips[pick];
                }
            }

            if (chosen != null)
            {
                voiceAudioSource.pitch = Random.Range(0.97f, 1.03f);
                voiceAudioSource.PlayOneShot(chosen, voiceVolume);
            }
            else if (fallbackCueClip != null)
            {
                voiceAudioSource.pitch = Random.Range(0.92f, 1.08f);
                voiceAudioSource.PlayOneShot(fallbackCueClip, 0.34f);
            }
        }

        private void ScheduleNextExplorationBanter()
        {
            nextBanterTime = Time.time + Random.Range(minBanterInterval, maxBanterInterval);
        }

        private static string PickNonRepeating(string[] pool, ref int lastIdx)
        {
            if (pool == null || pool.Length == 0) return "";
            if (pool.Length == 1) { lastIdx = 0; return pool[0]; }

            int idx = Random.Range(0, pool.Length);
            if (idx == lastIdx) idx = (idx + 1) % pool.Length;
            lastIdx = idx;
            return pool[idx];
        }

        private static AudioClip CreateSubtleVoiceCueClip()
        {
            const int sr = 22050;
            const float dur = 0.24f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 442004u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.78f + w * 0.22f;
                // Pequeño pulso vocal/radio discreto (dos tonos graves suaves + susurro corto)
                float env = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 340f, t / dur) * t) * 0.28f;
                float radio = lp * 0.35f;
                data[i] = Mathf.Clamp((tone + radio) * env, -0.75f, 0.75f);
            }
            AudioClip c = AudioClip.Create("SFX_RomarioVoiceCue", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
