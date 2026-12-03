using System.Collections;
using UnityEngine;
using CyclesHell.Camcorder;
using CyclesHell.FX;

namespace CyclesHell.Gameplay
{
    /// <summary>
    /// Evento de susto de un solo uso para un candelabro rústico colgante:
    /// 1) Al acercarse el jugador, se escucha un crujido tenso de cadena/madera (~0.6s) mientras el candelabro se tambalea fuerte.
    /// 2) La cadena se rompe: el candelabro cae físicamente con Rigidbody y gravedad.
    /// 3) Al impactar el suelo: estruendo fuerte de metal, madera y vidrio, lluvia de chispas URP + polvo, CameraShake intenso y luces moribundas.
    /// 4) Anti-atoro: tras asentarse (~2.5s), desactiva colliders sólidos y fija el Rigidbody para no bloquear al jugador ni a Romario.
    /// </summary>
    public class FallingChandelierScare : MonoBehaviour
    {
        [Header("Referencias del Candelabro")]
        [SerializeField] private Transform chandelierBody;
        [SerializeField] private GameObject chainVisualToBreak;
        [SerializeField] private Light[] chandelierLights;
        [SerializeField] private ParticleSystem[] candleFlames;

        [Header("Activación y Temporización")]
        [SerializeField] private float triggerRadius = 3.2f;
        [SerializeField] private float verticalTolerance = 2.6f;
        [SerializeField] private float creakDuration = 0.62f;
        [SerializeField] private float settleDisableDelay = 2.5f;
        [SerializeField] private float shakeIntensity = 0.19f;
        [SerializeField] private float shakeDuration = 0.48f;

        private bool triggered;
        private bool impactDone;
        private Transform playerTransform;
        private AudioClip sfxCreak;
        private AudioClip sfxSnap;
        private AudioClip sfxCrash;

        private void Awake()
        {
            if (chandelierBody == null) chandelierBody = transform;
            if (chandelierLights == null || chandelierLights.Length == 0)
            {
                chandelierLights = chandelierBody.GetComponentsInChildren<Light>(true);
            }
            if (candleFlames == null || candleFlames.Length == 0)
            {
                candleFlames = chandelierBody.GetComponentsInChildren<ParticleSystem>(true);
            }

            sfxCreak = CreateChainCreakClip();
            sfxSnap = CreateChainSnapClip();
            sfxCrash = CreateMetalWoodGlassCrashClip();
        }

        private void OnDestroy()
        {
            if (sfxCreak != null) Destroy(sfxCreak);
            if (sfxSnap != null) Destroy(sfxSnap);
            if (sfxCrash != null) Destroy(sfxCrash);
        }

        private void Update()
        {
            if (triggered) return;

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
                else if (Camera.main != null) playerTransform = Camera.main.transform;
                if (playerTransform == null) return;
            }

            Vector3 refPos = chandelierBody != null ? chandelierBody.position : transform.position;
            Vector3 delta = playerTransform.position - refPos;
            float horizDist = new Vector2(delta.x, delta.z).magnitude;
            if (horizDist <= triggerRadius && Mathf.Abs(delta.y) <= verticalTolerance)
            {
                TriggerFall();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (triggered || other == null) return;
            if (other.CompareTag("Player") || other.GetComponent<CharacterController>() != null || other.GetComponentInParent<CharacterController>() != null)
            {
                TriggerFall();
            }
        }

        public void TriggerFall()
        {
            if (triggered) return;
            triggered = true;
            StartCoroutine(FallSequenceRoutine());
        }

        private IEnumerator FallSequenceRoutine()
        {
            if (chandelierBody == null) yield break;

            // Desactivar balanceo suave normal si existe
            SwayingLamp sway = chandelierBody.GetComponent<SwayingLamp>();
            if (sway != null) sway.enabled = false;

            Play3DClip(sfxCreak, chandelierBody.position, 0.92f, 22f);

            Quaternion startRot = chandelierBody.localRotation;
            Vector3 startPos = chandelierBody.localPosition;
            float[] baseIntensities = new float[chandelierLights.Length];
            for (int i = 0; i < chandelierLights.Length; i++)
            {
                baseIntensities[i] = chandelierLights[i] != null ? chandelierLights[i].intensity : 1f;
            }

            // 1) Crujido tenso + tambaleo violento (~0.62s)
            float t = 0f;
            while (t < creakDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.1f, creakDuration));
                float amp = Mathf.Lerp(4f, 19f, u);
                float wobbleX = Mathf.Sin(t * 36f) * amp;
                float wobbleZ = Mathf.Cos(t * 43f) * amp;
                float dropJolt = u > 0.72f ? -0.09f * ((u - 0.72f) / 0.28f) : 0f;

