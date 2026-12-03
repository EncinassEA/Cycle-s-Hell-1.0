using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.Video;
using CyclesHell.AI;
using CyclesHell.Dialogue;
using CyclesHell.Player;
using CyclesHell.UI;

namespace CyclesHell.Camcorder
{
    /// <summary>
    /// Cinemática en 1.ª persona dentro del carro con brazos/manos visibles, radio hablada,
    /// encendido de videocámara 2004, apertura real de puerta del conductor y encuentro con Romario.
    /// - FASE 1 (~5.5s): Conduciendo por la carretera de tierra con manos en el volante + radio hablada (HUD VHS oculto).
    /// - FASE 2 (~2.0s): Frenado frente a la cabaña, mano derecha apaga estéreo/motor (radio se corta de golpe).
    /// - FASE 3 (~2.0s): Mano derecha toma la videocámara 2004 del asiento y la sube al ojo -> micro-estática + HUD VHS ON (LIGHT: OFF, NV: OFF).
    /// - FASE 4 (~3.0s): Mano izquierda acciona la manija, puerta del conductor abre en bisagra, salida + portazo + pasos hacia Romario.
    /// - Al entregar control (o saltar con Espacio): diálogo automático Detective <-> Romario y Romario pasa a seguirte con AllyFollower + CompanionBanter.
    /// 100% Unity 6, URP y exclusivamente UnityEngine.InputSystem.
    /// </summary>
    public class CarArrivalCutscene : MonoBehaviour
    {
        [Header("Modo Video Opcional (Arrastra aquí un .mp4 si deseas reemplazar el 3D)")]
        [SerializeField] private VideoClip introVideoClip;

        [Header("Radio Hablada del Carro (Arrastra un .mp3/.wav en Assets/Audio/Radio o déjalo vacío)")]
        public AudioClip carRadioVoiceClip;
        [HideInInspector] public AudioClip carRadioClip; // Compatibilidad retroactiva
        [SerializeField, Range(0f, 1f)] private float radioVolume = 0.58f;

        [Header("Modo 3D en Tiempo Real — Carro, Puerta y Videocámara")]
        [SerializeField] private Transform doctorCarTransform;
        [SerializeField] private Transform carSeatCameraAnchor;
        [SerializeField] private Transform steeringWheelPivot;
        [SerializeField] private Transform driverDoorPivot;
        [SerializeField] private Transform carCamcorderProp;
        [SerializeField] private Transform exitStandingAnchor;
        [SerializeField] private float approachDistance = 88.0f;
        [SerializeField] private float phase1DriveDuration = 5.5f;
        [SerializeField] private float phase2ShutoffDuration = 2.0f;
        [SerializeField] private float phase3CamcorderDuration = 2.0f;
        [SerializeField] private float phase4ExitDuration = 3.0f;
        [SerializeField] private float driverDoorOpenAngle = 66f;

        [Header("Encuentro con Romario")]
        [SerializeField] private AllyFollower romarioFollower;
        [SerializeField] private CompanionBanter romarioBanter;

        [Header("Tensión en Ventana Superior (Opcional)")]
        [SerializeField] private Light upstairsWindowTeaseLight;

        [Header("Referencias de Escena")]
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private CamcorderController camcorderController;
        [SerializeField] private Volume baseVolume;
        [SerializeField] private Volume nightVisionVolume;

        [Header("Overlay VHS")]
        [SerializeField] private GameObject cutsceneOverlayRoot;
        [SerializeField] private Image staticFadeOverlay;
        [SerializeField] private Image vhsScanBar;
        [SerializeField] private TMP_Text statusTagText;
        [SerializeField] private TMP_Text synopsisSubtitleText;
        [SerializeField] private TMP_Text skipHintText;

        [Header("Subtítulos de Radio Hablada (FASE 1)")]
        [TextArea(2, 3)]
        [SerializeField] private string radioSubtitleLine1 =
            "[RADIO FM]: \"...las autoridades continúan buscando a los jóvenes desaparecidos cerca del bosque al norte del condado...\"";
        [TextArea(2, 3)]
        [SerializeField] private string radioSubtitleLine2 =
            "[RADIO FM]: \"...testigos reportan luces extrañas en la vieja cabaña abandonada. Se recomienda no acercarse...\"";

        private InputAction skipAction;
        private AudioSource audioSrc;
        private AudioSource radioSource;
        private AudioSource engineLoopSource;

        private AudioClip sfxEngineLoop;
        private AudioClip sfxRadioVoiceProcedural;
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
        private Quaternion driverDoorClosedRot = Quaternion.identity;
        private Vector3 camcorderRestLocalPos;
        private Quaternion camcorderRestLocalRot;
        private Light[] carHeadlights;
        private float[] carHeadlightBaseIntensities;

        private Vector3 finalPlayerPos;
        private Quaternion finalPlayerRot;
        private Vector3 defaultPivotLocalPos;

        // Rig ligero 3D en 1.ª persona para la cinemática (brazos/manos + piernas sentadas)
        private GameObject fpsRigRoot;
        private Transform leftShoulderPivot;
        private Transform leftHandTip;
        private Transform rightShoulderPivot;
        private Transform rightHandTip;
        private Transform leftWheelGrip;
        private Transform rightWheelGrip;
        private Material matFpsJacket;
        private Material matFpsSkin;
        private Material matFpsTrousers;
        private Material matFpsCuff;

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
            if (driverDoorPivot == null && doctorCarTransform != null)
            {
                Transform body = doctorCarTransform.Find("Body_Structure");
                if (body != null) driverDoorPivot = body.Find("DriverDoor_HingePivot");
            }
            if (carCamcorderProp == null && doctorCarTransform != null)
            {
                Transform interior = doctorCarTransform.Find("Interior_Cabin");
                if (interior != null) carCamcorderProp = interior.Find("Car_CamcorderProp");
            }

