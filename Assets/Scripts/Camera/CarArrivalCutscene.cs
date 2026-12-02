using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.Video;
using CyclesHell.Player;
using CyclesHell.UI;

namespace CyclesHell.Camcorder
{
    /// <summary>
    /// Cinemática de llegada en carro por carretera de tierra para "Nivel_01_Cabana.unity" (saltable con Espacio).
    /// - MODO VIDEO OPCIONAL: si asignas introVideoClip reproduce el .mp4 a pantalla completa.
    /// - MODO 3D EN TIEMPO REAL (~12.4s):
    ///   FASE 1 (~7.6s) — Recorrido en 1.ª persona dentro del carro por la carretera de tierra entre árboles (~88m),
    ///                    viendo el volante girar sutilmente, tablero encendido y faros iluminando los troncos,
    ///                    mientras suena la radio AM vieja + motor + grava. Al estacionar, la radio se apaga con clic seco.
    ///   FASE 2 (~2.4s) — Apagado del motor, leve parpadeo de faros, salida del carro y portazo.
    ///   FASE 3 (~2.4s) — Encendido de videocámara VHS mirando la cabaña y entrega limpia del control.
    /// 100% Unity 6, URP y exclusivamente UnityEngine.InputSystem.
    /// </summary>
    public class CarArrivalCutscene : MonoBehaviour
    {
        [Header("Modo Video Opcional (Arrastra aquí un .mp4 si deseas reemplazar el 3D)")]
        [SerializeField] private VideoClip introVideoClip;

        [Header("Radio del Carro (Arrastra aquí un clip real o déjalo vacío para radio AM procedural)")]
        public AudioClip carRadioClip;
        [SerializeField, Range(0f, 1f)] private float radioVolume = 0.52f;

        [Header("Modo 3D en Tiempo Real — Carro y Carretera de Tierra")]
        [SerializeField] private Transform doctorCarTransform;
        [SerializeField] private Transform carSeatCameraAnchor;
        [SerializeField] private Transform steeringWheelPivot;
        [SerializeField] private Transform exitStandingAnchor;
        [SerializeField] private float approachDistance = 88.0f;
        [SerializeField] private float phase1DriveDuration = 7.6f;
        [SerializeField] private float phase2ExitDuration = 2.4f;
        [SerializeField] private float phase3CamcorderDuration = 2.4f;

        [Header("Tensión en Ventana Superior (Opcional)")]
        [SerializeField] private Light upstairsWindowTeaseLight;

        [Header("Referencias de Escena")]
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private CamcorderController camcorderController;
        [SerializeField] private Volume baseVolume;

        [Header("Overlay VHS")]
        [SerializeField] private GameObject cutsceneOverlayRoot;
        [SerializeField] private Image staticFadeOverlay;
        [SerializeField] private Image vhsScanBar;
        [SerializeField] private TMP_Text statusTagText;
        [SerializeField] private TMP_Text synopsisSubtitleText;
        [SerializeField] private TMP_Text skipHintText;

        [TextArea(2, 5)]
        [SerializeField] private string arrivalSubtitle =
            "NOV. 08. 2004 — 23:05. Caso sin resolver. Mis amigos vinieron a investigar reportes de una aparición en esta cabaña y desaparecieron. Voy a entrar a buscarlos.";

        private InputAction skipAction;
        private AudioSource audioSrc;
        private AudioSource radioSource;
        private AudioSource engineLoopSource;

        private AudioClip sfxEngineLoop;
        private AudioClip sfxRadioProcedural;
        private AudioClip sfxRadioClickOff;
        private AudioClip sfxEngineOff;
        private AudioClip sfxDoorOpen;
        private AudioClip sfxDoorSlam;
        private AudioClip sfxTapeOn;

        private VideoPlayer videoPlayer;
        private RenderTexture videoRT;
        private GameObject videoCanvasOverlay;

        private DepthOfField runtimeDof;
        private FilmGrain runtimeGrain;
        private ChromaticAberration runtimeChroma;
        private bool initialDofActive;
        private float initialGrain = 0.22f;
        private float initialChroma = 0f;

        private Vector3 finalCarPos;
        private Quaternion finalCarRot;
        private Quaternion steeringBaseLocalRot;
        private Light[] carHeadlights;
        private float[] carHeadlightBaseIntensities;

        private Vector3 finalPlayerPos;
        private Quaternion finalPlayerRot;
        private Vector3 defaultPivotLocalPos;

        private bool isPlaying;
        private bool finished;

