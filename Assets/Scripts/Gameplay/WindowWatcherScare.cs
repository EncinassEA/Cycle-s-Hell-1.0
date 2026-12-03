using System.Collections;
using UnityEngine;
using CyclesHell.Camcorder;

namespace CyclesHell.Gameplay
{
    /// <summary>
    /// Sombra humanoide oscura con dos ojos pálidos/rojizos tenues observando desde el exterior
    /// (detrás de árboles o asomándose por fuera de ventanas de planta baja y segundo piso).
    /// Cuando el jugador gira la cámara para mirarla directamente o le apunta con la linterna [L],
    /// sostiene la mirada ~0.8s y luego se oculta/desvanece rápido hacia un lado con crujido de ramas o golpe leve en el vidrio.
    /// </summary>
    public class WindowWatcherScare : MonoBehaviour
    {
        public enum RetreatSoundType
        {
            GlassTap,
            BranchRustle
        }

        [Header("Movimiento de Retirada")]
        [SerializeField] private Vector3 hideLocalOffset = new Vector3(1.45f, -0.55f, 0.25f);
        [SerializeField] private float stareHoldSeconds = 0.80f;
        [SerializeField] private float hideDuration = 0.42f;
        [SerializeField] private RetreatSoundType soundType = RetreatSoundType.GlassTap;

        [Header("Detección de Mirada / Linterna")]
        [SerializeField] private float maxDetectDistance = 24f;
        [SerializeField] private float minDetectDistance = 1.2f;
        [SerializeField] private float directLookDotThreshold = 0.87f;
        [SerializeField] private float flashlightLookDotThreshold = 0.80f;
        [SerializeField] private float eyeHeightOffset = 1.48f;
        [SerializeField] private float armDelaySeconds = 2.0f;

        private Transform playerCam;
        private CamcorderController camcorder;
        private AudioSource audioSrc;
        private AudioClip retreatClip;

        private Vector3 startLocalPos;
        private float armedAtTime;
        private float stareTimer;
        private bool retreating;
        private bool done;

        private void Awake()
        {
            startLocalPos = transform.localPosition;
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 1f;
            audioSrc.minDistance = 2.0f;
            audioSrc.maxDistance = 26f;
            retreatClip = soundType == RetreatSoundType.GlassTap
                ? CreateGlassTapClip()
                : CreateBranchSnapClip();
        }

        private void Start()
        {
            armedAtTime = Time.time + armDelaySeconds;
            if (Camera.main != null) playerCam = Camera.main.transform;
            camcorder = FindAnyObjectByType<CamcorderController>();
        }

        private void OnDestroy()
        {
            if (retreatClip != null) Destroy(retreatClip);
        }

        private void Update()
        {
            if (done || retreating) return;
            if (Time.time < armedAtTime) return;

            if (playerCam == null && Camera.main != null) playerCam = Camera.main.transform;
            if (playerCam == null) return;

            Vector3 eyePos = transform.position + Vector3.up * eyeHeightOffset;
            Vector3 toWatcher = eyePos - playerCam.position;
            float dist = toWatcher.magnitude;
            if (dist < minDetectDistance || dist > maxDetectDistance) return;

            // Rotación sutil manteniendo la mirada clavada en el jugador
            Vector3 flatToPlayer = playerCam.position - transform.position;
            flatToPlayer.y = 0f;
            if (flatToPlayer.sqrMagnitude > 0.25f)
            {
                Quaternion targetRot = Quaternion.LookRotation(flatToPlayer.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 2.4f);
            }

            Vector3 dir = toWatcher / dist;
            float dot = Vector3.Dot(playerCam.forward, dir);
            bool lampActive = camcorder != null && camcorder.IsLampOn;
            float threshold = lampActive ? flashlightLookDotThreshold : directLookDotThreshold;

            if (dot >= threshold)
            {
                // Verificar que no haya un muro opaco sólido tapándolo por completo (ignorando ventanas/triggers)
                bool visible = true;
                if (Physics.Raycast(playerCam.position, dir, out RaycastHit hit, dist - 0.35f, ~0, QueryTriggerInteraction.Ignore))
                {
                    string hn = hit.collider.name.ToLower();
                    if (!hn.Contains("glass") && !hn.Contains("window") && !hn.Contains("watcher") && !hn.Contains("tree"))
                    {
                        visible = false;
                    }
                }

                if (visible)
                {
                    stareTimer += Time.deltaTime * (lampActive ? 1.25f : 1.0f);
                    if (stareTimer >= stareHoldSeconds)
                    {
                        StartCoroutine(RetreatAndVanishRoutine());
                    }
                }
            }
            else
            {
                stareTimer = Mathf.Max(0f, stareTimer - Time.deltaTime * 0.5f);
            }
        }

        private IEnumerator RetreatAndVanishRoutine()
        {
            retreating = true;
            if (audioSrc != null && retreatClip != null)
            {
                audioSrc.PlayOneShot(retreatClip, 0.78f);
            }

            Vector3 fromPos = transform.localPosition;
            Vector3 toPos = startLocalPos + hideLocalOffset;
            float t = 0f;
            while (t < hideDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.08f, hideDuration));
                float ease = u * u * (3f - 2f * u);
                transform.localPosition = Vector3.Lerp(fromPos, toPos, ease);
                yield return null;
            }

            done = true;
            gameObject.SetActive(false);
        }

        private static AudioClip CreateGlassTapClip()
        {
            const int sr = 22050;
            const float dur = 0.42f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 223344u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                // Dos golpecitos secos rápidos sobre vidrio
                float tap1 = Mathf.Exp(-t * 58f) * (Mathf.Sin(2f * Mathf.PI * 1120f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 2380f * t) * 0.30f + w * 0.25f);
                float t2 = t - 0.14f;
                float tap2 = t2 >= 0f ? Mathf.Exp(-t2 * 64f) * (Mathf.Sin(2f * Mathf.PI * 1080f * t2) * 0.45f + w * 0.20f) : 0f;
                data[i] = Mathf.Clamp(tap1 + tap2, -0.90f, 0.90f);
            }
            AudioClip c = AudioClip.Create("SFX_WindowWatcherTap", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateBranchSnapClip()
        {
            const int sr = 22050;
            const float dur = 0.62f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 778899u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.74f + w * 0.26f;
                float snap = (t > 0.05f && t < 0.14f) ? Mathf.Exp(-(t - 0.05f) * 62f) * w * 0.92f : 0f;
                float brush = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI) * (lp * 0.55f + w * 0.20f);
                data[i] = Mathf.Clamp(snap + brush, -0.90f, 0.90f);
            }
            AudioClip c = AudioClip.Create("SFX_WatcherBranchSnap", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