            if (romarioFollower == null)
            {
                GameObject romGo = GameObject.Find("NPC_Romario");
                if (romGo != null) romarioFollower = romGo.GetComponent<AllyFollower>();
            }
            if (romarioBanter == null && romarioFollower != null)
            {
                romarioBanter = romarioFollower.GetComponent<CompanionBanter>();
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
            if (nightVisionVolume == null)
            {
                GameObject nv = GameObject.Find("NightVision_GlobalVolume");
                if (nv != null) nightVisionVolume = nv.GetComponent<Volume>();
            }

            // Bloquear inicialización automática de intro y de linterna/visión nocturna desde Awake
            StoryObjectiveManager mgr = StoryObjectiveManager.Instance ?? FindAnyObjectByType<StoryObjectiveManager>();
            if (mgr != null) mgr.ExternalIntroControlled = true;

            if (camcorderController != null)
            {
                camcorderController.ExternalCutsceneControlled = true;
                camcorderController.ForceState(camcorderOn: false, lampOn: false, nightVisionOn: false, inputEnabled: false, notify: false);
            }
            if (nightVisionVolume != null)
            {
                nightVisionVolume.weight = 0f;
            }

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
            engineLoopSource.volume = 0.52f;

            sfxEngineLoop = CreateEngineAndDirtRoadLoopClip();
            if (carRadioVoiceClip == null && carRadioClip == null)
            {
                sfxRadioVoiceProcedural = CreateSpokenAmRadioBroadcastClip();
            }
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
            if (sfxRadioVoiceProcedural != null) Destroy(sfxRadioVoiceProcedural);
            if (sfxRadioClickOff != null) Destroy(sfxRadioClickOff);
            if (sfxEngineOff != null) Destroy(sfxEngineOff);
            if (sfxDoorOpen != null) Destroy(sfxDoorOpen);
            if (sfxDoorSlam != null) Destroy(sfxDoorSlam);
            if (sfxTapeOn != null) Destroy(sfxTapeOn);
            if (matFpsJacket != null) Destroy(matFpsJacket);
            if (matFpsSkin != null) Destroy(matFpsSkin);
            if (matFpsTrousers != null) Destroy(matFpsTrousers);
            if (matFpsCuff != null) Destroy(matFpsCuff);
            CleanupVideoResources();
        }

