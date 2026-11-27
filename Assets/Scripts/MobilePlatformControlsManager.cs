using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
#endif

/// <summary>
/// Gestor centralizado para la detección automática de Android / dispositivos táctiles
/// y controles táctiles adaptados a la estética Noir de Voces Internas.
/// </summary>
public class MobilePlatformControlsManager : MonoBehaviour
{
    private static MobilePlatformControlsManager _instance;
    public static MobilePlatformControlsManager Instance => _instance;

    public static Vector2 VirtualMoveInput { get; private set; }
    public static bool IsSprintActive { get; private set; }

    private static bool s_interactQueued = false;
    private static int s_interactQueuedFrame = -1;

    private static readonly Color PureBlack = new Color(0.02f, 0.02f, 0.025f, 0.90f);
    private static readonly Color MatteBlack = new Color(0.05f, 0.05f, 0.07f, 0.88f);
    private static readonly Color BoneWhite = new Color(0.92f, 0.90f, 0.86f, 1f);
    private static readonly Color MutedGray = new Color(0.65f, 0.66f, 0.70f, 1f);
    private static readonly Color AccentAmberGold = new Color(0.88f, 0.60f, 0.20f, 1f);
    private static readonly Color BrightGold = new Color(1.00f, 0.85f, 0.25f, 1f);
    private static readonly Color AccentIntelectoBlue = new Color(0.20f, 0.56f, 0.88f, 1f);
    private static readonly Color AccentMotricidadYellow = new Color(0.90f, 0.68f, 0.16f, 1f);
    private static readonly Color AccentMundoViolet = new Color(0.58f, 0.26f, 0.78f, 1f);
    private static readonly Color AccentCorporeoRed = new Color(0.72f, 0.18f, 0.18f, 1f);
    private static readonly Color SubtleBorder = new Color(0.32f, 0.34f, 0.40f, 0.95f);

    private Canvas mobileCanvas;
    private GameObject explorationControlsRoot;
    private GameObject quickAccessBarRoot;

    // Joystick UI
    private RectTransform joystickZoneRT;
    private RectTransform joystickBgRT;
    private RectTransform joystickKnobRT;
    private Image joystickRingImg;
    private Image joystickKnobImg;
    private float joystickRadius = 85f;
    private bool isJoystickHeld = false;
    private int joystickPointerId = int.MinValue;

    // Action & Sprint Buttons
    private Button interactButton;
    private Image interactBorderImg;
    private TextMeshProUGUI interactLabelTMP;

    private Button sprintButton;
    private Image sprintBorderImg;
    private Image sprintInnerImg;
    private TextMeshProUGUI sprintLabelTMP;
    private bool sprintToggleState = false;

    // Top-right quick access buttons
    private Button inventoryQuickButton;
    private Image inventoryQuickBorderImg;
    private TextMeshProUGUI inventoryQuickLabelTMP;

    private Button statsQuickButton;
    private Image statsQuickBorderImg;
    private TextMeshProUGUI statsQuickLabelTMP;

    private Button pauseQuickButton;

    private PlayerController2D cachedPlayer;
    private PlayerStats cachedPlayerStats;
    private BattleManager cachedBattleManager;
    private TMP_FontAsset cachedFont;

    private readonly Collider2D[] overlapBuffer = new Collider2D[24];

    /// <summary>
    /// Detecta automáticamente si el juego se ejecuta en Android, móvil o dispositivo táctil.
    /// </summary>
    public static bool IsMobileOrTouchDevice
    {
        get
        {
#if UNITY_ANDROID || UNITY_IOS
            return true;
#else
            if (Application.platform == RuntimePlatform.Android ||
                Application.platform == RuntimePlatform.IPhonePlayer ||
                Application.isMobilePlatform ||
                SystemInfo.deviceType == DeviceType.Handheld)
            {
                return true;
            }
#if ENABLE_INPUT_SYSTEM
            if (Touchscreen.current != null)
            {
                return true;
            }
#endif
            return false;
#endif
        }
    }