        private void Awake()
        {
            if (playerController == null) playerController = FindAnyObjectByType<FirstPersonController>();
            if (camcorderController == null) camcorderController = FindAnyObjectByType<CamcorderController>();

            if (doctorCarTransform == null)
            {
                GameObject carGo = GameObject.Find("DoctorCar_Sedan");
                if (carGo != null) doctorCarTransform = carGo.transform;
            }
            if (carSeatCameraAnchor == null && doctorCarTransform != null)
            {
                carSeatCameraAnchor = doctorCarTransform.Find("CarSeatCameraAnchor");
            }
            if (steeringWheelPivot == null && doctorCarTransform != null)
            {
                Transform interior = doctorCarTransform.Find("Interior_Cabin");
                if (interior != null) steeringWheelPivot = interior.Find("SteeringWheel_Pivot");
            }

            if (cameraPivot == null && playerController != null)
            {
                UnityEngine.Camera cam = playerController.GetComponentInChildren<UnityEngine.Camera>();
                if (cam != null)
                {
                    cameraPivot = cam.transform.parent != null && cam.transform.parent != playerController.transform
                        ? cam.transform.parent
                        : cam.transform;
                }
            }

            if (baseVolume == null)
            {
                GameObject v = GameObject.Find("Base_GlobalVolume");
                if (v != null) baseVolume = v.GetComponent<Volume>();
            }

            StoryObjectiveManager mgr = StoryObjectiveManager.Instance ?? FindAnyObjectByType<StoryObjectiveManager>();
            if (mgr != null) mgr.ExternalIntroControlled = true;

            skipAction = new InputAction("SkipCarCutscene", InputActionType.Button, "<Keyboard>/space");

            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0f;

            radioSource = gameObject.AddComponent<AudioSource>();
            radioSource.playOnAwake = false;
            radioSource.loop = true;
            radioSource.spatialBlend = 0f;
            radioSource.volume = radioVolume;

            engineLoopSource = gameObject.AddComponent<AudioSource>();
            engineLoopSource.playOnAwake = false;
            engineLoopSource.loop = true;
            engineLoopSource.spatialBlend = 0f;
            engineLoopSource.volume = 0.56f;

            sfxEngineLoop = CreateEngineAndDirtRoadLoopClip();
            if (carRadioClip == null) sfxRadioProcedural = CreateCreepyAmRadioLoopClip();
            sfxRadioClickOff = CreateRadioSwitchOffClickClip();
            sfxEngineOff = CreateEngineShutoffClip();
            sfxDoorOpen = CreateCarDoorOpenClip();
            sfxDoorSlam = CreateCarDoorSlamClip();
            sfxTapeOn = CreateVhsPowerOnClip();
        }

        private void OnEnable() => skipAction?.Enable();
        private void OnDisable() => skipAction?.Disable();

        private void OnDestroy()
        {
            skipAction?.Dispose();
            if (sfxEngineLoop != null) Destroy(sfxEngineLoop);
            if (sfxRadioProcedural != null) Destroy(sfxRadioProcedural);
            if (sfxRadioClickOff != null) Destroy(sfxRadioClickOff);
            if (sfxEngineOff != null) Destroy(sfxEngineOff);
            if (sfxDoorOpen != null) Destroy(sfxDoorOpen);
            if (sfxDoorSlam != null) Destroy(sfxDoorSlam);
            if (sfxTapeOn != null) Destroy(sfxTapeOn);
            CleanupVideoResources();
        }

        private void Start()
        {
            if (doctorCarTransform != null)
            {
                finalCarPos = doctorCarTransform.position;
                finalCarRot = doctorCarTransform.rotation;
                carHeadlights = doctorCarTransform.GetComponentsInChildren<Light>(true);
                carHeadlightBaseIntensities = new float[carHeadlights.Length];
                for (int i = 0; i < carHeadlights.Length; i++)
                {
                    carHeadlightBaseIntensities[i] = carHeadlights[i].intensity;
                }
            }

            if (steeringWheelPivot != null)
            {
                steeringBaseLocalRot = steeringWheelPivot.localRotation;
            }

            if (playerController != null)
            {
                finalPlayerPos = exitStandingAnchor != null ? exitStandingAnchor.position : playerController.transform.position;
                finalPlayerRot = exitStandingAnchor != null ? exitStandingAnchor.rotation : playerController.transform.rotation;
            }
            if (cameraPivot != null)
            {
                defaultPivotLocalPos = cameraPivot.localPosition;
            }

            EnsureOverlayReferences();
            CacheVolumeOverrides();
            BeginCutscene();
        }

        private void Update()
        {
            if (!isPlaying) return;
            if (skipAction.WasPressedThisFrame())
            {
                FinishCutscene();
            }
        }