                chandelierBody.localRotation = startRot * Quaternion.Euler(wobbleX, 0f, wobbleZ);
                chandelierBody.localPosition = startPos + new Vector3(0f, dropJolt, 0f);

                for (int i = 0; i < chandelierLights.Length; i++)
                {
                    if (chandelierLights[i] != null)
                    {
                        float flick = Mathf.PerlinNoise(t * 50f, i * 1.7f) > 0.4f ? 1.25f : 0.25f;
                        chandelierLights[i].intensity = baseIntensities[i] * flick;
                    }
                }
                yield return null;
            }

            // 2) Cadena se rompe + caída física
            if (chainVisualToBreak != null) chainVisualToBreak.SetActive(false);
            Play3DClip(sfxSnap, chandelierBody.position, 0.95f, 24f);

            // Asegurar collider sólido temporal para caer y rebotar en el suelo
            BoxCollider fallCol = chandelierBody.GetComponent<BoxCollider>();
            if (fallCol == null)
            {
                fallCol = chandelierBody.gameObject.AddComponent<BoxCollider>();
                fallCol.center = new Vector3(0f, -0.55f, 0f);
                fallCol.size = new Vector3(0.95f, 0.45f, 0.95f);
            }
            fallCol.isTrigger = false;

            Rigidbody rb = chandelierBody.GetComponent<Rigidbody>();
            if (rb == null) rb = chandelierBody.gameObject.AddComponent<Rigidbody>();
            rb.mass = 18f;
            rb.useGravity = true;
            rb.isKinematic = false;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.angularDamping = 0.65f;
            rb.AddTorque(new Vector3(Random.Range(-18f, 18f), Random.Range(-8f, 8f), Random.Range(-18f, 18f)), ForceMode.Impulse);

            // Esperar impacto contra el suelo (por altura o velocidad)
            float startWorldY = chandelierBody.position.y;
            float fallElapsed = 0f;
            float prevVelY = 0f;
            while (!impactDone && fallElapsed < 1.35f)
            {
                fallElapsed += Time.deltaTime;
                float curVelY = rb.linearVelocity.y;
                if (fallElapsed > 0.18f && (curVelY > prevVelY + 1.8f || (startWorldY - chandelierBody.position.y) > 1.75f && Mathf.Abs(curVelY) < 0.8f))
                {
                    impactDone = true;
                }
                prevVelY = curVelY;
                yield return null;
            }