        private void Start()
        {
            // Re-garantizar estado inicial apagado (Linterna OFF, Visión Nocturna OFF, HUD VHS oculto, UV bloqueado)
            if (camcorderController != null)
            {
                camcorderController.ForceState(camcorderOn: false, lampOn: false, nightVisionOn: false, inputEnabled: false, notify: true);
            }
            if (nightVisionVolume != null) nightVisionVolume.weight = 0f;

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
            if (driverDoorPivot != null)
            {
                driverDoorClosedRot = driverDoorPivot.localRotation;
            }

            EnsureCamcorderPropAndFpsRig();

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

        private void EnsureCamcorderPropAndFpsRig()
        {
            if (doctorCarTransform == null) return;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            matFpsJacket = MakeLitMat(urpLit, new Color(0.11f, 0.12f, 0.14f, 1f), 0.0f, 0.16f);
            matFpsCuff = MakeLitMat(urpLit, new Color(0.18f, 0.18f, 0.19f, 1f), 0.0f, 0.14f);
            matFpsSkin = MakeLitMat(urpLit, new Color(0.66f, 0.50f, 0.40f, 1f), 0.0f, 0.18f);
            matFpsTrousers = MakeLitMat(urpLit, new Color(0.09f, 0.10f, 0.13f, 1f), 0.0f, 0.12f);

            // Anclas de agarre en el volante para que las manos sigan el giro real
            if (steeringWheelPivot != null)
            {
                leftWheelGrip = steeringWheelPivot.Find("LeftHandGripAnchor");
                if (leftWheelGrip == null)
                {
                    GameObject lg = new GameObject("LeftHandGripAnchor");
                    lg.transform.SetParent(steeringWheelPivot, false);
                    lg.transform.localPosition = new Vector3(-0.165f, 0.03f, -0.02f);
                    leftWheelGrip = lg.transform;
                }
                rightWheelGrip = steeringWheelPivot.Find("RightHandGripAnchor");
                if (rightWheelGrip == null)
                {
                    GameObject rg = new GameObject("RightHandGripAnchor");
                    rg.transform.SetParent(steeringWheelPivot, false);
                    rg.transform.localPosition = new Vector3(0.165f, 0.03f, -0.02f);
                    rightWheelGrip = rg.transform;
                }
            }

            // Si no existe prop 3D de videocámara 2004 en el carro, construir uno estilizado sobre el asiento/consola
            if (carCamcorderProp == null)
            {
                Transform interior = doctorCarTransform.Find("Interior_Cabin");
                Transform parentT = interior != null ? interior : doctorCarTransform;
                GameObject camGo = new GameObject("Car_CamcorderProp");
                camGo.transform.SetParent(parentT, false);
                camGo.transform.localPosition = new Vector3(0.16f, 0.59f, 0.18f);
                camGo.transform.localRotation = Quaternion.Euler(4f, -22f, 0f);

                Material bodyMat = MakeLitMat(urpLit, new Color(0.08f, 0.09f, 0.10f, 1f), 0.25f, 0.28f);
                Material silverMat = MakeLitMat(urpLit, new Color(0.45f, 0.47f, 0.50f, 1f), 0.55f, 0.42f);
                Material screenMat = MakeLitMat(urpLit, new Color(0.10f, 0.16f, 0.12f, 1f), 0.0f, 0.18f);
                Material recLedMat = MakeLitMat(urpLit, new Color(0.85f, 0.12f, 0.10f, 1f), 0.0f, 0.20f);
                recLedMat.EnableKeyword("_EMISSION");
                recLedMat.SetColor("_EmissionColor", new Color(0.95f, 0.12f, 0.08f, 1f));

                AddCleanPrimitive(camGo.transform, "Cam_Body", PrimitiveType.Cube, Vector3.zero, new Vector3(0.09f, 0.10f, 0.19f), bodyMat);
                AddCleanPrimitive(camGo.transform, "Cam_Lens", PrimitiveType.Cylinder, new Vector3(0f, 0.005f, 0.115f), new Vector3(0.068f, 0.045f, 0.068f), silverMat, Quaternion.Euler(90f, 0f, 0f));
                AddCleanPrimitive(camGo.transform, "Cam_HandleTop", PrimitiveType.Cube, new Vector3(0f, 0.072f, 0.01f), new Vector3(0.032f, 0.022f, 0.14f), silverMat);
                AddCleanPrimitive(camGo.transform, "Cam_Viewfinder", PrimitiveType.Cube, new Vector3(0f, 0.03f, -0.105f), new Vector3(0.04f, 0.036f, 0.045f), bodyMat);
                AddCleanPrimitive(camGo.transform, "Cam_FlipScreen", PrimitiveType.Cube, new Vector3(-0.078f, 0.0f, -0.01f), new Vector3(0.072f, 0.052f, 0.008f), screenMat, Quaternion.Euler(0f, 22f, 0f));
                AddCleanPrimitive(camGo.transform, "Cam_RecLed", PrimitiveType.Sphere, new Vector3(0.025f, 0.035f, -0.098f), new Vector3(0.014f, 0.014f, 0.014f), recLedMat);

                carCamcorderProp = camGo.transform;
            }
            camcorderRestLocalPos = carCamcorderProp.localPosition;
            camcorderRestLocalRot = carCamcorderProp.localRotation;

            // Rig 1.ª persona ligero: piernas sentadas + brazos articulados con mangas y manos
            fpsRigRoot = new GameObject("FPS_DriverCutsceneRig");
            fpsRigRoot.transform.SetParent(doctorCarTransform, false);
            fpsRigRoot.transform.localPosition = Vector3.zero;
            fpsRigRoot.transform.localRotation = Quaternion.identity;

            // Piernas sentadas visibles al mirar hacia abajo
            GameObject legs = new GameObject("FPS_SeatedLegs");
            legs.transform.SetParent(fpsRigRoot.transform, false);
            AddCleanPrimitive(legs.transform, "Thigh_L", PrimitiveType.Capsule, new Vector3(-0.47f, 0.56f, 0.16f), new Vector3(0.14f, 0.24f, 0.14f), matFpsTrousers, Quaternion.Euler(84f, -6f, 0f));
            AddCleanPrimitive(legs.transform, "Thigh_R", PrimitiveType.Capsule, new Vector3(-0.29f, 0.56f, 0.16f), new Vector3(0.14f, 0.24f, 0.14f), matFpsTrousers, Quaternion.Euler(84f, 6f, 0f));
            AddCleanPrimitive(legs.transform, "Shin_L", PrimitiveType.Capsule, new Vector3(-0.48f, 0.34f, 0.39f), new Vector3(0.11f, 0.23f, 0.11f), matFpsTrousers, Quaternion.Euler(14f, 0f, 0f));
            AddCleanPrimitive(legs.transform, "Shin_R", PrimitiveType.Capsule, new Vector3(-0.28f, 0.34f, 0.40f), new Vector3(0.11f, 0.23f, 0.11f), matFpsTrousers, Quaternion.Euler(18f, 0f, 0f));

            // Torso inferior sutil (para que nunca se vea hueco al bajar la mirada)
            AddCleanPrimitive(legs.transform, "Seated_JacketTorso", PrimitiveType.Cube, new Vector3(-0.38f, 0.78f, -0.09f), new Vector3(0.36f, 0.38f, 0.18f), matFpsJacket);

            // Brazo izquierdo + Brazo derecho (apuntan con eje +Z hacia su objetivo de mano)
            leftShoulderPivot = CreateArticulatedArm("FPS_LeftArm", new Vector3(-0.56f, 0.96f, -0.02f), out leftHandTip);
            rightShoulderPivot = CreateArticulatedArm("FPS_RightArm", new Vector3(-0.20f, 0.96f, -0.02f), out rightHandTip);
        }

        private Transform CreateArticulatedArm(string armName, Vector3 shoulderLocalPos, out Transform handTip)
        {
            GameObject pivot = new GameObject(armName);
            pivot.transform.SetParent(fpsRigRoot.transform, false);
            pivot.transform.localPosition = shoulderLocalPos;

            // Manga de chamarra oscura + puño + mano esculpida orientada a lo largo de +Z (longitud ~0.48m)
            AddCleanPrimitive(pivot.transform, "UpperSleeve", PrimitiveType.Capsule, new Vector3(0f, -0.015f, 0.11f), new Vector3(0.095f, 0.14f, 0.095f), matFpsJacket, Quaternion.Euler(90f, 0f, 0f));
            AddCleanPrimitive(pivot.transform, "ForearmSleeve", PrimitiveType.Capsule, new Vector3(0f, -0.01f, 0.28f), new Vector3(0.082f, 0.13f, 0.082f), matFpsJacket, Quaternion.Euler(90f, 0f, 0f));
            AddCleanPrimitive(pivot.transform, "JacketCuff", PrimitiveType.Cylinder, new Vector3(0f, -0.008f, 0.385f), new Vector3(0.078f, 0.022f, 0.078f), matFpsCuff, Quaternion.Euler(90f, 0f, 0f));

            // Palma + pulgar + dedos ligeramente curvados para agarrar volante/cámara/manija
            AddCleanPrimitive(pivot.transform, "Hand_Palm", PrimitiveType.Cube, new Vector3(0f, -0.006f, 0.435f), new Vector3(0.074f, 0.032f, 0.082f), matFpsSkin);
            AddCleanPrimitive(pivot.transform, "Hand_Fingers", PrimitiveType.Cube, new Vector3(0f, -0.018f, 0.488f), new Vector3(0.068f, 0.026f, 0.052f), matFpsSkin, Quaternion.Euler(26f, 0f, 0f));
            float thumbX = armName.Contains("Left") ? 0.042f : -0.042f;
            AddCleanPrimitive(pivot.transform, "Hand_Thumb", PrimitiveType.Capsule, new Vector3(thumbX, 0.004f, 0.445f), new Vector3(0.024f, 0.032f, 0.024f), matFpsSkin, Quaternion.Euler(72f, thumbX > 0 ? -24f : 24f, 0f));

            GameObject tip = new GameObject("HandTip");
            tip.transform.SetParent(pivot.transform, false);
            tip.transform.localPosition = new Vector3(0f, -0.01f, 0.46f);
            handTip = tip.transform;

            return pivot.transform;
        }

        private void AimArmAtLocalTarget(Transform shoulderPivot, Vector3 targetLocalPosInCar, float rollDeg = 0f)
        {
            if (shoulderPivot == null || doctorCarTransform == null) return;
            Vector3 from = shoulderPivot.localPosition;
            Vector3 dir = targetLocalPosInCar - from;
            float dist = dir.magnitude;
            if (dist < 0.02f) return;

            // Ajustar ligeramente la escala Z del brazo para alcanzar tablero/asiento sin desconectar el hombro
            float zScale = Mathf.Clamp(dist / 0.46f, 0.72f, 1.38f);
            shoulderPivot.localScale = new Vector3(1f, 1f, zScale);
            shoulderPivot.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, rollDeg);
        }