        private void EnsureOverlayReferences()
        {
            if (cutsceneOverlayRoot != null) return;
            GameObject found = GameObject.Find("ArrivalCutsceneOverlay");
            if (found != null)
            {
                cutsceneOverlayRoot = found;
                Transform fadeT = found.transform.Find("StaticFadeOverlay");
                if (fadeT != null) staticFadeOverlay = fadeT.GetComponent<Image>();
                Transform scanT = found.transform.Find("VHSScanBar");
                if (scanT != null) vhsScanBar = scanT.GetComponent<Image>();
                Transform tagT = found.transform.Find("CutsceneStatusTag");
                if (tagT != null) statusTagText = tagT.GetComponent<TMP_Text>();
                Transform subT = found.transform.Find("SubtitlePanel/SynopsisSubtitleText");
                if (subT != null) synopsisSubtitleText = subT.GetComponent<TMP_Text>();
                Transform hintT = found.transform.Find("SubtitlePanel/SkipHintText");
                if (hintT != null) skipHintText = hintT.GetComponent<TMP_Text>();
            }
        }

        private void CacheVolumeOverrides()
        {
            if (baseVolume == null || baseVolume.profile == null) return;

            if (!baseVolume.profile.TryGet(out runtimeDof))
            {
                runtimeDof = baseVolume.profile.Add<DepthOfField>(true);
                initialDofActive = false;
            }
            else
            {
                initialDofActive = runtimeDof.active;
            }

            if (!baseVolume.profile.TryGet(out runtimeGrain)) runtimeGrain = baseVolume.profile.Add<FilmGrain>(true);
            runtimeGrain.intensity.overrideState = true;
            initialGrain = runtimeGrain.intensity.value;

            if (!baseVolume.profile.TryGet(out runtimeChroma)) runtimeChroma = baseVolume.profile.Add<ChromaticAberration>(true);
            runtimeChroma.intensity.overrideState = true;
            initialChroma = runtimeChroma.intensity.value;
        }

        private void BeginCutscene()
        {
            isPlaying = true;
            finished = false;

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.ExternalIntroControlled = true;
                StoryObjectiveManager.Instance.SetExternalIntroActive(true);
            }

            if (introVideoClip != null)
            {
                StartCoroutine(PlayVideoModeRoutine());
            }
            else
            {
                StartCoroutine(PlayRealTime3DRoutine());
            }
        }

        private IEnumerator PlayVideoModeRoutine()
        {
            Canvas canvas = FindAnyObjectByType<Canvas>();
            videoCanvasOverlay = new GameObject("IntroVideoOverlay", typeof(RectTransform), typeof(RawImage));
            if (canvas != null) videoCanvasOverlay.transform.SetParent(canvas.transform, false);

            RectTransform rt = videoCanvasOverlay.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            videoRT = new RenderTexture(1920, 1080, 0);
            RawImage raw = videoCanvasOverlay.GetComponent<RawImage>();
            raw.texture = videoRT;
            raw.color = Color.white;

            GameObject hintGo = new GameObject("VideoSkipHint", typeof(RectTransform), typeof(TextMeshProUGUI));
            hintGo.transform.SetParent(videoCanvasOverlay.transform, false);
            RectTransform hRt = hintGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.5f, 0f);
            hRt.anchorMax = new Vector2(0.5f, 0f);
            hRt.pivot = new Vector2(0.5f, 0f);
            hRt.anchoredPosition = new Vector2(0f, 30f);
            hRt.sizeDelta = new Vector2(460f, 36f);
            var hTmp = hintGo.GetComponent<TextMeshProUGUI>();
            hTmp.text = "[ESPACIO] SALTAR VIDEO";
            hTmp.fontSize = 18f;
            hTmp.alignment = TextAlignmentOptions.Center;
            hTmp.color = new Color(0.92f, 0.94f, 0.90f, 0.80f);

            videoPlayer = gameObject.AddComponent<VideoPlayer>();
            videoPlayer.playOnAwake = false;
            videoPlayer.clip = introVideoClip;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.targetTexture = videoRT;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.SetTargetAudioSource(0, audioSrc);

            bool videoDone = false;
            videoPlayer.loopPointReached += _ => videoDone = true;
            videoPlayer.Prepare();

            float waitPrep = 0f;
            while (!videoPlayer.isPrepared && waitPrep < 5f && isPlaying)
            {
                waitPrep += Time.unscaledDeltaTime;
                yield return null;
            }

            if (isPlaying)
            {
                videoPlayer.Play();
                while (!videoDone && isPlaying)
                {
                    yield return null;
                }
            }

