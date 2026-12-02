using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using CyclesHell.Camcorder;

namespace CyclesHell.FX
{
    public enum DestructibleMaterialType
    {
        Wood,
        ConcreteOrCrate,
        Glass
    }

    /// <summary>
    /// Componente reutilizable de destrucción física real para Cycle's Hell (Unity 6 + URP).
    /// - Oculta al instante la malla intacta, colliders y NavMeshObstacle principal.
    /// - Genera de 8 a 14 fragmentos físicos reales con Rigidbody, BoxCollider y material URP envejecido.
    /// - Ignora colisiones con Player (CharacterController) y Enemigos desde el frame 0, congela los
    ///   Rigidbodies a isKinematic y desactiva colliders de fragmentos tras unos segundos para cero atoro y altos FPS.
    /// </summary>
    public class DestructibleProp : MonoBehaviour
    {
        [Header("Tipo y Visuales")]
        [SerializeField] private DestructibleMaterialType materialType = DestructibleMaterialType.Wood;
        [SerializeField] private GameObject intactRoot;
        [SerializeField] private Material shardMaterialOverride;
        [SerializeField] private Material dustParticleMaterial;
        [SerializeField] private Material sparkParticleMaterial;

        [Header("Fragmentos Físicos")]
        [SerializeField] private int minShards = 9;
        [SerializeField] private int maxShards = 14;
        [SerializeField] private Vector3 spawnVolumeSize = new Vector3(1.4f, 1.8f, 0.25f);
        [SerializeField] private Vector3 spawnVolumeOffset = new Vector3(0f, 1.0f, 0f);
        [SerializeField] private float explosionForce = 5.2f;
        [SerializeField] private float directionalBoost = 4.2f;
        [SerializeField] private float explosionRadius = 2.8f;
        [SerializeField] private float upwardModifier = 0.45f;
        [SerializeField] private float randomTorque = 8.5f;

        [Header("Optimización y Anti-Atoro")]
        [SerializeField] private float disableShardCollidersDelay = 2.0f;
        [SerializeField] private float freezeShardsDelay = 5.5f;

        [Header("Feedback (Cámara y Audio 3D)")]
        [SerializeField] private AudioClip customBreakClip;
        [SerializeField] private float breakVolume = 0.88f;
        [SerializeField] private float cameraShakeRadius = 11.5f;
        [SerializeField] private float cameraShakeIntensity = 0.14f;
        [SerializeField] private float cameraShakeDuration = 0.28f;

        [Header("Trigger Opcional")]
        [SerializeField] private bool breakOnPlayerTrigger = false;

        private bool isBroken;
        private AudioClip generatedBreakClip;

        public bool IsBroken => isBroken;

        private void OnDestroy()
        {
            if (generatedBreakClip != null) Destroy(generatedBreakClip);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!breakOnPlayerTrigger || isBroken || other == null) return;
            bool isPlayer = other.GetComponent<CharacterController>() != null ||
                            other.GetComponentInParent<CharacterController>() != null ||
                            other.CompareTag("Player");
            if (isPlayer)
            {
                Vector3 dir = (transform.position - other.transform.position).normalized;
                Break(other.transform.position, dir, extraSparks: false);
            }
        }