        private static Material MakeLitMat(Shader shader, Color baseColor, float metallic, float smoothness)
        {
            Material m = new Material(shader);
            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return m;
        }

        private static GameObject AddCleanPrimitive(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat, Quaternion? localRot = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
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
            if (statusTagText != null) statusTagText.text = "23:04   CARRETERA DEL BOSQUE  //  RADIO FM 98.7";

            // Forzar HUD VHS OCULTO, Linterna OFF, Visión Nocturna OFF y UV bloqueado
            if (camcorderController != null)
            {
                camcorderController.ForceState(camcorderOn: false, lampOn: false, nightVisionOn: false, inputEnabled: false, notify: true);
            }
            if (nightVisionVolume != null) nightVisionVolume.weight = 0f;

            if (upstairsWindowTeaseLight != null) upstairsWindowTeaseLight.enabled = true;
            if (fpsRigRoot != null) fpsRigRoot.SetActive(true);
            if (carCamcorderProp != null)
            {
                carCamcorderProp.gameObject.SetActive(true);
                carCamcorderProp.localPosition = camcorderRestLocalPos;
                carCamcorderProp.localRotation = camcorderRestLocalRot;
            }
            if (driverDoorPivot != null) driverDoorPivot.localRotation = driverDoorClosedRot;

            CharacterController cc = playerController != null ? playerController.GetComponent<CharacterController>() : null;
            if (cc != null) cc.enabled = false;

            Vector3 roadStartPos = new Vector3(0.0f, finalCarPos.y, finalCarPos.z - Mathf.Max(20f, approachDistance));
            Quaternion roadStraightRot = Quaternion.Euler(0f, 0f, 0f);
            if (doctorCarTransform != null)
            {
                doctorCarTransform.position = roadStartPos;
                doctorCarTransform.rotation = roadStraightRot;
            }

            // =========================================================================
            // FASE 1 (~5.5s) — CONDUCIENDO CON MANOS EN VOLANTE + RADIO HABLADA
            // =========================================================================
            if (engineLoopSource != null && sfxEngineLoop != null)
            {
                engineLoopSource.clip = sfxEngineLoop;
                engineLoopSource.pitch = 1.05f;
                engineLoopSource.volume = 0.50f;
                engineLoopSource.Play();
            }

            AudioClip radioClip = carRadioVoiceClip != null
                ? carRadioVoiceClip
                : (carRadioClip != null ? carRadioClip : sfxRadioVoiceProcedural);
            if (radioSource != null && radioClip != null)
            {
                radioSource.clip = radioClip;
                radioSource.volume = radioVolume;
                radioSource.Play();
            }

            float driveDur = Mathf.Max(3.0f, phase1DriveDuration);
            float t = 0f;
            while (t < driveDur && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / driveDur);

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

                float lateralCurve = Mathf.Sin(progress * Mathf.PI * 2.0f) * 0.42f * (1f - progress);
                Vector3 basePos = Vector3.Lerp(roadStartPos, finalCarPos, progress);
                basePos.x += lateralCurve;

                float speedFactor = u < 0.72f ? 1f : Mathf.Clamp01(1f - (u - 0.72f) / 0.28f);
                float bumpY = (Mathf.PerlinNoise(t * 7.8f, 0.35f) - 0.5f) * 0.055f * speedFactor;
                float rollDeg = (Mathf.PerlinNoise(t * 4.2f, 2.7f) - 0.5f) * 2.2f * speedFactor;

                float brakePitch = 0f;
                if (u > 0.76f)
                {
                    float bu = (u - 0.76f) / 0.24f;
                    brakePitch = Mathf.Sin(bu * Mathf.PI) * 2.0f * (1f - bu * 0.35f);
                }

                float parkBlend = Mathf.Clamp01((progress - 0.70f) / 0.30f);
                float smoothPark = parkBlend * parkBlend * (3f - 2f * parkBlend);
                float roadHeading = Mathf.Cos(progress * Mathf.PI * 2.0f) * 2.2f * (1f - progress);
                Quaternion baseRot = Quaternion.Slerp(Quaternion.Euler(0f, roadHeading, 0f), finalCarRot, smoothPark);

                if (doctorCarTransform != null)
                {
                    basePos.y = finalCarPos.y + bumpY * 0.6f;
                    doctorCarTransform.position = basePos;
                    doctorCarTransform.rotation = baseRot * Quaternion.Euler(brakePitch, 0f, rollDeg);
                }

                if (steeringWheelPivot != null)
                {
                    float steerAngle = -roadHeading * 9.5f - (parkBlend > 0f && parkBlend < 0.98f ? 14f * Mathf.Sin(parkBlend * Mathf.PI) : 0f);
                    steeringWheelPivot.localRotation = steeringBaseLocalRot * Quaternion.Euler(0f, 0f, steerAngle);
                }

                // Ambas manos sujetan el volante en tiempo real
                UpdateHandsOnWheel();

                if (cameraPivot != null && carSeatCameraAnchor != null)
                {
                    cameraPivot.position = carSeatCameraAnchor.position + new Vector3(0f, bumpY * 0.30f, 0f);
                    float lookYaw = (doctorCarTransform != null ? doctorCarTransform.eulerAngles.y : 0f) + Mathf.Sin(u * Mathf.PI * 1.4f) * 2.4f;
                    float lookPitch = 8.5f + brakePitch * 0.55f; // Muestra manos en el volante, tablero y carretera
                    cameraPivot.rotation = Quaternion.Euler(lookPitch, lookYaw, rollDeg * 0.40f);
                }

                if (engineLoopSource != null)
                {
                    engineLoopSource.pitch = Mathf.Lerp(0.75f, 1.06f, speedFactor);
                    engineLoopSource.volume = Mathf.Lerp(0.28f, 0.50f, speedFactor);
                }

                // Subtítulos discretos de la radio hablada
                if (synopsisSubtitleText != null)
                {
                    if (t < 0.35f) synopsisSubtitleText.text = "";
                    else if (u < 0.52f) synopsisSubtitleText.text = radioSubtitleLine1;
                    else synopsisSubtitleText.text = radioSubtitleLine2;
                }

                if (staticFadeOverlay != null)
                {
                    Color c = staticFadeOverlay.color;
                    c.a = Mathf.Clamp01(1f - (t / 0.85f));
                    staticFadeOverlay.color = c;
                }
                if (vhsScanBar != null) vhsScanBar.enabled = false;

                yield return null;
            }

