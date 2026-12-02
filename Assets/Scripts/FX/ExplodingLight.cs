using System.Collections;
using UnityEngine;
using CyclesHell.AI;
using CyclesHell.Camcorder;

namespace CyclesHell.FX
{
    /// <summary>
    /// Foco fluorescente / lámpara con vidrio explosivo (evento de un solo uso por pasillo).
    /// Al acercarse el jugador o durante una persecución:
    /// 1. Destello eléctrico intenso con chisporroteo.
    /// 2. Estalla en vidrios físicos y lluvia de chispas rebotando en el suelo (Collision World en URP).
    /// 3. Se apaga permanentemente dejando ese tramo a oscuras.
    /// </summary>
    public class ExplodingLight : MonoBehaviour
    {
        [Header("Referencias de Lámpara")]
        [SerializeField] private Light targetLight;
        [SerializeField] private Renderer bulbRenderer;
        [SerializeField] private DestructibleProp glassDestructible;
        [SerializeField] private Material sparkParticleMaterial;

        [Header("Comportamiento")]
        [SerializeField] private float flareDuration = 0.18f;
        [SerializeField] private float flareIntensityMultiplier = 3.8f;
        [SerializeField] private float shakeRadius = 10f;
        [SerializeField] private float shakeIntensity = 0.11f;
        [SerializeField] private bool triggerOnPlayer = true;
        [SerializeField] private bool triggerOnChasingEnemy = true;

        private bool hasExploded;
        private AudioClip shortCircuitClip;

        private void Awake()
        {
            if (targetLight == null) targetLight = GetComponentInChildren<Light>();
            if (glassDestructible == null) glassDestructible = GetComponent<DestructibleProp>();
            shortCircuitClip = CreateShortCircuitClip();
        }

        private void OnDestroy()
        {
            if (shortCircuitClip != null) Destroy(shortCircuitClip);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (hasExploded || other == null) return;

            bool isPlayer = triggerOnPlayer && (
                other.GetComponent<CharacterController>() != null ||
                other.GetComponentInParent<CharacterController>() != null ||
                other.CompareTag("Player"));

            bool isEnemy = false;
            if (!isPlayer && triggerOnChasingEnemy)
            {
                EnemyAI ai = other.GetComponentInParent<EnemyAI>();
                isEnemy = ai != null && ai.IsChasing;
            }

            if (isPlayer || isEnemy)
            {
                TriggerExplosion();
            }
        }

        public void TriggerExplosion()
        {
            if (hasExploded) return;
            hasExploded = true;
            StartCoroutine(ExplodeRoutine());
        }

        private IEnumerator ExplodeRoutine()
        {
            Vector3 lampPos = targetLight != null ? targetLight.transform.position : transform.position;
            float baseIntensity = targetLight != null ? targetLight.intensity : 1.5f;

            // Audio 3D de cortocircuito + estallido de foco
            if (shortCircuitClip != null)
            {
                GameObject audioGo = new GameObject($"{name}_ShortCircuitSFX");
                audioGo.transform.position = lampPos;
                AudioSource src = audioGo.AddComponent<AudioSource>();
                src.clip = shortCircuitClip;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 3f;
                src.maxDistance = 30f;
                src.volume = 0.90f;
                src.Play();
                Destroy(audioGo, shortCircuitClip.length + 0.3f);
            }

            // Destello intenso rápido antes de estallar
            float t = 0f;
            while (t < flareDuration)
            {
                t += Time.deltaTime;
                if (targetLight != null)
                {
                    float flick = Mathf.PerlinNoise(Time.time * 65f, 0.2f) > 0.35f ? flareIntensityMultiplier : 0.4f;
                    targetLight.enabled = true;
                    targetLight.intensity = baseIntensity * flick;
                }
                yield return null;
            }

            // Apagar foco y emisión
            if (targetLight != null)
            {
                targetLight.intensity = 0f;
                targetLight.enabled = false;
            }

            if (bulbRenderer != null)
            {
                Material mat = bulbRenderer.material;
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", new Color(0.10f, 0.11f, 0.12f, 1f));
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }

            // Lluvia de chispas físicas con colisión World
            SpawnSparkShower(lampPos);

            // Fragmentos de vidrio cayendo
            if (glassDestructible != null)
            {
                glassDestructible.Break(lampPos, Vector3.down, extraSparks: false);
            }

            // Sacudida sutil si el jugador está cerca
            if (CameraShake.Instance != null && Camera.main != null)
            {
                float dist = Vector3.Distance(Camera.main.transform.position, lampPos);
                if (dist <= shakeRadius)
                {
                    float k = 1f - Mathf.Clamp01(dist / shakeRadius);
                    CameraShake.Instance.Shake(shakeIntensity * (0.4f + 0.6f * k), 0.24f);
                }
            }
        }

        private void SpawnSparkShower(Vector3 origin)
        {
            GameObject go = new GameObject($"{name}_ElectricSparks");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.65f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.gravityModifier = 1.45f;
            main.maxParticles = 64;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.94f, 0.65f, 1f),
                new Color(1.0f, 0.52f, 0.15f, 1f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.0f, 40),
                new ParticleSystem.Burst(0.18f, 14)
            });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.22f;

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.bounce = 0.62f;
            collision.dampen = 0.22f;
            collision.lifetimeLoss = 0.08f;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.045f;
            pr.lengthScale = 2.2f;
            pr.sharedMaterial = sparkParticleMaterial != null ? sparkParticleMaterial : VfxMaterialLibrary.GetSparkAdditiveMaterial();

            ps.Play();
            Destroy(go, 3.2f);
        }

        private static AudioClip CreateShortCircuitClip()
        {
            const int sr = 22050;
            const float dur = 1.05f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 612345u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;

                float buzz = (t < 0.20f) ? (Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.4f + w * 0.35f) : 0f;
                float tb = t - 0.18f;
                float pop = (tb >= 0f) ? Mathf.Exp(-tb * 24f) * (w * 0.92f + Mathf.Sin(2f * Mathf.PI * 180f * tb) * 0.55f) : 0f;
                float crackle = (tb > 0.03f) ? Mathf.Exp(-tb * 5.2f) * w * (Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 3400f * tb)) * 0.35f) : 0f;
                data[i] = Mathf.Clamp(buzz + pop + crackle, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("Procedural_ShortCircuitPop", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