    public static bool WasInteractPressedThisFrame => s_interactQueued;

    public static bool ConsumeInteractRequested()
    {
        if (!s_interactQueued)
            return false;

        s_interactQueued = false;
        return true;
    }

    public static void TriggerVirtualInteract()
    {
        s_interactQueued = true;
        s_interactQueuedFrame = Time.frameCount;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInitializeOnSceneLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedRuntime;
        SceneManager.sceneLoaded += OnSceneLoadedRuntime;
        EnsureInScene();
    }

    private static void OnSceneLoadedRuntime(Scene scene, LoadSceneMode mode)
    {
        VirtualMoveInput = Vector2.zero;
        s_interactQueued = false;
        EnsureInScene();
    }

    public static MobilePlatformControlsManager EnsureInScene()
    {
        if (_instance != null)
        {
            _instance.RefreshSceneReferences();
            return _instance;
        }

        MobilePlatformControlsManager existing = FindAnyObjectByType<MobilePlatformControlsManager>(FindObjectsInactive.Include);
        if (existing != null)
        {
            _instance = existing;
            existing.InitializeIfNeeded();
            return existing;
        }

        GameObject go = new GameObject("MobileTouchCanvas");
        MobilePlatformControlsManager mgr = go.AddComponent<MobilePlatformControlsManager>();
        _instance = mgr;
        mgr.InitializeIfNeeded();
        return mgr;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(gameObject);

        ConfigureMobileDisplayAndFramerate();
        InitializeIfNeeded();
    }

