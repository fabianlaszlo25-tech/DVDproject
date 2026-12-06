using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

namespace Story
{
    /// <summary>
    /// Kitchen wall telephone story encounter source.
    /// Periodically rings with a spatial 3D retro telephone ring loop.
    /// Unanswered calls after 25s increment missedStoryCounter.
    /// Answering zooms the camera, freezes crawler movement, enables CRT post-processing,
    /// and presents the Tinder/Reigns swipe card UI.
    /// </summary>
    public class KitchenPhone : MonoBehaviour
    {
        public static KitchenPhone Instance { get; private set; }

        [Header("Ring Interval Settings (Seconds)")]
        [Tooltip("Minimum time between calls during normal gameplay.")]
        public float minRingInterval = 120f;
        [Tooltip("Maximum time between calls during normal gameplay.")]
        public float maxRingInterval = 240f;

        [Header("Endgame Ring Interval (Post-Max DVD & Discs)")]
        [Tooltip("Minimum time between calls during endgame pressure.")]
        public float endgameMinRingInterval = 45f;
        [Tooltip("Maximum time between calls during endgame pressure.")]
        public float endgameMaxRingInterval = 90f;

        [Header("Call Timeout")]
        [Tooltip("Time before an unanswered ring expires and counts as a missed call.")]
        public float ringTimeoutSeconds = 25f;

        [Header("Audio")]
        public AudioSource phoneAudio;
        public AudioClip ringLoopClip;
        public AudioClip pickupClip;
        public AudioClip hangupClip;

        [Header("Visual Feedback")]
        public bool shakeWhileRinging = true;
        public float ringShakeIntensity = 0.008f;

        [Header("Screen Effects & Camera (Match Death Sequence)")]
        [Tooltip("If true, switches CRT shader to duringpaused.mat. If false, keeps duringgameplay.mat just like the death sequence.")]
        public bool usePausedCrtOnCall = false;
        [Tooltip("If true, zooms camera into the kitchen phone model. If false, keeps normal player camera view just like the death sequence.")]
        public bool zoomCameraOnCall = false;

        [Header("Missed Unknown Unlock Notification")]
        [Tooltip("Duration (seconds) the top-middle missed-unlock messagebox stays visible before fading out.")]
        public float missedUnlockBannerHoldSeconds = 6.5f;
        [Tooltip("Optional TMP font override for the missed-unlock messagebox. Auto-resolves at runtime if empty.")]
        public TMP_FontAsset missedUnlockFont;
        [Tooltip("Optional 2D incoming message chime clip played when an unanswered Unknown Number call drops upgrades.")]
        public AudioClip missedUnlockMessageClip;

        public static bool ForceDay3FinaleForTesting = false;
        [HideInInspector] public bool pendingForceFinaleCall = false;
        [HideInInspector] public bool pendingRingOnStart = false;

        private InteractableObject interactable;
        private Collider phoneCollider;
        private InteractVisualizer visualizer;
        private bool isRinging = false;
        private bool isInCall = false;
        public bool IsRinging => isRinging;
        public bool IsInCall => isInCall;
        private float ringTimer = 0f;
        private float nextRingCountdown = 0f;
        private Vector3 originalLocalPos;
        private SmoothCameraFollow cachedCameraFollow;

        // Tutorial call state
        private StoryCardData activeTutorialCard = null;
        private Action activeTutorialCallback = null;

        // Shady Unknown Number gradual upgrade-unlock call state
        private float elapsedSinceLastUnlockWave = 0f;
        private bool isCurrentRingUnknownUnlock = false;
        private static int unlockWaveMessageIndex = 0;
        private static int lastMissedUnlockMessageIndex = -1;
        private static bool hasShownFirstMissedUnlockMessage = false;

        private static readonly string[] UnlockCallOpeners = new string[]
        {
            "Got a fresh piece of gear off the back of a truck. Check your room:\n",
            "Encrypted drop just cleared. Unlocked something new for you:\n",
            "Saw that CRT humming. Opened up a new upgrade for you:\n",
            "Don't ask where I got this. A new upgrade just went live:\n"
        };

        private static readonly string[] MissedUnlockMessages = new string[]
        {
            "I see, you're too busy to answer. I sent you the new drops anyways.",
            "Too locked into that TV to pick up? Relax, I pushed the new drops to your shop anyway.",
            "Guess you're ignoring my calls now. Whatever — I unlocked the new gear for you anyways.",
            "No answer, huh? Don't worry, I wired the fresh drops straight to your room anyway.",
            "Eyes glued to the screen again? Fine, I went ahead and unlocked the next shipment for you.",
            "Left me ringing... must be making good cash. Sent the new upgrades over anyways.",
            "Couldn't grab the phone? All good — the new hardware drops are already live in your shop.",
            "Busy bouncing logos, I get it. Dropped the next batch of upgrades into your catalog anyway."
        };

        // Runtime top-middle CRT messagebox UI & 2D audio state
        private Canvas missedUnlockCanvas;
        private RectTransform missedUnlockBoxRect;
        private CanvasGroup missedUnlockCanvasGroup;
        private TextMeshProUGUI missedUnlockHeaderText;
        private TextMeshProUGUI missedUnlockBodyText;
        private TextMeshProUGUI missedUnlockItemsText;
        private Sprite missedUnlockShadowSprite;
        private Texture2D missedUnlockShadowTex;
        private Coroutine missedUnlockBannerRoutine;
        private AudioSource notificationAudio;
        private AudioClip proceduralMessageChirpClip;

        public void StartTutorialCall(StoryCardData tutorialCard, Action onCallCompleted)
        {
            activeTutorialCard = tutorialCard;
            activeTutorialCallback = onCallCompleted;
            isCurrentRingUnknownUnlock = false;
            nextRingCountdown = -1f;
            if (!isRinging && !isInCall)
            {
                StartRinging();
            }
            ringTimer = 99999f;
        }

        public InteractableObject GetPrimaryInteractable()
        {
            if (interactable == null) SetupComponents();
            if (interactable != null && isRinging && !interactable.enabled)
            {
                interactable.enabled = true;
                interactable.hoverText = "Answer Phone";
            }
            return interactable;
        }

        public Bounds GetPhoneWorldBounds()
        {
            Renderer[] rends = GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                {
                    if (rends[i] != null) b.Encapsulate(rends[i].bounds);
                }
                return b;
            }
            if (phoneCollider != null) return phoneCollider.bounds;
            return new Bounds(transform.position, new Vector3(0.8f, 1.0f, 0.8f));
        }

