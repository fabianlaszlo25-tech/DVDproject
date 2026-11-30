using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Handles the ESC / HUD Button Pause Menu & Settings:
/// - Pressing ESC or clicking the HUD "pause" image under croper pauses the game completely (Time.timeScale = 0, disables world/movement input).
/// - Mutes/pauses every other AudioSource in the scene and plays the isolated paused sound.
/// - Switches the FullScreenPassRendererFeature CRT material from duringgameplay to duringpaused.
/// - Shows the Pause Canvas (the only clickable UI while paused) with 3 buttons:
///   1. Resume (closes canvas, resumes game & audio, switches CRT shader back to duringgameplay).
///   2. Settings (opens the 2 audio sliders: Music Volume & Every Other Sound / SFX Volume via AudioListener,
///      while DynamicMusicManager secretly boosts music to offset AudioListener.volume).
///   3. End Run (unpauses cleanly and immediately triggers the Heart Attack & Game End sequence).
/// - Supports both Unity EventSystem AND direct regular-cursor hit-testing/slider dragging for 100% reliability in Editor and WebGL.
/// </summary>
[DefaultExecutionOrder(100)]
public class PauseManager : MonoBehaviour
{
    private struct PausedAudioSourceState
    {
        public AudioSource source;
        public bool wasPlaying;
        public bool previousMute;
    }

    private struct DisabledBehaviourState
    {
        public Behaviour behaviour;
        public bool wasEnabled;
    }

    [Header("Core Game References (Auto-Found if left empty)")]
    public DynamicMusicManager musicManager;
    public BarManager barManager;
    public DepressionBreakdownSequence depressionBreakdown;
    public GridCrawlerController playerController;
    public SmoothCameraFollow cameraFollow;

    [Header("HUD Pause Button (Under Player Controller Canvas 'croper')")]
    [Tooltip("The 'pause' Image under the player controller's 'croper' overlay panel that uses the raycast cursor.")]
    public PauseButtonUI hudPauseButton;

    [Header("CRT Full Screen Renderer Feature & Materials")]
    [Tooltip("The URP FullScreenPassRendererFeature that renders the CRT effect (auto-found from mainRenderer if left empty).")]
    public FullScreenPassRendererFeature crtRendererFeature;
    [Tooltip("Optional reference to the UniversalRendererData / ScriptableRendererData asset (e.g. mainRenderer).")]
    public ScriptableRendererData rendererData;
    [Tooltip("Material used during normal gameplay (Assets/Shaders/duringgameplay.mat).")]
    public Material duringGameplayMaterial;
    [Tooltip("Material used while the game is paused (Assets/Shaders/duringpaused.mat).")]
    public Material duringPausedMaterial;

    [Header("Pause Menu UI References")]
    [Tooltip("Root Canvas for the Pause Menu (only active while paused).")]
    public Canvas pauseCanvas;
    [Tooltip("Panel containing the 3 main buttons: Resume, Settings, End Run.")]
    public GameObject mainButtonsPanel;
    [Tooltip("Panel containing the 2 audio sliders (Music & SFX) and Back button.")]
    public GameObject settingsPanel;
    [Tooltip("Sub-panel under Settings containing Quality, Resolution, Drawn Shader, and Pixelation toggles.")]
    public GameObject graphicsPanel;

    [Header("Pause Menu Buttons")]
    public Button resumeButton;
    public Button settingsButton;
    public Button endRunButton;
    public Button graphicsButton;
    public Button backFromSettingsButton;
    public Button backFromGraphicsButton;
    public Button drawnShaderToggleButton;
    public TextMeshProUGUI drawnShaderToggleLabel;
    public Button pixelationToggleButton;
    public TextMeshProUGUI pixelationToggleLabel;

    [Header("Settings Audio Sliders")]
    [Tooltip("Controls music volume on DynamicMusicManager.")]
    public Slider musicVolumeSlider;
    [Tooltip("Controls every other sound via AudioListener.volume while secretly boosting music to offset it.")]
    public Slider sfxVolumeSlider;
    [Tooltip("Controls mouse sensitivity for crosshair and camera look.")]
    public Slider sensitivitySlider;
    [Tooltip("Incremental Quality tier slider controlling shadows, MSAA, AA, SSAO, and LOD.")]
    public Slider qualitySlider;
    [Tooltip("Optional label displaying the current Quality tier name.")]
    public TextMeshProUGUI qualityLabelText;
    [Tooltip("Incremental Resolution scale slider (50% to 100%).")]
    public Slider resolutionSlider;
    [Tooltip("Optional label displaying the current Resolution percentage.")]
    public TextMeshProUGUI resolutionLabelText;

    [Header("Paused Audio (Only Sound Playing While Paused)")]
    [Tooltip("Dedicated AudioSource on PauseManager that plays the paused sound while everything else is muted.")]
    public AudioSource pausedAudioSource;
    [Tooltip("Sound clip that plays only while the Pause menu is open.")]
    public AudioClip pausedSound;
    [Tooltip("If true, the paused sound loops while the game remains paused.")]
    public bool loopPausedSound = true;
    [Range(0f, 1f)]
    public float pausedSoundVolume = 1.0f;

    [Header("Default Slider Values")]
    [Range(0f, 1f)] public float initialMusicVolume = 1.0f;
    [Range(0f, 1f)] public float initialSfxVolume = 1.0f;
    [Range(0.1f, 3f)] public float initialSensitivity = 1.0f;

    private readonly List<PausedAudioSourceState> pausedAudioSources = new List<PausedAudioSourceState>();
    private readonly List<DisabledBehaviourState> disabledBehavioursWhilePaused = new List<DisabledBehaviourState>();

    private EventSystem sceneEventSystem;
    private Slider activeDraggedSlider;

    private bool isPaused = false;
    private bool hasTriggeredEndRun = false;
    private float timeScaleBeforePause = 1.0f;
    private CursorLockMode cursorLockBeforePause = CursorLockMode.Confined;
    private bool cursorVisibleBeforePause = false;
    private bool crosshairWasActive = true;
    private bool isUpdatingSlidersInternally = false;
    private bool pendingRestoreInteractionsNextFrame = false;

    private int pauseOpenedFrame = -1;
    private int lastMenuActionFrame = -1;
    private int lastDrawnToggleFrame = -1;
    private int lastPixelationToggleFrame = -1;

    public bool IsPaused => isPaused;

    private static PauseManager activeInstance;

    public static bool HasInstance => EnsureInstance() != null;
    public static bool IsGamePaused => EnsureInstance() != null && EnsureInstance().isPaused;

    private static PauseManager EnsureInstance()
    {
        if (activeInstance == null)
        {
            activeInstance = UnityEngine.Object.FindObjectOfType<PauseManager>(true);
        }
        return activeInstance;
    }

    /// <summary>
    /// The real game speed (what Time.timeScale will be once unpaused). While paused, Time.timeScale is 0,
    /// so the true speed is the value we are going to restore on Resume.
    /// </summary>
    public static float GetGameSpeed()
    {
        PauseManager pm = EnsureInstance();
        if (pm != null && pm.isPaused)
        {
            return pm.timeScaleBeforePause > 0.001f ? pm.timeScaleBeforePause : 1.0f;
        }
        return Time.timeScale > 0.001f ? Time.timeScale : 1.0f;
    }

    /// <summary>
    /// Sets the real game speed. While paused this updates the value restored on Resume instead of touching
    /// Time.timeScale (which must stay 0), so game speed boosters that start/expire during a pause are never lost or made permanent.
    /// </summary>
    public static void SetGameSpeed(float speed)
    {
        float validSpeed = Mathf.Max(0.05f, speed);
        PauseManager pm = EnsureInstance();
        if (pm != null && pm.isPaused)
        {
            pm.timeScaleBeforePause = validSpeed;
            Time.timeScale = 0f;
            return;
        }
        Time.timeScale = validSpeed;
    }

    private void Awake()
    {
        activeInstance = this;
        AutoFindReferences();
        EnsurePausedAudioSource();
        EnsureRuntimeFallbackUIIfMissing();
        ConfigurePauseCanvasForClicking();
        BindUIEvents();

        // Ensure game starts unpaused with the gameplay CRT material active
        CrtPostProcessManager.RegisterMaterials(duringGameplayMaterial, duringPausedMaterial, crtRendererFeature);
        SetCrtMaterial(duringGameplayMaterial);

        if (pauseCanvas != null)
        {
            pauseCanvas.gameObject.SetActive(false);
        }
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (graphicsPanel != null)
        {
            graphicsPanel.SetActive(false);
        }
        if (mainButtonsPanel != null)
        {
            mainButtonsPanel.SetActive(true);
        }
    }

    private void Start()
    {
        AutoFindReferences();
        ConfigurePauseCanvasForClicking();

        initialMusicVolume = GlobalAudioSettings.MusicVolume;
        initialSfxVolume = GlobalAudioSettings.SfxVolume;
        initialSensitivity = GlobalAudioSettings.MouseSensitivity;
        GlobalAudioSettings.ApplyLoadedSettings();
        SyncSlidersToCurrentVolumes();
    }

    private void OnDisable()
    {
        RestoreRuntimeStateOnExit();
    }

    private void OnDestroy()
    {
        RestoreRuntimeStateOnExit();
        if (activeInstance == this) activeInstance = null;
    }

    private void RestoreRuntimeStateOnExit()
    {
        // Always restore the CRT material and timeScale if exiting Play Mode or reloading scene while paused
        SetCrtMaterial(duringGameplayMaterial);
        if (isPaused)
        {
            Time.timeScale = 1.0f;
            isPaused = false;
        }
    }

    private void Update()
    {
        // Complete any deferred gameplay interaction restore on the frame AFTER Resume was clicked
        // so the mouse click that pressed Resume never leaks into 3D world or HUD arrow clicks.
        if (pendingRestoreInteractionsNextFrame && !isPaused)
        {
            pendingRestoreInteractionsNextFrame = false;
            RestoreGameplayInteractionsAfterPauseImmediate();
        }

        if (WasEscapePressedThisFrame())
        {
            if (!CanTogglePause()) return;

            if (!isPaused)
            {
                PauseGame();
            }
            else
            {
                ResumeGame();
            }
            return;
        }

        if (isPaused)
        {
            if (Time.timeScale != 0f)
            {
                Time.timeScale = 0f;
            }

            // Keep the regular OS/WebGL cursor unlocked and visible while paused
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            EnsureEventSystemActive();

            if (pausedAudioSource != null)
            {
                pausedAudioSource.ignoreListenerVolume = true;
                pausedAudioSource.volume = pausedSoundVolume * GlobalAudioSettings.MusicVolume;
            }

            // Direct regular-cursor hover, button click, and slider drag handling
            // (guarantees 100% responsiveness with regular cursor in both Editor and WebGL)
            HandleDirectRegularCursorPauseUI();
        }
    }