    private void OnEnable()
    {
#if ENABLE_INPUT_SYSTEM
        if (IsMobileOrTouchDevice && !EnhancedTouchSupport.enabled)
        {
            EnhancedTouchSupport.Enable();
        }
#endif
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            VirtualMoveInput = Vector2.zero;
            IsSprintActive = false;
            s_interactQueued = false;
            _instance = null;
        }
    }

    private void ConfigureMobileDisplayAndFramerate()
    {
        if (Application.platform == RuntimePlatform.Android || Application.isMobilePlatform)
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
        }
    }

    private void InitializeIfNeeded()
    {
        RefreshSceneReferences();

        if (mobileCanvas == null || explorationControlsRoot == null)
        {
            BuildMobileUI();
        }

        UpdateVisibilityAndContextualState();
    }

    private void RefreshSceneReferences()
    {
        cachedPlayer = FindAnyObjectByType<PlayerController2D>();
        cachedPlayerStats = FindAnyObjectByType<PlayerStats>();
        cachedBattleManager = FindAnyObjectByType<BattleManager>(FindObjectsInactive.Include);
    }

    private void Update()
    {
        if (!IsMobileOrTouchDevice)
        {
            if (mobileCanvas != null && mobileCanvas.enabled)
            {
                mobileCanvas.enabled = false;
            }
            VirtualMoveInput = Vector2.zero;
            IsSprintActive = false;
            return;
        }

        if (mobileCanvas != null && !mobileCanvas.enabled)
        {
            mobileCanvas.enabled = true;
        }

        if (cachedPlayer == null) cachedPlayer = FindAnyObjectByType<PlayerController2D>();
        if (cachedPlayerStats == null) cachedPlayerStats = FindAnyObjectByType<PlayerStats>();
        if (cachedBattleManager == null) cachedBattleManager = FindAnyObjectByType<BattleManager>(FindObjectsInactive.Include);

        UpdateVisibilityAndContextualState();
        UpdateDynamicLabels();
    }

    private void LateUpdate()
    {
        if (s_interactQueued && Time.frameCount > s_interactQueuedFrame)
        {
            s_interactQueued = false;
        }
    }

    private void UpdateVisibilityAndContextualState()
    {
        if (mobileCanvas == null) return;

        bool isTouchActive = IsMobileOrTouchDevice;
        mobileCanvas.enabled = isTouchActive;
        if (!isTouchActive) return;

        Scene activeScene = SceneManager.GetActiveScene();
        bool isMenuOrIntro = !activeScene.IsValid() ||
                             activeScene.name.Contains("00_MenuIntro") ||
                             activeScene.name.Contains("Intro") ||
                             activeScene.name.Contains("Menu");

        if (isMenuOrIntro || cachedPlayer == null)
        {
            SetGroupActive(explorationControlsRoot, false);
            SetGroupActive(quickAccessBarRoot, false);
            ResetJoystick();
            return;
        }

        bool isPaused = PauseMenuManager.Instance != null && PauseMenuManager.Instance.IsPaused;
        bool isDialogue = ExplorationDialogueManager.Instance != null && ExplorationDialogueManager.Instance.IsDialogueActive;
        bool isPuzzle = GuaridaPuzzleMinigameUI.Instance != null && GuaridaPuzzleMinigameUI.Instance.isPuzzleOpen;
        bool isInvOpen = PlayerInventoryAndWeaponsUI.Instance != null && PlayerInventoryAndWeaponsUI.Instance.IsOpen;
        bool isStatsOpen = PlayerLevelUpAndStatsUI.Instance != null && PlayerLevelUpAndStatsUI.Instance.IsOpen;
        bool isTransition = BossVictoryTransitionUI.Instance != null && BossVictoryTransitionUI.Instance.gameObject.activeInHierarchy;

        bool inCombat = cachedBattleManager != null && cachedBattleManager.state != BattleState.INACTIVE;
        bool playerCanExplore = cachedPlayer.canMove && !inCombat && !isPaused && !isDialogue && !isPuzzle && !isInvOpen && !isStatsOpen && !isTransition;

        SetGroupActive(explorationControlsRoot, playerCanExplore);
        if (!playerCanExplore)
        {
            ResetJoystick();
        }

        bool showQuickBar = !isPaused && !isDialogue && !isPuzzle && !isInvOpen && !isStatsOpen && !isTransition;
        SetGroupActive(quickAccessBarRoot, showQuickBar);

        if (showQuickBar)
        {
            bool canOpenInv = !inCombat ||
                              cachedBattleManager.state == BattleState.PLAYERTURN ||
                              cachedBattleManager.state == BattleState.DETECTIVETURN;
            bool canOpenStats = !inCombat || cachedBattleManager.state == BattleState.PLAYERTURN;

            if (inventoryQuickButton != null)
            {
                inventoryQuickButton.gameObject.SetActive(canOpenInv);
            }
            if (statsQuickButton != null)
            {
                statsQuickButton.gameObject.SetActive(!inCombat && canOpenStats);
            }
            if (pauseQuickButton != null)
            {
                pauseQuickButton.gameObject.SetActive(true);
            }
        }
    }

    private void UpdateDynamicLabels()
    {
        if (explorationControlsRoot != null && explorationControlsRoot.activeSelf)
        {
            bool hasInteractable = GetNearestAvailableInteractionPrompt(out string actionLabel);

            if (interactBorderImg != null)
            {
                interactBorderImg.color = hasInteractable ? BrightGold : new Color(0.45f, 0.38f, 0.22f, 0.85f);
            }
            if (interactLabelTMP != null)
            {
                interactLabelTMP.text = hasInteractable ? $"{actionLabel}\n[ E ]" : "ACCIÓN\n[ E ]";
                interactLabelTMP.color = hasInteractable ? BrightGold : BoneWhite;
            }
        }

        if (statsQuickButton != null && statsQuickButton.gameObject.activeSelf && cachedPlayerStats != null)
        {
            int pts = cachedPlayerStats.availableSkillPoints;
            if (statsQuickLabelTMP != null)
            {
                statsQuickLabelTMP.text = pts > 0 ? $"VOCES (+{pts})" : "VOCES";
                statsQuickLabelTMP.color = pts > 0 ? BrightGold : BoneWhite;
            }
            if (statsQuickBorderImg != null)
            {
                statsQuickBorderImg.color = pts > 0 ? BrightGold : AccentMundoViolet;
            }
        }

        // En joystick analógico, correr si el toggle está activo O si se empuja el joystick al borde (> 88%)
        IsSprintActive = sprintToggleState || (isJoystickHeld && VirtualMoveInput.magnitude >= 0.88f);
    }

    /// <summary>
    /// Detecta el objeto interactuable disponible más cercano al jugador para resaltar el botón de Acción.
    /// </summary>
    public bool GetNearestAvailableInteractionPrompt(out string actionLabel)
    {
        actionLabel = "INTERACTUAR";
        if (cachedPlayer == null) return false;

        Vector2 pos = cachedPlayer.transform.position;
        ContactFilter2D filter = new ContactFilter2D().NoFilter();
        int hits = Physics2D.OverlapCircle(pos, 0.85f, filter, overlapBuffer);

        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hits; i++)
        {
            Collider2D col = overlapBuffer[i];
            if (col == null) continue;

            float d = Vector2.Distance(pos, col.transform.position);
            if (d >= bestDist) continue;

            InteractableLoot loot = col.GetComponent<InteractableLoot>() ?? col.GetComponentInParent<InteractableLoot>();
            if (loot != null && !loot.isLooted)
            {
                bestDist = d;
                actionLabel = "REGISTRAR";
                found = true;
                continue;
            }

            MapInteractable mapInt = col.GetComponent<MapInteractable>() ?? col.GetComponentInParent<MapInteractable>();
            if (mapInt != null && mapInt.IsInteractableReady)
            {
                bestDist = d;
                actionLabel = mapInt.type == InteractableType.PickupItem ? "RECOGER" : "EXAMINAR";
                found = true;
                continue;
            }

            GuaridaSecurityGateInteractable gate = col.GetComponent<GuaridaSecurityGateInteractable>() ?? col.GetComponentInParent<GuaridaSecurityGateInteractable>();
            if (gate != null && !gate.isGateUnlocked)
            {
                bestDist = d;
                actionLabel = "TERMINAL";
                found = true;
                continue;
            }

            GuaridaClueTerminalInteractable clue = col.GetComponent<GuaridaClueTerminalInteractable>() ?? col.GetComponentInParent<GuaridaClueTerminalInteractable>();
            if (clue != null)
            {
                bestDist = d;
                actionLabel = "PISTA";
                found = true;
                continue;
            }

            SecretRoomZone secret = col.GetComponent<SecretRoomZone>() ?? col.GetComponentInParent<SecretRoomZone>();
            if (secret != null && !secret.IsOpened)
            {
                bestDist = d;
                actionLabel = "PUERTA";
                found = true;
                continue;
            }

            SceneTransitionTrigger transition = col.GetComponent<SceneTransitionTrigger>() ?? col.GetComponentInParent<SceneTransitionTrigger>();
            if (transition != null && !transition.triggerOnEnter && !transition.HasTriggered)
            {
                bestDist = d;
                actionLabel = "AVANZAR";
                found = true;
            }
        }

        if (!found)
        {
            CompanionFollowAI companion = FindAnyObjectByType<CompanionFollowAI>();
            if (companion != null && Vector2.Distance(pos, companion.transform.position) <= 2.3f)
            {
                actionLabel = "HABLAR";
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    /// Permite tocar directamente un objeto del mundo (fuera de UI) cuando el jugador está en rango.
    /// </summary>
    public static bool WasObjectTappedThisFrame(GameObject target)
    {
        if (target == null || !IsMobileOrTouchDevice) return false;

        Camera cam = Camera.main;
        if (cam == null) return false;

#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current != null)
        {
            foreach (var touch in Touchscreen.current.touches)
            {
                if (!touch.press.wasPressedThisFrame) continue;

                int touchId = touch.touchId.ReadValue();
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touchId))
                    continue;

                Vector2 screenPos = touch.position.ReadValue();
                if (IsWorldPointHittingTarget(cam, screenPos, target))
                    return true;
            }
        }
#endif
        return false;
    }

    private static bool IsWorldPointHittingTarget(Camera cam, Vector2 screenPos, GameObject target)
    {
        Vector3 worldPoint3 = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(cam.transform.position.z)));
        Vector2 worldPoint = new Vector2(worldPoint3.x, worldPoint3.y);

        Collider2D[] hits = Physics2D.OverlapPointAll(worldPoint);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null) continue;
            Transform t = hits[i].transform;
            if (t == target.transform || t.IsChildOf(target.transform) || target.transform.IsChildOf(t))
            {
                return true;
            }
        }

        // Margen táctil generoso de 0.75 unidades alrededor del centro del objeto
        return Vector2.Distance(worldPoint, target.transform.position) <= 0.75f;
    }

    /// <summary>
    /// Comprueba si hubo un toque en pantalla (respetando botones UI) para avanzar diálogos o diapositivas.
    /// </summary>
    public static bool WasScreenTouchPressedIgnoringButtons()
    {
#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current == null) return false;

        foreach (var touch in Touchscreen.current.touches)
        {
            if (!touch.press.wasPressedThisFrame) continue;

            int touchId = touch.touchId.ReadValue();
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touchId))
            {
                GameObject selected = EventSystem.current.currentSelectedGameObject;
                if (selected != null && selected.GetComponent<Button>() != null)
                {
                    continue;
                }
            }
            return true;
        }