            if (!finished) FinishCutscene();
        }

        private IEnumerator PlayRealTime3DRoutine()
        {
            if (cutsceneOverlayRoot != null) cutsceneOverlayRoot.SetActive(true);
            if (skipHintText != null) skipHintText.text = "[ESPACIO] SALTAR SECUENCIA";
            if (synopsisSubtitleText != null) synopsisSubtitleText.text = "";
            if (statusTagText != null) statusTagText.text = "23:04   CARRETERA DEL BOSQUE  //  RADIO AM 1040";

            if (camcorderController != null)
            {
                camcorderController.SetCamcorderActive(false, notify: true);
            }

            if (upstairsWindowTeaseLight != null)
            {
                upstairsWindowTeaseLight.enabled = true;
            }

            CharacterController cc = playerController != null ? playerController.GetComponent<CharacterController>() : null;
            if (cc != null) cc.enabled = false;

            // Recorrido sobre la carretera recta de tierra (-Z hacia la cabaña en +Z) terminando exactamente en finalCarPos
            Vector3 roadStartPos = new Vector3(0.0f, finalCarPos.y, finalCarPos.z - Mathf.Max(20f, approachDistance));
            Quaternion roadStraightRot = Quaternion.Euler(0f, 0f, 0f);

            if (doctorCarTransform != null)
            {
                doctorCarTransform.position = roadStartPos;
                doctorCarTransform.rotation = roadStraightRot;
            }

            Vector3 standingEyePos = finalPlayerPos + defaultPivotLocalPos;
            Vector3 preStepPos = standingEyePos - Vector3.forward * 1.35f;

            // =========================================================================
            // FASE 1 (~7.6s) — RECORRIDO POR CARRETERA DE TIERRA + RADIO AM DE FONDO
            // =========================================================================
            if (engineLoopSource != null && sfxEngineLoop != null)
            {
                engineLoopSource.clip = sfxEngineLoop;
                engineLoopSource.pitch = 1.05f;
                engineLoopSource.volume = 0.56f;
                engineLoopSource.Play();
            }

            AudioClip radioClip = carRadioClip != null ? carRadioClip : sfxRadioProcedural;
            if (radioSource != null && radioClip != null)
            {
                radioSource.clip = radioClip;
                radioSource.volume = radioVolume;
                radioSource.Play();
            }

            float t = 0f;
            float driveDur = Mathf.Max(3.5f, phase1DriveDuration);
            while (t < driveDur && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / driveDur);

                // Velocidad de crucero sobre tierra y desaceleración realista en el tramo final (u = 0.72..1.0)
                float progress;
                if (u < 0.72f)
                {
                    progress = (u / 0.72f) * 0.80f;
                }
                else
                {
                    float du = (u - 0.72f) / 0.28f;
                    float decel = 1f - Mathf.Pow(1f - du, 2.6f);
                    progress = 0.80f + 0.20f * decel;
                }

                // Micro-curvas naturales del camino de tierra y ajuste suave al estacionar
                float lateralCurve = Mathf.Sin(progress * Mathf.PI * 2.0f) * 0.45f * (1f - progress);
                Vector3 basePos = Vector3.Lerp(roadStartPos, finalCarPos, progress);
                basePos.x += lateralCurve;

                // Baches y balanceo de suspensión sobre camino irregular (se calma al frenar)
                float speedFactor = u < 0.72f ? 1f : Mathf.Clamp01(1f - (u - 0.72f) / 0.28f);
                float bumpY = (Mathf.PerlinNoise(t * 7.8f, 0.35f) - 0.5f) * 0.065f * speedFactor;
                float rollDeg = (Mathf.PerlinNoise(t * 4.2f, 2.7f) - 0.5f) * 2.4f * speedFactor;

                // Cabeceo al frenar frente a la cabaña
                float brakePitch = 0f;
                if (u > 0.76f)
                {
                    float bu = (u - 0.76f) / 0.24f;
                    brakePitch = Mathf.Sin(bu * Mathf.PI) * 2.1f * (1f - bu * 0.35f);
                }

                // Orientación suave hacia la posición estacionada en el último 30%
                float parkBlend = Mathf.Clamp01((progress - 0.70f) / 0.30f);
                float smoothPark = parkBlend * parkBlend * (3f - 2f * parkBlend);
                float roadHeading = Mathf.Cos(progress * Mathf.PI * 2.0f) * 2.2f * (1f - progress);
                Quaternion baseRot = Quaternion.Slerp(Quaternion.Euler(0f, roadHeading, 0f), finalCarRot, smoothPark);

                if (doctorCarTransform != null)
                {
                    basePos.y = finalCarPos.y + bumpY * 0.65f;
                    doctorCarTransform.position = basePos;
                    doctorCarTransform.rotation = baseRot * Quaternion.Euler(brakePitch, 0f, rollDeg);
                }

                // Girar el volante ligeramente acorde al camino
                if (steeringWheelPivot != null)
                {
                    float steerAngle = -roadHeading * 9.5f - (parkBlend > 0f && parkBlend < 0.98f ? 14f * Mathf.Sin(parkBlend * Mathf.PI) : 0f);
                    steeringWheelPivot.localRotation = steeringBaseLocalRot * Quaternion.Euler(0f, 0f, steerAngle);
                }

                // Cámara en primera persona desde el asiento del conductor (ve volante, tablero encendido y carretera)
                if (cameraPivot != null && carSeatCameraAnchor != null)
                {
                    cameraPivot.position = carSeatCameraAnchor.position + new Vector3(0f, bumpY * 0.35f, 0f);
                    float lookYaw = (doctorCarTransform != null ? doctorCarTransform.eulerAngles.y : 0f) + Mathf.Sin(u * Mathf.PI * 1.5f) * 2.8f;
                    float lookPitch = 5.5f + brakePitch * 0.65f; // Inclinación suave que encuadra tablero + volante + carretera
                    cameraPivot.rotation = Quaternion.Euler(lookPitch, lookYaw, rollDeg * 0.45f);
                }

                // Bajar revoluciones del motor al frenar
                if (engineLoopSource != null)
                {
                    engineLoopSource.pitch = Mathf.Lerp(0.76f, 1.08f, speedFactor);
                    engineLoopSource.volume = Mathf.Lerp(0.32f, 0.56f, speedFactor);
                }

                if (statusTagText != null && u > 0.72f)
                {
                    statusTagText.text = "23:05   LLEGADA A LA CABAÑA";
                }

                // Fade inicial suave desde negro (0 - 1.0s)
                if (staticFadeOverlay != null)
                {
                    Color c = staticFadeOverlay.color;
                    c.a = Mathf.Clamp01(1f - (t / 1.0f));
                    staticFadeOverlay.color = c;
                }
                if (vhsScanBar != null) vhsScanBar.enabled = false;

                yield return null;
            }

            // Estacionar completamente y apagar la radio con clic seco + detener motor
            if (doctorCarTransform != null)
            {
                doctorCarTransform.position = finalCarPos;
                doctorCarTransform.rotation = finalCarRot;
            }
            if (steeringWheelPivot != null) steeringWheelPivot.localRotation = steeringBaseLocalRot;

            if (radioSource != null) radioSource.Stop();
            if (engineLoopSource != null) engineLoopSource.Stop();
            if (audioSrc != null && sfxRadioClickOff != null) audioSrc.PlayOneShot(sfxRadioClickOff, 0.85f);

            // =========================================================================
            // FASE 2 (~2.4s) — APAGADO DEL MOTOR, PARPADEO DE FAROS Y BAJADA DEL CARRO
            // =========================================================================
            if (audioSrc != null && sfxEngineOff != null) audioSrc.PlayOneShot(sfxEngineOff, 0.74f);

            Vector3 seatWorldPos = carSeatCameraAnchor != null ? carSeatCameraAnchor.position : finalCarPos + new Vector3(-0.38f, 1.14f, -0.05f);
            Vector3 outsideDoorPos = finalCarPos + (doctorCarTransform != null ? -doctorCarTransform.right * 1.55f : Vector3.left * 1.55f) + Vector3.up * 1.55f;

            bool doorOpenPlayed = false;
            bool doorSlamPlayed = false;
            t = 0f;
            while (t < phase2ExitDuration && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.1f, phase2ExitDuration));

                if (carHeadlights != null && t >= 0.12f && t <= 0.62f)
                {
                    float flick = (Mathf.PerlinNoise(t * 28f, 1.9f) > 0.55f) ? 0.45f : 0.95f;
                    SetCarHeadlightsMultiplier(flick);
                }
                else
                {
                    SetCarHeadlightsMultiplier(1f);
                }

                if (!doorOpenPlayed && t >= 0.42f)
                {
                    doorOpenPlayed = true;
                    if (audioSrc != null && sfxDoorOpen != null) audioSrc.PlayOneShot(sfxDoorOpen, 0.78f);
                }

                if (!doorSlamPlayed && t >= 1.88f)
                {
                    doorSlamPlayed = true;
                    if (audioSrc != null && sfxDoorSlam != null) audioSrc.PlayOneShot(sfxDoorSlam, 0.85f);
                    if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.05f, 0.16f);
                }

                if (cameraPivot != null)
                {
                    Vector3 camPos;
                    float lookYaw;
                    float lookPitch;

                    if (u < 0.45f)
                    {
                        float e1 = u / 0.45f;
                        float s1 = e1 * e1 * (3f - 2f * e1);
                        camPos = Vector3.Lerp(seatWorldPos, outsideDoorPos, s1);
                        lookYaw = Mathf.Lerp(8f, -22f, s1);
                        lookPitch = Mathf.Lerp(5f, 9f, s1);
                    }
                    else
                    {
                        float e2 = (u - 0.45f) / 0.55f;
                        float s2 = e2 * e2 * (3f - 2f * e2);
                        camPos = Vector3.Lerp(outsideDoorPos, preStepPos, s2);
                        float bobY = Mathf.Abs(Mathf.Sin(e2 * Mathf.PI * 3f)) * 0.055f;
                        float bobX = Mathf.Cos(e2 * Mathf.PI * 1.5f) * 0.03f;
                        camPos += new Vector3(bobX, bobY, 0f);
                        lookYaw = Mathf.Lerp(-22f, -4f, s2);
                        lookPitch = Mathf.Lerp(9f, -6f, s2);
                    }

                    cameraPivot.position = camPos;
                    cameraPivot.rotation = Quaternion.Euler(lookPitch, lookYaw, 0f);
                }

                yield return null;
            }

            SetCarHeadlightsMultiplier(1f);

            // =========================================================================
            // FASE 3 (~2.4s) — PASOS HACIA LA CABAÑA, LUZ EN VENTANA SUPERIOR Y VHS ON
            // =========================================================================
            bool camOnTriggered = false;
            bool windowLightSnappedOff = false;
            t = 0f;
            while (t < phase3CamcorderDuration && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(0.1f, phase3CamcorderDuration));

                if (!camOnTriggered && t >= 0.32f)
                {
                    camOnTriggered = true;
                    if (audioSrc != null && sfxTapeOn != null) audioSrc.PlayOneShot(sfxTapeOn, 0.78f);
                    if (camcorderController != null)
                    {
                        camcorderController.SetCamcorderActive(true, notify: true);
                        camcorderController.SetLampActive(true, notify: true);
                    }
                    if (statusTagText != null) statusTagText.text = "● REC   CINTA #01 — CABAÑA";
                }

                if (!windowLightSnappedOff && t >= 0.85f)
                {
                    windowLightSnappedOff = true;
                    if (upstairsWindowTeaseLight != null) upstairsWindowTeaseLight.enabled = false;
                }

                if (cameraPivot != null)
                {
                    float walkU = Mathf.Clamp01(u / 0.75f);
                    float smoothWalk = walkU * walkU * (3f - 2f * walkU);
                    Vector3 pos = Vector3.Lerp(preStepPos, standingEyePos, smoothWalk);
                    float stepBob = (walkU < 1f) ? Mathf.Abs(Mathf.Sin(walkU * Mathf.PI * 2.5f)) * 0.045f : 0f;
                    pos.y += stepBob;

                    float pitchCurve = u < 0.45f
                        ? Mathf.Lerp(-6f, -16f, u / 0.45f)
                        : Mathf.Lerp(-16f, 0f, (u - 0.45f) / 0.55f);
                    float yawCurve = Mathf.Lerp(-4f, 0f, u);

                    cameraPivot.position = pos;
                    cameraPivot.rotation = Quaternion.Euler(pitchCurve, yawCurve, 0f);
                }

                float vhsBoot = Mathf.Clamp01((t - 0.32f) / 1.0f);
                if (t >= 0.32f)
                {
                    if (staticFadeOverlay != null)
                    {
                        Color c = staticFadeOverlay.color;
                        c.a = (1f - vhsBoot) * 0.70f * (0.65f + 0.35f * Mathf.PerlinNoise(t * 42f, 0.5f));
                        staticFadeOverlay.color = c;
                    }
                    if (vhsScanBar != null)
                    {
                        bool showBar = vhsBoot < 0.95f;
                        vhsScanBar.enabled = showBar;
                        if (showBar)
                        {
                            RectTransform rt = vhsScanBar.rectTransform;
                            float y = Mathf.Repeat(t * 1.25f, 1f);
                            rt.anchorMin = new Vector2(0f, y);
                            rt.anchorMax = new Vector2(1f, y);
                            rt.sizeDelta = new Vector2(0f, Mathf.Lerp(26f, 8f, vhsBoot));
                        }
                    }
                    if (runtimeDof != null)
                    {
                        bool blur = vhsBoot < 0.85f;
                        runtimeDof.active = blur || initialDofActive;
                        if (blur)
                        {
                            runtimeDof.mode.Override(DepthOfFieldMode.Gaussian);
                            runtimeDof.gaussianStart.Override(Mathf.Lerp(0.3f, 8f, vhsBoot));
                            runtimeDof.gaussianEnd.Override(Mathf.Lerp(2.2f, 20f, vhsBoot));
                            runtimeDof.gaussianMaxRadius.Override(Mathf.Lerp(1.1f, 0.1f, vhsBoot));
                        }
                    }
                    if (runtimeGrain != null) runtimeGrain.intensity.value = Mathf.Lerp(0.95f, initialGrain, vhsBoot);
                    if (runtimeChroma != null) runtimeChroma.intensity.value = Mathf.Lerp(0.62f, initialChroma, vhsBoot);
                }

                if (synopsisSubtitleText != null && t >= 0.42f)
                {
                    float typeT = Mathf.Clamp01((t - 0.42f) / 1.75f);
                    int len = Mathf.Clamp(Mathf.FloorToInt(arrivalSubtitle.Length * typeT), 0, arrivalSubtitle.Length);
                    synopsisSubtitleText.text = arrivalSubtitle.Substring(0, len);
                }

                yield return null;
            }

            if (cc != null) cc.enabled = true;
            if (!finished) FinishCutscene();
        }

        public void FinishCutscene()
        {
            if (finished) return;
            finished = true;
            isPlaying = false;

            StopAllCoroutines();
            if (audioSrc != null) audioSrc.Stop();
            if (radioSource != null) radioSource.Stop();
            if (engineLoopSource != null) engineLoopSource.Stop();
            CleanupVideoResources();

            if (doctorCarTransform != null)
            {
                doctorCarTransform.position = finalCarPos;
                doctorCarTransform.rotation = finalCarRot;
            }
            if (steeringWheelPivot != null) steeringWheelPivot.localRotation = steeringBaseLocalRot;
            SetCarHeadlightsMultiplier(1f);

            if (upstairsWindowTeaseLight != null)
            {
                upstairsWindowTeaseLight.enabled = false;
            }

            if (cutsceneOverlayRoot != null) cutsceneOverlayRoot.SetActive(false);
            if (runtimeDof != null) runtimeDof.active = initialDofActive;
            if (runtimeGrain != null) runtimeGrain.intensity.value = initialGrain;
            if (runtimeChroma != null) runtimeChroma.intensity.value = initialChroma;

            if (playerController != null)
            {
                CharacterController cc = playerController.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerController.transform.position = finalPlayerPos;
                playerController.transform.rotation = finalPlayerRot;
                if (cc != null) cc.enabled = true;
            }

            if (cameraPivot != null)
            {
                cameraPivot.localPosition = defaultPivotLocalPos;
                cameraPivot.localRotation = Quaternion.identity;
            }

            if (playerController != null)
            {
                playerController.SyncLookAnglesFromTransform();
            }

            if (camcorderController != null)
            {
                camcorderController.SetCamcorderActive(true, notify: true);
                camcorderController.SetLampActive(true, notify: true);
            }

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.SetExternalIntroActive(false);
            }
            else if (playerController != null)
            {
                playerController.SetControlPaused(false, false, false);
                playerController.SetCursorLocked(true);
            }
        }

        private void SetCarHeadlightsMultiplier(float mult)
        {
            if (carHeadlights == null || carHeadlightBaseIntensities == null) return;
            for (int i = 0; i < carHeadlights.Length; i++)
            {
                if (carHeadlights[i] != null && carHeadlights[i].type == LightType.Spot)
                {
                    carHeadlights[i].intensity = carHeadlightBaseIntensities[i] * mult;
                }
            }
        }

        private void CleanupVideoResources()
        {
            if (videoPlayer != null)
            {
                videoPlayer.Stop();
                Destroy(videoPlayer);
                videoPlayer = null;
            }
            if (videoCanvasOverlay != null)
            {
                Destroy(videoCanvasOverlay);
                videoCanvasOverlay = null;
            }
            if (videoRT != null)
            {
                videoRT.Release();
                Destroy(videoRT);
                videoRT = null;
            }
        }

        private static AudioClip CreateEngineAndDirtRoadLoopClip()
        {
            const int sr = 22050;
            const float dur = 4.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 551122u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Motor sedán 90s grave + grava constante bajo neumáticos
                float eng = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.28f
                          + Mathf.Sin(2f * Mathf.PI * 116f * t) * 0.14f
                          + Mathf.Sin(2f * Mathf.PI * 29f * t) * 0.16f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.78f + w * 0.22f;
                float crunch = (Mathf.Sin(2f * Mathf.PI * 3.5f * t) * 0.25f + 0.75f) * lp * 0.42f;
                data[i] = Mathf.Clamp(eng + crunch, -0.88f, 0.88f);
            }
            AudioClip c = AudioClip.Create("SFX_CarEngineDirtLoop", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCreepyAmRadioLoopClip()
        {
            const int sr = 22050;
            const float dur = 10.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 10402004u;
            float bp1 = 0f, bp2 = 0f;

            // Notas lentas en tono menor inquietante filtradas como radio AM antigua (banda angosta 500-2200 Hz)
            float[] melody = { 293.66f, 311.13f, 261.63f, 220.00f, 233.08f, 207.65f, 196.00f, 220.00f };

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;

                int noteIdx = Mathf.FloorToInt(t / 1.25f) % melody.Length;
                float noteLocalT = t % 1.25f;
                float env = Mathf.Sin(Mathf.Clamp01(noteLocalT / 1.25f) * Mathf.PI);
                float wow = 1f + Mathf.Sin(2f * Mathf.PI * 1.4f * t) * 0.012f; // desafinación vieja AM
                float f = melody[noteIdx] * wow;

                float organ = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.45f
                             + Mathf.Sin(2f * Mathf.PI * f * 2.0f * t) * 0.24f
                             + Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.18f) * env;

                // Interferencia periódica de estática de señal débil en el bosque
                float fadeSignal = 0.48f + 0.52f * Mathf.PerlinNoise(t * 1.1f, 0.8f);
                float staticBurst = Mathf.PerlinNoise(t * 4.5f, 3.2f) > 0.62f ? 0.45f : 0.14f;
                float raw = organ * fadeSignal + w * staticBurst + Mathf.Sin(2f * Mathf.PI * 1020f * t) * 0.03f;

                // Filtro paso-banda estilo bocina vieja de tablero AM + saturación leve
                bp1 = bp1 * 0.62f + raw * 0.38f;
                bp2 = bp2 * 0.92f + bp1 * 0.08f;
                float amSound = (float)System.Math.Tanh((bp1 - bp2) * 2.4f) * 0.62f;

                data[i] = Mathf.Clamp(amSound, -0.88f, 0.88f);
            }

            AudioClip c = AudioClip.Create("SFX_CarAmRadioCreepyLoop", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateRadioSwitchOffClickClip()
        {
            const int sr = 22050;
            const float dur = 0.12f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 889911u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float click = Mathf.Exp(-t * 115f) * (w * 0.72f + Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.45f);
                float pop = Mathf.Exp(-t * 38f) * Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.45f;
                data[i] = Mathf.Clamp(click + pop, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_CarRadioOffClick", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateEngineShutoffClip()
        {
            const int sr = 22050;
            const float dur = 1.15f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 123789u;
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float norm = t / dur;
                float rpmFreq = Mathf.Lerp(46f, 12f, norm * norm);
                phase += (2f * Mathf.PI * rpmFreq) / sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.90f + w * 0.10f;
                float env = Mathf.Clamp01(1f - Mathf.Pow(norm, 1.5f));
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * 0.45f + lp * 0.35f) * env, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SFX_CarEngineOff", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCarDoorOpenClip()
        {
            const int sr = 22050;
            const float dur = 0.55f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 224466u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float latch = Mathf.Exp(-t * 46f) * (w * 0.65f + Mathf.Sin(2f * Mathf.PI * 580f * t) * 0.28f);
                float hinge = (t > 0.12f) ? Mathf.Sin(2f * Mathf.PI * 220f * t) * Mathf.Exp(-(t - 0.12f) * 8f) * 0.14f : 0f;
                data[i] = Mathf.Clamp(latch + hinge, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_CarDoorOpen", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCarDoorSlamClip()
        {
            const int sr = 22050;
            const float dur = 0.55f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 334455u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float slam = Mathf.Exp(-t * 20f) * (Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.88f + w * 0.52f);
                data[i] = Mathf.Clamp(slam, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_CarDoorSlam", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateVhsPowerOnClip()
        {
            const int sr = 22050;
            const float dur = 0.75f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 776655u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float beep = (t > 0.06f && t < 0.24f) ? Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.26f : 0f;
                float burst = Mathf.Exp(-t * 4.8f) * w * 0.36f;
                float motor = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 340f, t / dur) * t) * Mathf.Exp(-t * 2.5f) * 0.14f;
                data[i] = Mathf.Clamp(beep + burst + motor, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_VhsPowerOn", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