            // Estacionar completamente frente a la cabaña
            if (doctorCarTransform != null)
            {
                doctorCarTransform.position = finalCarPos;
                doctorCarTransform.rotation = finalCarRot;
            }
            if (steeringWheelPivot != null) steeringWheelPivot.localRotation = steeringBaseLocalRot;

            // =========================================================================
            // FASE 2 (~2.0s) — MANO DERECHA APAGA CARRO Y RADIO DE GOLPE
            // =========================================================================
            Vector3 rightWheelLocal = GetLocalInCar(rightWheelGrip, new Vector3(-0.22f, 0.88f, 0.34f));
            Vector3 stereoSwitchLocal = new Vector3(-0.04f, 0.79f, 0.56f);
            bool radioSwitchedOff = false;
            float shutDur = Mathf.Max(1.2f, phase2ShutoffDuration);
            t = 0f;
            while (t < shutDur && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / shutDur);

                // Mano izquierda queda sobre el volante; mano derecha va al tablero/estéreo y pulsa apagado
                Vector3 leftWheelLocal = GetLocalInCar(leftWheelGrip, new Vector3(-0.54f, 0.88f, 0.34f));
                AimArmAtLocalTarget(leftShoulderPivot, leftWheelLocal, -12f);

                float reachU = u < 0.55f
                    ? SmoothStep01(u / 0.55f)
                    : 1f - SmoothStep01((u - 0.68f) / 0.32f) * 0.45f;
                Vector3 rightTarget = Vector3.Lerp(rightWheelLocal, stereoSwitchLocal, Mathf.Clamp01(reachU));
                AimArmAtLocalTarget(rightShoulderPivot, rightTarget, 14f);

                if (!radioSwitchedOff && u >= 0.54f)
                {
                    radioSwitchedOff = true;
                    if (radioSource != null) radioSource.Stop();
                    if (engineLoopSource != null) engineLoopSource.Stop();
                    if (audioSrc != null && sfxRadioClickOff != null) audioSrc.PlayOneShot(sfxRadioClickOff, 0.90f);
                    if (audioSrc != null && sfxEngineOff != null) audioSrc.PlayOneShot(sfxEngineOff, 0.76f);
                    if (synopsisSubtitleText != null) synopsisSubtitleText.text = "";
                    if (statusTagText != null) statusTagText.text = "23:05   LLEGADA A LA CABAÑA";
                }

                // Breve caída de voltaje en faros al apagar motor
                if (radioSwitchedOff && u < 0.85f)
                {
                    float flick = (Mathf.PerlinNoise(t * 24f, 1.3f) > 0.52f) ? 0.55f : 0.95f;
                    SetCarHeadlightsMultiplier(flick);
                }
                else
                {
                    SetCarHeadlightsMultiplier(1f);
                }

                // Mirada acompaña sutilmente la mano hacia el tablero/estéreo
                if (cameraPivot != null && carSeatCameraAnchor != null)
                {
                    float baseYaw = doctorCarTransform != null ? doctorCarTransform.eulerAngles.y : 0f;
                    float lookYaw = baseYaw + Mathf.Sin(u * Mathf.PI) * 14f;
                    float lookPitch = Mathf.Lerp(8.5f, 18.5f, Mathf.Sin(u * Mathf.PI));
                    cameraPivot.position = carSeatCameraAnchor.position;
                    cameraPivot.rotation = Quaternion.Euler(lookPitch, lookYaw, 0f);
                }

                yield return null;
            }
            SetCarHeadlightsMultiplier(1f);

            // =========================================================================
            // FASE 3 (~2.0s) — TOMAR VIDEOCÁMARA 2004 Y SUBIRLA -> APARECE HUD VHS
            // =========================================================================
            float camDur = Mathf.Max(1.4f, phase3CamcorderDuration);
            Vector3 eyeTargetLocal = carSeatCameraAnchor != null
                ? carSeatCameraAnchor.localPosition + new Vector3(0.02f, -0.05f, 0.22f)
                : new Vector3(-0.36f, 1.09f, 0.17f);
            bool vhsPoweredOn = false;
            t = 0f;
            while (t < camDur && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / camDur);

                Vector3 leftWheelLocal = GetLocalInCar(leftWheelGrip, new Vector3(-0.54f, 0.88f, 0.34f));
                AimArmAtLocalTarget(leftShoulderPivot, leftWheelLocal, -10f);

                if (u < 0.36f)
                {
                    // Mano derecha alcanza la videocámara en el asiento/consola
                    float ru = SmoothStep01(u / 0.36f);
                    Vector3 rPos = Vector3.Lerp(stereoSwitchLocal, camcorderRestLocalPos + new Vector3(-0.04f, 0.04f, -0.04f), ru);
                    AimArmAtLocalTarget(rightShoulderPivot, rPos, 18f);
                }
                else
                {
                    // Levanta la videocámara hacia la cara
                    float lu = SmoothStep01((u - 0.36f) / 0.46f);
                    Vector3 liftPos = Vector3.Lerp(camcorderRestLocalPos, eyeTargetLocal, lu);
                    AimArmAtLocalTarget(rightShoulderPivot, liftPos + new Vector3(0.05f, -0.04f, -0.04f), 8f);
                    if (carCamcorderProp != null && !vhsPoweredOn)
                    {
                        carCamcorderProp.localPosition = liftPos;
                        carCamcorderProp.localRotation = Quaternion.Slerp(camcorderRestLocalRot, Quaternion.Euler(-4f, 4f, 0f), lu);
                    }
                }

