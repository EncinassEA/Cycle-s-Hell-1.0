using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CyclesHell.AI;
using CyclesHell.Audio;
using CyclesHell.Camcorder;
using CyclesHell.FX;
using CyclesHell.Interaction;
using CyclesHell.Player;
using CyclesHell.Survival;
using CyclesHell.UI;

namespace CyclesHell.Gameplay
{
    /// <summary>
    /// Cinemática final épica en "Nivel_05_Escape.unity":
    /// - FASE 1 (~3.5s): Detective, Romario, Oswaldo y Eclud salen corriendo hacia Car_Detective
    ///   perseguidos de cerca por el Payaso con Motosierra echando chispas + audio persecucion + grito.
    /// - FASE 2 (~2.5s): Suben al carro, puertas se cierran de golpe, el monstruo casi golpea la trasera,
    ///   motor ruge y llantas levantan polvo/chispas.
    /// - FASE 3 (~5.0s): Huida a toda velocidad por el camino nocturno dejando atrás al Payaso bajo las
    ///   luces rojas traseras hasta perderse en la niebla.
    /// - FASE 4 (~3.2s): Sube canción "final", letrero VHS "CINTA RECUPERADA — LOGRASTE ESCAPAR CON TUS AMIGOS",
    ///   fundido a negro y carga automática de "Creditos.unity".
    /// Permite saltar directo a Créditos con [Espacio] usando exclusivamente UnityEngine.InputSystem.
    /// </summary>
    public class FinalEscapeCutscene : MonoBehaviour
    {
        public static bool IsPlayingCutscene { get; private set; }

        [Header("Escena Destino")]
        [SerializeField] private string creditsSceneName = "Creditos";

        [Header("Audios Personalizados (Auto-vinculados)")]
        public AudioClip chaseMusicClip;
        public AudioClip screamClip;
        public AudioClip finaleCreditsClip;

        [Header("Escenario y Vehículo de Escape")]
        [SerializeField] private GameObject exteriorStageRoot;
        [SerializeField] private Transform exteriorGatePivot;
        [SerializeField] private Transform escapeCarRoot;
        [SerializeField] private Transform carDriverDoorPivot;
        [SerializeField] private Transform[] carWheels;
        [SerializeField] private ParticleSystem tireDustVfx;
        [SerializeField] private Camera cutsceneCamera;

        [Header("Actores de Cinemática")]
        [SerializeField] private Transform[] runningFriends; // Detective, Romario, Oswaldo, Eclud
        [SerializeField] private Transform chasingClown;
        [SerializeField] private Transform carBoardPoint;
        [SerializeField] private Vector3 roadDriveDirection = Vector3.forward;

        private InputAction skipAction;
        private bool isRunning;
        private bool skipping;

        private Canvas overlayCanvas;
        private Image fadeImage;
        private TMP_Text subtitleText;
        private GameObject subtitleBox;
        private TMP_Text endCardTitle;
        private TMP_Text endCardSub;
        private TMP_Text skipHintText;

        private AudioSource sfxSource;
        private AudioSource engineSource;
        private AudioSource localMusicSource;
        private AudioClip genDoorSlam;
        private AudioClip genEngineRev;
        private AudioClip genTireScreech;
        private float wheelSpinAngle;

        private void Awake()
        {
            IsPlayingCutscene = false;
            skipAction = new InputAction("SkipFinalCutscene", InputActionType.Button, "<Keyboard>/space");

            if (cutsceneCamera != null)
            {
                cutsceneCamera.enabled = false;
                var al = cutsceneCamera.GetComponent<AudioListener>();
                if (al != null) al.enabled = false;
            }

            SetActorsActive(false);
        }

        private void OnEnable() => skipAction?.Enable();
        private void OnDisable() => skipAction?.Disable();

        private void OnDestroy()
        {
            IsPlayingCutscene = false;
            skipAction?.Dispose();
            if (genDoorSlam != null) Destroy(genDoorSlam);
            if (genEngineRev != null) Destroy(genEngineRev);
            if (genTireScreech != null) Destroy(genTireScreech);
        }

        public void StartCutscene()
        {
            if (isRunning) return;
            isRunning = true;
            IsPlayingCutscene = true;
            StartCoroutine(RunFinalEscapeSequence());
        }