        private static bool IsArcadeSceneName(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) && sceneName.IndexOf("Arcade", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsSupportedPhoneScene(string sceneName)
        {
            return sceneName == "01Day" || IsArcadeSceneName(sceneName);
        }

        public bool IsArcadeUnlockOnlyMode => IsArcadeSceneName(SceneManager.GetActiveScene().name);

        // Auto-bootstrap in 01Day and 07Arcade scenes
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneLoadedListener()
        {
            SceneManager.sceneLoaded -= OnAnySceneLoaded;
            SceneManager.sceneLoaded += OnAnySceneLoaded;

            if (IsSupportedPhoneScene(SceneManager.GetActiveScene().name))
            {
                EnsureInstanceInScene();
            }
        }

        private static void OnAnySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsSupportedPhoneScene(scene.name))
            {
                EnsureInstanceInScene();
            }
        }

        public static KitchenPhone EnsureInstanceInScene()
        {
            if (Instance != null) return Instance;

            KitchenPhone existing = FindObjectOfType<KitchenPhone>(true);
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            // Search active scene objects even if deeply nested in prefab hierarchies
            Transform[] allTransforms = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Transform phoneTransform = null;
            string activeSceneName = SceneManager.GetActiveScene().name;

            foreach (Transform t in allTransforms)
            {
                if (t == null) continue;
                if (!string.IsNullOrEmpty(activeSceneName) && t.gameObject.scene.name != activeSceneName) continue;
                if (string.Equals(t.name, "Phone", StringComparison.OrdinalIgnoreCase) ||
                    t.name.IndexOf("KitchenPhone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.name.EndsWith("Phone", StringComparison.OrdinalIgnoreCase))
                {
                    phoneTransform = t;
                    break;
                }
            }

            if (phoneTransform != null)
            {
                existing = phoneTransform.gameObject.GetComponent<KitchenPhone>();
                if (existing == null) existing = phoneTransform.gameObject.AddComponent<KitchenPhone>();
                Instance = existing;
                return existing;
            }

            // Fallback only if a scene has no KitchenPhone baked into the hierarchy
            GameObject anchor = new GameObject("KitchenPhoneAnchor");
            anchor.transform.position = new Vector3(-5.298f, 2.277f, -1.953f);
            existing = anchor.AddComponent<KitchenPhone>();
            Instance = existing;
            return existing;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            originalLocalPos = transform.localPosition;
            SetupComponents();
        }

        private void OnDisable()
        {
            HideMissedUnlockBannerImmediate();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            if (missedUnlockShadowSprite != null)
            {
                Destroy(missedUnlockShadowSprite);
                missedUnlockShadowSprite = null;
            }
            if (missedUnlockShadowTex != null)
            {
                Destroy(missedUnlockShadowTex);
                missedUnlockShadowTex = null;
            }
            if (proceduralMessageChirpClip != null)
            {
                Destroy(proceduralMessageChirpClip);
                proceduralMessageChirpClip = null;
            }
        }

        private void Start()
        {
            cachedCameraFollow = FindObjectOfType<SmoothCameraFollow>();
            EnsureStoryCardCanvas();

            // Do not ring during secret Good Day
            if (RunSaveManager.HasInstance && RunSaveManager.Instance.isGoodDayActive)
            {
                enabled = false;
                if (interactable != null) interactable.enabled = false;
                return;
            }

            if (IsArcadeUnlockOnlyMode)
            {
                // Arcade mode only uses Phone calls for Unknown Number upgrade unlock waves.
                nextRingCountdown = -1f;
                return;
            }

            if (pendingForceFinaleCall)
            {
                ForceDay3FinaleForTesting = true;
                StoryCardController.ForceDay3FinaleForTesting = true;
            }

            if (pendingRingOnStart || ForceDay3FinaleForTesting)
            {
                pendingRingOnStart = false;
                isCurrentRingUnknownUnlock = false;
                StartRinging();
                return;
            }

            ScheduleNextRing(isInitialDelay: true);
        }

        private void Update()
        {
            if (RunSaveManager.HasInstance && RunSaveManager.Instance.isGoodDayActive)
            {
                if (isRinging) StopRinging();
                enabled = false;
                return;
            }

            // Guard: While a call is in progress, absolutely no timers, rings, or editor key triggers
            if (isInCall) return;

#if UNITY_EDITOR
            // In-Editor testing: Press 'P' or 'E' while ringing to answer; press 'P' while idle to ring
            if (isRinging && (WasEditorPKeyPressed() || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)))
            {
                Debug.Log("[KitchenPhone] Editor debug: Phone answered via shortcut key (P/E).");
                OnPhoneInteracted();
                return;
            }
            if (!isRinging && WasEditorPKeyPressed())
            {
                Debug.Log("[KitchenPhone] Editor debug: Telephone started ringing (P pressed). Walk up to the phone on the desk or press P/E again to answer.");
                ForceRingPhoneInEditor();
                return;
            }
#endif

            if (isRinging)
            {
                if (interactable != null && !interactable.enabled)
                {
                    interactable.enabled = true;
                    interactable.hoverText = "Answer Phone";
                }

                bool isFinaleRing = !IsArcadeUnlockOnlyMode && !isCurrentRingUnknownUnlock && (ForceDay3FinaleForTesting || pendingForceFinaleCall || StoryCardController.ForceDay3FinaleForTesting ||
                    (RunSaveManager.HasInstance && RunSaveManager.Instance.postMaxDaysSurvived >= 3 && !RunSaveManager.Instance.finalPhoneEncounterDone));
                bool isTutorialRing = activeTutorialCard != null || TutorialManager.IsTutorialActive;

                if (!isFinaleRing && !isTutorialRing)
                {
                    ringTimer -= Time.deltaTime;
                }

                if (shakeWhileRinging)
                {
                    float shake = Mathf.Sin(Time.time * 65f) * ringShakeIntensity;
                    transform.localPosition = originalLocalPos + new Vector3(shake, 0f, 0f);
                }

                if (!isFinaleRing && !isTutorialRing && ringTimer <= 0f)
                {
                    OnCallMissed();
                }
            }
            else
            {
                // Do not auto-ring random or unlock calls while the tutorial sequence is active
                if (TutorialManager.IsTutorialActive) return;

                if (TVFocusController.Instance != null && TVFocusController.Instance.IsInFocusMode)
                {
                    elapsedSinceLastUnlockWave += Time.deltaTime;
                }

                if (UpgradeManager.Instance != null)
                {
                    double wallet = UpgradeManager.Instance.bouncer != null ? UpgradeManager.Instance.bouncer.currentMoney : 0.0;
                    if (UpgradeManager.Instance.ShouldTriggerNextUnknownUnlockCall(wallet, elapsedSinceLastUnlockWave))
                    {
                        isCurrentRingUnknownUnlock = true;
                        StartRinging();
                        return;
                    }
                }

                // Arcade mode only rings for upgrade unlock waves (no story/choice calls)
                if (IsArcadeUnlockOnlyMode) return;

                if (nextRingCountdown > 0f)
                {
                    nextRingCountdown -= Time.deltaTime;
                    if (nextRingCountdown <= 0f)
                    {
                        isCurrentRingUnknownUnlock = false;
                        StartRinging();
                    }
                }
            }
        }

        private void SetupComponents()
        {
            // Visualizer (Swirl outline when ringing)
            if (visualizer == null)
            {
                visualizer = GetComponent<InteractVisualizer>();
                if (visualizer == null) visualizer = GetComponentInChildren<InteractVisualizer>(true);
                if (visualizer == null) visualizer = gameObject.AddComponent<InteractVisualizer>();
            }
            if (visualizer != null)
            {
                visualizer.glowColor = new Color(1f, 0.82f, 0.25f, 1f);
                visualizer.thickness = 0.035f;
                visualizer.ResetGlow(keepPeriodicGlow: false);
            }

            // Respect an already-baked Collider so hitbox size/center stays aligned to the scene Inspector
            phoneCollider = GetComponent<Collider>();
            if (phoneCollider == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.36f, 0.76f, 0.56f);
                box.center = new Vector3(0f, -0.225f, 0f);
                phoneCollider = box;
            }

            // Root InteractableObject
            interactable = GetComponent<InteractableObject>();
            if (interactable == null)
            {
                interactable = gameObject.AddComponent<InteractableObject>();
            }
            if (interactable.onClick == null)
            {
                interactable.onClick = new UnityEngine.Events.UnityEvent();
            }
            interactable.hoverText = isRinging ? "Answer Phone" : "Telephone (Idle)";
            interactable.onClick.RemoveListener(OnPhoneInteracted);
            interactable.onClick.AddListener(OnPhoneInteracted);
            interactable.enabled = isRinging;

            // Wire all child colliders so raycasts hitting any part of the phone model register interaction
            Collider[] childCols = GetComponentsInChildren<Collider>(true);
            foreach (var col in childCols)
            {
                if (col == null || col == phoneCollider) continue;
                InteractableObject childIo = col.GetComponent<InteractableObject>();
                if (childIo == null) childIo = col.gameObject.AddComponent<InteractableObject>();
                if (childIo.onClick == null) childIo.onClick = new UnityEngine.Events.UnityEvent();
                childIo.hoverText = isRinging ? "Answer Phone" : "Telephone (Idle)";
                childIo.onClick.RemoveListener(OnPhoneInteracted);
                childIo.onClick.AddListener(OnPhoneInteracted);
                childIo.enabled = isRinging;
            }

            // AudioSource (3D spatial audio)
            if (phoneAudio == null)
            {
                phoneAudio = GetComponent<AudioSource>();
                if (phoneAudio == null) phoneAudio = gameObject.AddComponent<AudioSource>();
            }
            phoneAudio.playOnAwake = false;
            phoneAudio.spatialBlend = 1.0f; // 3D sound
            phoneAudio.minDistance = 1.5f;
            phoneAudio.maxDistance = 16f;
            phoneAudio.rolloffMode = AudioRolloffMode.Linear;

            if (ringLoopClip == null) ringLoopClip = GenerateProceduralRingClip();
            if (pickupClip == null) pickupClip = GenerateProceduralClickClip(880f, 0.05f);
            if (hangupClip == null) hangupClip = GenerateProceduralClickClip(440f, 0.07f);
        }

        private void EnsureStoryCardCanvas()
        {
            StoryCardController sc = StoryCardController.EnsureInstance();
            if (sc != null && !isInCall && sc.gameObject.activeSelf)
            {
                sc.gameObject.SetActive(false);
            }
            if (!IsArcadeUnlockOnlyMode)
            {
                StoryManager.EnsureInstanceInScene();
            }
        }

        private void ScheduleNextRing(bool isInitialDelay = false)
        {
            bool isEndgame = UpgradeManager.Instance != null && UpgradeManager.Instance.IsEndgameMaxed;
            float min = isEndgame ? endgameMinRingInterval : minRingInterval;
            float max = isEndgame ? endgameMaxRingInterval : maxRingInterval;

            if (isInitialDelay)
            {
                // Give player some breathing room right after scene load
                min = isEndgame ? 25f : 60f;
                max = isEndgame ? 45f : 120f;
            }

            nextRingCountdown = UnityEngine.Random.Range(min, max);
        }

        public void StartRinging()
        {
            if (isRinging || isInCall) return;
            SetupComponents();

            isRinging = true;
            ringTimer = ringTimeoutSeconds;

            // Enable interactables on both root and all child colliders
            InteractableObject[] allIos = GetComponentsInChildren<InteractableObject>(true);
            foreach (var io in allIos)
            {
                if (io == null) continue;
                io.enabled = true;
                io.hoverText = "Answer Phone";
            }

            // Trigger interact visualizer swirl effect while ringing
            if (visualizer == null)
            {
                visualizer = GetComponent<InteractVisualizer>();
                if (visualizer == null) visualizer = GetComponentInChildren<InteractVisualizer>(true);
                if (visualizer == null) visualizer = gameObject.AddComponent<InteractVisualizer>();
            }
            if (visualizer != null)
            {
                visualizer.glowColor = new Color(1f, 0.82f, 0.25f, 1f);
                visualizer.enablePeriodicGlow = true;
                visualizer.SetIntensity(1f);
            }

            if (phoneAudio != null && ringLoopClip != null)
            {
                phoneAudio.clip = ringLoopClip;
                phoneAudio.loop = true;
                phoneAudio.Play();
            }
        }

        public void StopRinging()
        {
            if (!isRinging) return;
            isRinging = false;
            transform.localPosition = originalLocalPos;

            // Turn off interact visualizer effect when ringing ceases
            if (visualizer != null)
            {
                visualizer.ResetGlow(keepPeriodicGlow: false);
            }

            if (phoneAudio != null && phoneAudio.isPlaying)
            {
                phoneAudio.Stop();
            }

            // Disable interactables on both root and all child colliders
            InteractableObject[] allIos = GetComponentsInChildren<InteractableObject>(true);
            foreach (var io in allIos)
            {
                if (io == null) continue;
                io.enabled = false;
                io.hoverText = "Telephone (Idle)";
            }
        }

        private void OnCallMissed()
        {
            bool wasUnlockRing = isCurrentRingUnknownUnlock;
            isCurrentRingUnknownUnlock = false;
            StopRinging();

            if (phoneAudio != null && hangupClip != null)
            {
                phoneAudio.PlayOneShot(hangupClip, 0.6f);
            }

            if (wasUnlockRing || IsArcadeUnlockOnlyMode)
            {
                if (activeTutorialCard == null && !TutorialManager.IsTutorialActive)
                {
                    HandleMissedUnknownUnlockCall();
                }
                return;
            }

            if (RunSaveManager.HasInstance)
            {
                RunSaveManager.Instance.missedStoryCounter += 0.5f;
            }

            ScheduleNextRing();
        }

        public void OnPhoneInteracted()
        {
            if (!isRinging || isInCall) return;
            isInCall = true;
            StopRinging();
            HideMissedUnlockBannerImmediate();

            if (phoneAudio != null && pickupClip != null)
            {
                phoneAudio.PlayOneShot(pickupClip, 0.8f);
            }

            // Forward editor debug Day 3 test flag (not used in Arcade unlock-only mode)
            if (!IsArcadeUnlockOnlyMode && (ForceDay3FinaleForTesting || pendingForceFinaleCall))
            {
                StoryCardController.ForceDay3FinaleForTesting = true;
                ForceDay3FinaleForTesting = false;
                pendingForceFinaleCall = false;
            }

            // Lock movement and mouse look
            GridCrawlerController.InputFrozen = true;

            // Screen effects: match the death sequence (subtle gameplay CRT) unless paused CRT is explicitly requested
            if (usePausedCrtOnCall)
            {
                CrtPostProcessManager.SetPausedCrtActive(true);
            }
            else
            {
                CrtPostProcessManager.SetGameplayCrtActive();
            }

            // Optional zoom camera smoothly into the phone
            if (zoomCameraOnCall)
            {
                if (cachedCameraFollow == null) cachedCameraFollow = FindObjectOfType<SmoothCameraFollow>();
                if (cachedCameraFollow != null)
                {
                    Vector3 phoneCenter = transform.position + Vector3.up * 0.1f;
                    Camera mainCam = Camera.main;
                    Vector3 viewDir = mainCam != null ? (mainCam.transform.position - phoneCenter).normalized : transform.forward;
                    Vector3 focusPos = phoneCenter + viewDir * 0.68f + Vector3.up * 0.06f;
                    Quaternion focusRot = Quaternion.LookRotation((phoneCenter - focusPos).normalized, Vector3.up);

                    cachedCameraFollow.EnterFocusMode(focusPos, focusRot, 36f);
                }
            }

            // Keep OS cursor locked so it never leaves the Unity Editor Game View tab!
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            GridCrawlerController crawler = FindObjectOfType<GridCrawlerController>();
            if (crawler != null) crawler.SetFocusCursorVisuals(false, false, "");

            if (!IsArcadeUnlockOnlyMode && ForceDay3FinaleForTesting)
            {
                StoryCardController.ForceDay3FinaleForTesting = true;
                ForceDay3FinaleForTesting = false;
            }

            StoryCardController cardController = StoryCardController.EnsureInstance();
            if (cardController != null)
            {
                if (activeTutorialCard != null)
                {
                    isCurrentRingUnknownUnlock = false;
                    StoryCardData tutCard = activeTutorialCard;
                    activeTutorialCard = null;
                    cardController.ShowCard(tutCard, OnEncounterFinished);
                }
                else if (isCurrentRingUnknownUnlock || IsArcadeUnlockOnlyMode)
                {
                    isCurrentRingUnknownUnlock = false;
                    elapsedSinceLastUnlockWave = 0f;
                    ShowUnknownUnlockCallCard(cardController);
                }
                else
                {
                    cardController.ShowNextEncounter(OnEncounterFinished);
                }
            }
        }

        private void ShowUnknownUnlockCallCard(StoryCardController cardController)
        {
            List<string> unlockedLines = UpgradeManager.Instance != null
                ? UpgradeManager.Instance.UnlockNextUpgradeWave()
                : new System.Collections.Generic.List<string>();

            if (unlockedLines == null || unlockedLines.Count == 0)
            {
                if (IsArcadeUnlockOnlyMode)
                {
                    StoryCardData noDropCard = new StoryCardData
                    {
                        id = "arcade_unlock_idle_" + (++unlockWaveMessageIndex),
                        contactName = "UNKNOWN NUMBER",
                        contactRole = "ENCRYPTED LINE — HARDWARE DROP",
                        narrativeText = "No new shipments cleared yet. Keep bouncing and stack up some cash — I'll ping you when the next crate drops.",
                        isMessageOnly = true,
                        messageDismissLabel = "HANG UP",
                        messageDismissPrompt = "Click to end call"
                    };
                    cardController.ShowCard(noDropCard, OnEncounterFinished);
                    return;
                }

                cardController.ShowNextEncounter(OnEncounterFinished);
                return;
            }

            string opener = UnlockCallOpeners[unlockWaveMessageIndex % UnlockCallOpeners.Length];
            unlockWaveMessageIndex++;

            StoryCardData unlockCard = new StoryCardData
            {
                id = "unlock_wave_" + unlockWaveMessageIndex,
                contactName = "UNKNOWN NUMBER",
                contactRole = "ENCRYPTED LINE — NEW HARDWARE",
                narrativeText = opener + string.Join("\n", unlockedLines),
                isMessageOnly = true,
                messageDismissLabel = "HANG UP",
                messageDismissPrompt = "Click to end call"
            };

            cardController.ShowCard(unlockCard, OnEncounterFinished);
        }

        private void OnEncounterFinished()
        {
            isInCall = false;
            elapsedSinceLastUnlockWave = 0f;

            if (phoneAudio != null && hangupClip != null)
            {
                phoneAudio.PlayOneShot(hangupClip, 0.8f);
            }

            // Restore camera FOV and position if zoomed
            if (cachedCameraFollow != null && zoomCameraOnCall)
            {
                cachedCameraFollow.ExitFocusMode(0.28f);
            }

            // Unlock player input
            GridCrawlerController.InputFrozen = false;

            // Ensure normal gameplay CRT is active
            CrtPostProcessManager.SetGameplayCrtActive();

            if (activeTutorialCallback != null)
            {
                Action cb = activeTutorialCallback;
                activeTutorialCallback = null;
                cb.Invoke();
                return;
            }

            if (IsArcadeUnlockOnlyMode) return;

            // Schedule the next encounter call
            ScheduleNextRing();
        }

        // =========================================================================
        // MISSED UNKNOWN CALLER UPGRADE UNLOCK & TOP-MIDDLE CRT MESSAGEBOX
        // =========================================================================

        private void HandleMissedUnknownUnlockCall()
        {
            elapsedSinceLastUnlockWave = 0f;

            List<string> unlockedLines = UpgradeManager.Instance != null
                ? UpgradeManager.Instance.UnlockNextUpgradeWave()
                : null;

            if (unlockedLines == null || unlockedLines.Count == 0)
            {
                return;
            }

            string message = PickMissedUnlockMessage();
            string itemsSummary = FormatUnlockedDropsSummary(unlockedLines);

            PlayMissedUnlockMessageChirp();
            ShowMissedUnlockBanner(message, itemsSummary);
        }

        private static string PickMissedUnlockMessage()
        {
            if (MissedUnlockMessages == null || MissedUnlockMessages.Length == 0)
            {
                return "I see, you're too busy to answer. I sent you the new drops anyways.";
            }

            if (!hasShownFirstMissedUnlockMessage)
            {
                hasShownFirstMissedUnlockMessage = true;
                lastMissedUnlockMessageIndex = 0;
                return MissedUnlockMessages[0];
            }

            if (MissedUnlockMessages.Length == 1)
            {
                return MissedUnlockMessages[0];
            }

            int idx = UnityEngine.Random.Range(0, MissedUnlockMessages.Length - 1);
            if (idx >= lastMissedUnlockMessageIndex)
            {
                idx++;
            }
            lastMissedUnlockMessageIndex = idx;
            return MissedUnlockMessages[idx];
        }

        private static string FormatUnlockedDropsSummary(List<string> unlockedLines)
        {
            if (unlockedLines == null || unlockedLines.Count == 0) return string.Empty;

            List<string> names = new List<string>(unlockedLines.Count);
            for (int i = 0; i < unlockedLines.Count; i++)
            {
                string line = unlockedLines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                string trimmed = line.Trim();
                if (trimmed.StartsWith("- ", StringComparison.Ordinal))
                {
                    trimmed = trimmed.Substring(2).TrimStart();
                }

                int metaIdx = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
                if (metaIdx > 0)
                {
                    trimmed = trimmed.Substring(0, metaIdx).TrimEnd();
                }

                if (!string.IsNullOrEmpty(trimmed))
                {
                    names.Add(trimmed);
                }
            }

            if (names.Count == 0) return string.Empty;
            return "UNLOCKED: " + string.Join("  \u2022  ", names);
        }

        private void PlayMissedUnlockMessageChirp()
        {
            if (notificationAudio == null)
            {
                Transform existing = transform.Find("MissedUnlockNotificationAudio");
                GameObject audioObj = existing != null ? existing.gameObject : new GameObject("MissedUnlockNotificationAudio");
                if (existing == null) audioObj.transform.SetParent(transform, false);

                notificationAudio = audioObj.GetComponent<AudioSource>();
                if (notificationAudio == null) notificationAudio = audioObj.AddComponent<AudioSource>();
                notificationAudio.playOnAwake = false;
                notificationAudio.spatialBlend = 0f;
            }

            AudioClip clipToPlay = missedUnlockMessageClip;
            if (clipToPlay == null)
            {
                if (proceduralMessageChirpClip == null)
                {
                    proceduralMessageChirpClip = GenerateProceduralMessageChirpClip();
                }
                clipToPlay = proceduralMessageChirpClip;
            }

            if (notificationAudio != null && clipToPlay != null)
            {
                notificationAudio.PlayOneShot(clipToPlay, 0.75f);
            }
        }

        private void HideMissedUnlockBannerImmediate()
        {
            if (missedUnlockBannerRoutine != null)
            {
                StopCoroutine(missedUnlockBannerRoutine);
                missedUnlockBannerRoutine = null;
            }
            if (missedUnlockCanvasGroup != null)
            {
                missedUnlockCanvasGroup.alpha = 0f;
            }
            if (missedUnlockBoxRect != null && missedUnlockBoxRect.gameObject.activeSelf)
            {
                missedUnlockBoxRect.gameObject.SetActive(false);
            }
        }

        private void ShowMissedUnlockBanner(string message, string itemsSummary)
        {
            EnsureMissedUnlockBannerUI();
            if (missedUnlockBoxRect == null || missedUnlockBodyText == null) return;

            if (missedUnlockBannerRoutine != null)
            {
                StopCoroutine(missedUnlockBannerRoutine);
                missedUnlockBannerRoutine = null;
            }

            missedUnlockBodyText.text = message;
            if (missedUnlockItemsText != null)
            {
                bool hasItems = !string.IsNullOrEmpty(itemsSummary);
                missedUnlockItemsText.gameObject.SetActive(hasItems);
                missedUnlockItemsText.text = hasItems ? itemsSummary : string.Empty;
            }

            const float horizontalPadding = 60f;
            const float maxInnerTextWidth = 720f - horizontalPadding;
            Vector2 msgPref = missedUnlockBodyText.GetPreferredValues(message, maxInnerTextWidth, 0f);
            Vector2 itemsPref = (missedUnlockItemsText != null && !string.IsNullOrEmpty(itemsSummary))
                ? missedUnlockItemsText.GetPreferredValues(itemsSummary, maxInnerTextWidth, 0f)
                : Vector2.zero;
            Vector2 headerPref = missedUnlockHeaderText != null
                ? missedUnlockHeaderText.GetPreferredValues(missedUnlockHeaderText.text)
                : Vector2.zero;

            float desiredContentWidth = Mathf.Max(msgPref.x, itemsPref.x, headerPref.x);
            float boxWidth = Mathf.Clamp(desiredContentWidth + horizontalPadding, 520f, 720f);
            float innerTextWidth = boxWidth - 50f;

            float msgHeight = Mathf.Ceil(missedUnlockBodyText.GetPreferredValues(message, innerTextWidth, 0f).y);
            float itemsHeight = (missedUnlockItemsText != null && !string.IsNullOrEmpty(itemsSummary))
                ? Mathf.Ceil(missedUnlockItemsText.GetPreferredValues(itemsSummary, innerTextWidth, 0f).y)
                : 0f;

            const float headerHeight = 32f;
            const float topGap = 12f;
            const float midGap = 8f;
            const float bottomGap = 14f;
            const float borderTotal = 6f;

            RectTransform bodyRT = missedUnlockBodyText.rectTransform;
            bodyRT.anchoredPosition = new Vector2(0f, -(headerHeight + topGap));
            bodyRT.sizeDelta = new Vector2(-44f, msgHeight);

            if (missedUnlockItemsText != null && itemsHeight > 0f)
            {
                RectTransform itemsRT = missedUnlockItemsText.rectTransform;
                itemsRT.anchoredPosition = new Vector2(0f, -(headerHeight + topGap + msgHeight + midGap));
                itemsRT.sizeDelta = new Vector2(-44f, itemsHeight);
            }

            float rawHeight = borderTotal + headerHeight + topGap + msgHeight + (itemsHeight > 0f ? midGap + itemsHeight : 0f) + bottomGap;
            float boxHeight = Mathf.Clamp(rawHeight, 118f, 240f);
            missedUnlockBoxRect.sizeDelta = new Vector2(boxWidth, boxHeight);

            missedUnlockBannerRoutine = StartCoroutine(MissedUnlockBannerRoutine());
        }

        private IEnumerator MissedUnlockBannerRoutine()
        {
            EnsureMissedUnlockCameraBound();

            if (missedUnlockCanvasGroup != null) missedUnlockCanvasGroup.alpha = 0f;
            if (missedUnlockBoxRect != null)
            {
                missedUnlockBoxRect.anchoredPosition = new Vector2(0f, -110f);
                missedUnlockBoxRect.gameObject.SetActive(true);
            }

            const float inDuration = 0.28f;
            float t = 0f;
            while (t < inDuration)
            {
                if (!PauseManager.IsGamePaused)
                {
                    t += Time.deltaTime;
                    float k = Mathf.Clamp01(t / inDuration);
                    float easeOut = 1f - (1f - k) * (1f - k);
                    if (missedUnlockCanvasGroup != null) missedUnlockCanvasGroup.alpha = easeOut;
                    if (missedUnlockBoxRect != null)
                    {
                        missedUnlockBoxRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-110f, -148f, easeOut));
                    }
                }
                yield return null;
            }
            if (missedUnlockCanvasGroup != null) missedUnlockCanvasGroup.alpha = 1f;
            if (missedUnlockBoxRect != null) missedUnlockBoxRect.anchoredPosition = new Vector2(0f, -148f);

            float holdDuration = Mathf.Max(2f, missedUnlockBannerHoldSeconds);
            float held = 0f;
            while (held < holdDuration)
            {
                if (!PauseManager.IsGamePaused)
                {
                    held += Time.deltaTime;
                }
                yield return null;
            }

            const float outDuration = 0.55f;
            t = 0f;
            while (t < outDuration)
            {
                if (!PauseManager.IsGamePaused)
                {
                    t += Time.deltaTime;
                    float k = Mathf.Clamp01(t / outDuration);
                    if (missedUnlockCanvasGroup != null) missedUnlockCanvasGroup.alpha = 1f - k;
                    if (missedUnlockBoxRect != null)
                    {
                        missedUnlockBoxRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-148f, -124f, k));
                    }
                }
                yield return null;
            }

            if (missedUnlockCanvasGroup != null) missedUnlockCanvasGroup.alpha = 0f;
            if (missedUnlockBoxRect != null) missedUnlockBoxRect.gameObject.SetActive(false);
            missedUnlockBannerRoutine = null;
        }

        private Camera ResolveMainPlayerCamera()
        {
            SmoothCameraFollow scf = FindAnyObjectByType<SmoothCameraFollow>(FindObjectsInactive.Include);
            if (scf != null)
            {
                Camera scfCam = scf.GetComponent<Camera>();
                if (scfCam != null && scfCam.targetTexture == null) return scfCam;
            }

            if (Camera.main != null && Camera.main.targetTexture == null)
            {
                return Camera.main;
            }

            Camera[] allCams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            string activeScene = SceneManager.GetActiveScene().name;
            for (int i = 0; i < allCams.Length; i++)
            {
                Camera c = allCams[i];
                if (c == null || c.targetTexture != null) continue;
                if (!string.IsNullOrEmpty(activeScene) && c.gameObject.scene.name != activeScene) continue;
                return c;
            }

            return null;
        }

        private void EnsureMissedUnlockCameraBound()
        {
            if (missedUnlockCanvas == null) return;
            Camera cam = ResolveMainPlayerCamera();
            missedUnlockCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            if (cam != null)
            {
                missedUnlockCanvas.worldCamera = cam;
                missedUnlockCanvas.planeDistance = Mathf.Clamp(cam.nearClipPlane + 0.16f, 0.21f, 0.35f);
            }
            else
            {
                missedUnlockCanvas.planeDistance = 0.21f;
            }
        }

        private TMP_FontAsset ResolveNotificationFont()
        {
            if (missedUnlockFont != null) return missedUnlockFont;

            if (UpgradeManager.Instance != null &&
                UpgradeManager.Instance.bouncer != null &&
                UpgradeManager.Instance.bouncer.totalMoneyText != null &&
                UpgradeManager.Instance.bouncer.totalMoneyText.font != null)
            {
                return UpgradeManager.Instance.bouncer.totalMoneyText.font;
            }

            TMP_FontAsset[] loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < loadedFonts.Length; i++)
            {
                TMP_FontAsset f = loadedFonts[i];
                if (f != null && f.name.IndexOf("IMPACT", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return f;
                }
            }

            if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
            return Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        }

        private void EnsureMissedUnlockBannerUI()
        {
            if (missedUnlockCanvas != null && missedUnlockBoxRect != null) return;

            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer < 0) uiLayer = 5;

            GameObject canvasObj = new GameObject("MissedUnlockMessageCanvas");
            canvasObj.layer = uiLayer;
            canvasObj.transform.SetParent(transform, false);

            missedUnlockCanvas = canvasObj.AddComponent<Canvas>();
            EnsureMissedUnlockCameraBound();
            missedUnlockCanvas.sortingOrder = 32764;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Root container anchored to top-middle below the HUD top crop
            GameObject boxRoot = new GameObject("MissedUnlockBoxRoot", typeof(RectTransform), typeof(CanvasGroup));
            boxRoot.layer = uiLayer;
            boxRoot.transform.SetParent(canvasObj.transform, false);

            missedUnlockBoxRect = boxRoot.GetComponent<RectTransform>();
            missedUnlockBoxRect.anchorMin = new Vector2(0.5f, 1f);
            missedUnlockBoxRect.anchorMax = new Vector2(0.5f, 1f);
            missedUnlockBoxRect.pivot = new Vector2(0.5f, 1f);
            missedUnlockBoxRect.sizeDelta = new Vector2(620f, 148f);
            missedUnlockBoxRect.anchoredPosition = new Vector2(0f, -148f);

            missedUnlockCanvasGroup = boxRoot.GetComponent<CanvasGroup>();
            missedUnlockCanvasGroup.blocksRaycasts = false;
            missedUnlockCanvasGroup.interactable = false;
            missedUnlockCanvasGroup.alpha = 0f;

            // 1. Soft feathered outer drop shadow
            missedUnlockShadowSprite = CreateSoftShadowBoxSprite(64, 18);
            GameObject shadowObj = new GameObject("DropShadow", typeof(RectTransform), typeof(Image));
            shadowObj.layer = uiLayer;
            shadowObj.transform.SetParent(boxRoot.transform, false);
            RectTransform shadowRT = shadowObj.GetComponent<RectTransform>();
            shadowRT.anchorMin = Vector2.zero;
            shadowRT.anchorMax = Vector2.one;
            shadowRT.offsetMin = new Vector2(-18f, -18f);
            shadowRT.offsetMax = new Vector2(18f, 18f);
            Image shadowImg = shadowObj.GetComponent<Image>();
            shadowImg.sprite = missedUnlockShadowSprite;
            shadowImg.type = Image.Type.Sliced;
            shadowImg.color = new Color(0f, 0f, 0f, 0.58f);
            shadowImg.raycastTarget = false;

            // 2. Cyan-teal glowing outer border
            GameObject borderObj = new GameObject("OuterBorder", typeof(RectTransform), typeof(Image));
            borderObj.layer = uiLayer;
            borderObj.transform.SetParent(boxRoot.transform, false);
            RectTransform borderRT = borderObj.GetComponent<RectTransform>();
            borderRT.anchorMin = Vector2.zero;
            borderRT.anchorMax = Vector2.one;
            borderRT.offsetMin = Vector2.zero;
            borderRT.offsetMax = Vector2.zero;
            Image borderImg = borderObj.GetComponent<Image>();
            borderImg.color = new Color(0.28f, 0.88f, 1.0f, 0.90f);
            borderImg.raycastTarget = false;

            // 3. Dark CRT terminal inner panel
            GameObject innerObj = new GameObject("InnerPanel", typeof(RectTransform), typeof(Image));
            innerObj.layer = uiLayer;
            innerObj.transform.SetParent(boxRoot.transform, false);
            RectTransform innerRT = innerObj.GetComponent<RectTransform>();
            innerRT.anchorMin = Vector2.zero;
            innerRT.anchorMax = Vector2.one;
            innerRT.offsetMin = new Vector2(3f, 3f);
            innerRT.offsetMax = new Vector2(-3f, -3f);
            Image innerImg = innerObj.GetComponent<Image>();
            innerImg.color = new Color(0.08f, 0.13f, 0.19f, 0.95f);
            innerImg.raycastTarget = false;

            // 4. Header strip
            GameObject headerObj = new GameObject("HeaderStrip", typeof(RectTransform), typeof(Image));
            headerObj.layer = uiLayer;
            headerObj.transform.SetParent(innerObj.transform, false);
            RectTransform headerRT = headerObj.GetComponent<RectTransform>();
            headerRT.anchorMin = new Vector2(0f, 1f);
            headerRT.anchorMax = new Vector2(1f, 1f);
            headerRT.pivot = new Vector2(0.5f, 1f);
            headerRT.sizeDelta = new Vector2(0f, 32f);
            headerRT.anchoredPosition = Vector2.zero;
            Image headerImg = headerObj.GetComponent<Image>();
            headerImg.color = new Color(0.13f, 0.22f, 0.32f, 0.98f);
            headerImg.raycastTarget = false;

            TMP_FontAsset resolvedFont = ResolveNotificationFont();

            missedUnlockHeaderText = CreateBannerTMP(
                "HeaderLabel",
                headerObj.transform,
                "UNKNOWN NUMBER  \u2014  MISSED CALL",
                18f,
                new Color(0.45f, 1.0f, 0.62f, 1f),
                resolvedFont,
                uiLayer,
                wordWrap: false);
            RectTransform hLabelRT = missedUnlockHeaderText.rectTransform;
            hLabelRT.anchorMin = Vector2.zero;
            hLabelRT.anchorMax = Vector2.one;
            hLabelRT.offsetMin = new Vector2(12f, 2f);
            hLabelRT.offsetMax = new Vector2(-12f, -2f);

            // 5. Snarky missed-call message body
            missedUnlockBodyText = CreateBannerTMP(
                "MessageBodyText",
                innerObj.transform,
                string.Empty,
                23f,
                new Color(0.96f, 0.97f, 0.99f, 1f),
                resolvedFont,
                uiLayer,
                wordWrap: true);
            RectTransform bodyRT = missedUnlockBodyText.rectTransform;
            bodyRT.anchorMin = new Vector2(0f, 1f);
            bodyRT.anchorMax = new Vector2(1f, 1f);
            bodyRT.pivot = new Vector2(0.5f, 1f);
            bodyRT.anchoredPosition = new Vector2(0f, -44f);
            bodyRT.sizeDelta = new Vector2(-44f, 56f);

            // 6. Unlocked items summary line
            missedUnlockItemsText = CreateBannerTMP(
                "UnlockedItemsText",
                innerObj.transform,
                string.Empty,
                18f,
                new Color(0.55f, 0.95f, 1.0f, 0.98f),
                resolvedFont,
                uiLayer,
                wordWrap: true);
            RectTransform itemsRT = missedUnlockItemsText.rectTransform;
            itemsRT.anchorMin = new Vector2(0f, 1f);
            itemsRT.anchorMax = new Vector2(1f, 1f);
            itemsRT.pivot = new Vector2(0.5f, 1f);
            itemsRT.anchoredPosition = new Vector2(0f, -108f);
            itemsRT.sizeDelta = new Vector2(-44f, 32f);

            boxRoot.SetActive(false);
        }

        private static TextMeshProUGUI CreateBannerTMP(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TMP_FontAsset font,
            int uiLayer,
            bool wordWrap)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = uiLayer;
            go.transform.SetParent(parent, false);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Normal;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.textWrappingMode = wordWrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;

            if (tmp.font != null)
            {
                Material mat = tmp.fontMaterial;
                if (mat != null)
                {
                    mat.EnableKeyword("OUTLINE_ON");
                    mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.07f);
                    mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.85f));
                    mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.05f);

                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.78f));
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.2f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.3f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.1f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.4f);

                    tmp.UpdateMeshPadding();
                }
            }

            return tmp;
        }

        private Sprite CreateSoftShadowBoxSprite(int size, int featherBorder)
        {
            if (missedUnlockShadowTex != null)
            {
                Destroy(missedUnlockShadowTex);
                missedUnlockShadowTex = null;
            }

            missedUnlockShadowTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            missedUnlockShadowTex.wrapMode = TextureWrapMode.Clamp;
            missedUnlockShadowTex.filterMode = FilterMode.Bilinear;

            int innerMin = featherBorder;
            int innerMax = size - 1 - featherBorder;
            float invBorder = 1f / Mathf.Max(1f, featherBorder);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = 0f;
                if (y < innerMin) dy = (innerMin - y) * invBorder;
                else if (y > innerMax) dy = (y - innerMax) * invBorder;

                for (int x = 0; x < size; x++)
                {
                    float dx = 0f;
                    if (x < innerMin) dx = (innerMin - x) * invBorder;
                    else if (x > innerMax) dx = (x - innerMax) * invBorder;

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float t = Mathf.Clamp01(1f - dist);
                    float smooth = t * t * (3f - 2f * t);
                    float alpha = smooth * smooth;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            missedUnlockShadowTex.SetPixels(pixels);
            missedUnlockShadowTex.Apply(false, true);

            Vector4 border = new Vector4(featherBorder, featherBorder, featherBorder, featherBorder);
            return Sprite.Create(missedUnlockShadowTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        // =========================================================================
        // PROCEDURAL RETRO TELEPHONE AUDIO SYNTHESIS
        // =========================================================================

        private AudioClip GenerateProceduralRingClip()
        {
            const int sampleRate = 44100;
            const float totalLength = 5.0f; // 2s ring, 3s silence cadence
            int totalSamples = (int)(sampleRate * totalLength);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;

                // 2-second ringing burst
                if (t < 2.0f)
                {
                    // Vintage bell clapper modulation (20Hz square pulse)
                    float clapper = Mathf.Sin(2f * Mathf.PI * 20f * t) > 0f ? 1.0f : 0.05f;

                    // Classic dual-tone frequencies (440Hz + 480Hz)
                    float tone1 = Mathf.Sin(2f * Mathf.PI * 440f * t);
                    float tone2 = Mathf.Sin(2f * Mathf.PI * 480f * t);

                    // Fade in / fade out envelope to avoid clicks
                    float env = 1f;
                    if (t < 0.05f) env = t / 0.05f;
                    else if (t > 1.95f) env = (2.0f - t) / 0.05f;

                    data[i] = (tone1 * 0.5f + tone2 * 0.5f) * clapper * env * 0.35f;
                }
                else
                {
                    data[i] = 0f;
                }
            }

            AudioClip clip = AudioClip.Create("VintageTelephoneRing", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip GenerateProceduralClickClip(float freq, float duration)
        {
            const int sampleRate = 44100;
            int totalSamples = (int)(sampleRate * duration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = 1f - (t / duration);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.3f;
            }

            AudioClip clip = AudioClip.Create("PhoneClick", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip GenerateProceduralMessageChirpClip()
        {
            const int sampleRate = 44100;
            const float totalDuration = 0.24f;
            int totalSamples = (int)(sampleRate * totalDuration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float sample = 0f;

                if (t < 0.08f)
                {
                    float localT = t;
                    float env = Mathf.Min(localT / 0.01f, (0.08f - localT) / 0.015f, 1f);
                    sample = Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Clamp01(env) * 0.22f;
                }
                else if (t >= 0.11f && t < 0.23f)
                {
                    float localT = t - 0.11f;
                    float env = Mathf.Min(localT / 0.01f, (0.23f - t) / 0.025f, 1f);
                    sample = Mathf.Sin(2f * Mathf.PI * 1174.66f * t) * Mathf.Clamp01(env) * 0.24f;
                }

                data[i] = sample;
            }

            AudioClip clip = AudioClip.Create("UnknownMessageChirp", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

#if UNITY_EDITOR
        [ContextMenu("Force Start Phone Sequence")]
        public void ForceStartPhoneSequenceInEditor()
        {
            if (isInCall) return;
            isInCall = true;

            SetupComponents();

            StopRinging();
            HideMissedUnlockBannerImmediate();

            if (phoneAudio != null && pickupClip != null)
            {
                phoneAudio.PlayOneShot(pickupClip, 0.8f);
            }

            // Lock movement and mouse look
            GridCrawlerController.InputFrozen = true;

            // Screen effects: match the death sequence (subtle gameplay CRT) unless paused CRT is explicitly requested
            if (usePausedCrtOnCall)
            {
                CrtPostProcessManager.SetPausedCrtActive(true);
            }
            else
            {
                CrtPostProcessManager.SetGameplayCrtActive();
            }

            // Optional zoom camera smoothly into the phone
            if (zoomCameraOnCall)
            {
                if (cachedCameraFollow == null) cachedCameraFollow = FindObjectOfType<SmoothCameraFollow>();
                if (cachedCameraFollow != null)
                {
                    Vector3 phoneCenter = transform.position + Vector3.up * 0.1f;
                    Camera mainCam = Camera.main != null ? Camera.main : cachedCameraFollow.GetComponent<Camera>();
                    Vector3 viewDir = mainCam != null ? (mainCam.transform.position - phoneCenter).normalized : transform.forward;
                    Vector3 focusPos = phoneCenter + viewDir * 0.68f + Vector3.up * 0.06f;
                    Quaternion focusRot = Quaternion.LookRotation((phoneCenter - focusPos).normalized, Vector3.up);

                    cachedCameraFollow.EnterFocusMode(focusPos, focusRot, 36f);
                }
            }

            // Keep OS cursor locked so it never leaves the Unity Editor Game View tab!
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            GridCrawlerController crawler = FindObjectOfType<GridCrawlerController>();
            if (crawler != null) crawler.SetFocusCursorVisuals(false, false, "");

            if (ForceDay3FinaleForTesting)
            {
                StoryCardController.ForceDay3FinaleForTesting = true;
                ForceDay3FinaleForTesting = false;
            }

            StoryCardController cardController = StoryCardController.EnsureInstance();
            if (cardController != null)
            {
                cardController.ShowNextEncounter(OnEncounterFinished);
            }
            else
            {
                Debug.LogError("[KitchenPhone] StoryCardController could not be obtained!");
            }
        }

        [ContextMenu("Force Ring Phone")]
        public void ForceRingPhoneInEditor()
        {
            if (isInCall) return;
            if (IsArcadeUnlockOnlyMode)
            {
                isCurrentRingUnknownUnlock = true;
            }
            if (isRinging)
            {
                ringTimer = ringTimeoutSeconds;
                return;
            }
            StartRinging();
        }

        [ContextMenu("Test Missed Unknown Unlock Call")]
        public void TestMissedUnknownUnlockCallInEditor()
        {
            if (!Application.isPlaying || isInCall) return;
            isCurrentRingUnknownUnlock = true;
            if (!isRinging)
            {
                StartRinging();
            }
            OnCallMissed();
        }

        private bool WasEditorPKeyPressed()
        {
            try
            {
                if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
                {
                    return true;
                }
            }
            catch {}

            try
            {
                if (Input.GetKeyDown(KeyCode.P))
                {
                    return true;
                }
            }
            catch {}

            return false;
        }
#endif
    }
}