    private bool WasEscapePressedThisFrame()
    {
        if (Keyboard.current != null)
        {
            return Keyboard.current.escapeKey.wasPressedThisFrame;
        }

        try
        {
            return Input.GetKeyDown(KeyCode.Escape);
        }
        catch
        {
            return false;
        }
    }

    private bool CanTogglePause()
    {
        if (hasTriggeredEndRun) return false;
        if (depressionBreakdown == null) depressionBreakdown = FindObjectOfType<DepressionBreakdownSequence>();
        if (depressionBreakdown != null && depressionBreakdown.HasTriggered) return false;
        if (SubstanceCombinationManager.HasInstance && SubstanceCombinationManager.Instance.IsOverdoseSequenceRunning) return false;
        return true;
    }

    // =========================================================================
    // PAUSE / RESUME / SETTINGS / END RUN ACTIONS
    // =========================================================================

    public void PauseGame()
    {
        if (isPaused || !CanTogglePause()) return;

        pendingRestoreInteractionsNextFrame = false;
        pauseOpenedFrame = Time.frameCount;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        AutoFindReferences();
        EnsurePausedAudioSource();
        ConfigurePauseCanvasForClicking();

        isPaused = true;
        if (Time.timeScale > 0.001f)
        {
            timeScaleBeforePause = Time.timeScale;
        }
        else if (timeScaleBeforePause <= 0.001f)
        {
            timeScaleBeforePause = 1.0f;
        }
        Time.timeScale = 0f;

        // 1. Switch Full Screen CRT effect material from duringgameplay to duringpaused
        SetCrtMaterial(duringPausedMaterial);

        // 2. Mute & pause all other AudioSources in the game and play the isolated paused sound
        MuteAllOtherAudioAndPlayPausedSound();

        // 3. Disable world interactions & movement so ONLY the Pause Canvas is clickable
        DisableGameplayInteractionsForPause();

        // 4. Show Pause Canvas on the main 3-button view and unlock regular cursor
        if (pauseCanvas != null)
        {
            pauseCanvas.gameObject.SetActive(true);
            ConfigurePauseCanvasForClicking();
            Transform blocker = pauseCanvas.transform.Find("PauseBackground_RaycastBlocker");
            if (blocker != null) blocker.gameObject.SetActive(true);
        }
        if (mainButtonsPanel != null)
        {
            mainButtonsPanel.SetActive(true);
            if (mainButtonsPanel.transform.localScale == Vector3.zero)
            {
                mainButtonsPanel.transform.localScale = Vector3.one;
            }
        }
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (graphicsPanel != null) graphicsPanel.SetActive(false);

        ResetButtonHoverScales();
        SyncSlidersToCurrentVolumes();

        // 5. Ensure EventSystem is active (SceneTransitionIn disables EventSystem.current on Start,
        //    which makes EventSystem.current null unless re-enabled via FindObjectOfType<EventSystem>(true)!)
        EnsureEventSystemActive();

        cursorLockBeforePause = Cursor.lockState;
        cursorVisibleBeforePause = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Canvas.ForceUpdateCanvases();
    }

    public void ResumeGame()
    {
        if (!isPaused) return;

        isPaused = false;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        // 1. Stop the paused sound and restore all previously playing audio sources
        StopPausedSoundAndRestoreAudio();

        // 2. Switch Full Screen CRT effect material back to duringgameplay
        SetCrtMaterial(duringGameplayMaterial);

        // 3. Hide Pause Canvas & Settings/Graphics Panels
        ResetButtonHoverScales();
        if (graphicsPanel != null) graphicsPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (mainButtonsPanel != null) mainButtonsPanel.SetActive(true);
        if (pauseCanvas != null) pauseCanvas.gameObject.SetActive(false);

        // 4. Restore crosshair visibility & defer re-enabling playerController by 1 frame
        //    so clicking RESUME with the regular cursor cannot accidentally click a 3D prop on the same frame
        if (playerController != null && playerController.crosshairContainer != null)
        {
            playerController.crosshairContainer.gameObject.SetActive(crosshairWasActive);
        }
        pendingRestoreInteractionsNextFrame = true;

        EnsureEventSystemActive();

        Cursor.lockState = cursorLockBeforePause;
        Cursor.visible = cursorVisibleBeforePause;

        Time.timeScale = timeScaleBeforePause > 0.001f ? timeScaleBeforePause : 1.0f;
    }

    public void OpenSettings()
    {
        if (!isPaused) return;
        if (lastMenuActionFrame == Time.frameCount && settingsPanel != null && settingsPanel.activeSelf) return;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        SyncSlidersToCurrentVolumes();
        NormalizeSliderVisualAlignment(musicVolumeSlider);
        NormalizeSliderVisualAlignment(sfxVolumeSlider);
        NormalizeSliderVisualAlignment(sensitivitySlider);
        ResetButtonHoverScales();

        if (graphicsPanel != null) graphicsPanel.SetActive(false);
        if (mainButtonsPanel != null && settingsPanel != null && mainButtonsPanel != settingsPanel)
        {
            mainButtonsPanel.SetActive(false);
            settingsPanel.SetActive(true);
        }
        else if (settingsPanel != null)
        {
            settingsPanel.SetActive(!settingsPanel.activeSelf);
        }

        Canvas.ForceUpdateCanvases();
    }

    public void CloseSettings()
    {
        if (lastMenuActionFrame == Time.frameCount && mainButtonsPanel != null && mainButtonsPanel.activeSelf) return;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        ResetButtonHoverScales();
        if (graphicsPanel != null) graphicsPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (mainButtonsPanel != null) mainButtonsPanel.SetActive(true);
        Canvas.ForceUpdateCanvases();
    }

    public void OpenGraphicsSettings()
    {
        if (!isPaused) return;
        if (lastMenuActionFrame == Time.frameCount && graphicsPanel != null && graphicsPanel.activeSelf) return;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        SyncSlidersToCurrentVolumes();
        NormalizeSliderVisualAlignment(qualitySlider);
        NormalizeSliderVisualAlignment(resolutionSlider);
        ResetButtonHoverScales();

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (mainButtonsPanel != null && mainButtonsPanel != graphicsPanel) mainButtonsPanel.SetActive(false);
        if (graphicsPanel != null)
        {
            graphicsPanel.SetActive(true);
            if (graphicsPanel.transform.localScale == Vector3.zero)
            {
                graphicsPanel.transform.localScale = Vector3.one;
            }
        }

        Canvas.ForceUpdateCanvases();
    }