            // 3) Estruendo fuerte + chispas URP + polvo + CameraShake + luces moribundas
            Vector3 impactPos = chandelierBody.position + Vector3.down * 0.25f;
            Play3DClip(sfxCrash, impactPos, 1.0f, 34f);
            SpawnCrashSparksAndDust(impactPos);

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(shakeIntensity, shakeDuration);
            }

            // Apagar flamas de velas
            for (int i = 0; i < candleFlames.Length; i++)
            {
                if (candleFlames[i] != null) candleFlames[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            // Parpadeo moribundo de las luces del candelabro durante ~1.4s y luego apagado definitivo
            float dieTime = 0f;
            while (dieTime < 1.35f)
            {
                dieTime += Time.deltaTime;
                float decay = 1f - (dieTime / 1.35f);
                bool pulse = Mathf.PerlinNoise(dieTime * 38f, 3.1f) > 0.55f;
                for (int i = 0; i < chandelierLights.Length; i++)
                {
                    if (chandelierLights[i] != null)
                    {
                        chandelierLights[i].intensity = pulse ? baseIntensities[i] * decay * 1.15f : 0f;
                    }
                }
                yield return null;
            }
            for (int i = 0; i < chandelierLights.Length; i++)
            {
                if (chandelierLights[i] != null)
                {
                    chandelierLights[i].intensity = 0f;
                    chandelierLights[i].enabled = false;
                }
            }

            // 4) ANTI-ATORO tras asentarse (~2.5s desde el impacto)
            float waitRemain = Mathf.Max(0.2f, settleDisableDelay - 1.35f);
            yield return new WaitForSeconds(waitRemain);

            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }
            foreach (Collider col in chandelierBody.GetComponentsInChildren<Collider>(true))
            {
                if (!col.isTrigger)
                {
                    col.enabled = false;
                }
            }
        }

        private void SpawnCrashSparksAndDust(Vector3 pos)
        {
            // Lluvia de chispas URP con colisión 3D
            GameObject sparkGo = new GameObject("ChandelierCrash_Sparks");
            sparkGo.transform.position = pos + Vector3.up * 0.15f;
            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.gravityModifier = 1.4f;
            main.maxParticles = 64;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.90f, 0.55f, 1f),
                new Color(1.0f, 0.45f, 0.12f, 1f));
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 45), new ParticleSystem.Burst(0.14f, 15) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.45f;
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.bounce = 0.55f;
            col.dampen = 0.25f;
            var pr = sparkGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.04f;
            pr.lengthScale = 2.0f;
            pr.sharedMaterial = VfxMaterialLibrary.GetSparkAdditiveMaterial();
            ps.Play();
            Destroy(sparkGo, 3.0f);

            // Nube de polvo URP
            GameObject dustGo = new GameObject("ChandelierCrash_Dust");
            dustGo.transform.position = pos + Vector3.up * 0.12f;
            ParticleSystem dps = dustGo.AddComponent<ParticleSystem>();
            dps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var dMain = dps.main;
            dMain.duration = 1.2f;
            dMain.loop = false;
            dMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            dMain.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            dMain.gravityModifier = -0.08f;
            dMain.startColor = new Color(0.72f, 0.68f, 0.62f, 0.42f);
            var dEm = dps.emission;
            dEm.rateOverTime = 0f;
            dEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
            var dShape = dps.shape;
            dShape.shapeType = ParticleSystemShapeType.Circle;
            dShape.radius = 0.65f;
            var dPr = dustGo.GetComponent<ParticleSystemRenderer>();
            dPr.sharedMaterial = VfxMaterialLibrary.GetDustTransparentMaterial();
            dps.Play();
            Destroy(dustGo, 4.0f);
        }

        private static void Play3DClip(AudioClip clip, Vector3 pos, float volume, float maxDist)
        {
            if (clip == null) return;
            GameObject go = new GameObject("SFX_ChandelierTemp");
            go.transform.position = pos;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 2.5f;
            src.maxDistance = maxDist;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.25f);
        }

        private static AudioClip CreateChainCreakClip()
        {
            const int sr = 22050;
            const float dur = 0.68f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 334455u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float env = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                float woodGroan = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(145f, 240f, t / dur) * t + Mathf.Sin(t * 28f) * 1.4f) * 0.42f;
                float metalStrain = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(780f, 1180f, t / dur) * t) * 0.18f * (0.5f + 0.5f * Mathf.Sin(t * 42f));
                float rattle = w * 0.20f * Mathf.Abs(Mathf.Sin(t * 24f));
                data[i] = Mathf.Clamp((woodGroan + metalStrain + rattle) * env, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_ChandelierCreak", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateChainSnapClip()
        {
            const int sr = 22050;
            const float dur = 0.32f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 998811u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float snap = Mathf.Exp(-t * 48f) * (w * 0.85f + Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.55f);
                float ring = Mathf.Exp(-t * 14f) * Mathf.Sin(2f * Mathf.PI * 2450f * t) * 0.30f;
                data[i] = Mathf.Clamp(snap + ring, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_ChainSnap", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateMetalWoodGlassCrashClip()
        {
            const int sr = 22050;
            const float dur = 1.65f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 776655u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.72f + w * 0.28f;

                // Impacto pesado de madera y metal
                float boom = Mathf.Exp(-t * 7.5f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 34f, Mathf.Min(1f, t * 4f)) * t) * 0.90f;
                // Clang metálico inarmónico
                float clang = Mathf.Exp(-t * 4.8f) * (Mathf.Sin(2f * Mathf.PI * 380f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 612f * t) * 0.20f + Mathf.Sin(2f * Mathf.PI * 945f * t) * 0.16f);
                // Vidrios y escombros rebotando
                float glass = Mathf.Exp(-t * 3.2f) * w * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 58f)));
                float secondaryBounce = (t > 0.26f) ? Mathf.Exp(-(t - 0.26f) * 10f) * (lp * 0.65f + Mathf.Sin(2f * Mathf.PI * 490f * t) * 0.22f) : 0f;
                data[i] = Mathf.Clamp(boom + clang + glass * 0.55f + secondaryBounce, -0.98f, 0.98f);
            }
            AudioClip c = AudioClip.Create("SFX_ChandelierCrash", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
