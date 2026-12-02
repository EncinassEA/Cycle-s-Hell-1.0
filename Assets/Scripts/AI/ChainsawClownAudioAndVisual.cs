using UnityEngine;

namespace CyclesHell.AI
{
    /// <summary>
    /// Audio 3D y vibración/pose visual de la motosierra para "Payaso_Motosierra".
    /// - Ralentí grave y sucio al patrullar/investigar.
    /// - Rugido acelerado y agresivo al perseguir o atacar.
    /// - Incluye campos públicos en el Inspector (idleChainsawClip, chaseChainsawClip) para arrastrar audios .wav reales;
    ///   si están vacíos, genera sonidos procedurales realistas de motor de 2 tiempos (cero NullReferenceException).
    /// </summary>
    public class ChainsawClownAudioAndVisual : MonoBehaviour
    {
        [Header("Audios Opcionales (.wav reales si deseas reemplazar el procedural)")]
        public AudioClip idleChainsawClip;
        public AudioClip chaseChainsawClip;

        [Header("Referencias")]
        [SerializeField] private EnemyAI enemyAI;
        [SerializeField] private Transform chainsawRoot;
        [SerializeField] private Transform chainsawChainVisual;
        [SerializeField] private Transform rightArmPivot;

        [Header("VFX Chispas de Motosierra (URP)")]
        [SerializeField] private ParticleSystem chainsawSparks;
        [SerializeField] private Light chainsawSparkLight;
        [SerializeField] private float sparkLightBaseIntensity = 1.45f;

        [Header("Volumen y Alcance 3D")]
        [SerializeField] private float minDistance3D = 3.0f;
        [SerializeField] private float maxDistance3D = 36.0f;
        [SerializeField] private float idleVolume = 0.52f;
        [SerializeField] private float chaseVolume = 0.88f;

        private AudioSource idleSource;
        private AudioSource chaseSource;
        private AudioClip genIdleClip;
        private AudioClip genChaseClip;

        private Vector3 baseChainsawLocalPos;
        private Vector3 baseChainLocalPos;
        private float blendChase;

        private void Awake()
        {
            if (enemyAI == null) enemyAI = GetComponent<EnemyAI>();
            if (chainsawRoot != null) baseChainsawLocalPos = chainsawRoot.localPosition;
            if (chainsawChainVisual != null) baseChainLocalPos = chainsawChainVisual.localPosition;

            idleSource = Create3DSource("Chainsaw_IdleAudio", idleChainsawClip ?? (genIdleClip = CreateChainsawIdleClip()));
            chaseSource = Create3DSource("Chainsaw_ChaseAudio", chaseChainsawClip ?? (genChaseClip = CreateChainsawChaseClip()));
        }

        private void OnDestroy()
        {
            if (genIdleClip != null) Destroy(genIdleClip);
            if (genChaseClip != null) Destroy(genChaseClip);
        }

        private void Start()
        {
            if (idleSource != null && !idleSource.isPlaying) idleSource.Play();
            if (chaseSource != null && !chaseSource.isPlaying) chaseSource.Play();
        }