                // Mirada baja ligeramente hacia la videocámara y vuelve al frente al subirla
                if (cameraPivot != null && carSeatCameraAnchor != null)
                {
                    float baseYaw = doctorCarTransform != null ? doctorCarTransform.eulerAngles.y : 0f;
                    float glanceRight = u < 0.45f ? SmoothStep01(u / 0.45f) : 1f - SmoothStep01((u - 0.45f) / 0.40f);
                    float lookYaw = baseYaw + glanceRight * 24f;
                    float lookPitch = 8.5f + glanceRight * 16f;
                    cameraPivot.position = carSeatCameraAnchor.position;
                    cameraPivot.rotation = Quaternion.Euler(lookPitch, lookYaw, 0f);
                }

                // Al llegar a la altura del visor: micro-estática + pitido + HUD VHS ON (LIGHT: OFF, NV: OFF)
                if (!vhsPoweredOn && u >= 0.78f)
                {
                    vhsPoweredOn = true;
                    if (carCamcorderProp != null) carCamcorderProp.gameObject.SetActive(false);
                    if (audioSrc != null && sfxTapeOn != null) audioSrc.PlayOneShot(sfxTapeOn, 0.80f);
                    if (camcorderController != null)
                    {
                        camcorderController.ForceState(camcorderOn: true, lampOn: false, nightVisionOn: false, inputEnabled: false, notify: true);
                    }
                    if (nightVisionVolume != null) nightVisionVolume.weight = 0f;
                    if (statusTagText != null) statusTagText.text = "● REC   CINTA #01 — CABAÑA";
                }

                if (vhsPoweredOn)
                {
                    float bootU = Mathf.Clamp01((u - 0.78f) / 0.22f);
                    ApplyVhsBootGlitch(bootU, t);
                }

