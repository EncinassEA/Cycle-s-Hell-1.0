using System.Collections;
using UnityEngine;

namespace CyclesHell.Gameplay
{
    /// <summary>
    /// Aparición psicológica sutil afuera de la cabaña:
    /// Una silueta oscura se asoma detrás de un árbol o esquina observando al detective al bajarse del carro.
    /// Si el jugador se acerca o la alumbra/mira directamente, se desliza rápido para ocultarse con un crujido de ramas.
    /// </summary>
    public class ExteriorWatcherScare : MonoBehaviour
    {
        [Header("Posiciones (Asomado -> Oculto detrás del árbol/esquina)")]
        [SerializeField] private Vector3 peekLocalPosition = Vector3.zero;
        [SerializeField] private Vector3 hiddenLocalOffset = new Vector3(-1.65f, 0f, 0.55f);
        [SerializeField] private float hideDuration = 0.55f;

        [Header("Condiciones de Retirada")]
        [SerializeField] private float triggerDistance = 10.5f;
        [SerializeField] private float lookDotThreshold = 0.89f;
        [SerializeField] private float lookTimeToHide = 0.42f;
        [SerializeField] private float armDelaySeconds = 1.5f;

        private Transform playerCam;
        private AudioSource audioSrc;
        private AudioClip rustleClip;
        private float armedAtTime;
        private float lookTimer;
        private bool retreating;
        private bool done;

        private void Awake()
        {
            peekLocalPosition = transform.localPosition;
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 1f;
            audioSrc.minDistance = 2.5f;
            audioSrc.maxDistance = 28f;
            rustleClip = CreateBranchRustleClip();
        }

        private void Start()
        {
            armedAtTime = Time.time + armDelaySeconds;
            if (Camera.main != null) playerCam = Camera.main.transform;
        }

        private void OnDestroy()
        {
            if (rustleClip != null) Destroy(rustleClip);
        }

        private void Update()
        {
            if (done || retreating) return;
            if (Time.time < armedAtTime) return;

            if (playerCam == null && Camera.main != null) playerCam = Camera.main.transform;
            if (playerCam == null) return;

            Vector3 toMe = transform.position + Vector3.up * 1.25f - playerCam.position;
            float dist = toMe.magnitude;

            // Suave giro mirando al jugador mientras permanece inmóvil observándolo
            Vector3 flatToPlayer = playerCam.position - transform.position;
            flatToPlayer.y = 0f;
            if (flatToPlayer.sqrMagnitude > 0.1f)
            {
                Quaternion targetRot = Quaternion.LookRotation(flatToPlayer.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 2.5f);
            }

            if (dist <= triggerDistance)
            {
                StartCoroutine(HideBehindCoverRoutine());
                return;
            }

            if (dist < 28f)
            {
                float dot = Vector3.Dot(playerCam.forward, toMe / Mathf.Max(0.01f, dist));
                if (dot >= lookDotThreshold)
                {
                    lookTimer += Time.deltaTime;
                    if (lookTimer >= lookTimeToHide)
                    {
                        StartCoroutine(HideBehindCoverRoutine());
                    }
                }
                else
                {
                    lookTimer = Mathf.Max(0f, lookTimer - Time.deltaTime * 0.6f);
                }
            }
        }

        private IEnumerator HideBehindCoverRoutine()
        {
            retreating = true;
            if (audioSrc != null && rustleClip != null)
            {
                audioSrc.PlayOneShot(rustleClip, 0.72f);
            }

            Vector3 startPos = transform.localPosition;
            Vector3 endPos = peekLocalPosition + hiddenLocalOffset;
            float elapsed = 0f;
            while (elapsed < hideDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / Mathf.Max(0.08f, hideDuration));
                float ease = u * u * (3f - 2f * u);
                transform.localPosition = Vector3.Lerp(startPos, endPos, ease);
                yield return null;
            }

            done = true;
            gameObject.SetActive(false);
        }

        private static AudioClip CreateBranchRustleClip()
        {
            const int sr = 22050;
            const float dur = 0.65f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 661144u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.76f + w * 0.24f;
                float snap = (t > 0.08f && t < 0.16f) ? Mathf.Exp(-(t - 0.08f) * 55f) * w * 0.9f : 0f;
                float brush = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI) * (w * 0.25f + lp * 0.55f);
                data[i] = Mathf.Clamp(brush + snap, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SFX_ExteriorWatcherRustle", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