        private void Update()
        {
            bool muted = Time.timeScale <= 0.001f || (enemyAI != null && enemyAI.IsDormant);
            if (muted)
            {
                if (idleSource != null) idleSource.volume = 0f;
                if (chaseSource != null) chaseSource.volume = 0f;
                UpdateChainsawSparks(false);
                return;
            }

            EnemyState state = enemyAI != null ? enemyAI.CurrentState : EnemyState.Patrol;
            float targetChase = (state == EnemyState.Chase || state == EnemyState.Attack)
                ? 1f
                : (state == EnemyState.Investigate ? 0.35f : 0f);

            float dt = Time.deltaTime;
            blendChase = Mathf.Lerp(blendChase, targetChase, 1f - Mathf.Exp(-4.5f * dt));

            if (idleSource != null)
            {
                idleSource.volume = Mathf.Lerp(idleVolume, idleVolume * 0.25f, blendChase);
                idleSource.pitch = state == EnemyState.Flee ? 0.82f : Mathf.Lerp(0.95f, 1.18f, blendChase);
            }

            if (chaseSource != null)
            {
                float fleeMult = state == EnemyState.Flee ? 0.15f : 1f;
                chaseSource.volume = blendChase * chaseVolume * fleeMult;
                chaseSource.pitch = Mathf.Lerp(0.92f, 1.18f, blendChase) + Mathf.Sin(Time.time * 17f) * 0.04f;
            }

            // Vibración visual de la motosierra y cadena
            float vibAmp = Mathf.Lerp(0.004f, 0.015f, blendChase);
            float vibFreq = Mathf.Lerp(32f, 68f, blendChase);
            if (chainsawRoot != null)
            {
                Vector3 jitter = new Vector3(
                    Mathf.Sin(Time.time * vibFreq) * vibAmp,
                    Mathf.Cos(Time.time * vibFreq * 1.3f) * vibAmp,
                    0f);
                chainsawRoot.localPosition = baseChainsawLocalPos + jitter;
            }

            if (chainsawChainVisual != null)
            {
                float chainJitter = Mathf.Sin(Time.time * vibFreq * 1.8f) * (vibAmp * 1.4f);
                chainsawChainVisual.localPosition = baseChainLocalPos + new Vector3(0f, chainJitter, chainJitter);
            }

            // Al perseguir/atacar levanta el brazo derecho con la motosierra al frente
            if (rightArmPivot != null && blendChase > 0.08f)
            {
                float holdPitch = Mathf.Lerp(0f, -68f, blendChase);
                float slashOsc = (state == EnemyState.Attack) ? Mathf.Sin(Time.time * 24f) * 18f : Mathf.Sin(Time.time * 7f) * 5f;
                rightArmPivot.localRotation = Quaternion.Euler(holdPitch + slashOsc, -8f * blendChase, -6f);
            }

            UpdateChainsawSparks(state == EnemyState.Chase || state == EnemyState.Attack);
        }

        private void UpdateChainsawSparks(bool active)
        {
            if (chainsawSparks != null)
            {
                var em = chainsawSparks.emission;
                if (em.enabled != active) em.enabled = active;
                if (active && !chainsawSparks.isPlaying) chainsawSparks.Play();
            }

            if (chainsawSparkLight != null)
            {
                if (!active)
                {
                    if (chainsawSparkLight.enabled) chainsawSparkLight.enabled = false;
                }
                else
                {
                    chainsawSparkLight.enabled = true;
                    float flick = Mathf.PerlinNoise(Time.time * 38f, 0.7f);
                    chainsawSparkLight.intensity = sparkLightBaseIntensity * (flick > 0.35f ? Mathf.Lerp(0.45f, 1.35f, flick) : 0.15f);
                }
            }
        }

        private AudioSource Create3DSource(string childName, AudioClip clip)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.35f, 1.25f, 0.4f);
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDistance3D;
            src.maxDistance = maxDistance3D;
            src.volume = 0f;
            return src;
        }

        private static AudioClip CreateChainsawIdleClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 135791u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Motor 2 tiempos en ralentí irregular (~18-24 Hz pulsos de combustión)
                float putt = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * 19f * t + Mathf.Sin(2f * Mathf.PI * 3.5f * t) * 1.1f);
                float engine = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 57f * t)) * 0.28f +
                               Mathf.Sin(2f * Mathf.PI * 114f * t) * 0.22f +
                               Mathf.Sin(2f * Mathf.PI * 38f * t) * 0.25f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.78f + w * 0.22f;
                data[i] = Mathf.Clamp((engine + lp * 0.35f) * putt * 0.85f, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("Procedural_ChainsawIdle", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateChainsawChaseClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 975319u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Rugido agudo de aceleración irregular de motosierra
                float revMod = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 2.5f * t);
                float f = Mathf.Lerp(145f, 220f, revMod);
                float saw = (2f * ((t * f) % 1f) - 1f) * 0.42f +
                            Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * 1.5f * t)) * 0.24f +
                            Mathf.Sin(2f * Mathf.PI * 75f * t) * 0.20f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.55f + w * 0.45f;
                data[i] = Mathf.Clamp((saw + lp * 0.42f) * 0.88f, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("Procedural_ChainsawChase", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