                yield return null;
            }
            ClearVhsBootGlitch();

            // =========================================================================
            // FASE 4 (~3.0s) — MANO IZQUIERDA ABRE PUERTA EN BISAGRA, BAJAR Y ENCUENTRO CON ROMARIO
            // =========================================================================
            Vector3 seatWorldPos = carSeatCameraAnchor != null ? carSeatCameraAnchor.position : finalCarPos + new Vector3(-0.38f, 1.14f, -0.05f);
            Vector3 outsideDoorPos = finalCarPos + (doctorCarTransform != null ? -doctorCarTransform.right * 1.55f : Vector3.left * 1.55f) + Vector3.up * 1.55f;
            Vector3 standingEyePos = finalPlayerPos + defaultPivotLocalPos;
            Vector3 doorHandleLocal = new Vector3(-0.78f, 0.72f, 0.26f);

            bool doorOpenPlayed = false;
            bool doorSlamPlayed = false;
            bool windowLightSnappedOff = false;
            float exitDur = Mathf.Max(2.0f, phase4ExitDuration);
            t = 0f;
            while (t < exitDur && isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / exitDur);

                // 0.00..0.28: Mano izquierda acciona manija y abre la puerta del conductor
                if (u < 0.28f)
                {
                    float du = SmoothStep01(u / 0.28f);
                    Vector3 lTarget = Vector3.Lerp(GetLocalInCar(leftWheelGrip, new Vector3(-0.54f, 0.88f, 0.34f)), doorHandleLocal, Mathf.Clamp01(du * 1.4f));
                    AimArmAtLocalTarget(leftShoulderPivot, lTarget, -24f);

                    if (!doorOpenPlayed && u >= 0.08f)
                    {
                        doorOpenPlayed = true;
                        if (audioSrc != null && sfxDoorOpen != null) audioSrc.PlayOneShot(sfxDoorOpen, 0.82f);
                    }

                    if (driverDoorPivot != null)
                    {
                        // +Y gira el borde trasero (-Z local desde bisagra delantera-izquierda) hacia -X (exterior izquierdo del carro)
                        float openAngle = Mathf.Lerp(0f, driverDoorOpenAngle, SmoothStep01(Mathf.Clamp01((u - 0.08f) / 0.20f)));
                        driverDoorPivot.localRotation = driverDoorClosedRot * Quaternion.Euler(0f, openAngle, 0f);
                    }

                    if (cameraPivot != null)
                    {
                        float baseYaw = doctorCarTransform != null ? doctorCarTransform.eulerAngles.y : 0f;
                        cameraPivot.position = seatWorldPos;
                        cameraPivot.rotation = Quaternion.Euler(Mathf.Lerp(8f, 12f, du), baseYaw - du * 28f, 0f);
                    }
                }
                else
                {
                    // Ocultar rig sentado al bajar del vehículo
                    if (fpsRigRoot != null && fpsRigRoot.activeSelf) fpsRigRoot.SetActive(false);

                    // 0.28..0.64: Salir del carro y cerrar puerta de golpe detrás
                    if (u < 0.64f)
                    {
                        float eu = SmoothStep01((u - 0.28f) / 0.36f);
                        if (driverDoorPivot != null)
                        {
                            float closeU = SmoothStep01(Mathf.Clamp01((u - 0.48f) / 0.14f));
                            float angle = Mathf.Lerp(driverDoorOpenAngle, 0f, closeU);
                            driverDoorPivot.localRotation = driverDoorClosedRot * Quaternion.Euler(0f, angle, 0f);
                        }
                        if (!doorSlamPlayed && u >= 0.60f)
                        {
                            doorSlamPlayed = true;
                            if (audioSrc != null && sfxDoorSlam != null) audioSrc.PlayOneShot(sfxDoorSlam, 0.88f);
                            if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.055f, 0.16f);
                        }

                        if (cameraPivot != null)
                        {
                            Vector3 pos = Vector3.Lerp(seatWorldPos, outsideDoorPos, eu);
                            pos.y += Mathf.Sin(eu * Mathf.PI) * 0.08f;
                            float yaw = Mathf.Lerp(-20f, -8f, eu);
                            float pitch = Mathf.Lerp(10f, 3f, eu);
                            cameraPivot.position = pos;
                            cameraPivot.rotation = Quaternion.Euler(pitch, yaw, 0f);
                        }
                    }
                    else
                    {
                        // 0.64..1.00: Dar un par de pasos al frente mirando la cabaña y a Romario
                        if (!windowLightSnappedOff && u >= 0.78f)
                        {
                            windowLightSnappedOff = true;
                            if (upstairsWindowTeaseLight != null) upstairsWindowTeaseLight.enabled = false;
                        }

                        float wu = SmoothStep01((u - 0.64f) / 0.36f);
                        if (cameraPivot != null)
                        {
                            Vector3 pos = Vector3.Lerp(outsideDoorPos, standingEyePos, wu);
                            float bobY = Mathf.Abs(Mathf.Sin(wu * Mathf.PI * 2.5f)) * 0.05f;
                            float bobX = Mathf.Cos(wu * Mathf.PI * 1.25f) * 0.025f;
                            pos += new Vector3(bobX, bobY, 0f);

                            Quaternion lookEnd = finalPlayerRot;
                            if (romarioFollower != null)
                            {
                                Vector3 toRomario = (romarioFollower.transform.position + Vector3.up * 1.45f) - standingEyePos;
                                if (toRomario.sqrMagnitude > 0.25f)
                                {
                                    Quaternion towardRomario = Quaternion.LookRotation(toRomario.normalized, Vector3.up);
                                    lookEnd = Quaternion.Slerp(finalPlayerRot, towardRomario, 0.55f);
                                }
                            }
                            cameraPivot.position = pos;
                            cameraPivot.rotation = Quaternion.Slerp(Quaternion.Euler(3f, -8f, 0f), lookEnd, wu);
                        }
                    }
                }

                yield return null;
            }

            if (cc != null) cc.enabled = true;
            if (!finished) FinishCutscene();
        }

        private void UpdateHandsOnWheel()
        {
            Vector3 leftTarget = GetLocalInCar(leftWheelGrip, new Vector3(-0.54f, 0.88f, 0.34f));
            Vector3 rightTarget = GetLocalInCar(rightWheelGrip, new Vector3(-0.22f, 0.88f, 0.34f));
            AimArmAtLocalTarget(leftShoulderPivot, leftTarget, -14f);
            AimArmAtLocalTarget(rightShoulderPivot, rightTarget, 14f);
        }

        private Vector3 GetLocalInCar(Transform target, Vector3 fallback)
        {
            if (target == null || doctorCarTransform == null) return fallback;
            return doctorCarTransform.InverseTransformPoint(target.position);
        }

        private void ApplyVhsBootGlitch(float bootU, float t)
        {
            if (staticFadeOverlay != null)
            {
                Color c = staticFadeOverlay.color;
                c.a = (1f - bootU) * 0.65f * (0.65f + 0.35f * Mathf.PerlinNoise(t * 44f, 0.5f));
                staticFadeOverlay.color = c;
            }
            if (vhsScanBar != null)
            {
                bool showBar = bootU < 0.95f;
                vhsScanBar.enabled = showBar;
                if (showBar)
                {
                    RectTransform rt = vhsScanBar.rectTransform;
                    float y = Mathf.Repeat(t * 1.45f, 1f);
                    rt.anchorMin = new Vector2(0f, y);
                    rt.anchorMax = new Vector2(1f, y);
                    rt.sizeDelta = new Vector2(0f, Mathf.Lerp(24f, 6f, bootU));
                }
            }
            if (runtimeGrain != null) runtimeGrain.intensity.value = Mathf.Lerp(0.92f, initialGrain, bootU);
            if (runtimeChroma != null) runtimeChroma.intensity.value = Mathf.Lerp(0.55f, initialChroma, bootU);
        }

        private void ClearVhsBootGlitch()
        {
            if (staticFadeOverlay != null)
            {
                Color c = staticFadeOverlay.color;
                c.a = 0f;
                staticFadeOverlay.color = c;
            }
            if (vhsScanBar != null) vhsScanBar.enabled = false;
            if (runtimeDof != null) runtimeDof.active = initialDofActive;
            if (runtimeGrain != null) runtimeGrain.intensity.value = initialGrain;
            if (runtimeChroma != null) runtimeChroma.intensity.value = initialChroma;
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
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
            if (driverDoorPivot != null) driverDoorPivot.localRotation = driverDoorClosedRot;
            if (fpsRigRoot != null) fpsRigRoot.SetActive(false);
            if (carCamcorderProp != null) carCamcorderProp.gameObject.SetActive(false);
            SetCarHeadlightsMultiplier(1f);

            if (upstairsWindowTeaseLight != null) upstairsWindowTeaseLight.enabled = false;
            if (cutsceneOverlayRoot != null) cutsceneOverlayRoot.SetActive(false);
            ClearVhsBootGlitch();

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

            // Entregar control con HUD VHS ON, Linterna OFF (LIGHT: OFF), Visión Nocturna OFF y controles libres [L]/[F]/[Q]
            if (camcorderController != null)
            {
                camcorderController.ForceState(camcorderOn: true, lampOn: false, nightVisionOn: false, inputEnabled: true, notify: true);
            }
            if (nightVisionVolume != null) nightVisionVolume.weight = 0f;

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.SetExternalIntroActive(false);
            }
            else if (playerController != null)
            {
                playerController.SetControlPaused(false, false, false);
                playerController.SetCursorLocked(true);
            }

            TriggerRomarioEncounterDialogue();
        }

        private void TriggerRomarioEncounterDialogue()
        {
            if (romarioBanter != null)
            {
                romarioBanter.SuppressIntroLine();
            }

            if (romarioFollower != null)
            {
                romarioFollower.LookAtPlayerForSpeech(14f);
            }

            DialogueSystem ds = DialogueSystem.Instance ?? FindAnyObjectByType<DialogueSystem>();
            if (ds != null)
            {
                DialogueLine[] lines =
                {
                    new DialogueLine("ROMARIO", "Al fin llegaste... escuché ruidos raros adentro y la puerta estaba entreabierta.", 4.6f),
                    new DialogueLine("DETECTIVE", "Mantente cerca, vamos a buscar a Oswaldo y a Eclud.", 3.8f),
                    new DialogueLine("ROMARIO", "Va, yo te cubro las espaldas. Si ves algo raro, usa el flash [Q] o la linterna [L].", 4.6f)
                };

                ds.StartDialogue(lines, () =>
                {
                    if (romarioFollower != null)
                    {
                        romarioFollower.ReleaseAndFollow(playerController != null ? playerController.transform : null);
                    }
                });
            }
            else if (romarioFollower != null)
            {
                romarioFollower.ReleaseAndFollow(playerController != null ? playerController.transform : null);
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
                float eng = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.28f
                          + Mathf.Sin(2f * Mathf.PI * 116f * t) * 0.14f
                          + Mathf.Sin(2f * Mathf.PI * 29f * t) * 0.16f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.78f + w * 0.22f;
                float crunch = (Mathf.Sin(2f * Mathf.PI * 3.5f * t) * 0.25f + 0.75f) * lp * 0.40f;
                data[i] = Mathf.Clamp(eng + crunch, -0.88f, 0.88f);
            }
            AudioClip c = AudioClip.Create("SFX_CarEngineDirtLoop", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        /// <summary>
        /// Simula una transmisión hablada de noticias por radio AM/FM antigua (cadencia de sílabas con formantes vocales + estática filtrada).
        /// Reemplazable arrastrando cualquier .mp3/.wav real al campo público carRadioVoiceClip.
        /// </summary>
        private static AudioClip CreateSpokenAmRadioBroadcastClip()
        {
            const int sr = 22050;
            const float dur = 6.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 882004u;
            float hpPrev = 0f, lp1 = 0f, lp2 = 0f;
            float phaseF0 = 0f, phaseF1 = 0f, phaseF2 = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;

                // Envolvente de frases y sílabas estilo locutor de noticias (pausa natural entre oraciones)
                float phraseGate = (t % 2.85f) < 2.38f ? 1f : 0f;
                float syllFreq = 4.6f + 1.3f * Mathf.Sin(2f * Mathf.PI * 0.55f * t);
                float syllWave = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * syllFreq * t));
                float wordEnv = phraseGate * Mathf.Pow(syllWave, 0.65f);

                // Tono fundamental masculino de locutor (112..148 Hz) + formantes vocales AM (520..920 Hz y 1450..2150 Hz)
                float f0 = 124f + 18f * Mathf.Sin(2f * Mathf.PI * 1.15f * t) + 8f * Mathf.Sin(2f * Mathf.PI * 3.1f * t);
                float f1 = 680f + 220f * Mathf.Sin(2f * Mathf.PI * 2.4f * t + 0.7f);
                float f2 = 1750f + 340f * Mathf.Sin(2f * Mathf.PI * 3.7f * t + 1.4f);

                phaseF0 += (2f * Mathf.PI * f0) / sr;
                phaseF1 += (2f * Mathf.PI * f1) / sr;
                phaseF2 += (2f * Mathf.PI * f2) / sr;

                float glottal = Mathf.Sin(phaseF0) * 0.45f + Mathf.Sin(phaseF0 * 2f) * 0.30f + Mathf.Sin(phaseF0 * 3f) * 0.15f;
                float formants = (Mathf.Sin(phaseF1) * 0.50f + Mathf.Sin(phaseF2) * 0.28f) * (0.55f + 0.45f * glottal);
                float consonantHiss = white * 0.14f * (1f - syllWave) * phraseGate;

                // Compresión estilo radio AM vieja (banda media) + estática de sintonía y zumbido 60Hz
                float rawVoice = (formants + consonantHiss) * wordEnv * 0.62f;
                float radioStatic = white * (0.11f + 0.05f * Mathf.Sin(2f * Mathf.PI * 0.8f * t));
                float hum = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.035f;

                float sig = rawVoice + radioStatic + hum;
                // Filtro pasa-banda AM (elimina subgraves y agudos extremos)
                float hp = sig - hpPrev * 0.82f;
                hpPrev = sig;
                lp1 = lp1 * 0.62f + hp * 0.38f;
                lp2 = lp2 * 0.55f + lp1 * 0.45f;

                data[i] = Mathf.Clamp(lp2 * 1.45f, -0.88f, 0.88f);
            }

            AudioClip c = AudioClip.Create("SFX_SpokenAmRadioBroadcast", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateRadioSwitchOffClickClip()
        {
            const int sr = 22050;
            const float dur = 0.14f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 12377u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float snap = Mathf.Exp(-t * 75f) * (w * 0.72f + Mathf.Sin(2f * Mathf.PI * 1450f * t) * 0.42f);
                float pop = Mathf.Exp(-t * 36f) * Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.35f;
                data[i] = Mathf.Clamp(snap + pop, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_RadioClickOff", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateEngineShutoffClip()
        {
            const int sr = 22050;
            const float dur = 0.72f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(62f, 18f, t / dur);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = Mathf.Exp(-t * 4.0f);
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * 0.65f + Mathf.Sin(phase * 2f) * 0.25f) * env, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SFX_CarEngineOff", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCarDoorOpenClip()
        {
            const int sr = 22050;
            const float dur = 0.56f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 88991u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float latch = t < 0.08f ? Mathf.Exp(-t * 58f) * (w * 0.62f + Mathf.Sin(2f * Mathf.PI * 940f * t) * 0.45f) : 0f;
                float creak = t >= 0.09f ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 410f, t) * t) * Mathf.Exp(-(t - 0.09f) * 5.2f) * 0.24f : 0f;
                data[i] = Mathf.Clamp(latch + creak, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SFX_CarDoorOpen", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateCarDoorSlamClip()
        {
            const int sr = 22050;
            const float dur = 0.45f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 66113u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float thud = Mathf.Exp(-t * 14f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(105f, 36f, Mathf.Min(1f, t * 5f)) * t) * 0.92f;
                float metal = Mathf.Exp(-t * 32f) * w * 0.48f;
                data[i] = Mathf.Clamp(thud + metal, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_CarDoorSlam", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateVhsPowerOnClip()
        {
            const int sr = 22050;
            const float dur = 0.58f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 44221u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float beep = (t > 0.04f && t < 0.16f) ? Mathf.Sin(2f * Mathf.PI * 1920f * t) * 0.36f : 0f;
                float burst = Mathf.Exp(-t * 5.8f) * w * 0.30f;
                float motor = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 320f, t / dur) * t) * 0.16f * (1f - t / dur);
                data[i] = Mathf.Clamp(beep + burst + motor, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_VhsPowerOn", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