#endif
        return false;
    }

    // =========================================================================
    // MANEJADORES DEL JOYSTICK VIRTUAL Y BOTONES
    // =========================================================================

    private void OnJoystickPointerDown(PointerEventData eventData)
    {
        if (isJoystickHeld && eventData.pointerId != joystickPointerId)
            return;

        isJoystickHeld = true;
        joystickPointerId = eventData.pointerId;
        UpdateJoystickPosition(eventData);
    }

    private void OnJoystickDrag(PointerEventData eventData)
    {
        if (!isJoystickHeld || eventData.pointerId != joystickPointerId)
            return;

        UpdateJoystickPosition(eventData);
    }

    private void OnJoystickPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != joystickPointerId)
            return;

        ResetJoystick();
    }

    private void UpdateJoystickPosition(PointerEventData eventData)
    {
        if (joystickBgRT == null || joystickKnobRT == null) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            joystickBgRT,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 localPoint))
        {
            Vector2 clamped = Vector2.ClampMagnitude(localPoint, joystickRadius);
            joystickKnobRT.anchoredPosition = clamped;

            Vector2 normalized = clamped / Mathf.Max(1f, joystickRadius);
            if (normalized.magnitude < 0.14f)
            {
                VirtualMoveInput = Vector2.zero;
            }
            else
            {
                VirtualMoveInput = normalized;
            }

            if (joystickRingImg != null)
            {
                joystickRingImg.color = VirtualMoveInput.sqrMagnitude > 0.02f ? AccentAmberGold : SubtleBorder;
            }
            if (joystickKnobImg != null)
            {
                joystickKnobImg.color = (VirtualMoveInput.magnitude >= 0.88f || sprintToggleState) ? BrightGold : BoneWhite;
            }
        }
    }

    private void ResetJoystick()
    {
        isJoystickHeld = false;
        joystickPointerId = int.MinValue;
        VirtualMoveInput = Vector2.zero;
        if (joystickKnobRT != null)
        {
            joystickKnobRT.anchoredPosition = Vector2.zero;
        }
        if (joystickRingImg != null)
        {
            joystickRingImg.color = SubtleBorder;
        }
        if (joystickKnobImg != null)
        {
            joystickKnobImg.color = BoneWhite;
        }
    }

    private void OnInteractButtonClicked()
    {
        TriggerVirtualInteract();
    }

    private void OnSprintButtonClicked()
    {
        sprintToggleState = !sprintToggleState;
        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayEsquiveSfx();
        }
        RefreshSprintButtonVisuals();
    }

    private void RefreshSprintButtonVisuals()
    {
        if (sprintBorderImg != null)
        {
            sprintBorderImg.color = sprintToggleState ? BrightGold : AccentMotricidadYellow;
        }
        if (sprintInnerImg != null)
        {
            sprintInnerImg.color = sprintToggleState ? new Color(0.22f, 0.17f, 0.06f, 0.94f) : MatteBlack;
        }
        if (sprintLabelTMP != null)
        {
            sprintLabelTMP.text = sprintToggleState ? "CORRER\n[ ON ]" : "CORRER\n[ OFF ]";
            sprintLabelTMP.color = sprintToggleState ? BrightGold : BoneWhite;
        }
    }

    private void OnInventoryQuickClicked()
    {
        PlayerInventoryAndWeaponsUI invUI = PlayerInventoryAndWeaponsUI.EnsureInScene();
        if (invUI != null)
        {
            invUI.ToggleInventoryMenu();
        }
    }

    private void OnStatsQuickClicked()
    {
        PlayerLevelUpAndStatsUI statsUI = PlayerLevelUpAndStatsUI.EnsureInScene();
        if (statsUI != null)
        {
            statsUI.ToggleStatsMenu();
        }
    }

    private void OnPauseQuickClicked()
    {
        PauseMenuManager pauseMgr = PauseMenuManager.EnsureInScene();
        if (pauseMgr != null)
        {
            if (pauseMgr.IsPaused)
                pauseMgr.ResumeGame();
            else
                pauseMgr.PauseGame();
        }
    }

    // =========================================================================
    // CONSTRUCCIÓN DE LA INTERFAZ TÁCTIL NOIR (1920x1080)
    // =========================================================================

    private void BuildMobileUI()
    {
        cachedFont = PlayerHealthBarUI.GetCleanPixelFont();

        mobileCanvas = GetComponent<Canvas>();
        if (mobileCanvas == null) mobileCanvas = gameObject.AddComponent<Canvas>();
        mobileCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mobileCanvas.sortingOrder = 120;

        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (GetComponent<GraphicRaycaster>() == null)
        {
            gameObject.AddComponent<GraphicRaycaster>();
        }

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(transform.GetChild(i).gameObject);
        }

        // 1. Controles de Exploración (Joystick + Sprint + Acción)
        explorationControlsRoot = new GameObject("ExplorationTouchControls", typeof(RectTransform));
        explorationControlsRoot.transform.SetParent(transform, false);
        SetAnchors(explorationControlsRoot.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

        BuildVirtualJoystick(explorationControlsRoot.transform);
        BuildActionAndSprintButtons(explorationControlsRoot.transform);

        // 2. Barra Superior Derecha de Accesos Rápidos
        quickAccessBarRoot = new GameObject("QuickAccessTouchBar", typeof(RectTransform));
        quickAccessBarRoot.transform.SetParent(transform, false);
        SetAnchors(quickAccessBarRoot.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

        BuildQuickAccessBar(quickAccessBarRoot.transform);
    }

    private void BuildVirtualJoystick(Transform parent)
    {
        GameObject zoneGO = new GameObject("VirtualJoystickZone", typeof(RectTransform), typeof(Image));
        zoneGO.transform.SetParent(parent, false);
        joystickZoneRT = zoneGO.GetComponent<RectTransform>();
        SetAnchors(joystickZoneRT, new Vector2(0.02f, 0.04f), new Vector2(0.24f, 0.42f));

        Image zoneImg = zoneGO.GetComponent<Image>();
        zoneImg.color = new Color(0f, 0f, 0f, 0.01f); // Transparente pero capta toques en toda la esquina
        zoneImg.raycastTarget = true;

        VirtualJoystickHandler handler = zoneGO.AddComponent<VirtualJoystickHandler>();
        handler.owner = this;

        // Anillo exterior Noir (220x220)
        GameObject ringGO = new GameObject("JoystickOuterRing", typeof(RectTransform), typeof(Image));
        ringGO.transform.SetParent(zoneGO.transform, false);
        joystickBgRT = ringGO.GetComponent<RectTransform>();
        joystickBgRT.anchorMin = new Vector2(0.5f, 0.5f);
        joystickBgRT.anchorMax = new Vector2(0.5f, 0.5f);
        joystickBgRT.pivot = new Vector2(0.5f, 0.5f);
        joystickBgRT.anchoredPosition = Vector2.zero;
        joystickBgRT.sizeDelta = new Vector2(220f, 220f);
        joystickRingImg = ringGO.GetComponent<Image>();
        joystickRingImg.sprite = GetCircleSprite(128, filled: false, borderThickness: 7);
        joystickRingImg.color = SubtleBorder;
        joystickRingImg.raycastTarget = false;

        // Fondo oscuro semitransparente interior
        GameObject bgFillGO = new GameObject("JoystickInnerBg", typeof(RectTransform), typeof(Image));
        bgFillGO.transform.SetParent(ringGO.transform, false);
        RectTransform bgFillRT = bgFillGO.GetComponent<RectTransform>();
        SetAnchors(bgFillRT, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
        Image bgFillImg = bgFillGO.GetComponent<Image>();
        bgFillImg.sprite = GetCircleSprite(128, filled: true, borderThickness: 0);
        bgFillImg.color = new Color(0.04f, 0.04f, 0.06f, 0.62f);
        bgFillImg.raycastTarget = false;

        // Pomo / Knob interior (92x92)
        GameObject knobGO = new GameObject("JoystickKnob", typeof(RectTransform), typeof(Image));
        knobGO.transform.SetParent(ringGO.transform, false);
        joystickKnobRT = knobGO.GetComponent<RectTransform>();
        joystickKnobRT.anchorMin = new Vector2(0.5f, 0.5f);
        joystickKnobRT.anchorMax = new Vector2(0.5f, 0.5f);
        joystickKnobRT.pivot = new Vector2(0.5f, 0.5f);
        joystickKnobRT.anchoredPosition = Vector2.zero;
        joystickKnobRT.sizeDelta = new Vector2(92f, 92f);
        joystickKnobImg = knobGO.GetComponent<Image>();
        joystickKnobImg.sprite = GetCircleSprite(64, filled: true, borderThickness: 0);
        joystickKnobImg.color = BoneWhite;
        joystickKnobImg.raycastTarget = false;

        joystickRadius = 85f;
    }

    private void BuildActionAndSprintButtons(Transform parent)
    {
        // Botón Acción / Interactuar (Esquina Inferior Derecha)
        interactButton = CreateNoirTouchButton(
            "TouchInteractButton",
            parent,
            new Vector2(0.83f, 0.06f),
            new Vector2(0.97f, 0.25f),
            AccentAmberGold,
            MatteBlack,
            "ACCIÓN\n[ E ]",
            28f,
            out interactBorderImg,
            out _,
            out interactLabelTMP
        );
        interactButton.onClick.AddListener(OnInteractButtonClicked);

        // Botón Correr / Sprint (Junto al botón de Acción)
        sprintButton = CreateNoirTouchButton(
            "TouchSprintButton",
            parent,
            new Vector2(0.71f, 0.06f),
            new Vector2(0.815f, 0.20f),
            AccentMotricidadYellow,
            MatteBlack,
            "CORRER\n[ OFF ]",
            21f,
            out sprintBorderImg,
            out sprintInnerImg,
            out sprintLabelTMP
        );
        sprintButton.onClick.AddListener(OnSprintButtonClicked);
        RefreshSprintButtonVisuals();
    }

    private void BuildQuickAccessBar(Transform parent)
    {
        inventoryQuickButton = CreateNoirTouchButton(
            "QuickInventoryButton",
            parent,
            new Vector2(0.58f, 0.89f),
            new Vector2(0.71f, 0.975f),
            AccentIntelectoBlue,
            PureBlack,
            "MOCHILA",
            22f,
            out inventoryQuickBorderImg,
            out _,
            out inventoryQuickLabelTMP
        );
        inventoryQuickButton.onClick.AddListener(OnInventoryQuickClicked);

        statsQuickButton = CreateNoirTouchButton(
            "QuickStatsButton",
            parent,
            new Vector2(0.72f, 0.89f),
            new Vector2(0.85f, 0.975f),
            AccentMundoViolet,
            PureBlack,
            "VOCES",
            22f,
            out statsQuickBorderImg,
            out _,
            out statsQuickLabelTMP
        );
        statsQuickButton.onClick.AddListener(OnStatsQuickClicked);

        pauseQuickButton = CreateNoirTouchButton(
            "QuickPauseButton",
            parent,
            new Vector2(0.86f, 0.89f),
            new Vector2(0.975f, 0.975f),
            AccentCorporeoRed,
            PureBlack,
            "PAUSA",
            22f,
            out _,
            out _,
            out _
        );
        pauseQuickButton.onClick.AddListener(OnPauseQuickClicked);
    }

    private Button CreateNoirTouchButton(
        string name,
        Transform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Color borderColor,
        Color innerColor,
        string label,
        float fontSize,
        out Image borderImgOut,
        out Image innerImgOut,
        out TextMeshProUGUI labelOut)
    {
        GameObject btnGO = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        btnGO.transform.SetParent(parent, false);
        SetAnchors(btnGO.GetComponent<RectTransform>(), anchorMin, anchorMax);

        borderImgOut = btnGO.GetComponent<Image>();
        borderImgOut.color = borderColor;

        GameObject innerGO = new GameObject("Inner", typeof(RectTransform), typeof(Image));
        innerGO.transform.SetParent(btnGO.transform, false);
        SetAnchors(innerGO.GetComponent<RectTransform>(), new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
        innerImgOut = innerGO.GetComponent<Image>();
        innerImgOut.color = innerColor;

        Button btn = btnGO.GetComponent<Button>();
        btn.targetGraphic = innerImgOut;

        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        cb.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
        btn.colors = cb;

        GameObject lblGO = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblGO.transform.SetParent(innerGO.transform, false);
        SetAnchors(lblGO.GetComponent<RectTransform>(), new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));

        labelOut = lblGO.GetComponent<TextMeshProUGUI>();
        if (cachedFont != null) labelOut.font = cachedFont;
        labelOut.text = label;
        labelOut.fontSize = fontSize;
        labelOut.alignment = TextAlignmentOptions.Center;
        labelOut.color = BoneWhite;
        labelOut.textWrappingMode = TextWrappingModes.Normal;
        labelOut.raycastTarget = false;
        PlayerHealthBarUI.EnsureCleanPixelFont(labelOut);

        return btn;
    }

    private static void SetGroupActive(GameObject go, bool active)
    {
        if (go != null && go.activeSelf != active)
        {
            go.SetActive(active);
        }
    }

    private static void SetAnchors(RectTransform rt, Vector2 min, Vector2 max)
    {
        if (rt == null) return;
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Sprite s_cachedFilledCircle;
    private static Sprite s_cachedRingCircle;

    private static Sprite GetCircleSprite(int size, bool filled, int borderThickness)
    {
        if (filled && s_cachedFilledCircle != null) return s_cachedFilledCircle;
        if (!filled && s_cachedRingCircle != null) return s_cachedRingCircle;

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        float center = (size - 1) * 0.5f;
        float outerR = size * 0.5f - 1f;
        float innerR = filled ? 0f : Mathf.Max(0f, outerR - borderThickness);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                float alpha = 0f;
                if (filled)
                {
                    alpha = Mathf.Clamp01(outerR - dist + 0.5f);
                }
                else
                {
                    float outerAlpha = Mathf.Clamp01(outerR - dist + 0.5f);
                    float innerAlpha = Mathf.Clamp01(dist - innerR + 0.5f);
                    alpha = Mathf.Min(outerAlpha, innerAlpha);
                }
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);

        if (filled) s_cachedFilledCircle = sp;
        else s_cachedRingCircle = sp;

        return sp;
    }

    private sealed class VirtualJoystickHandler : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public MobilePlatformControlsManager owner;

        public void OnPointerDown(PointerEventData eventData)
        {
            owner?.OnJoystickPointerDown(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            owner?.OnJoystickDrag(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            owner?.OnJoystickPointerUp(eventData);
        }
    }
}