        private void Update()
        {
            if (!isRunning || skipping) return;
            if (skipAction != null && skipAction.WasPressedThisFrame())
            {
                skipping = true;
                StopAllCoroutines();
                StartCoroutine(SkipToCreditsRoutine());
            }
        }

        private IEnumerator RunFinalEscapeSequence()
        {
            // 1. Bloquear jugador, IA normal y ocultar objetivos del HUD
            DisableGameplaySystems();
            PrepareAudioSources();
            BuildCutsceneOverlayUI();

            // Activar escenario y actores de cinemática
            if (exteriorStageRoot != null) exteriorStageRoot.SetActive(true);
            SetActorsActive(true);

            // Evitar doble rotación con CarDynamicDetails mientras la cinemática controla las 4 ruedas
            if (escapeCarRoot != null)
            {
                var carDyn = escapeCarRoot.GetComponent<CarDynamicDetails>();
                if (carDyn != null) carDyn.SetExternalWheelControl(true);
            }
            wheelSpinAngle = 0f;

            // Abrir el portón exterior
            if (exteriorGatePivot != null)
            {
                exteriorGatePivot.localRotation = Quaternion.Euler(0f, 108f, 0f);
            }

            // Activar cámara cinematográfica
            SwitchToCutsceneCamera();

            // Activar música de persecución + chispas del Payaso
            ActivateClownChaseEffects(true);
            if (DynamicHorrorAudio.Instance != null)
            {
                DynamicHorrorAudio.Instance.ForceChaseMusic(true);
                DynamicHorrorAudio.Instance.PlayIntenseScream(1.0f, ignoreCooldown: true);
            }
            else if (chaseMusicClip != null && localMusicSource != null)
            {
                localMusicSource.clip = chaseMusicClip;
                localMusicSource.loop = true;
                localMusicSource.volume = 0.78f;
                localMusicSource.Play();
                if (screamClip != null && sfxSource != null) sfxSource.PlayOneShot(screamClip, 0.92f);
            }

            // Guardar posiciones iniciales
            Vector3 carBasePos = escapeCarRoot != null ? escapeCarRoot.position : new Vector3(0f, 0f, 47f);
            Vector3 boardPos = carBoardPoint != null ? carBoardPoint.position : carBasePos + new Vector3(-1.35f, 0f, 0.2f);
            Vector3[] friendStarts = new Vector3[runningFriends != null ? runningFriends.Length : 0];
            for (int i = 0; i < friendStarts.Length; i++)
            {
                if (runningFriends[i] != null) friendStarts[i] = runningFriends[i].position;
            }
            Vector3 clownStart = chasingClown != null ? chasingClown.position : new Vector3(0f, 0f, 30f);
            Vector3 clownCarTarget = carBasePos + new Vector3(0.15f, 0f, -3.1f);

            // Fade-in rápido desde el corte de puerta
            yield return StartCoroutine(FadeScreen(1f, 0f, 0.45f));

            // ==================== FASE 1: CORRIDA DESESPERADA (~3.5s) ====================
            ShowSubtitle("ROMARIO: ¡SÚBANSE AL CARRO, AHÍ VIENE!");
            float phase1Dur = 3.5f;
            float t = 0f;
            while (t < phase1Dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / phase1Dur);

                // Amigos corriendo desesperados hacia el carro
                for (int i = 0; i < friendStarts.Length; i++)
                {
                    if (runningFriends[i] == null) continue;
                    float offsetZ = (i % 2 == 0 ? -0.45f : 0.45f);
                    float offsetX = (i < 2 ? -1.15f : 1.15f);
                    Vector3 dst = carBasePos + new Vector3(offsetX, 0f, offsetZ);
                    float fu = Mathf.Clamp01(u * (1.06f - i * 0.05f));
                    Vector3 pos = Vector3.Lerp(friendStarts[i], dst, fu);
                    pos.y += Mathf.Abs(Mathf.Sin(t * 14f + i * 1.4f)) * 0.11f;
                    runningFriends[i].position = pos;
                    Vector3 dir = (dst - friendStarts[i]); dir.y = 0f;
                    if (dir.sqrMagnitude > 0.01f) runningFriends[i].rotation = Quaternion.LookRotation(dir.normalized);
                }

                // Payaso saliendo por la puerta persiguiéndolos a toda velocidad
                if (chasingClown != null)
                {
                    float cu = Mathf.Clamp01((t - 0.35f) / (phase1Dur - 0.15f));
                    Vector3 cPos = Vector3.Lerp(clownStart, clownCarTarget + new Vector3(0f, 0f, -4.2f), cu);
                    cPos.y += Mathf.Abs(Mathf.Sin(t * 13f)) * 0.13f;
                    chasingClown.position = cPos;
                    Vector3 cDir = (carBasePos - cPos); cDir.y = 0f;
                    if (cDir.sqrMagnitude > 0.01f) chasingClown.rotation = Quaternion.LookRotation(cDir.normalized);
                }

                // Abrir puerta del conductor al final de la corrida
                if (carDriverDoorPivot != null && u > 0.68f)
                {
                    float du = Mathf.InverseLerp(0.68f, 0.95f, u);
                    carDriverDoorPivot.localRotation = Quaternion.Euler(0f, Mathf.Lerp(0f, 65f, du), 0f);
                }

                // Cámara cinematográfica baja siguiendo la carrera + vibración de pánico
                if (cutsceneCamera != null)
                {
                    Vector3 camA = carBasePos + new Vector3(-4.2f, 1.85f, -4.5f);
                    Vector3 camB = carBasePos + new Vector3(-3.6f, 1.55f, 3.8f);
                    Vector3 shake = Random.insideUnitSphere * 0.045f;
                    cutsceneCamera.transform.position = Vector3.Lerp(camA, camB, u) + shake;
                    Vector3 lookFocus = Vector3.Lerp(clownStart + Vector3.forward * 6f, carBasePos + Vector3.up * 1.1f, u * 0.85f);
                    cutsceneCamera.transform.LookAt(lookFocus);
                }

                yield return null;
            }

