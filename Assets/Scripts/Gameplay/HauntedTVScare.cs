using System.Collections;
using UnityEngine;
using CyclesHell.Audio;
using CyclesHell.Camcorder;
using CyclesHell.FX;
using CyclesHell.Interaction;

namespace CyclesHell.Gameplay
{
    /// <summary>
    /// Televisor CRT antiguo interactivo ([E] mediante IInteractable / Nuevo Input System):
    /// - Mantiene su pantalla de interferencia animada en tiempo real ("SIN SEÑAL" con rayas, luz fría parpadeante y zumbido 3D) esperando al jugador.
    /// - Al apuntarle de cerca muestra "[E] Apagar televisor".
    /// - Al presionar [E] (un solo uso):
    ///   1) Suena un clic seco de botón mecánico.
    ///   2) La estática se dispara brevemente y aparece el rostro perturbador (~0.45s) + golpe sonoro.
    ///   3) Inmediatamente la TV truena y explota con chispas físicas URP rebotando, humo oscuro, CameraShake y queda rota/apagada definitivamente.
    /// </summary>
    public class HauntedTVScare : MonoBehaviour, IInteractable
    {
        [Header("Referencias de la TV")]
        [SerializeField] private Renderer screenRenderer;
        [SerializeField] private Light screenLight;
        [SerializeField] private Texture2D screamerFaceTexture;

        [Header("Interacción y Estática")]
        [SerializeField] private string interactPrompt = "[E] Apagar televisor";
        [SerializeField] private float staticUpdateInterval = 0.045f;
        [SerializeField] private float baseLightIntensity = 1.65f;

        private Texture2D staticTex;
        private Color32[] pixels;
        private Material screenMat;
        private AudioSource humSource;
        private AudioClip sfxStaticHum;
        private AudioClip sfxButtonClick;
        private AudioClip sfxScreamer;
        private AudioClip sfxExplode;

        private const int TexW = 128;
        private const int TexH = 96;
        private uint rngState = 2463534242u;
        private float nextStaticUpdate;
        private float scanBandY;

        private bool triggered;
        private bool exploded;
        private bool showingFace;
        private bool accelerateStatic;

        private static readonly string[] NoSignalGlyphs =
        {
            " ###  ### #   #    ###  #### #   #  ###  #   ",
            "#      #  ##  #   #     #    ##  # #   # #   ",
            " ###   #  # # #    ###  ###  # # # ##### #   ",
            "    #  #  #  ##       # #    #  ## #   # #   ",
            " ###  ### #   #    ###  #### #   # #   # ####"
        };

        private void Awake()
        {
            staticTex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false);
            staticTex.name = "Tex_Runtime_CRTStatic";
            staticTex.filterMode = FilterMode.Point;
            staticTex.wrapMode = TextureWrapMode.Clamp;
            pixels = new Color32[TexW * TexH];

            if (screenRenderer != null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit == null) urpLit = Shader.Find("Universal Render Pipeline/Unlit");
                screenMat = new Material(urpLit);
                screenMat.name = "Mat_Runtime_CRTScreen";
                screenMat.SetColor("_BaseColor", Color.white);
                screenMat.SetFloat("_Smoothness", 0.65f);
                screenMat.SetFloat("_Metallic", 0.05f);
                screenMat.EnableKeyword("_EMISSION");
                screenMat.SetTexture("_BaseMap", staticTex);
                screenMat.SetTexture("_EmissionMap", staticTex);
                screenMat.SetColor("_EmissionColor", new Color(0.82f, 0.92f, 1.05f, 1f));
                screenRenderer.sharedMaterial = screenMat;
            }

            if (screenLight == null) screenLight = GetComponentInChildren<Light>(true);
            if (screenLight != null)
            {
                screenLight.color = new Color(0.68f, 0.84f, 1.0f, 1f);
                screenLight.intensity = baseLightIntensity;
            }

            humSource = gameObject.AddComponent<AudioSource>();
            humSource.playOnAwake = false;
            humSource.loop = true;
            humSource.spatialBlend = 1f;
            humSource.rolloffMode = AudioRolloffMode.Logarithmic;
            humSource.minDistance = 1.4f;
            humSource.maxDistance = 12.5f;
            humSource.volume = 0.42f;