    public void CloseGraphicsSettings()
    {
        if (lastMenuActionFrame == Time.frameCount && settingsPanel != null && settingsPanel.activeSelf) return;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        ResetButtonHoverScales();
        if (graphicsPanel != null) graphicsPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);
        Canvas.ForceUpdateCanvases();
    }

    public void EndRun()
    {
        if (hasTriggeredEndRun) return;
        lastMenuActionFrame = Time.frameCount;
        activeDraggedSlider = null;

        // First cleanly unpause (closes Pause Canvas, restores duringgameplay shader, unmutes audio, sets timeScale = 1)
        if (isPaused)
        {
            ResumeGame();
        }
        else
        {
            SetCrtMaterial(duringGameplayMaterial);
            if (pauseCanvas != null) pauseCanvas.gameObject.SetActive(false);
            Time.timeScale = 1.0f;
        }

        // Immediately restore behaviours before triggering breakdown so Breakdown can manage its own state
        pendingRestoreInteractionsNextFrame = false;
        RestoreGameplayInteractionsAfterPauseImmediate();

        hasTriggeredEndRun = true;

        AutoFindReferences();

        // Trigger the Heart Attack & Game End sequence via BarManager and DepressionBreakdownSequence
        if (barManager != null)
        {
            barManager.currentDepression = barManager.maxDepression;
        }

        if (depressionBreakdown == null && barManager != null)
        {
            depressionBreakdown = barManager.depressionBreakdown;
        }
        if (depressionBreakdown == null)
        {
            depressionBreakdown = FindObjectOfType<DepressionBreakdownSequence>();
        }

        if (depressionBreakdown != null && !depressionBreakdown.HasTriggered)
        {
            depressionBreakdown.TriggerDepressionBreakdown();
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1.0f;
            UnityEngine.SceneManagement.SceneManager.LoadScene("06Menu");
        }
    }

    // =========================================================================
    // DIRECT REGULAR-CURSOR UI INTERACTION (BUTTONS + SLIDERS)
    // =========================================================================

    private void HandleDirectRegularCursorPauseUI()
    {
        if (pauseCanvas == null || !pauseCanvas.gameObject.activeInHierarchy) return;

        Vector2 mouseScreenPos = GetRegularMouseScreenPosition();
        Camera uiCam = GetPauseCanvasEventCamera();

        bool mainActive = mainButtonsPanel != null && mainButtonsPanel.activeInHierarchy;
        bool graphicsActive = graphicsPanel != null && graphicsPanel.activeInHierarchy;
        bool settingsActive = settingsPanel != null && settingsPanel.activeInHierarchy && !graphicsActive;

        // 1. Update button hover scale feedback using unscaled time
        UpdateButtonHoverFeedback(resumeButton, mainActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(settingsButton, mainActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(endRunButton, mainActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(graphicsButton, settingsActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(backFromSettingsButton, settingsActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(drawnShaderToggleButton, graphicsActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(pixelationToggleButton, graphicsActive, mouseScreenPos, uiCam);
        UpdateButtonHoverFeedback(backFromGraphicsButton, graphicsActive, mouseScreenPos, uiCam);

        // Ignore mouse clicks on the exact frame the pause menu was opened (e.g. from clicking the HUD pause button)
        if (Time.frameCount == pauseOpenedFrame)
        {
            return;
        }

        bool leftPressedThisFrame = WasLeftMousePressedThisFrame();
        bool leftReleasedThisFrame = WasLeftMouseReleasedThisFrame();
        bool leftHeld = IsLeftMousePressed();
        bool justReleasedSliderDrag = false;

        // 2. Handle Slider Dragging in Settings or Graphics Panel with the regular cursor
        if (settingsActive)
        {
            if (leftPressedThisFrame)
            {
                if (IsScreenPointNearSlider(musicVolumeSlider, mouseScreenPos, uiCam, 24f))
                {
                    activeDraggedSlider = musicVolumeSlider;
                }
                else if (IsScreenPointNearSlider(sfxVolumeSlider, mouseScreenPos, uiCam, 24f))
                {
                    activeDraggedSlider = sfxVolumeSlider;
                }
                else if (IsScreenPointNearSlider(sensitivitySlider, mouseScreenPos, uiCam, 24f))
                {
                    activeDraggedSlider = sensitivitySlider;
                }
            }

            if (activeDraggedSlider != null)
            {
                if (leftHeld)
                {
                    UpdateSliderValueFromScreenPoint(activeDraggedSlider, mouseScreenPos, uiCam);
                    return;
                }
                else
                {
                    activeDraggedSlider = null;
                    justReleasedSliderDrag = true;
                }
            }
        }
        else if (graphicsActive)
        {
            if (leftPressedThisFrame)
            {
                if (IsScreenPointNearSlider(qualitySlider, mouseScreenPos, uiCam, 24f))
                {
                    activeDraggedSlider = qualitySlider;
                }
                else if (IsScreenPointNearSlider(resolutionSlider, mouseScreenPos, uiCam, 24f))
                {
                    activeDraggedSlider = resolutionSlider;
                }
            }

            if (activeDraggedSlider != null)
            {
                if (leftHeld)
                {
                    UpdateSliderValueFromScreenPoint(activeDraggedSlider, mouseScreenPos, uiCam);
                    return;
                }
                else
                {
                    activeDraggedSlider = null;
                    justReleasedSliderDrag = true;
                }
            }
        }
        else
        {
            activeDraggedSlider = null;
        }

        // 3. Handle Direct Button Clicks with the regular cursor on mouse release (matches EventSystem click behavior so holding never toggles)
        if (leftReleasedThisFrame && !justReleasedSliderDrag && activeDraggedSlider == null && lastMenuActionFrame != Time.frameCount)
        {
            if (mainActive)
            {
                if (IsScreenPointOverButton(resumeButton, mouseScreenPos, uiCam))
                {
                    ResumeGame();
                    return;
                }
                if (IsScreenPointOverButton(settingsButton, mouseScreenPos, uiCam))
                {
                    OpenSettings();
                    return;
                }
                if (IsScreenPointOverButton(endRunButton, mouseScreenPos, uiCam))
                {
                    EndRun();
                    return;
                }
            }

            if (settingsActive)
            {
                if (IsScreenPointOverButton(graphicsButton, mouseScreenPos, uiCam))
                {
                    OpenGraphicsSettings();
                    return;
                }
                if (IsScreenPointOverButton(backFromSettingsButton, mouseScreenPos, uiCam))
                {
                    CloseSettings();
                    return;
                }
            }

            if (graphicsActive)
            {
                if (IsScreenPointOverButton(drawnShaderToggleButton, mouseScreenPos, uiCam))
                {
                    OnDrawnShaderToggleClicked();
                    return;
                }
                if (IsScreenPointOverButton(pixelationToggleButton, mouseScreenPos, uiCam))
                {
                    OnPixelationToggleClicked();
                    return;
                }
                if (IsScreenPointOverButton(backFromGraphicsButton, mouseScreenPos, uiCam))
                {
                    CloseGraphicsSettings();
                    return;
                }
            }
        }
    }

    private void UpdateButtonHoverFeedback(Button btn, bool panelActive, Vector2 mouseScreenPos, Camera uiCam)
    {
        if (btn == null) return;
        RectTransform rt = btn.GetComponent<RectTransform>();
        if (rt == null) return;

        bool hovered = panelActive && btn.gameObject.activeInHierarchy && btn.interactable && IsScreenPointOverRect(rt, mouseScreenPos, uiCam, 6f);
        Vector3 targetScale = hovered ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
        if ((rt.localScale - targetScale).sqrMagnitude <= 0.00001f) return;

        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
        rt.localScale = Vector3.Lerp(rt.localScale, targetScale, dt * 14f);
        if ((rt.localScale - targetScale).sqrMagnitude <= 0.00001f)
        {
            rt.localScale = targetScale;
        }
    }

    private void ResetButtonHoverScales()
    {
        if (resumeButton != null) resumeButton.transform.localScale = Vector3.one;
        if (settingsButton != null) settingsButton.transform.localScale = Vector3.one;
        if (endRunButton != null) endRunButton.transform.localScale = Vector3.one;
        if (graphicsButton != null) graphicsButton.transform.localScale = Vector3.one;
        if (backFromSettingsButton != null) backFromSettingsButton.transform.localScale = Vector3.one;
        if (drawnShaderToggleButton != null) drawnShaderToggleButton.transform.localScale = Vector3.one;
        if (pixelationToggleButton != null) pixelationToggleButton.transform.localScale = Vector3.one;
        if (backFromGraphicsButton != null) backFromGraphicsButton.transform.localScale = Vector3.one;
    }

    private bool IsScreenPointOverButton(Button btn, Vector2 screenPos, Camera uiCam)
    {
        if (btn == null || !btn.gameObject.activeInHierarchy || !btn.interactable) return false;
        RectTransform rt = btn.GetComponent<RectTransform>();
        return IsScreenPointOverRect(rt, screenPos, uiCam, 6f);
    }

    private bool IsScreenPointNearSlider(Slider slider, Vector2 screenPos, Camera uiCam, float padding)
    {
        if (slider == null || !slider.gameObject.activeInHierarchy || !slider.interactable) return false;
        RectTransform rt = slider.GetComponent<RectTransform>();
        if (IsScreenPointOverRect(rt, screenPos, uiCam, padding)) return true;

        if (slider.handleRect != null && IsScreenPointOverRect(slider.handleRect, screenPos, uiCam, padding))
            return true;

        return false;
    }

    private bool IsScreenPointOverRect(RectTransform rt, Vector2 screenPos, Camera uiCam, float padding)
    {
        if (rt == null) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, uiCam, out Vector2 localPoint))
            return false;

        Rect r = rt.rect;
        r.xMin -= padding;
        r.xMax += padding;
        r.yMin -= padding;
        r.yMax += padding;
        return r.Contains(localPoint);
    }

    private void UpdateSliderValueFromScreenPoint(Slider slider, Vector2 screenPos, Camera uiCam)
    {
        if (slider == null) return;

        Transform handleAreaTransform = slider.transform.Find("Handle Slide Area");
        RectTransform trackRect = (handleAreaTransform is RectTransform handleAreaRT)
            ? handleAreaRT
            : slider.GetComponent<RectTransform>();
        if (trackRect == null) return;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(trackRect, screenPos, uiCam, out Vector2 localPoint))
            return;

        Rect r = trackRect.rect;
        float normalized = Mathf.InverseLerp(r.xMin, r.xMax, localPoint.x);
        if (slider.direction == Slider.Direction.RightToLeft)
        {
            normalized = 1f - normalized;
        }

        float newValue = Mathf.Lerp(slider.minValue, slider.maxValue, Mathf.Clamp01(normalized));
        if (slider.wholeNumbers)
        {
            newValue = Mathf.Round(newValue);
        }
        slider.value = newValue;

        if (slider == musicVolumeSlider)
        {
            OnMusicVolumeChanged(newValue);
        }
        else if (slider == sfxVolumeSlider)
        {
            OnSfxVolumeChanged(newValue);
        }
        else if (slider == sensitivitySlider)
        {
            OnSensitivityChanged(newValue);
        }
        else if (slider == qualitySlider)
        {
            OnQualityChanged(newValue);
        }
        else if (slider == resolutionSlider)
        {
            OnResolutionChanged(newValue);
        }
    }

    private Camera GetPauseCanvasEventCamera()
    {
        if (pauseCanvas == null) return null;
        if (pauseCanvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
        return pauseCanvas.worldCamera != null ? pauseCanvas.worldCamera : Camera.main;
    }

    private static Vector2 GetRegularMouseScreenPosition()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.position.ReadValue();
        }

        try
        {
            return Input.mousePosition;
        }
        catch
        {
            return Vector2.zero;
        }
    }

    private static bool WasLeftMousePressedThisFrame()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.leftButton.wasPressedThisFrame;
        }

        try
        {
            return Input.GetMouseButtonDown(0);
        }
        catch
        {
            return false;
        }
    }

    private static bool WasLeftMouseReleasedThisFrame()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.leftButton.wasReleasedThisFrame;
        }

        try
        {
            return Input.GetMouseButtonUp(0);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsLeftMousePressed()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.leftButton.isPressed;
        }

        try
        {
            return Input.GetMouseButton(0);
        }
        catch
        {
            return false;
        }
    }

    // =========================================================================
    // AUDIO & GRAPHICS SLIDER / TOGGLE HANDLERS
    // =========================================================================

    public void OnMusicVolumeChanged(float value)
    {
        if (isUpdatingSlidersInternally) return;

        float clamped = Mathf.Clamp01(value);
        initialMusicVolume = clamped;
        GlobalAudioSettings.SetMusicVolume(clamped);

        if (pausedAudioSource != null)
        {
            pausedAudioSource.ignoreListenerVolume = true;
            pausedAudioSource.volume = pausedSoundVolume * clamped;
        }
    }

    public void OnSfxVolumeChanged(float value)
    {
        if (isUpdatingSlidersInternally) return;

        float clamped = Mathf.Clamp01(value);
        initialSfxVolume = clamped;
        GlobalAudioSettings.SetSfxVolume(clamped);
    }

    public void OnSensitivityChanged(float value)
    {
        if (isUpdatingSlidersInternally) return;

        float clamped = Mathf.Clamp(value, GlobalAudioSettings.MinMouseSensitivity, GlobalAudioSettings.MaxMouseSensitivity);
        initialSensitivity = clamped;
        GlobalAudioSettings.SetMouseSensitivity(clamped);
    }

    public void OnQualityChanged(float value)
    {
        if (isUpdatingSlidersInternally) return;

        int step = Mathf.Clamp(Mathf.RoundToInt(value), GlobalQualitySettings.MinQualityLevel, GlobalQualitySettings.MaxQualityLevel);
        if (qualitySlider != null && Mathf.Abs(qualitySlider.value - step) > 0.01f)
        {
            qualitySlider.SetValueWithoutNotify(step);
        }
        GlobalQualitySettings.SetQualityLevel(step);
        UpdateGraphicsControlLabels();
    }

    public void OnResolutionChanged(float value)
    {
        if (isUpdatingSlidersInternally) return;

        int step = Mathf.Clamp(Mathf.RoundToInt(value), GlobalQualitySettings.MinResolutionLevel, GlobalQualitySettings.MaxResolutionLevel);
        if (resolutionSlider != null && Mathf.Abs(resolutionSlider.value - step) > 0.01f)
        {
            resolutionSlider.SetValueWithoutNotify(step);
        }
        GlobalQualitySettings.SetResolutionLevel(step);
        UpdateGraphicsControlLabels();
    }

    public void OnDrawnShaderToggleClicked()
    {
        if (lastDrawnToggleFrame == Time.frameCount) return;
        lastDrawnToggleFrame = Time.frameCount;
        lastMenuActionFrame = Time.frameCount;

        GlobalQualitySettings.SetDrawnShaderEnabled(!GlobalQualitySettings.DrawnShaderEnabled);
        UpdateGraphicsControlLabels();
    }

    public void OnPixelationToggleClicked()
    {
        if (lastPixelationToggleFrame == Time.frameCount) return;
        lastPixelationToggleFrame = Time.frameCount;
        lastMenuActionFrame = Time.frameCount;

        GlobalQualitySettings.SetPixelationEnabled(!GlobalQualitySettings.PixelationEnabled);
        UpdateGraphicsControlLabels();
    }

    private void UpdateQualityLabelText(int step)
    {
        if (qualityLabelText != null)
        {
            qualityLabelText.text = $"QUALITY: {GlobalQualitySettings.GetQualityTierName(step)}";
        }
    }

    private void UpdateGraphicsControlLabels()
    {
        UpdateQualityLabelText(GlobalQualitySettings.QualityLevel);

        if (resolutionLabelText != null)
        {
            resolutionLabelText.text = $"RESOLUTION: {GlobalQualitySettings.GetResolutionScaleLabel(GlobalQualitySettings.ResolutionLevel)}";
        }
        if (drawnShaderToggleLabel != null)
        {
            drawnShaderToggleLabel.text = $"DIRTY SHADER: {(GlobalQualitySettings.DrawnShaderEnabled ? "ON" : "OFF")}";
        }
        if (drawnShaderToggleButton != null)
        {
            Image img = drawnShaderToggleButton.GetComponent<Image>();
            if (img != null) img.color = GlobalQualitySettings.DrawnShaderEnabled ? new Color(0.84f, 0.96f, 0.86f, 1f) : new Color(0.74f, 0.74f, 0.78f, 1f);
        }
        if (pixelationToggleLabel != null)
        {
            pixelationToggleLabel.text = $"PIXELATION: {(GlobalQualitySettings.PixelationEnabled ? "ON" : "OFF")}";
        }
        if (pixelationToggleButton != null)
        {
            Image img = pixelationToggleButton.GetComponent<Image>();
            if (img != null) img.color = GlobalQualitySettings.PixelationEnabled ? new Color(0.84f, 0.96f, 0.86f, 1f) : new Color(0.74f, 0.74f, 0.78f, 1f);
        }
    }

    private void ApplyAudioSettings(float musicVol, float sfxVol)
    {
        AudioListener.volume = Mathf.Clamp01(sfxVol);

        if (musicManager == null) musicManager = FindObjectOfType<DynamicMusicManager>();
        if (musicManager != null)
        {
            musicManager.SetMusicSliderVolume(Mathf.Clamp01(musicVol));
            musicManager.SetSfxListenerVolume(Mathf.Clamp01(sfxVol));
        }
    }

    private void SyncSlidersToCurrentVolumes()
    {
        isUpdatingSlidersInternally = true;

        float currentMusic = GlobalAudioSettings.MusicVolume;
        float currentSfx = GlobalAudioSettings.SfxVolume;
        float currentSens = GlobalAudioSettings.MouseSensitivity;
        int currentQuality = GlobalQualitySettings.QualityLevel;
        int currentResolution = GlobalQualitySettings.ResolutionLevel;

        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(currentMusic));
        }
        if (sfxVolumeSlider != null)
        {
            sfxVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(currentSfx));
        }
        if (sensitivitySlider != null)
        {
            sensitivitySlider.minValue = GlobalAudioSettings.MinMouseSensitivity;
            sensitivitySlider.maxValue = GlobalAudioSettings.MaxMouseSensitivity;
            sensitivitySlider.SetValueWithoutNotify(Mathf.Clamp(currentSens, GlobalAudioSettings.MinMouseSensitivity, GlobalAudioSettings.MaxMouseSensitivity));
        }
        if (qualitySlider != null)
        {
            qualitySlider.minValue = GlobalQualitySettings.MinQualityLevel;
            qualitySlider.maxValue = GlobalQualitySettings.MaxQualityLevel;
            qualitySlider.wholeNumbers = true;
            qualitySlider.SetValueWithoutNotify(currentQuality);
        }
        if (resolutionSlider != null)
        {
            resolutionSlider.minValue = GlobalQualitySettings.MinResolutionLevel;
            resolutionSlider.maxValue = GlobalQualitySettings.MaxResolutionLevel;
            resolutionSlider.wholeNumbers = true;
            resolutionSlider.SetValueWithoutNotify(currentResolution);
        }
        UpdateGraphicsControlLabels();

        isUpdatingSlidersInternally = false;
    }

    // =========================================================================
    // PAUSE AUDIO ISOLATION & MUTE MANAGEMENT
    // =========================================================================

    private void EnsurePausedAudioSource()
    {
        if (pausedAudioSource == null)
        {
            pausedAudioSource = GetComponent<AudioSource>();
            if (pausedAudioSource == null)
            {
                pausedAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        pausedAudioSource.playOnAwake = false;
        pausedAudioSource.spatialBlend = 0f;
        pausedAudioSource.loop = loopPausedSound;
        pausedAudioSource.ignoreListenerPause = true;
        // Governed by Music Volume, so ignore AudioListener.volume (which controls SFX)
        pausedAudioSource.ignoreListenerVolume = true;
        pausedAudioSource.volume = pausedSoundVolume * GlobalAudioSettings.MusicVolume;

        if (pausedSound != null && pausedSound.loadState == AudioDataLoadState.Unloaded)
        {
            pausedSound.LoadAudioData();
        }
    }

    private void MuteAllOtherAudioAndPlayPausedSound()
    {
        pausedAudioSources.Clear();

        if (musicManager != null)
        {
            musicManager.SetPausedState(true);
        }

        AudioSource[] allSources = FindObjectsOfType<AudioSource>(true);
        for (int i = 0; i < allSources.Length; i++)
        {
            AudioSource src = allSources[i];
            if (src == null || src == pausedAudioSource) continue;

            pausedAudioSources.Add(new PausedAudioSourceState
            {
                source = src,
                wasPlaying = src.isPlaying,
                previousMute = src.mute
            });

            if (src.isPlaying)
            {
                src.Pause();
            }
            src.mute = true;
        }

        if (pausedAudioSource != null && pausedSound != null)
        {
            pausedAudioSource.clip = pausedSound;
            pausedAudioSource.loop = loopPausedSound;
            pausedAudioSource.ignoreListenerVolume = true;
            pausedAudioSource.volume = pausedSoundVolume * GlobalAudioSettings.MusicVolume;
            pausedAudioSource.mute = false;
            pausedAudioSource.Play();
        }
    }

    private void StopPausedSoundAndRestoreAudio()
    {
        if (pausedAudioSource != null)
        {
            pausedAudioSource.Stop();
        }

        for (int i = 0; i < pausedAudioSources.Count; i++)
        {
            PausedAudioSourceState state = pausedAudioSources[i];
            if (state.source == null) continue;

            state.source.mute = state.previousMute;
            if (state.wasPlaying && state.source.enabled && state.source.gameObject.activeInHierarchy)
            {
                state.source.UnPause();
            }
        }
        pausedAudioSources.Clear();

        if (musicManager != null)
        {
            musicManager.SetPausedState(false);
        }
    }

    // =========================================================================
    // INPUT ISOLATION WHILE PAUSED
    // =========================================================================

    private void DisableGameplayInteractionsForPause()
    {
        disabledBehavioursWhilePaused.Clear();

        void DisableBehaviour(Behaviour b)
        {
            if (b == null) return;
            disabledBehavioursWhilePaused.Add(new DisabledBehaviourState
            {
                behaviour = b,
                wasEnabled = b.enabled
            });
            b.enabled = false;
        }

        if (playerController != null)
        {
            if (playerController.crosshairContainer != null)
            {
                crosshairWasActive = playerController.crosshairContainer.gameObject.activeSelf;
                playerController.crosshairContainer.gameObject.SetActive(false);
            }
            if (playerController.interactTextUI != null)
            {
                playerController.interactTextUI.transform.localScale = Vector3.zero;
            }
            DisableBehaviour(playerController);
        }

        if (cameraFollow != null)
        {
            DisableBehaviour(cameraFollow);
        }

        InteractableObject[] interactables = FindObjectsOfType<InteractableObject>(false);
        for (int i = 0; i < interactables.Length; i++)
        {
            DisableBehaviour(interactables[i]);
        }
    }

    private void RestoreGameplayInteractionsAfterPauseImmediate()
    {
        for (int i = 0; i < disabledBehavioursWhilePaused.Count; i++)
        {
            DisabledBehaviourState state = disabledBehavioursWhilePaused[i];
            if (state.behaviour != null)
            {
                state.behaviour.enabled = state.wasEnabled;
            }
        }
        disabledBehavioursWhilePaused.Clear();

        if (playerController != null && playerController.crosshairContainer != null)
        {
            playerController.crosshairContainer.gameObject.SetActive(crosshairWasActive);
        }
    }

    private void EnsureEventSystemActive()
    {
        if (sceneEventSystem == null)
        {
            sceneEventSystem = EventSystem.current != null
                ? EventSystem.current
                : FindObjectOfType<EventSystem>(true);
        }

        if (sceneEventSystem == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            sceneEventSystem = esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();
        }

        if (!sceneEventSystem.gameObject.activeSelf)
        {
            sceneEventSystem.gameObject.SetActive(true);
        }
        if (!sceneEventSystem.enabled)
        {
            sceneEventSystem.enabled = true;
        }

        BaseInputModule inputModule = sceneEventSystem.GetComponent<BaseInputModule>();
        if (inputModule != null && !inputModule.enabled)
        {
            inputModule.enabled = true;
        }
    }

    private void ConfigurePauseCanvasForClicking()
    {
        if (pauseCanvas == null) return;

        // Render PauseCanvas in ScreenSpaceOverlay strictly above AdjustableACES_OverlayCanvas (32750)
        // so URP MainCam post-processing / double-rendering cannot cause flicker while keeping clicked scene CRT intact.
        pauseCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        pauseCanvas.worldCamera = null;

        if (pauseCanvas.transform.localScale == Vector3.zero)
        {
            pauseCanvas.transform.localScale = Vector3.one;
        }
        if (mainButtonsPanel != null && mainButtonsPanel.transform.localScale == Vector3.zero)
        {
            mainButtonsPanel.transform.localScale = Vector3.one;
        }
        if (settingsPanel != null && settingsPanel.transform.localScale == Vector3.zero)
        {
            settingsPanel.transform.localScale = Vector3.one;
        }
        if (graphicsPanel != null && graphicsPanel.transform.localScale == Vector3.zero)
        {
            graphicsPanel.transform.localScale = Vector3.one;
        }

        // Keep PauseCanvas above AdjustableACES_OverlayCanvas (32750) and substance overlays (32760-32765)
        pauseCanvas.sortingOrder = 32766;

        NormalizeSliderVisualAlignment(musicVolumeSlider);
        NormalizeSliderVisualAlignment(sfxVolumeSlider);
        NormalizeSliderVisualAlignment(sensitivitySlider);
        NormalizeSliderVisualAlignment(qualitySlider);
        NormalizeSliderVisualAlignment(resolutionSlider);

        GraphicRaycaster raycaster = pauseCanvas.GetComponent<GraphicRaycaster>();
        if (raycaster == null)
        {
            raycaster = pauseCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }
        raycaster.enabled = true;
        raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.None;
    }

    public static void NormalizeSliderVisualAlignment(Slider slider)
    {
        if (slider == null) return;

        RectTransform sliderRT = slider.GetComponent<RectTransform>();
        if (sliderRT == null) return;

        Transform bgTransform = slider.transform.Find("Background");
        Transform fillAreaTransform = slider.transform.Find("Fill Area");
        Transform handleAreaTransform = slider.transform.Find("Handle Slide Area");

        // Ensure Background is drawn first, Fill Area second, and Handle Slide Area last (on top)
        if (bgTransform != null) bgTransform.SetSiblingIndex(0);
        if (fillAreaTransform != null) fillAreaTransform.SetSiblingIndex(1);
        if (handleAreaTransform != null) handleAreaTransform.SetAsLastSibling();

        if (bgTransform != null)
        {
            RectTransform bgRT = bgTransform as RectTransform;
            Image bgImg = bgTransform.GetComponent<Image>();
            if (bgRT != null)
            {
                bgRT.anchorMin = new Vector2(0f, 0.25f);
                bgRT.anchorMax = new Vector2(1f, 0.75f);
                bgRT.anchoredPosition = Vector2.zero;
                bgRT.sizeDelta = Vector2.zero;
            }
            if (bgImg != null && bgImg.sprite != null)
            {
                // Disable PreserveAspect so the track stretches across the full 440px slider width instead of shrinking to a small centered pill
                bgImg.preserveAspect = false;
            }
        }

        if (fillAreaTransform is RectTransform fillAreaRT)
        {
            fillAreaRT.anchorMin = new Vector2(0f, 0.25f);
            fillAreaRT.anchorMax = new Vector2(1f, 0.75f);
            fillAreaRT.offsetMin = new Vector2(6f, 0f);
            fillAreaRT.offsetMax = new Vector2(-6f, 0f);

            if (slider.fillRect != null)
            {
                slider.fillRect.anchorMin = Vector2.zero;
                slider.fillRect.anchorMax = Vector2.one;
                slider.fillRect.anchoredPosition = Vector2.zero;
                slider.fillRect.sizeDelta = Vector2.zero;
                Image fillImg = slider.fillRect.GetComponent<Image>();
                if (fillImg != null && fillImg.sprite != null)
                {
                    fillImg.preserveAspect = false;
                }
            }
        }

        if (handleAreaTransform is RectTransform handleAreaRT)
        {
            handleAreaRT.anchorMin = Vector2.zero;
            handleAreaRT.anchorMax = Vector2.one;
            handleAreaRT.offsetMin = new Vector2(14f, 0f);
            handleAreaRT.offsetMax = new Vector2(-14f, 0f);

            if (slider.handleRect != null)
            {
                slider.handleRect.pivot = new Vector2(0.5f, 0.5f);
                slider.handleRect.anchoredPosition = Vector2.zero;
                slider.handleRect.sizeDelta = new Vector2(28f, 0f);
                Image handleImg = slider.handleRect.GetComponent<Image>();
                if (handleImg != null && handleImg.type == Image.Type.Filled)
                {
                    handleImg.type = Image.Type.Simple;
                    handleImg.preserveAspect = true;
                }
            }
        }

        // Force Slider component to re-apply its current normalized value to the handle and fill anchors
        float currentVal = slider.value;
        slider.SetValueWithoutNotify(slider.minValue);
        slider.SetValueWithoutNotify(currentVal);
    }

    // =========================================================================
    // CRT FULLSCREEN PASS MATERIAL SWITCHING
    // =========================================================================

    private void SetCrtMaterial(Material targetMaterial)
    {
        if (targetMaterial == null) return;

        if (crtRendererFeature == null)
        {
            FindCrtRendererFeature();
        }

        if (crtRendererFeature != null)
        {
            crtRendererFeature.passMaterial = targetMaterial;
        }
    }

    private void FindCrtRendererFeature()
    {
        // 1. Check assigned ScriptableRendererData (e.g. mainRenderer.asset)
        if (rendererData != null && TryFindCrtFeatureInRendererData(rendererData, out FullScreenPassRendererFeature found))
        {
            crtRendererFeature = found;
            return;
        }

        // 2. Search active UniversalRenderPipelineAsset renderer data list via reflection
        RenderPipelineAsset pipeline = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.currentRenderPipeline;

        if (pipeline != null)
        {
            FieldInfo listField = pipeline.GetType().GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (listField != null && listField.GetValue(pipeline) is ScriptableRendererData[] dataList)
            {
                for (int i = 0; i < dataList.Length; i++)
                {
                    if (dataList[i] != null && TryFindCrtFeatureInRendererData(dataList[i], out FullScreenPassRendererFeature feature))
                    {
                        crtRendererFeature = feature;
                        return;
                    }
                }
            }
        }

        // 3. Fallback: search all loaded FullScreenPassRendererFeature instances in memory
        FullScreenPassRendererFeature[] loadedFeatures = Resources.FindObjectsOfTypeAll<FullScreenPassRendererFeature>();
        for (int i = 0; i < loadedFeatures.Length; i++)
        {
            FullScreenPassRendererFeature f = loadedFeatures[i];
            if (f == null) continue;
            if (IsMatchingCrtFeature(f))
            {
                crtRendererFeature = f;
                return;
            }
        }
    }

    private bool TryFindCrtFeatureInRendererData(ScriptableRendererData data, out FullScreenPassRendererFeature result)
    {
        result = null;
        if (data == null || data.rendererFeatures == null) return false;

        for (int i = 0; i < data.rendererFeatures.Count; i++)
        {
            if (data.rendererFeatures[i] is FullScreenPassRendererFeature f && IsMatchingCrtFeature(f))
            {
                result = f;
                return true;
            }
        }
        return false;
    }

    private bool IsMatchingCrtFeature(FullScreenPassRendererFeature feature)
    {
        if (feature == null) return false;

        if (duringGameplayMaterial != null && feature.passMaterial == duringGameplayMaterial)
            return true;
        if (duringPausedMaterial != null && feature.passMaterial == duringPausedMaterial)
            return true;

        if (feature.passMaterial != null)
        {
            string matName = feature.passMaterial.name.ToLowerInvariant();
            if (matName.Contains("duringgameplay") || matName.Contains("duringpaused") || matName.Contains("crt"))
                return true;

            if (feature.passMaterial.shader != null && feature.passMaterial.shader.name.Contains("URP_CRT"))
                return true;
        }

        if (feature.name.Contains("FullScreenPassRendererFeatureOldGUID"))
            return true;

        return false;
    }

    // =========================================================================
    // AUTO-WIRING & UI EVENT BINDING
    // =========================================================================

    private void AutoFindReferences()
    {
        if (musicManager == null) musicManager = FindObjectOfType<DynamicMusicManager>(true);
        if (barManager == null) barManager = FindObjectOfType<BarManager>(true);
        if (depressionBreakdown == null) depressionBreakdown = FindObjectOfType<DepressionBreakdownSequence>(true);
        if (playerController == null) playerController = FindObjectOfType<GridCrawlerController>(true);
        if (cameraFollow == null) cameraFollow = FindObjectOfType<SmoothCameraFollow>(true);
        if (crtRendererFeature == null) FindCrtRendererFeature();

        if (pauseCanvas == null)
        {
            Canvas[] allCanvases = FindObjectsOfType<Canvas>(true);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                if (allCanvases[i] != null && allCanvases[i].name.IndexOf("pause", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pauseCanvas = allCanvases[i];
                    break;
                }
            }
        }

        if (pauseCanvas != null)
        {
            if (mainButtonsPanel == null)
            {
                Transform t = pauseCanvas.transform.Find("PauseMainMenuPanel");
                if (t != null) mainButtonsPanel = t.gameObject;
            }
            if (settingsPanel == null)
            {
                Transform t = pauseCanvas.transform.Find("SettingsPanel");
                if (t != null) settingsPanel = t.gameObject;
            }
            if (graphicsPanel == null)
            {
                Transform t = pauseCanvas.transform.Find("GraphicsPanel");
                if (t != null) graphicsPanel = t.gameObject;
            }

            if (resumeButton == null || settingsButton == null || endRunButton == null || backFromSettingsButton == null)
            {
                Button[] btns = pauseCanvas.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < btns.Length; i++)
                {
                    string n = btns[i].name.ToLowerInvariant();
                    if (resumeButton == null && n.Contains("resume")) resumeButton = btns[i];
                    else if (settingsButton == null && n.Contains("settings")) settingsButton = btns[i];
                    else if (endRunButton == null && (n.Contains("end") || n.Contains("run"))) endRunButton = btns[i];
                    else if (backFromSettingsButton == null && n.Contains("back") && (graphicsPanel == null || !btns[i].transform.IsChildOf(graphicsPanel.transform))) backFromSettingsButton = btns[i];
                }
            }

            if (musicVolumeSlider == null || sfxVolumeSlider == null || sensitivitySlider == null)
            {
                Slider[] sliders = pauseCanvas.GetComponentsInChildren<Slider>(true);
                for (int i = 0; i < sliders.Length; i++)
                {
                    string n = sliders[i].name.ToLowerInvariant();
                    if (sensitivitySlider == null && (n.Contains("sens") || n.Contains("mouse"))) sensitivitySlider = sliders[i];
                    else if (musicVolumeSlider == null && n.Contains("music")) musicVolumeSlider = sliders[i];
                    else if (sfxVolumeSlider == null && (n.Contains("sfx") || n.Contains("sound"))) sfxVolumeSlider = sliders[i];
                }
            }

            EnsureGraphicsSubPanelInExistingPauseMenu();
        }

        EnsureHudPauseButtonSetup();
    }

    private void EnsureGraphicsSubPanelInExistingPauseMenu()
    {
        if (pauseCanvas == null || settingsPanel == null) return;

        Transform sRoot = settingsPanel.transform;
        if (sRoot is RectTransform settingsRT)
        {
            settingsRT.sizeDelta = new Vector2(Mathf.Max(settingsRT.sizeDelta.x, 660f), Mathf.Max(settingsRT.sizeDelta.y, 580f));
        }

        // Hide any legacy inline QualityLabel / QualitySlider left inside SettingsPanel
        Transform legacyQLabel = sRoot.Find("QualityLabel");
        if (legacyQLabel != null) legacyQLabel.gameObject.SetActive(false);
        Transform legacyQSlider = sRoot.Find("QualitySlider");
        if (legacyQSlider != null) legacyQSlider.gameObject.SetActive(false);
        qualitySlider = null;
        qualityLabelText = null;

        // Space Audio & Sensitivity rows + place GRAPHICS button inside SettingsPanel
        if (sRoot.Find("SettingsTitle") is RectTransform stRT) stRT.anchoredPosition = new Vector2(0f, 228f);
        if (sRoot.Find("MusicLabel") is RectTransform mlRT) mlRT.anchoredPosition = new Vector2(0f, 172f);
        if (musicVolumeSlider != null && musicVolumeSlider.transform is RectTransform msRT) msRT.anchoredPosition = new Vector2(0f, 136f);
        if (sRoot.Find("SfxLabel") is RectTransform sflRT) sflRT.anchoredPosition = new Vector2(0f, 90f);
        if (sfxVolumeSlider != null && sfxVolumeSlider.transform is RectTransform sfsRT) sfsRT.anchoredPosition = new Vector2(0f, 54f);
        if (sRoot.Find("SensitivityLabel") is RectTransform selRT) selRT.anchoredPosition = new Vector2(0f, 8f);
        if (sensitivitySlider != null && sensitivitySlider.transform is RectTransform sesRT) sesRT.anchoredPosition = new Vector2(0f, -28f);

        Button pauseBtnTemplate = backFromSettingsButton != null ? backFromSettingsButton : (settingsButton != null ? settingsButton : resumeButton);
        Slider pauseSliderTemplate = sensitivitySlider != null ? sensitivitySlider : (sfxVolumeSlider != null ? sfxVolumeSlider : musicVolumeSlider);
        TMP_FontAsset fontAsset = qualityLabelText != null ? qualityLabelText.font
            : (backFromSettingsButton != null ? backFromSettingsButton.GetComponentInChildren<TextMeshProUGUI>(true)?.font : TMP_Settings.defaultFontAsset);
        if (fontAsset == null) fontAsset = TMP_Settings.defaultFontAsset;

        if (graphicsButton == null)
        {
            Transform existingGfxBtn = sRoot.Find("GraphicsButton");
            if (existingGfxBtn != null) graphicsButton = existingGfxBtn.GetComponent<Button>();
        }
        if (graphicsButton == null)
        {
            graphicsButton = pauseBtnTemplate != null
                ? ClonePauseButton(pauseBtnTemplate, sRoot, "GraphicsButton", "GRAPHICS", new Vector2(0f, -108f), new Vector2(320f, 56f))
                : CreateRuntimeButton("GraphicsButton", sRoot, "GRAPHICS", fontAsset, new Vector2(0f, -108f), new Vector2(320f, 56f), new Color(0.92f, 0.92f, 0.92f, 1f));
        }
        if (backFromSettingsButton != null && backFromSettingsButton.transform is RectTransform bkRT)
        {
            bkRT.anchoredPosition = new Vector2(0f, -198f);
        }

        // Build or resolve GraphicsPanel under PauseCanvas matching scene art
        if (graphicsPanel == null)
        {
            Transform existingGfxPanel = pauseCanvas.transform.Find("GraphicsPanel");
            if (existingGfxPanel != null) graphicsPanel = existingGfxPanel.gameObject;
        }

        if (graphicsPanel == null)
        {
            graphicsPanel = new GameObject("GraphicsPanel", typeof(RectTransform));
            graphicsPanel.layer = settingsPanel.layer;
            graphicsPanel.transform.SetParent(pauseCanvas.transform, false);
            RectTransform gfxRT = graphicsPanel.GetComponent<RectTransform>();
            if (sRoot is RectTransform srcRT)
            {
                gfxRT.anchorMin = srcRT.anchorMin;
                gfxRT.anchorMax = srcRT.anchorMax;
                gfxRT.pivot = srcRT.pivot;
                gfxRT.anchoredPosition = srcRT.anchoredPosition;
                gfxRT.localScale = Vector3.one;
            }
            gfxRT.sizeDelta = new Vector2(660f, 620f);
            Image srcBg = settingsPanel.GetComponent<Image>();
            if (srcBg != null && srcBg.enabled)
            {
                Image gfxBg = graphicsPanel.AddComponent<Image>();
                gfxBg.sprite = srcBg.sprite;
                gfxBg.type = srcBg.type;
                gfxBg.color = srcBg.color;
                gfxBg.material = srcBg.material;
            }

            Transform settingsTitleTr = sRoot.Find("SettingsTitle");
            if (settingsTitleTr != null)
            {
                GameObject gtObj = Instantiate(settingsTitleTr.gameObject, graphicsPanel.transform);
                gtObj.name = "GraphicsTitle";
                if (gtObj.transform is RectTransform gtRT)
                {
                    gtRT.anchoredPosition = new Vector2(0f, 248f);
                    gtRT.sizeDelta = new Vector2(500f, 75f);
                }
                TextMeshProUGUI gtTmp = gtObj.GetComponent<TextMeshProUGUI>();
                if (gtTmp != null) gtTmp.text = "GRAPHICS";
            }
            else
            {
                CreateRuntimeText("GraphicsTitle", graphicsPanel.transform, "GRAPHICS", fontAsset, 50f, new Vector2(0f, 248f), new Vector2(500f, 75f), Color.white);
            }

            Transform labelTemplateTr = sRoot.Find("SensitivityLabel") ?? sRoot.Find("SfxLabel");
            qualityLabelText = ClonePauseLabel(labelTemplateTr, graphicsPanel.transform, "QualityLabel", $"QUALITY: {GlobalQualitySettings.GetQualityTierName(GlobalQualitySettings.QualityLevel)}", fontAsset, 28f, new Vector2(0f, 188f), new Vector2(520f, 38f));
            qualitySlider = pauseSliderTemplate != null
                ? ClonePauseSlider(pauseSliderTemplate, graphicsPanel.transform, "QualitySlider", new Vector2(0f, 150f), new Vector2(440f, 34f))
                : CreateRuntimeSlider("QualitySlider", graphicsPanel.transform, new Vector2(0f, 150f), new Vector2(440f, 34f));

            resolutionLabelText = ClonePauseLabel(labelTemplateTr, graphicsPanel.transform, "ResolutionLabel", $"RESOLUTION: {GlobalQualitySettings.GetResolutionScaleLabel(GlobalQualitySettings.ResolutionLevel)}", fontAsset, 28f, new Vector2(0f, 102f), new Vector2(520f, 38f));
            resolutionSlider = pauseSliderTemplate != null
                ? ClonePauseSlider(pauseSliderTemplate, graphicsPanel.transform, "ResolutionSlider", new Vector2(0f, 64f), new Vector2(440f, 34f))
                : CreateRuntimeSlider("ResolutionSlider", graphicsPanel.transform, new Vector2(0f, 64f), new Vector2(440f, 34f));

            drawnShaderToggleButton = pauseBtnTemplate != null
                ? ClonePauseButton(pauseBtnTemplate, graphicsPanel.transform, "DrawnShaderToggleButton", "DIRTY SHADER: ON", new Vector2(0f, -4f), new Vector2(390f, 52f))
                : CreateRuntimeButton("DrawnShaderToggleButton", graphicsPanel.transform, "DIRTY SHADER: ON", fontAsset, new Vector2(0f, -4f), new Vector2(390f, 52f), new Color(0.84f, 0.96f, 0.86f, 1f));
            drawnShaderToggleLabel = drawnShaderToggleButton.GetComponentInChildren<TextMeshProUGUI>(true);

            pixelationToggleButton = pauseBtnTemplate != null
                ? ClonePauseButton(pauseBtnTemplate, graphicsPanel.transform, "PixelationToggleButton", "PIXELATION: OFF", new Vector2(0f, -72f), new Vector2(390f, 52f))
                : CreateRuntimeButton("PixelationToggleButton", graphicsPanel.transform, "PIXELATION: OFF", fontAsset, new Vector2(0f, -72f), new Vector2(390f, 52f), new Color(0.74f, 0.74f, 0.78f, 1f));
            pixelationToggleLabel = pixelationToggleButton.GetComponentInChildren<TextMeshProUGUI>(true);

            backFromGraphicsButton = pauseBtnTemplate != null
                ? ClonePauseButton(pauseBtnTemplate, graphicsPanel.transform, "BackFromGraphicsButton", "BACK", new Vector2(0f, -198f), new Vector2(280f, 62f))
                : CreateRuntimeButton("BackFromGraphicsButton", graphicsPanel.transform, "BACK", fontAsset, new Vector2(0f, -198f), new Vector2(280f, 62f), new Color(0.92f, 0.92f, 0.92f, 1f));
        }
        else
        {
            Image srcBg = settingsPanel.GetComponent<Image>();
            Image existingGfxBg = graphicsPanel.GetComponent<Image>();
            if (existingGfxBg != null && (srcBg == null || !srcBg.enabled))
            {
                existingGfxBg.enabled = false;
            }
            Slider[] gfxSliders = graphicsPanel.GetComponentsInChildren<Slider>(true);
            for (int i = 0; i < gfxSliders.Length; i++)
            {
                if (gfxSliders[i] == null) continue;
                string n = gfxSliders[i].name.ToLowerInvariant();
                if (qualitySlider == null && n.Contains("quality")) qualitySlider = gfxSliders[i];
                else if (resolutionSlider == null && n.Contains("resolution")) resolutionSlider = gfxSliders[i];
            }

            Button[] gfxBtns = graphicsPanel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < gfxBtns.Length; i++)
            {
                if (gfxBtns[i] == null) continue;
                string n = gfxBtns[i].name.ToLowerInvariant();
                if (drawnShaderToggleButton == null && n.Contains("drawn"))
                {
                    drawnShaderToggleButton = gfxBtns[i];
                    drawnShaderToggleLabel = gfxBtns[i].GetComponentInChildren<TextMeshProUGUI>(true);
                }
                else if (pixelationToggleButton == null && n.Contains("pixel"))
                {
                    pixelationToggleButton = gfxBtns[i];
                    pixelationToggleLabel = gfxBtns[i].GetComponentInChildren<TextMeshProUGUI>(true);
                }
                else if (backFromGraphicsButton == null && n.Contains("back"))
                {
                    backFromGraphicsButton = gfxBtns[i];
                }
            }

            TextMeshProUGUI[] gfxTmps = graphicsPanel.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < gfxTmps.Length; i++)
            {
                if (gfxTmps[i] == null) continue;
                if (qualityLabelText == null && gfxTmps[i].name.IndexOf("Quality", StringComparison.OrdinalIgnoreCase) >= 0) qualityLabelText = gfxTmps[i];
                else if (resolutionLabelText == null && gfxTmps[i].name.IndexOf("Resolution", StringComparison.OrdinalIgnoreCase) >= 0) resolutionLabelText = gfxTmps[i];
            }
        }

        if (qualitySlider != null)
        {
            qualitySlider.minValue = GlobalQualitySettings.MinQualityLevel;
            qualitySlider.maxValue = GlobalQualitySettings.MaxQualityLevel;
            qualitySlider.wholeNumbers = true;
        }
        if (resolutionSlider != null)
        {
            resolutionSlider.minValue = GlobalQualitySettings.MinResolutionLevel;
            resolutionSlider.maxValue = GlobalQualitySettings.MaxResolutionLevel;
            resolutionSlider.wholeNumbers = true;
        }

        if (!isPaused && graphicsPanel != null)
        {
            graphicsPanel.SetActive(false);
        }
        UpdateGraphicsControlLabels();
    }

    public void EnsureHudPauseButtonSetup()
    {
        if (hudPauseButton == null)
        {
            hudPauseButton = FindObjectOfType<PauseButtonUI>(true);
        }

        if (hudPauseButton == null)
        {
            Transform pauseImgTransform = FindHudPauseImageTransform();
            if (pauseImgTransform != null)
            {
                hudPauseButton = pauseImgTransform.GetComponent<PauseButtonUI>();
                if (hudPauseButton == null)
                {
                    hudPauseButton = pauseImgTransform.gameObject.AddComponent<PauseButtonUI>();
                }
            }
        }

        if (hudPauseButton != null)
        {
            if (hudPauseButton.controller == null) hudPauseButton.controller = playerController;
            if (hudPauseButton.pauseManager == null) hudPauseButton.pauseManager = this;

            // If the user also added a UnityEngine.UI.Button component to 'pause', wire it too
            Button optionalBtn = hudPauseButton.GetComponent<Button>();
            if (optionalBtn != null)
            {
                optionalBtn.onClick.RemoveListener(PauseGame);
                optionalBtn.onClick.AddListener(PauseGame);
            }
        }
    }

    private Transform FindHudPauseImageTransform()
    {
        // 1. Search under playerController.cropPanel ("croper") first
        if (playerController != null && playerController.cropPanel != null)
        {
            Transform found = FindPauseChildRecursive(playerController.cropPanel);
            if (found != null) return found;
        }

        // 2. Search any RectTransform named "croper" in the scene
        RectTransform[] allRects = FindObjectsOfType<RectTransform>(true);
        for (int i = 0; i < allRects.Length; i++)
        {
            RectTransform rt = allRects[i];
            if (rt == null) continue;
            if (pauseCanvas != null && rt.IsChildOf(pauseCanvas.transform)) continue;

            if (string.Equals(rt.name.Trim(), "croper", StringComparison.OrdinalIgnoreCase))
            {
                Transform found = FindPauseChildRecursive(rt);
                if (found != null) return found;
            }
        }

        // 3. Fallback: any UI Image named "pause" outside PauseCanvas
        for (int i = 0; i < allRects.Length; i++)
        {
            RectTransform rt = allRects[i];
            if (rt == null) continue;
            if (pauseCanvas != null && rt.IsChildOf(pauseCanvas.transform)) continue;
            if (rt.gameObject == gameObject) continue;

            if (string.Equals(rt.name.Trim(), "pause", StringComparison.OrdinalIgnoreCase) && rt.GetComponent<Image>() != null)
            {
                return rt;
            }
        }

        return null;
    }

    private Transform FindPauseChildRecursive(Transform parent)
    {
        if (parent == null) return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == null) continue;
            if (pauseCanvas != null && child.IsChildOf(pauseCanvas.transform)) continue;

            string trimmedName = child.name.Trim();
            if (string.Equals(trimmedName, "pause", StringComparison.OrdinalIgnoreCase)
                || trimmedName.IndexOf("pause", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (child.GetComponent<Image>() != null)
                {
                    return child;
                }
            }

            Transform nested = FindPauseChildRecursive(child);
            if (nested != null) return nested;
        }

        return null;
    }

    private void BindUIEvents()
    {
        if (resumeButton != null)
        {
            resumeButton.onClick.RemoveListener(ResumeGame);
            resumeButton.onClick.AddListener(ResumeGame);
        }
        if (settingsButton != null)
        {
            settingsButton.onClick.RemoveListener(OpenSettings);
            settingsButton.onClick.AddListener(OpenSettings);
        }
        if (graphicsButton != null)
        {
            graphicsButton.onClick.RemoveListener(OpenGraphicsSettings);
            graphicsButton.onClick.AddListener(OpenGraphicsSettings);
        }
        if (endRunButton != null)
        {
            endRunButton.onClick.RemoveListener(EndRun);
            endRunButton.onClick.AddListener(EndRun);
        }
        if (backFromSettingsButton != null)
        {
            backFromSettingsButton.onClick.RemoveListener(CloseSettings);
            backFromSettingsButton.onClick.AddListener(CloseSettings);
        }
        if (backFromGraphicsButton != null)
        {
            backFromGraphicsButton.onClick.RemoveListener(CloseGraphicsSettings);
            backFromGraphicsButton.onClick.AddListener(CloseGraphicsSettings);
        }
        if (drawnShaderToggleButton != null)
        {
            drawnShaderToggleButton.onClick.RemoveListener(OnDrawnShaderToggleClicked);
            drawnShaderToggleButton.onClick.AddListener(OnDrawnShaderToggleClicked);
        }
        if (pixelationToggleButton != null)
        {
            pixelationToggleButton.onClick.RemoveListener(OnPixelationToggleClicked);
            pixelationToggleButton.onClick.AddListener(OnPixelationToggleClicked);
        }
        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.onValueChanged.RemoveListener(OnMusicVolumeChanged);
            musicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
        }
        if (sfxVolumeSlider != null)
        {
            sfxVolumeSlider.onValueChanged.RemoveListener(OnSfxVolumeChanged);
            sfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
        }
        if (sensitivitySlider != null)
        {
            sensitivitySlider.minValue = GlobalAudioSettings.MinMouseSensitivity;
            sensitivitySlider.maxValue = GlobalAudioSettings.MaxMouseSensitivity;
            sensitivitySlider.onValueChanged.RemoveListener(OnSensitivityChanged);
            sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
        }
        if (qualitySlider != null)
        {
            qualitySlider.minValue = GlobalQualitySettings.MinQualityLevel;
            qualitySlider.maxValue = GlobalQualitySettings.MaxQualityLevel;
            qualitySlider.wholeNumbers = true;
            qualitySlider.onValueChanged.RemoveListener(OnQualityChanged);
            qualitySlider.onValueChanged.AddListener(OnQualityChanged);
        }
        if (resolutionSlider != null)
        {
            resolutionSlider.minValue = GlobalQualitySettings.MinResolutionLevel;
            resolutionSlider.maxValue = GlobalQualitySettings.MaxResolutionLevel;
            resolutionSlider.wholeNumbers = true;
            resolutionSlider.onValueChanged.RemoveListener(OnResolutionChanged);
            resolutionSlider.onValueChanged.AddListener(OnResolutionChanged);
        }
    }

    private void EnsureRuntimeFallbackUIIfMissing()
    {
        if (pauseCanvas != null) return;

        Canvas existingChildCanvas = GetComponentInChildren<Canvas>(true);
        if (existingChildCanvas != null)
        {
            pauseCanvas = existingChildCanvas;
            return;
        }

        TMP_FontAsset fontAsset = TMP_Settings.defaultFontAsset;

        GameObject canvasObj = new GameObject("PauseCanvas");
        canvasObj.layer = 5;
        canvasObj.transform.SetParent(transform, false);

        pauseCanvas = canvasObj.AddComponent<Canvas>();
        pauseCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        pauseCanvas.worldCamera = null;
        pauseCanvas.sortingOrder = 32766;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        GameObject blockerObj = new GameObject("PauseBackground_RaycastBlocker", typeof(RectTransform));
        blockerObj.layer = 5;
        blockerObj.transform.SetParent(canvasObj.transform, false);
        RectTransform blockerRT = blockerObj.GetComponent<RectTransform>();
        blockerRT.anchorMin = Vector2.zero;
        blockerRT.anchorMax = Vector2.one;
        blockerRT.offsetMin = Vector2.zero;
        blockerRT.offsetMax = Vector2.zero;
        Image blockerImg = blockerObj.AddComponent<Image>();
        blockerImg.color = new Color(0.02f, 0.02f, 0.03f, 0.78f);
        blockerImg.raycastTarget = true;

        mainButtonsPanel = new GameObject("PauseMainMenuPanel", typeof(RectTransform));
        mainButtonsPanel.layer = 5;
        mainButtonsPanel.transform.SetParent(canvasObj.transform, false);
        RectTransform mainRT = mainButtonsPanel.GetComponent<RectTransform>();
        mainRT.sizeDelta = new Vector2(620f, 540f);
        Image mainBg = mainButtonsPanel.AddComponent<Image>();
        mainBg.color = new Color(0.08f, 0.08f, 0.10f, 0.92f);

        CreateRuntimeText("PausedTitle", mainButtonsPanel.transform, "PAUSED", fontAsset, 54f, new Vector2(0f, 185f), new Vector2(500f, 80f), Color.white);
        resumeButton = CreateRuntimeButton("ResumeButton", mainButtonsPanel.transform, "RESUME", fontAsset, new Vector2(0f, 65f), new Vector2(360f, 68f), new Color(0.92f, 0.92f, 0.92f, 1f));
        settingsButton = CreateRuntimeButton("SettingsButton", mainButtonsPanel.transform, "SETTINGS", fontAsset, new Vector2(0f, -25f), new Vector2(360f, 68f), new Color(0.92f, 0.92f, 0.92f, 1f));
        endRunButton = CreateRuntimeButton("EndRunButton", mainButtonsPanel.transform, "END RUN", fontAsset, new Vector2(0f, -115f), new Vector2(360f, 68f), new Color(0.85f, 0.25f, 0.25f, 1f));

        settingsPanel = new GameObject("SettingsPanel", typeof(RectTransform));
        settingsPanel.layer = 5;
        settingsPanel.transform.SetParent(canvasObj.transform, false);
        RectTransform settingsRT = settingsPanel.GetComponent<RectTransform>();
        settingsRT.sizeDelta = new Vector2(660f, 580f);
        Image settingsBg = settingsPanel.AddComponent<Image>();
        settingsBg.color = new Color(0.08f, 0.08f, 0.10f, 0.92f);

        CreateRuntimeText("SettingsTitle", settingsPanel.transform, "SETTINGS", fontAsset, 50f, new Vector2(0f, 228f), new Vector2(500f, 75f), Color.white);
        CreateRuntimeText("MusicLabel", settingsPanel.transform, "MUSIC", fontAsset, 30f, new Vector2(0f, 172f), new Vector2(460f, 40f), Color.white);
        musicVolumeSlider = CreateRuntimeSlider("MusicVolumeSlider", settingsPanel.transform, new Vector2(0f, 136f), new Vector2(440f, 34f));

        CreateRuntimeText("SfxLabel", settingsPanel.transform, "SFX / OTHER SOUNDS", fontAsset, 30f, new Vector2(0f, 90f), new Vector2(460f, 40f), Color.white);
        sfxVolumeSlider = CreateRuntimeSlider("SfxVolumeSlider", settingsPanel.transform, new Vector2(0f, 54f), new Vector2(440f, 34f));

        CreateRuntimeText("SensitivityLabel", settingsPanel.transform, "MOUSE SENSITIVITY", fontAsset, 30f, new Vector2(0f, 8f), new Vector2(460f, 40f), Color.white);
        sensitivitySlider = CreateRuntimeSlider("SensitivitySlider", settingsPanel.transform, new Vector2(0f, -28f), new Vector2(440f, 34f));
        sensitivitySlider.minValue = GlobalAudioSettings.MinMouseSensitivity;
        sensitivitySlider.maxValue = GlobalAudioSettings.MaxMouseSensitivity;

        graphicsButton = CreateRuntimeButton("GraphicsButton", settingsPanel.transform, "GRAPHICS", fontAsset, new Vector2(0f, -108f), new Vector2(320f, 56f), new Color(0.88f, 0.92f, 0.98f, 1f));
        backFromSettingsButton = CreateRuntimeButton("BackButton", settingsPanel.transform, "BACK", fontAsset, new Vector2(0f, -198f), new Vector2(280f, 62f), new Color(0.92f, 0.92f, 0.92f, 1f));

        graphicsPanel = new GameObject("GraphicsPanel", typeof(RectTransform));
        graphicsPanel.layer = 5;
        graphicsPanel.transform.SetParent(canvasObj.transform, false);
        RectTransform gfxRT = graphicsPanel.GetComponent<RectTransform>();
        gfxRT.sizeDelta = new Vector2(660f, 620f);
        Image gfxBg = graphicsPanel.AddComponent<Image>();
        gfxBg.color = new Color(0.08f, 0.08f, 0.10f, 0.92f);

        CreateRuntimeText("GraphicsTitle", graphicsPanel.transform, "GRAPHICS", fontAsset, 50f, new Vector2(0f, 248f), new Vector2(500f, 75f), Color.white);
        qualityLabelText = CreateRuntimeText("QualityLabel", graphicsPanel.transform, $"QUALITY: {GlobalQualitySettings.GetQualityTierName(GlobalQualitySettings.QualityLevel)}", fontAsset, 28f, new Vector2(0f, 188f), new Vector2(520f, 38f), Color.white);
        qualitySlider = CreateRuntimeSlider("QualitySlider", graphicsPanel.transform, new Vector2(0f, 150f), new Vector2(440f, 34f));
        qualitySlider.minValue = GlobalQualitySettings.MinQualityLevel;
        qualitySlider.maxValue = GlobalQualitySettings.MaxQualityLevel;
        qualitySlider.wholeNumbers = true;

        resolutionLabelText = CreateRuntimeText("ResolutionLabel", graphicsPanel.transform, $"RESOLUTION: {GlobalQualitySettings.GetResolutionScaleLabel(GlobalQualitySettings.ResolutionLevel)}", fontAsset, 28f, new Vector2(0f, 102f), new Vector2(520f, 38f), Color.white);
        resolutionSlider = CreateRuntimeSlider("ResolutionSlider", graphicsPanel.transform, new Vector2(0f, 64f), new Vector2(440f, 34f));
        resolutionSlider.minValue = GlobalQualitySettings.MinResolutionLevel;
        resolutionSlider.maxValue = GlobalQualitySettings.MaxResolutionLevel;
        resolutionSlider.wholeNumbers = true;

        drawnShaderToggleButton = CreateRuntimeButton("DrawnShaderToggleButton", graphicsPanel.transform, "DIRTY SHADER: ON", fontAsset, new Vector2(0f, -4f), new Vector2(390f, 52f), new Color(0.84f, 0.96f, 0.86f, 1f));
        drawnShaderToggleLabel = drawnShaderToggleButton.GetComponentInChildren<TextMeshProUGUI>(true);

        pixelationToggleButton = CreateRuntimeButton("PixelationToggleButton", graphicsPanel.transform, "PIXELATION: OFF", fontAsset, new Vector2(0f, -72f), new Vector2(390f, 52f), new Color(0.74f, 0.74f, 0.78f, 1f));
        pixelationToggleLabel = pixelationToggleButton.GetComponentInChildren<TextMeshProUGUI>(true);

        backFromGraphicsButton = CreateRuntimeButton("BackFromGraphicsButton", graphicsPanel.transform, "BACK", fontAsset, new Vector2(0f, -198f), new Vector2(280f, 62f), new Color(0.92f, 0.92f, 0.92f, 1f));
        graphicsPanel.SetActive(false);
    }

    private static Button ClonePauseButton(Button template, Transform parent, string name, string label, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        GameObject clone = Instantiate(template.gameObject, parent);
        clone.name = name;
        clone.SetActive(true);

        if (clone.transform is RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            rt.localScale = Vector3.one;
        }

        Button btn = clone.GetComponent<Button>();
        if (btn != null)
        {
            btn.onClick = new Button.ButtonClickedEvent();
            btn.interactable = true;
        }

        TextMeshProUGUI tmp = clone.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tmp != null)
        {
            tmp.text = label;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 14f;
            tmp.fontSizeMax = 32f;
        }

        return btn;
    }

    private static TextMeshProUGUI ClonePauseLabel(Transform templateTr, Transform parent, string name, string text, TMP_FontAsset fallbackFont, float fontSize, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        if (templateTr == null)
        {
            return CreateRuntimeText(name, parent, text, fallbackFont, fontSize, anchoredPos, sizeDelta, Color.white);
        }

        GameObject clone = Instantiate(templateTr.gameObject, parent);
        clone.name = name;
        clone.SetActive(true);

        if (clone.transform is RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            rt.localScale = Vector3.one;
        }

        TextMeshProUGUI tmp = clone.GetComponent<TextMeshProUGUI>();
        if (tmp != null)
        {
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
        }

        return tmp;
    }

    private static Slider ClonePauseSlider(Slider template, Transform parent, string name, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        GameObject clone = Instantiate(template.gameObject, parent);
        clone.name = name;
        clone.SetActive(true);

        if (clone.transform is RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            rt.localScale = Vector3.one;
        }

        Slider slider = clone.GetComponent<Slider>();
        if (slider != null)
        {
            slider.onValueChanged = new Slider.SliderEvent();
            slider.interactable = true;
        }

        return slider;
    }

    private static TextMeshProUGUI CreateRuntimeText(string name, Transform parent, string text, TMP_FontAsset font, float size, Vector2 pos, Vector2 sizeDelta, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        if (font != null) tmp.font = font;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateRuntimeButton(string name, Transform parent, string label, TMP_FontAsset font, Vector2 pos, Vector2 sizeDelta, Color bgColor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;

        Image img = go.AddComponent<Image>();
        img.color = bgColor;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        GameObject txtGo = new GameObject("Text (TMP)", typeof(RectTransform));
        txtGo.layer = 5;
        txtGo.transform.SetParent(go.transform, false);
        RectTransform txtRT = txtGo.GetComponent<RectTransform>();
        txtRT.anchorMin = Vector2.zero;
        txtRT.anchorMax = Vector2.one;
        txtRT.offsetMin = Vector2.zero;
        txtRT.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtGo.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        if (font != null) tmp.font = font;
        tmp.fontSize = 32f;
        tmp.color = new Color(0.12f, 0.12f, 0.12f, 1f);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }

    private static Slider CreateRuntimeSlider(string name, Transform parent, Vector2 pos, Vector2 sizeDelta)
    {
        GameObject sliderObj = new GameObject(name, typeof(RectTransform));
        sliderObj.layer = 5;
        sliderObj.transform.SetParent(parent, false);
        RectTransform sliderRT = sliderObj.GetComponent<RectTransform>();
        sliderRT.anchoredPosition = pos;
        sliderRT.sizeDelta = sizeDelta;

        GameObject bgObj = new GameObject("Background", typeof(RectTransform));
        bgObj.layer = 5;
        bgObj.transform.SetParent(sliderObj.transform, false);
        RectTransform bgRT = bgObj.GetComponent<RectTransform>();
        bgRT.anchorMin = new Vector2(0f, 0.25f);
        bgRT.anchorMax = new Vector2(1f, 0.75f);
        bgRT.offsetMin = Vector2.zero;
        bgRT.offsetMax = Vector2.zero;
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.22f, 0.22f, 0.25f, 1f);

        GameObject fillAreaObj = new GameObject("Fill Area", typeof(RectTransform));
        fillAreaObj.layer = 5;
        fillAreaObj.transform.SetParent(sliderObj.transform, false);
        RectTransform fillAreaRT = fillAreaObj.GetComponent<RectTransform>();
        fillAreaRT.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRT.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRT.offsetMin = new Vector2(5f, 0f);
        fillAreaRT.offsetMax = new Vector2(-15f, 0f);

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform));
        fillObj.layer = 5;
        fillObj.transform.SetParent(fillAreaObj.transform, false);
        RectTransform fillRT = fillObj.GetComponent<RectTransform>();
        fillRT.anchorMin = Vector2.zero;
        fillRT.anchorMax = Vector2.one;
        fillRT.sizeDelta = new Vector2(10f, 0f);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.color = new Color(0.85f, 0.85f, 0.85f, 1f);

        GameObject handleAreaObj = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleAreaObj.layer = 5;
        handleAreaObj.transform.SetParent(sliderObj.transform, false);
        RectTransform handleAreaRT = handleAreaObj.GetComponent<RectTransform>();
        handleAreaRT.anchorMin = Vector2.zero;
        handleAreaRT.anchorMax = Vector2.one;
        handleAreaRT.offsetMin = new Vector2(10f, 0f);
        handleAreaRT.offsetMax = new Vector2(-10f, 0f);

        GameObject handleObj = new GameObject("Handle", typeof(RectTransform));
        handleObj.layer = 5;
        handleObj.transform.SetParent(handleAreaObj.transform, false);
        RectTransform handleRT = handleObj.GetComponent<RectTransform>();
        handleRT.anchorMin = new Vector2(0f, 0f);
        handleRT.anchorMax = new Vector2(0f, 1f);
        handleRT.sizeDelta = new Vector2(26f, 0f);
        Image handleImg = handleObj.AddComponent<Image>();
        handleImg.color = Color.white;

        Slider slider = sliderObj.AddComponent<Slider>();
        slider.fillRect = fillRT;
        slider.handleRect = handleRT;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.value = 1f;

        return slider;
    }
}