            // ==================== FASE 2: SUBEN Y ARRANCAN (~2.5s) ====================
            // Todos entran al carro
            if (runningFriends != null)
            {
                foreach (var f in runningFriends)
                    if (f != null) f.gameObject.SetActive(false);
            }

            // Portazo fuerte + rugido del motor
            if (sfxSource != null && genDoorSlam != null) sfxSource.PlayOneShot(genDoorSlam, 0.95f);
            if (engineSource != null && genEngineRev != null)
            {
                engineSource.clip = genEngineRev;
                engineSource.loop = true;
                engineSource.volume = 0.82f;
                engineSource.pitch = 0.95f;
                engineSource.Play();
            }
            ShowSubtitle("OSWALDO: ¡PÍSALE A FONDO! ¡ESTÁ DETRÁS DEL CARRO!");

            if (tireDustVfx != null) tireDustVfx.Play(true);

            Vector3 clownPhase2Start = chasingClown != null ? chasingClown.position : clownCarTarget + new Vector3(0f, 0f, -4.2f);
            float phase2Dur = 2.5f;
            t = 0f;
            bool slamTriggered = false;
            while (t < phase2Dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / phase2Dur);

                // Puerta del conductor se cierra de golpe
                if (carDriverDoorPivot != null)
                {
                    float closeU = Mathf.Clamp01(t / 0.25f);
                    carDriverDoorPivot.localRotation = Quaternion.Euler(0f, Mathf.Lerp(65f, 0f, closeU), 0f);
                }

                // El Payaso alcanza casi la cajuela y embiste/ruge
                if (chasingClown != null)
                {
                    Vector3 cPos = Vector3.Lerp(clownPhase2Start, clownCarTarget, Mathf.SmoothStep(0f, 1f, u));
                    cPos.y += Mathf.Abs(Mathf.Sin(t * 15f)) * 0.11f;
                    chasingClown.position = cPos;
                    chasingClown.LookAt(new Vector3(carBasePos.x, cPos.y, carBasePos.z));
                }

                if (!slamTriggered && u > 0.55f)
                {
                    slamTriggered = true;
                    if (sfxSource != null && genTireScreech != null) sfxSource.PlayOneShot(genTireScreech, 0.88f);
                    if (DynamicHorrorAudio.Instance != null) DynamicHorrorAudio.Instance.PlayIntenseScream(0.85f, ignoreCooldown: true);
                }

