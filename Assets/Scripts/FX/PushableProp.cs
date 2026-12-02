using UnityEngine;
using CyclesHell.AI;

namespace CyclesHell.FX
{
    /// <summary>
    /// Prop decorativo ligero empujable con Rigidbody, buena fricción y sonido sutil de impacto 3D.
    /// Reacciona tanto al CharacterController (via ApplyPush) como a enemigos embistiendo cerca.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PushableProp : MonoBehaviour
    {
        [SerializeField] private bool metallicSound = false;
        [SerializeField] private float minImpactSpeed = 0.85f;
        [SerializeField] private float impactVolume = 0.38f;
        [SerializeField] private float enemyKnockRadius = 1.25f;
        [SerializeField] private float enemyKnockForce = 4.0f;

        private Rigidbody rb;
        private AudioSource audioSrc;
        private AudioClip thudClip;
        private float lastSoundTime = -10f;
        private float startupGraceTime;
        private EnemyAI[] cachedEnemies;
        private float enemyCheckTimer;

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(rb.mass, 1.2f, 5.0f);
            rb.linearDamping = Mathf.Max(rb.linearDamping, 0.85f);
            rb.angularDamping = Mathf.Max(rb.angularDamping, 1.25f);
            startupGraceTime = Time.time + 0.75f;

            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.loop = false;
            audioSrc.spatialBlend = 1f;
            audioSrc.rolloffMode = AudioRolloffMode.Logarithmic;
            audioSrc.minDistance = 1.5f;
            audioSrc.maxDistance = 16f;
            thudClip = CreateThudClip(metallicSound);
        }

        private void OnDestroy()
        {
            if (thudClip != null) Destroy(thudClip);
        }

        private void Start()
        {
            cachedEnemies = FindObjectsByType<EnemyAI>();
        }

        private void Update()
        {
            if (rb == null || rb.isKinematic) return;
            enemyCheckTimer -= Time.deltaTime;
            if (enemyCheckTimer > 0f) return;
            enemyCheckTimer = 0.16f;

            if (cachedEnemies == null || cachedEnemies.Length == 0) return;

            float rSqr = enemyKnockRadius * enemyKnockRadius;
            for (int i = 0; i < cachedEnemies.Length; i++)
            {
                EnemyAI e = cachedEnemies[i];
                if (e == null || !e.gameObject.activeInHierarchy || !e.IsChasing) continue;

                Vector3 diff = transform.position - e.transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSqr && diff.sqrMagnitude > 0.001f)
                {
                    Vector3 impulse = (diff.normalized + Vector3.up * 0.28f) * enemyKnockForce;
                    rb.AddForce(impulse, ForceMode.Impulse);
                    rb.AddTorque(Random.insideUnitSphere * 2.5f, ForceMode.Impulse);
                }
            }
        }

        public void ApplyPlayerPush(Vector3 pushDir, float strength)
        {
            if (rb == null || rb.isKinematic) return;
            Vector3 dir = new Vector3(pushDir.x, 0.08f, pushDir.z).normalized;
            rb.AddForce(dir * strength, ForceMode.Impulse);
            rb.AddTorque(Vector3.Cross(Vector3.up, dir) * (strength * 0.35f), ForceMode.Impulse);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (Time.time < startupGraceTime || Time.time - lastSoundTime < 0.22f) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < minImpactSpeed) return;

            lastSoundTime = Time.time;
            if (audioSrc != null && thudClip != null)
            {
                float vol = Mathf.Clamp01((speed - minImpactSpeed) / 4.5f) * impactVolume;
                audioSrc.pitch = Random.Range(0.88f, 1.14f);
                audioSrc.PlayOneShot(thudClip, Mathf.Max(0.08f, vol));
            }
        }

        private static AudioClip CreateThudClip(bool metallic)
        {
            const int sr = 22050;
            const float dur = 0.28f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = metallic ? 314159u : 271828u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.80f + w * 0.20f;
                if (metallic)
                {
                    float ring = (Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.45f +
                                  Mathf.Sin(2f * Mathf.PI * 845f * t) * 0.30f) * Mathf.Exp(-t * 14f);
                    float hit = Mathf.Exp(-t * 36f) * w * 0.5f;
                    data[i] = Mathf.Clamp(ring + hit, -0.9f, 0.9f);
                }
                else
                {
                    float body = Mathf.Sin(2f * Mathf.PI * 105f * t) * Mathf.Exp(-t * 22f) * 0.7f;
                    float tap = Mathf.Exp(-t * 30f) * lp * 0.65f;
                    data[i] = Mathf.Clamp(body + tap, -0.9f, 0.9f);
                }
            }
            AudioClip c = AudioClip.Create(metallic ? "Procedural_PropMetalHit" : "Procedural_PropWoodHit", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