        public void Break(Vector3 impactOrigin, Vector3 impactDirection, bool extraSparks = false)
        {
            if (isBroken) return;
            isBroken = true;

            Vector3 center = transform.TransformPoint(spawnVolumeOffset);
            Vector3 pushDir = impactDirection.sqrMagnitude > 0.001f ? impactDirection.normalized : transform.forward;

            // 1. Desactivar inmediatamente malla intacta, colliders y NavMeshObstacle
            foreach (NavMeshObstacle obs in GetComponentsInChildren<NavMeshObstacle>(true))
            {
                if (obs != null) obs.enabled = false;
            }
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
            {
                if (col != null) col.enabled = false;
            }

            if (intactRoot != null && intactRoot != gameObject)
            {
                intactRoot.SetActive(false);
            }
            else
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null) r.enabled = false;
                }
            }
            Physics.SyncTransforms();

            // 2. Generar fragmentos físicos reales ignorando colisiones con jugador y enemigos
            List<Rigidbody> spawnedBodies = new List<Rigidbody>();
            List<Collider> spawnedCols = new List<Collider>();
            SpawnPhysicalShards(center, impactOrigin, pushDir, spawnedBodies, spawnedCols);

            // 3. Partículas de polvo/astillas (+ chispas opcionales si rompe con motosierra o vidrio eléctrico)
            SpawnBreakParticles(center, pushDir, extraSparks);

            // 4. CameraShake si el jugador está cerca
            TriggerProximityCameraShake(center);

            // 5. Audio 3D de rotura
            PlayBreakSound(center);

            // 6. Corrutina de limpieza/congelado para rendimiento estable y cero bloqueo
            if (gameObject.activeInHierarchy)
            {
                StartCoroutine(SettleAndFreezeShardsRoutine(spawnedBodies, spawnedCols));
            }
        }

        private void SpawnPhysicalShards(
            Vector3 center,
            Vector3 impactOrigin,
            Vector3 pushDir,
            List<Rigidbody> outBodies,
            List<Collider> outCols)
        {
            int count = Random.Range(Mathf.Max(6, minShards), Mathf.Max(minShards + 1, maxShards + 1));
            Material shardMat = shardMaterialOverride != null ? shardMaterialOverride : GetDefaultShardMaterial();

            // Recolectar colliders de jugador y enemigos para ignorar colisiones desde el frame 0
            List<Collider> actorCols = new List<Collider>();
            foreach (CharacterController cc in FindObjectsByType<CharacterController>())
            {
                if (cc != null) actorCols.Add(cc);
            }
            foreach (NavMeshAgent agent in FindObjectsByType<NavMeshAgent>())
            {
                if (agent == null) continue;
                foreach (Collider c in agent.GetComponentsInChildren<Collider>(true))
                {
                    if (c != null) actorCols.Add(c);
                }
            }

            GameObject container = new GameObject($"{name}_Shards");
            container.transform.position = center;

            for (int i = 0; i < count; i++)
            {
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = $"Shard_{i:D2}";
                shard.transform.SetParent(container.transform, true);

                Vector3 localJitter = new Vector3(
                    Random.Range(-spawnVolumeSize.x * 0.45f, spawnVolumeSize.x * 0.45f),
                    Random.Range(-spawnVolumeSize.y * 0.42f, spawnVolumeSize.y * 0.42f),
                    Random.Range(-spawnVolumeSize.z * 0.45f, spawnVolumeSize.z * 0.45f));

                shard.transform.position = transform.TransformPoint(spawnVolumeOffset + localJitter);
                shard.transform.rotation = Random.rotation;
                shard.transform.localScale = GetRandomShardScale();

                Renderer mr = shard.GetComponent<Renderer>();
                if (mr != null && shardMat != null)
                {
                    mr.sharedMaterial = shardMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                BoxCollider bc = shard.GetComponent<BoxCollider>();
                if (bc != null)
                {
                    for (int a = 0; a < actorCols.Count; a++)
                    {
                        if (actorCols[a] != null)
                        {
                            Physics.IgnoreCollision(bc, actorCols[a], true);
                        }
                    }
                    outCols.Add(bc);
                }

                Rigidbody rb = shard.AddComponent<Rigidbody>();
                rb.mass = materialType == DestructibleMaterialType.Glass ? 0.25f : 0.75f;
                rb.linearDamping = 0.35f;
                rb.angularDamping = 0.5f;
                rb.interpolation = RigidbodyInterpolation.None;

                Vector3 expCenter = impactOrigin + (-pushDir * 0.35f);
                rb.AddExplosionForce(explosionForce, expCenter, explosionRadius, upwardModifier, ForceMode.Impulse);
                rb.AddForce((pushDir + Vector3.up * Random.Range(0.08f, 0.35f)) * (directionalBoost * Random.Range(0.75f, 1.35f)), ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * randomTorque, ForceMode.Impulse);

                outBodies.Add(rb);
            }
        }

        private Vector3 GetRandomShardScale()
        {
            switch (materialType)
            {
                case DestructibleMaterialType.Wood:
                    return new Vector3(
                        Random.Range(0.06f, 0.14f),
                        Random.Range(0.03f, 0.06f),
                        Random.Range(0.32f, 0.78f));
                case DestructibleMaterialType.Glass:
                    return new Vector3(
                        Random.Range(0.04f, 0.13f),
                        Random.Range(0.01f, 0.025f),
                        Random.Range(0.05f, 0.15f));
                default:
                    return new Vector3(
                        Random.Range(0.10f, 0.24f),
                        Random.Range(0.08f, 0.18f),
                        Random.Range(0.10f, 0.24f));
            }
        }

        private Material GetDefaultShardMaterial()
        {
            switch (materialType)
            {
                case DestructibleMaterialType.Glass: return VfxMaterialLibrary.GetGlassShardMaterial();
                case DestructibleMaterialType.ConcreteOrCrate: return VfxMaterialLibrary.GetConcreteShardMaterial();
                default: return VfxMaterialLibrary.GetWoodShardMaterial();
            }
        }

        private void SpawnBreakParticles(Vector3 center, Vector3 pushDir, bool extraSparks)
        {
            // Nube de polvo/astillas en URP
            GameObject dustGo = new GameObject($"{name}_BreakDustVFX");
            dustGo.transform.position = center;
            dustGo.transform.rotation = Quaternion.LookRotation(pushDir);

            ParticleSystem ps = dustGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.8f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.78f);
            main.gravityModifier = 0.12f;
            main.maxParticles = 40;
            main.startColor = materialType == DestructibleMaterialType.Glass
                ? new Color(0.82f, 0.88f, 0.90f, 0.42f)
                : new Color(0.55f, 0.48f, 0.40f, 0.50f);

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(spawnVolumeSize.x * 0.7f, spawnVolumeSize.y * 0.6f, 0.3f);

            var colorLife = ps.colorOverLifetime;
            colorLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) });
            colorLife.color = grad;

            var pr = dustGo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = dustParticleMaterial != null ? dustParticleMaterial : VfxMaterialLibrary.GetDustTransparentMaterial();
            ps.Play();
            Destroy(dustGo, 3.0f);

            if (extraSparks)
            {
                SpawnSparkBurst(center, pushDir);
            }
        }

        private void SpawnSparkBurst(Vector3 center, Vector3 pushDir)
        {
            GameObject sparkGo = new GameObject($"{name}_BreakSparksVFX");
            sparkGo.transform.position = center;
            sparkGo.transform.rotation = Quaternion.LookRotation(pushDir);

            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 7.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.gravityModifier = 1.35f;
            main.maxParticles = 48;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.85f, 0.35f, 1f),
                new Color(1.0f, 0.42f, 0.08f, 1f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 36f;
            shape.radius = 0.25f;

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.bounce = 0.55f;
            collision.dampen = 0.25f;

            var pr = sparkGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.04f;
            pr.lengthScale = 2.0f;
            pr.sharedMaterial = sparkParticleMaterial != null ? sparkParticleMaterial : VfxMaterialLibrary.GetSparkAdditiveMaterial();
            ps.Play();
            Destroy(sparkGo, 2.5f);
        }

        private void TriggerProximityCameraShake(Vector3 center)
        {
            if (CameraShake.Instance == null || cameraShakeIntensity <= 0f) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            float dist = Vector3.Distance(cam.transform.position, center);
            if (dist > cameraShakeRadius) return;
            float falloff = 1f - Mathf.Clamp01(dist / cameraShakeRadius);
            CameraShake.Instance.Shake(cameraShakeIntensity * (0.35f + 0.65f * falloff), cameraShakeDuration);
        }

        private void PlayBreakSound(Vector3 center)
        {
            AudioClip clip = customBreakClip;
            if (clip == null)
            {
                generatedBreakClip = CreateProceduralBreakClip(materialType);
                clip = generatedBreakClip;
            }
            if (clip == null) return;

            GameObject audioGo = new GameObject($"{name}_BreakAudio");
            audioGo.transform.position = center;
            AudioSource src = audioGo.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 3.0f;
            src.maxDistance = 32f;
            src.volume = breakVolume;
            src.pitch = Random.Range(0.92f, 1.08f);
            src.Play();
            Destroy(audioGo, clip.length + 0.35f);
        }

        private IEnumerator SettleAndFreezeShardsRoutine(List<Rigidbody> bodies, List<Collider> cols)
        {
            float freezeAt = Mathf.Max(disableShardCollidersDelay, freezeShardsDelay);
            yield return new WaitForSeconds(freezeAt);

            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] != null)
                {
                    bodies[i].linearVelocity = Vector3.zero;
                    bodies[i].angularVelocity = Vector3.zero;
                    bodies[i].isKinematic = true;
                }
            }

            for (int i = 0; i < cols.Count; i++)
            {
                if (cols[i] != null)
                {
                    cols[i].enabled = false;
                }
            }
        }

        private static AudioClip CreateProceduralBreakClip(DestructibleMaterialType matType)
        {
            const int sr = 22050;
            float dur = matType == DestructibleMaterialType.Glass ? 0.95f : 0.85f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = (uint)(matType == DestructibleMaterialType.Glass ? 445566u : 991122u);
            float lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;

                if (matType == DestructibleMaterialType.Glass)
                {
                    float pop = Mathf.Exp(-t * 36f) * w * 0.9f;
                    float tinkle = (Mathf.Sin(2f * Mathf.PI * 2450f * t) * 0.25f +
                                    Mathf.Sin(2f * Mathf.PI * 3680f * t) * 0.22f +
                                    Mathf.Sin(2f * Mathf.PI * 5120f * t) * 0.16f) * Mathf.Exp(-t * 6.5f) * (0.4f + 0.6f * Mathf.Abs(w));
                    float scatter = (t > 0.12f) ? Mathf.Exp(-(t - 0.12f) * 4.5f) * w * 0.22f * Mathf.Sin(2f * Mathf.PI * 4100f * t) : 0f;
                    data[i] = Mathf.Clamp(pop + tinkle + scatter, -0.96f, 0.96f);
                }
                else
                {
                    lp = lp * 0.72f + w * 0.28f;
                    float crunch1 = Mathf.Exp(-t * 16f) * (Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.82f + w * 0.68f);
                    float crack2 = (t > 0.08f) ? Mathf.Exp(-(t - 0.08f) * 24f) * (lp * 0.85f + w * 0.45f) : 0f;
                    float splinter = (t > 0.18f) ? Mathf.Exp(-(t - 0.18f) * 9f) * lp * 0.42f : 0f;
                    data[i] = Mathf.Clamp(crunch1 + crack2 + splinter, -0.96f, 0.96f);
                }
            }

            AudioClip c = AudioClip.Create($"Procedural_Break_{matType}", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