                // Llantas giran quemando llanta + carro vibra
                SpinWheels(720f * Time.deltaTime);
                if (escapeCarRoot != null)
                {
                    float vib = Mathf.Sin(t * 48f) * 0.025f;
                    escapeCarRoot.position = carBasePos + new Vector3(vib, Mathf.Abs(vib) * 0.4f, u * 0.4f);
                }

                if (engineSource != null) engineSource.pitch = Mathf.Lerp(0.95f, 1.48f, u);

                // Cámara dramática lateral trasera enfocando el carro y al Payaso encima
                if (cutsceneCamera != null)
                {
                    Vector3 camPos = carBasePos + new Vector3(3.4f, 1.55f, -5.2f) + Random.insideUnitSphere * (u > 0.55f ? 0.09f : 0.035f);
                    cutsceneCamera.transform.position = camPos;
                    cutsceneCamera.transform.LookAt(carBasePos + new Vector3(0f, 1.15f, -1.2f));
                }

                yield return null;
            }

            // ==================== FASE 3: HUIDA A TODA VELOCIDAD (~5.0s) ====================
            HideSubtitle();
            Vector3 driveDir = roadDriveDirection.sqrMagnitude > 0.01f ? roadDriveDirection.normalized : Vector3.forward;
            Vector3 carLaunchPos = escapeCarRoot != null ? escapeCarRoot.position : carBasePos;
            Vector3 clownRunStart = chasingClown != null ? chasingClown.position : clownCarTarget;

            float phase3Dur = 5.0f;
            float speed = 4.5f;
            t = 0f;
            while (t < phase3Dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / phase3Dur);

                // Aceleración fuerte del carro por la carretera oscura
                speed = Mathf.Lerp(5.5f, 29.0f, u * u * 0.65f + u * 0.35f);
                if (escapeCarRoot != null)
                {
                    escapeCarRoot.position += driveDir * (speed * Time.deltaTime);
                }
                SpinWheels(speed * 165f * Time.deltaTime);

                // El Payaso corre un tramo corto pero queda atrás envuelto en las luces rojas traseras y niebla
                if (chasingClown != null)
                {
                    float clownSpeed = Mathf.Lerp(5.2f, 1.2f, u);
                    Vector3 cp = chasingClown.position + driveDir * (clownSpeed * Time.deltaTime);
                    cp.y = clownRunStart.y + Mathf.Abs(Mathf.Sin(t * 11f)) * 0.08f * (1f - u);
                    chasingClown.position = cp;
                }

                if (engineSource != null)
                {
                    engineSource.pitch = Mathf.Lerp(1.48f, 1.85f, u);
                    engineSource.volume = Mathf.Lerp(0.82f, 0.25f, Mathf.InverseLerp(0.55f, 1f, u));
                }

                // Cámara cinematográfica mirando atrás desde el coche hacia el Payaso iluminado en rojo, luego toma amplia alejándose en la niebla
                if (cutsceneCamera != null && escapeCarRoot != null)
                {
                    if (u < 0.58f)
                    {
                        float k = u / 0.58f;
                        // Vista trasera / retrovisor viendo al Payaso quedar atrás bajo las calaveras rojas
                        Vector3 camPos = escapeCarRoot.position + new Vector3(Mathf.Lerp(1.65f, 2.2f, k), 1.45f, 1.2f);
                        cutsceneCamera.transform.position = camPos + Random.insideUnitSphere * 0.03f;
                        Vector3 target = chasingClown != null ? chasingClown.position + Vector3.up * 1.25f : carLaunchPos;
                        cutsceneCamera.transform.LookAt(target);
                    }
                    else
                    {
                        // Cámara queda fija en la carretera viendo el carro perderse en la niebla con sus luces rojas
                        Vector3 fixedCam = carLaunchPos + driveDir * 14f + new Vector3(-3.8f, 2.1f, 0f);
                        cutsceneCamera.transform.position = Vector3.Lerp(cutsceneCamera.transform.position, fixedCam, 1f - Mathf.Exp(-3.5f * Time.deltaTime));
                        cutsceneCamera.transform.LookAt(escapeCarRoot.position + Vector3.up * 0.9f);
                    }
                }