            sfxStaticHum = CreateCRTStaticLoopClip();
            sfxButtonClick = CreatePowerButtonClickClip();
            sfxScreamer = CreateTVScreamerClip();
            sfxExplode = CreateTVExplosionClip();

            UpdateStaticTexture(fastMode: false);
        }

        private void Start()
        {
            if (humSource != null && sfxStaticHum != null)
            {
                humSource.clip = sfxStaticHum;
                humSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (staticTex != null) Destroy(staticTex);
            if (screenMat != null) Destroy(screenMat);
            if (sfxStaticHum != null) Destroy(sfxStaticHum);
            if (sfxButtonClick != null) Destroy(sfxButtonClick);
            if (sfxScreamer != null) Destroy(sfxScreamer);
            if (sfxExplode != null) Destroy(sfxExplode);
        }

        private void Update()
        {
            if (exploded) return;

            if (!showingFace && Time.time >= nextStaticUpdate)
            {
                float interval = accelerateStatic ? staticUpdateInterval * 0.32f : staticUpdateInterval;
                nextStaticUpdate = Time.time + interval;
                UpdateStaticTexture(accelerateStatic);
            }

            if (screenLight != null && !showingFace)
            {
                float spd = accelerateStatic ? 55f : 18f;
                float n = Mathf.PerlinNoise(Time.time * spd, 4.7f);
                float mult = accelerateStatic ? Mathf.Lerp(0.6f, 2.2f, n) : Mathf.Lerp(0.55f, 1.25f, n);
                screenLight.intensity = baseLightIntensity * mult;
            }
        }

        // =========================================================================
        // IInteractable (Activación EXCLUSIVA al presionar [E] apuntando a la TV)
        // =========================================================================
        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            return CanInteract(interactor) ? interactPrompt : string.Empty;
        }

        public bool CanInteract(PlayerInteraction interactor)
        {
            return !triggered && !exploded;
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (!CanInteract(interactor)) return;
            TriggerTVScare();
        }

        public void TriggerTVScare()
        {
            if (triggered || exploded) return;
            triggered = true;
            StartCoroutine(TVScareRoutine());
        }

        private IEnumerator TVScareRoutine()
        {
            // FASE 1: Clic seco de botón + estática acelerada breve (~0.24s)
            Play3DClip(sfxButtonClick, transform.position, 0.95f, 16f);
            accelerateStatic = true;
            if (humSource != null)
            {
                humSource.pitch = 1.50f;
                humSource.volume = 0.80f;
            }
            yield return new WaitForSeconds(0.24f);

            // FASE 2 (~0.45s): Destello del rostro perturbador + golpe sonoro
            showingFace = true;
            if (screenMat != null && screamerFaceTexture != null)
            {
                screenMat.SetTexture("_BaseMap", screamerFaceTexture);
                screenMat.SetTexture("_EmissionMap", screamerFaceTexture);
                screenMat.SetColor("_EmissionColor", new Color(1.15f, 1.05f, 1.05f, 1f));
            }
            if (screenLight != null)
            {
                screenLight.color = new Color(0.95f, 0.82f, 0.80f, 1f);
                screenLight.intensity = baseLightIntensity * 2.4f;
            }

            Play3DClip(sfxScreamer, transform.position, 0.95f, 24f);
            if (HorrorAudioManager.Instance != null) HorrorAudioManager.Instance.PlayJumpscareStinger();
            if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.14f, 0.42f);

            float faceT = 0f;
            while (faceT < 0.45f)
            {
                faceT += Time.deltaTime;
                if (screenMat != null)
                {
                    float jx = (Random.value - 0.5f) * 0.05f;
                    float jy = (Random.value - 0.5f) * 0.04f;
                    screenMat.SetTextureOffset("_BaseMap", new Vector2(jx, jy));
                    screenMat.SetTextureOffset("_EmissionMap", new Vector2(jx, jy));
                }
                yield return null;
            }

            // FASE 3: EXPLOSIÓN DEL CRT — chispas físicas URP, humo oscuro, CameraShake y apagado definitivo
            exploded = true;
            showingFace = false;
            if (humSource != null) humSource.Stop();

            Play3DClip(sfxExplode, transform.position, 1.0f, 30f);
            if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.20f, 0.45f);

            if (screenLight != null)
            {
                screenLight.intensity = 0f;
                screenLight.enabled = false;
            }

            if (screenMat != null)
            {
                screenMat.SetTextureOffset("_BaseMap", Vector2.zero);
                screenMat.SetTextureOffset("_EmissionMap", Vector2.zero);
                screenMat.SetTexture("_BaseMap", null);
                screenMat.SetTexture("_EmissionMap", null);
                screenMat.SetColor("_BaseColor", new Color(0.03f, 0.035f, 0.04f, 1f));
                screenMat.SetColor("_EmissionColor", Color.black);
                screenMat.SetFloat("_Smoothness", 0.25f);
            }

            Vector3 burstOrigin = screenRenderer != null ? screenRenderer.bounds.center : (transform.position + Vector3.up * 0.3f);
            SpawnExplosionVFX(burstOrigin);
        }

        private void UpdateStaticTexture(bool fastMode)
        {
            scanBandY = (scanBandY + (fastMode ? 11f : 3.5f)) % TexH;
            bool showText = !fastMode && (Mathf.Sin(Time.time * 2.4f) > -0.35f);
            int textStartX = (TexW - NoSignalGlyphs[0].Length * 2) / 2;
            int textStartY = TexH / 2 - 5;

            for (int y = 0; y < TexH; y++)
            {
                bool scanlineDark = (y & 1) == 0;
                float bandDist = Mathf.Abs(y - scanBandY);
                bool inRollBand = bandDist < 6f;
                bool tearLine = ((y + (int)(Time.time * 40f)) % 23 == 0);

                for (int x = 0; x < TexW; x++)
                {
                    rngState ^= rngState << 13;
                    rngState ^= rngState >> 17;
                    rngState ^= rngState << 5;
                    int v = (int)(rngState & 0xFF);
                    if (scanlineDark) v = (v * 185) >> 8;
                    if (inRollBand) v = Mathf.Min(255, v + 68);
                    if (tearLine) v = Mathf.Min(255, v + 95);

                    byte b = (byte)Mathf.Clamp(v, 18, 245);
                    byte r = (byte)(b * 0.80f);
                    byte g = (byte)(b * 0.90f);
                    pixels[y * TexW + x] = new Color32(r, g, b, 255);
                }
            }

            if (showText)
            {
                int boxX0 = textStartX - 6;
                int boxX1 = textStartX + NoSignalGlyphs[0].Length * 2 + 6;
                int boxY0 = textStartY - 5;
                int boxY1 = textStartY + NoSignalGlyphs.Length * 2 + 5;
                for (int y = Mathf.Max(0, boxY0); y < Mathf.Min(TexH, boxY1); y++)
                {
                    for (int x = Mathf.Max(0, boxX0); x < Mathf.Min(TexW, boxX1); x++)
                    {
                        Color32 c = pixels[y * TexW + x];
                        pixels[y * TexW + x] = new Color32((byte)(c.r >> 2), (byte)(c.g >> 2), (byte)(c.b >> 1), 255);
                    }
                }

                for (int gy = 0; gy < NoSignalGlyphs.Length; gy++)
                {
                    string row = NoSignalGlyphs[NoSignalGlyphs.Length - 1 - gy];
                    for (int gx = 0; gx < row.Length; gx++)
                    {
                        if (row[gx] != '#') continue;
                        int px = textStartX + gx * 2;
                        int py = textStartY + gy * 2;
                        for (int dy = 0; dy < 2; dy++)
                        {
                            for (int dx = 0; dx < 2; dx++)
                            {
                                int fx = px + dx;
                                int fy = py + dy;
                                if (fx >= 0 && fx < TexW && fy >= 0 && fy < TexH)
                                {
                                    pixels[fy * TexW + fx] = new Color32(225, 240, 255, 255);
                                }
                            }
                        }
                    }
                }
            }

            staticTex.SetPixels32(pixels);
            staticTex.Apply(false, false);
        }

        private void SpawnExplosionVFX(Vector3 origin)
        {
            GameObject sparkGo = new GameObject("TVExplosion_Sparks");
            sparkGo.transform.position = origin;
            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.75f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 6.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.gravityModifier = 1.45f;
            main.maxParticles = 80;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.85f, 0.96f, 1.0f, 1f),
                new Color(1.0f, 0.62f, 0.18f, 1f));
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, 52),
                new ParticleSystem.Burst(0.18f, 18)
            });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.18f;
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.bounce = 0.65f;
            col.dampen = 0.20f;
            var pr = sparkGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.045f;
            pr.lengthScale = 2.2f;
            pr.sharedMaterial = VfxMaterialLibrary.GetSparkAdditiveMaterial();
            ps.Play();
            Destroy(sparkGo, 3.6f);

            GameObject smokeGo = new GameObject("TVExplosion_DarkSmoke");
            smokeGo.transform.position = origin + Vector3.up * 0.08f;
            ParticleSystem sps = smokeGo.AddComponent<ParticleSystem>();
            sps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sMain = sps.main;
            sMain.duration = 4.5f;
            sMain.loop = false;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.25f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.78f);
            sMain.gravityModifier = -0.18f;
            sMain.startColor = new Color(0.14f, 0.14f, 0.15f, 0.65f);
            var sEm = sps.emission;
            sEm.rateOverTime = 8f;
            sEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var sShape = sps.shape;
            sShape.shapeType = ParticleSystemShapeType.Cone;
            sShape.angle = 26f;
            sShape.radius = 0.16f;
            var sPr = smokeGo.GetComponent<ParticleSystemRenderer>();
            sPr.sharedMaterial = VfxMaterialLibrary.GetSmokeTransparentMaterial();
            sps.Play();
            Destroy(smokeGo, 8.5f);
        }

        private static void Play3DClip(AudioClip clip, Vector3 pos, float volume, float maxDist)
        {
            if (clip == null) return;
            GameObject go = new GameObject("SFX_TVTemp");
            go.transform.position = pos;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 2.0f;
            src.maxDistance = maxDist;
            src.volume = volume;
            src.Play();
            Destroy(go, clip.length + 0.25f);
        }

        private static AudioClip CreatePowerButtonClickClip()
        {
            const int sr = 22050;
            const float dur = 0.12f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 77119u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float click1 = Mathf.Exp(-t * 95f) * (w * 0.80f + Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.55f);
                float t2 = t - 0.032f;
                float click2 = t2 >= 0f ? Mathf.Exp(-t2 * 110f) * (w * 0.55f + Mathf.Sin(2f * Mathf.PI * 1120f * t2) * 0.45f) : 0f;
                data[i] = Mathf.Clamp(click1 + click2, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_TVPowerButtonClick", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCRTStaticLoopClip()
        {
            const int sr = 22050;
            const float dur = 3.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 135791u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.45f + w * 0.55f;
                float hum60 = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.16f + Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.08f;
                float crtWhine = Mathf.Sin(2f * Mathf.PI * 3950f * t) * 0.035f;
                float crackle = Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 3.5f * t)) * 0.12f;
                data[i] = Mathf.Clamp(lp * (0.38f + crackle) + hum60 + crtWhine, -0.88f, 0.88f);
            }
            AudioClip c = AudioClip.Create("SFX_CRTStaticLoop", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateTVScreamerClip()
        {
            const int sr = 22050;
            const float dur = 0.52f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 666123u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float f = Mathf.Lerp(540f, 890f, t / dur) + Mathf.Sin(2f * Mathf.PI * 46f * t) * 65f;
                float shriek = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.44f
                             + Mathf.Sin(2f * Mathf.PI * (f * 1.49f) * t) * 0.24f;
                float hit = Mathf.Exp(-t * 10f) * Mathf.Sin(2f * Mathf.PI * 72f * t) * 0.65f;
                data[i] = Mathf.Clamp((shriek + w * 0.42f + hit) * (1f - t / dur * 0.25f), -0.98f, 0.98f);
            }
            AudioClip c = AudioClip.Create("SFX_TVScreamer", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateTVExplosionClip()
        {
            const int sr = 22050;
            const float dur = 1.35f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 448822u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float implosion = Mathf.Exp(-t * 9.5f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 36f, Mathf.Min(1f, t * 5f)) * t) * 0.95f;
                float glassPop = Mathf.Exp(-t * 16f) * w * 0.88f;
                float sparks = (t > 0.06f) ? Mathf.Exp(-(t - 0.06f) * 3.8f) * w * (0.35f + 0.35f * Mathf.Abs(Mathf.Sin(t * 92f))) : 0f;
                data[i] = Mathf.Clamp(implosion + glassPop + sparks, -0.98f, 0.98f);
            }
            AudioClip c = AudioClip.Create("SFX_TVExplosion", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