                yield return null;
            }

            // ==================== FASE 4: CANCIÓN FINAL + LETRERO VHS -> CRÉDITOS ====================
            ActivateClownChaseEffects(false);
            if (engineSource != null) engineSource.Stop();

            if (DynamicHorrorAudio.Instance != null)
            {
                DynamicHorrorAudio.Instance.PlayFinaleMusic(1.5f, 0.80f);
            }
            else if (finaleCreditsClip != null && localMusicSource != null)
            {
                localMusicSource.Stop();
                localMusicSource.clip = finaleCreditsClip;
                localMusicSource.loop = true;
                localMusicSource.volume = 0.80f;
                localMusicSource.Play();
            }

            // Oscurecer parcialmente y mostrar letrero VHS
            yield return StartCoroutine(FadeScreen(0f, 0.86f, 0.9f));
            ShowEndCard("CINTA RECUPERADA — LOGRASTE ESCAPAR CON TUS AMIGOS",
                        "NOV. 09. 2004  //  CASO #04 CERRADO  —  CARGANDO CRÉDITOS...");
            yield return new WaitForSecondsRealtime(2.85f);

            // Fundido total a negro y transición a Creditos.unity
            HideEndCard();
            yield return StartCoroutine(FadeScreen(0.86f, 1.0f, 0.75f));

            LoadCreditsScene();
        }

        private IEnumerator SkipToCreditsRoutine()
        {
            if (engineSource != null) engineSource.Stop();
            if (DynamicHorrorAudio.Instance != null) DynamicHorrorAudio.Instance.ForceChaseMusic(false);
            yield return StartCoroutine(FadeScreen(fadeImage != null ? fadeImage.color.a : 0f, 1f, 0.35f));
            LoadCreditsScene();
        }

        private void LoadCreditsScene()
        {
            IsPlayingCutscene = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (!string.IsNullOrWhiteSpace(creditsSceneName) && Application.CanStreamedLevelBeLoaded(creditsSceneName))
            {
                SceneManager.LoadScene(creditsSceneName);
            }
            else
            {
                SceneManager.LoadScene(0);
            }
        }

        private void DisableGameplaySystems()
        {
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.SetExternalIntroActive(true);
            }

            FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null)
            {
                fpc.SetControlPaused(true, true, true);
                fpc.SetCursorLocked(true);
            }

            CamcorderController camCtrl = FindAnyObjectByType<CamcorderController>();
            if (camCtrl != null) camCtrl.InputEnabled = false;

            PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
            if (inv != null) inv.InputBlocked = true;

            PlayerHealth health = FindAnyObjectByType<PlayerHealth>();
            if (health != null) health.HealInputBlocked = true;

            PlayerInteraction inter = FindAnyObjectByType<PlayerInteraction>();
            if (inter != null) inter.InputBlocked = true;

            // Desactivar enemigos reales de gameplay para que no maten al jugador durante la cinemática
            var enemies = FindObjectsByType<EnemyAI>();
            foreach (var e in enemies)
            {
                if (e != null && (chasingClown == null || (e.transform != chasingClown && !e.transform.IsChildOf(chasingClown))))
                {
                    e.gameObject.SetActive(false);
                }
            }

            // Ocultar objetivos/elementos HUD innecesarios manteniendo marco VHS sutil
            GameObject objBar = GameObject.Find("ObjectiveHudBar");
            if (objBar != null) objBar.SetActive(false);
            GameObject prompt = GameObject.Find("InteractionPromptPanel");
            if (prompt != null) prompt.SetActive(false);
            GameObject statusGroup = GameObject.Find("SurvivalStatusGroup");
            if (statusGroup != null) statusGroup.SetActive(false);
            GameObject centerDot = GameObject.Find("CenterDot");
            if (centerDot != null) centerDot.SetActive(false);
        }

        private void SwitchToCutsceneCamera()
        {
            if (cutsceneCamera == null) return;

            var allCams = FindObjectsByType<Camera>();
            foreach (var c in allCams)
            {
                if (c != null && c != cutsceneCamera)
                {
                    c.enabled = false;
                    var al = c.GetComponent<AudioListener>();
                    if (al != null) al.enabled = false;
                }
            }

            cutsceneCamera.enabled = true;
            var myAl = cutsceneCamera.GetComponent<AudioListener>();
            if (myAl == null) myAl = cutsceneCamera.gameObject.AddComponent<AudioListener>();
            myAl.enabled = true;
        }

        private void SetActorsActive(bool active)
        {
            if (runningFriends != null)
            {
                foreach (var f in runningFriends)
                    if (f != null) f.gameObject.SetActive(active);
            }
            if (chasingClown != null) chasingClown.gameObject.SetActive(active);
        }

        private void ActivateClownChaseEffects(bool active)
        {
            if (chasingClown == null) return;
            var psList = chasingClown.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in psList)
            {
                if (ps == null || ps.name.Contains("UV_")) continue;
                var em = ps.emission;
                em.enabled = active;
                if (active) ps.Play(true);
                else ps.Stop(true);
            }
            var lights = chasingClown.GetComponentsInChildren<Light>(true);
            foreach (var l in lights) if (l != null) l.enabled = active;
        }

        private void SpinWheels(float degrees)
        {
            if (carWheels == null || Mathf.Abs(degrees) <= 0.0001f) return;
            wheelSpinAngle = (wheelSpinAngle + degrees) % 360f;
            Quaternion spinRot = Quaternion.Euler(wheelSpinAngle, 0f, 0f);
            for (int i = 0; i < carWheels.Length; i++)
            {
                Transform p = carWheels[i];
                // Jamás rotar el contenedor padre "Wheels" ni modificar localPosition
                if (p == null || p.name == "Wheels") continue;
                p.localRotation = spinRot;
            }
        }

        private void PrepareAudioSources()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;

            engineSource = gameObject.AddComponent<AudioSource>();
            engineSource.playOnAwake = false;
            engineSource.spatialBlend = 0f;

            localMusicSource = gameObject.AddComponent<AudioSource>();
            localMusicSource.playOnAwake = false;
            localMusicSource.spatialBlend = 0f;

            genDoorSlam = CreateDoorSlamClip();
            genEngineRev = CreateEngineRevClip();
            genTireScreech = CreateTireScreechClip();
        }

        private void BuildCutsceneOverlayUI()
        {
            GameObject cGo = new GameObject("FinalEscapeCutsceneCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlayCanvas = cGo.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 500;
            var scaler = cGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            // Barras letterbox cinematográficas VHS
            CreateBar(cGo.transform, "LetterboxTop", new Vector2(0f, 0.91f), new Vector2(1f, 1f), new Color(0.02f, 0.02f, 0.025f, 0.94f));
            CreateBar(cGo.transform, "LetterboxBot", new Vector2(0f, 0f), new Vector2(1f, 0.09f), new Color(0.02f, 0.02f, 0.025f, 0.94f));

            // Etiqueta REC VHS sutil arriba izquierda
            var recTag = CreateLabel(cGo.transform, "CutsceneRecTag", "● REC   //   CINTA #05 — ESCAPE FINAL", 20f, FontStyles.Bold,
                new Color(0.92f, 0.24f, 0.20f, 0.88f), new Vector2(0.03f, 0.92f), new Vector2(0.45f, 0.985f), TextAlignmentOptions.MidlineLeft);
            recTag.raycastTarget = false;

            // Hint de salto con Espacio arriba derecha
            skipHintText = CreateLabel(cGo.transform, "SkipHint", "[ESPACIO] SALTAR A CRÉDITOS", 18f, FontStyles.Normal,
                new Color(0.82f, 0.84f, 0.78f, 0.78f), new Vector2(0.62f, 0.92f), new Vector2(0.97f, 0.985f), TextAlignmentOptions.MidlineRight);
            skipHintText.raycastTarget = false;

            // Caja de subtítulos
            subtitleBox = CreateBar(cGo.transform, "SubtitleBox", new Vector2(0.14f, 0.105f), new Vector2(0.86f, 0.185f), new Color(0.04f, 0.045f, 0.05f, 0.82f));
            CreateBar(subtitleBox.transform, "SubLeftAccent", new Vector2(0f, 0f), new Vector2(0.006f, 1f), new Color(0.85f, 0.18f, 0.16f, 0.95f));
            subtitleText = CreateLabel(subtitleBox.transform, "SubText", "", 27f, FontStyles.Bold,
                new Color(0.94f, 0.93f, 0.88f, 1f), new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f), TextAlignmentOptions.Center);
            subtitleBox.SetActive(false);

            // Fade overlay
            GameObject fadeGo = CreateBar(cGo.transform, "FadeOverlay", Vector2.zero, Vector2.one, new Color(0.01f, 0.01f, 0.015f, 1f));
            fadeImage = fadeGo.GetComponent<Image>();
            fadeImage.raycastTarget = false;

            // Tarjeta final VHS
            endCardTitle = CreateLabel(cGo.transform, "EndCardTitle", "", 42f, FontStyles.Bold,
                new Color(0.95f, 0.93f, 0.86f, 1f), new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.62f), TextAlignmentOptions.Center);
            endCardSub = CreateLabel(cGo.transform, "EndCardSub", "", 22f, FontStyles.Normal,
                new Color(0.85f, 0.26f, 0.22f, 0.92f), new Vector2(0.12f, 0.39f), new Vector2(0.88f, 0.47f), TextAlignmentOptions.Center);
            endCardTitle.gameObject.SetActive(false);
            endCardSub.gameObject.SetActive(false);
        }

        private void ShowSubtitle(string text)
        {
            if (subtitleBox != null) subtitleBox.SetActive(true);
            if (subtitleText != null) subtitleText.text = text;
        }

        private void HideSubtitle()
        {
            if (subtitleBox != null) subtitleBox.SetActive(false);
        }

        private void ShowEndCard(string title, string sub)
        {
            if (endCardTitle != null) { endCardTitle.text = title; endCardTitle.gameObject.SetActive(true); }
            if (endCardSub != null) { endCardSub.text = sub; endCardSub.gameObject.SetActive(true); }
        }

        private void HideEndCard()
        {
            if (endCardTitle != null) endCardTitle.gameObject.SetActive(false);
            if (endCardSub != null) endCardSub.gameObject.SetActive(false);
        }

        private IEnumerator FadeScreen(float from, float to, float duration)
        {
            if (fadeImage == null) yield break;
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                Color c = fadeImage.color;
                c.a = Mathf.Lerp(from, to, Mathf.Clamp01(t / Mathf.Max(0.01f, duration)));
                fadeImage.color = c;
                yield return null;
            }
            Color endC = fadeImage.color;
            endC.a = to;
            fadeImage.color = endC;
        }

        private static GameObject CreateBar(Transform parent, string name, Vector2 minA, Vector2 maxA, Color col)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = minA; rt.anchorMax = maxA;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return go;
        }

        private static TMP_Text CreateLabel(Transform parent, string name, string text, float size, FontStyles style, Color col, Vector2 minA, Vector2 maxA, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = minA; rt.anchorMax = maxA;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = col;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        // Respaldos SFX procedurales (portazo, motor acelerando, chirrido de llantas)
        private static AudioClip CreateDoorSlamClip()
        {
            const int sr = 22050;
            const float dur = 0.55f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 102938u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float thud = Mathf.Exp(-t * 20f) * Mathf.Sin(2f * Mathf.PI * 72f * t) * 0.90f;
                float latch = Mathf.Exp(-t * 42f) * w * 0.60f;
                data[i] = Mathf.Clamp(thud + latch, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_EscapeDoorSlam", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateEngineRevClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 564738u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float f = 68f;
                float v8 = Mathf.Sin(2f * Mathf.PI * f * t) * 0.42f
                         + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * 1.5f * t)) * 0.22f
                         + Mathf.Sin(2f * Mathf.PI * f * 2.0f * t) * 0.20f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.80f + w * 0.20f;
                data[i] = Mathf.Clamp((v8 + lp * 0.35f) * 0.85f, -0.94f, 0.94f);
            }
            AudioClip c = AudioClip.Create("SFX_EscapeEngineRev", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateTireScreechClip()
        {
            const int sr = 22050;
            const float dur = 1.1f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 837465u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float squeal = (Mathf.Sin(2f * Mathf.PI * 1120f * t) * 0.28f + Mathf.Sin(2f * Mathf.PI * 1490f * t) * 0.18f + w * 0.25f) * env;
                data[i] = Mathf.Clamp(squeal, -0.88f, 0.88f);
            }
            AudioClip c = AudioClip.Create("SFX_EscapeTireScreech", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
