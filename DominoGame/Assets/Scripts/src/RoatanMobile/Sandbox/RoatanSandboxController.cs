using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Self-contained Domino Sandbox Studio controller (Phases 1–3).
/// Completely isolated from RoatanMatchEngine, offline save slots, and RoatanOnlineController.
/// Features:
/// - Icon-first dark-navy (#0D2238) / gold (#E8B931) HUD with PlayerPrefs-persisted Aa label toggle
/// - Dynamic & Static portrait table modes, felt alignment grid, pan/pinch/scroll camera & recenter
/// - Collapsible 28-tile tray (Unique Deck / Infinite Spawner) with tap & drag-onto-felt spawning
/// - Contextual Tile Inspector with interactive Radial Rotation Wheel, per-tile scale, flip, duplicate, lock & Z-order
/// - Multi-Select (tap + marquee box) & Group Transform (move, rotate around centroid, scale, delete)
/// - Smart Domino Magnet Snapping with live gold ghost preview & haptic/tick lock feedback
/// - Pixel-accurate non-raycast Match HUD Ghost Overlay, Live Metrics Readout Chip & Quick-Fill Presets (28-Grid & S-Curve)
/// - JSON Layout Save / Load / Delete / Copy-to-Clipboard Modal & 64-step reversible command stack
/// </summary>
public class RoatanSandboxController : MonoBehaviour, ISandboxStateTarget
{
    private const float BaseTileW = 62f;
    private const float BaseTileH = 124f;
    private const float TileUnitSize = 124f; // 1 tile unit = 1 domino length (6x10 -> 744x1240 portrait)
    private const float MinZoom = 0.25f;
    private const float MaxZoom = 2.50f;
    private const float DoubleTapMaxInterval = 0.34f;
    private const float DoubleTapMaxDistancePx = 80f;
    private const float TapCancelDragDistancePx = 22f;
    private const float TrayHeaderHeight = 68f;
    private const float TrayBodyExpandedHeight = 304f;
    private const float InspectorWidth = 776f;
    private const float WheelDialDiameter = 204f;
    private const float WheelKnobOrbitRadius = 81f;

    private static readonly float[] SnapIncrementPresets = { 1f, 5f, 15f, 45f, 90f, 180f };

    private static readonly Color NavyBg = RoatanVisualAssets.OrientationCardNavy; // #0D2238
    private static readonly Color GoldAccent = RoatanVisualAssets.OrientationGold; // #E8B931
    private static readonly Color NavyPanelDark = new Color(9f / 255f, 24f / 255f, 42f / 255f, 0.96f);
    private static readonly Color NavyButtonFill = new Color(18f / 255f, 44f / 255f, 72f / 255f, 0.98f);
    private static readonly Color ActiveGoldFill = new Color(232f / 255f, 185f / 255f, 49f / 255f, 0.24f);
    private static readonly Color SubtleGoldBorder = new Color(232f / 255f, 185f / 255f, 49f / 255f, 0.55f);
    private static readonly Color MutedTextCol = new Color(0.76f, 0.85f, 0.92f, 1f);
    private static readonly Color GhostCyan = new Color(0.24f, 0.88f, 0.96f, 1f);

    private enum InspectorSubPanel
    {
        None = 0,
        Rotate = 1,
        Scale = 2
    }

    private enum GroupSubPanel
    {
        None = 0,
        Rotate = 1,
        Scale = 2
    }

    public bool IsOpen => sandboxRoot != null && sandboxRoot.activeSelf;
    public SandboxTableConfig CurrentConfig => config;
    public SandboxCommandStack CommandStack => commandStack;
    public int PlacedTileCount => tilesById.Count;

    private RectTransform safeAreaRoot;
    private TMP_FontAsset uiFont;
    private Action onExitRequested;

    private SandboxTableConfig config;
    private SandboxCommandStack commandStack;

    // Sandbox tile model & view maps (isolated)
    private readonly Dictionary<string, SandboxTileData> tilesById = new Dictionary<string, SandboxTileData>();
    private readonly Dictionary<string, TileVisualRef> tileViewsById = new Dictionary<string, TileVisualRef>();
    private readonly List<TraySlotRef> traySlots = new List<TraySlotRef>();
    private int nextZOrder = 1;
    private string selectedTileId;
    private int spawnCascadeIndex;

    // Multi-Select & Group Transform state
    private bool multiSelectMode;
    private readonly HashSet<string> multiSelectedIds = new HashSet<string>();
    private bool isGroupDragging;
    private readonly List<SandboxTileTransformState> groupDragStartStates = new List<SandboxTileTransformState>();
    private Vector2 groupPivotCentroid;
    private bool isDraggingGroupWheel;
    private float groupWheelStartDelta;
    private float groupWheelLastSnappedDelta;
    private float groupScaleMultiplier = 1f;
    private readonly List<SandboxTileTransformState> groupScaleStartStates = new List<SandboxTileTransformState>();
    private bool isDrawingMarquee;
    private Vector2 marqueeStartVp;
    private GameObject marqueeBoxObj;
    private RectTransform marqueeBoxRect;

    // Smart Magnet Snapping state
    private GameObject snapPreviewObj;
    private RectTransform snapPreviewRect;
    private bool hasActiveSnapCandidate;
    private Vector2 activeSnapPos;
    private float activeSnapAngle;
    private string activeSnapKey;

    // Root & Viewport UI
    private GameObject sandboxRoot;
    private RectTransform tableViewport;
    private RectTransform boardContent;
    private RectTransform staticTableFrameRect;
    private GameObject staticTableFrameObj;
    private TMP_Text staticTableBadgeLabel;
    private RectTransform gridOverlayRect;
    private Image gridOverlayImage;
    private GameObject gridOverlayObj;
    private RectTransform tilesLayer;
    private RectTransform dragGhostLayer;
    private GameObject dragGhostObj;
    private RectTransform dragGhostRect;
    private Image dragGhostFaceImg;
    private Image dragGhostShadowImg;

    // Match HUD Ghost Overlay & Live Metrics Chip
    private GameObject matchHudGhostObj;
    private GameObject metricsChipObj;
    private RectTransform metricsChipRect;
    private TMP_Text metricsChipLabel;
    private string lastMetricsString;

    // Top Icon-First Toolbar UI (12 buttons)
    private RectTransform topToolbarRect;
    private readonly List<ToolbarButtonRef> toolbarButtons = new List<ToolbarButtonRef>();
    private ToolbarButtonRef undoBtnRef;
    private ToolbarButtonRef redoBtnRef;
    private ToolbarButtonRef multiSelectBtnRef;
    private ToolbarButtonRef magnetSnapBtnRef;
    private ToolbarButtonRef ghostHudBtnRef;
    private ToolbarButtonRef settingsBtnRef;
    private ToolbarButtonRef gridBtnRef;
    private ToolbarButtonRef layoutsBtnRef;
    private ToolbarButtonRef clearBtnRef;
    private ToolbarButtonRef labelToggleBtnRef;

    // Compact Table Settings Popover UI (with Metrics toggle & Quick-Fill Presets)
    private GameObject settingsPopoverObj;
    private RectTransform settingsPopoverRect;
    private Image dynamicModeBtnBg;
    private Image dynamicModeBtnOutline;
    private TMP_Text dynamicModeBtnText;
    private Image staticModeBtnBg;
    private Image staticModeBtnOutline;
    private TMP_Text staticModeBtnText;
    private readonly List<StaticPresetButtonRef> presetButtons = new List<StaticPresetButtonRef>();
    private Slider globalScaleSlider;
    private TMP_Text globalScaleValueLabel;
    private Image metricsToggleBtnBg;
    private Image metricsToggleBtnOutline;
    private TMP_Text metricsToggleBtnLabel;
    private TMP_Text settingsModeSummaryLabel;
    private bool suppressSliderCallback;
    private SandboxTableConfig sliderDragStartConfig;

    // Contextual Single-Tile Inspector Popover & Sub-Panels
    private GameObject tileInspectorObj;
    private RectTransform tileInspectorRect;
    private TMP_Text inspectorHeaderLabel;
    private RectTransform inspectorActionRowRect;
    private readonly List<ToolbarButtonRef> inspectorButtons = new List<ToolbarButtonRef>();
    private ToolbarButtonRef inspRotateBtnRef;
    private ToolbarButtonRef inspScaleBtnRef;
    private ToolbarButtonRef inspFlipBtnRef;
    private ToolbarButtonRef inspDuplicateBtnRef;
    private ToolbarButtonRef inspLockBtnRef;
    private ToolbarButtonRef inspFrontBtnRef;
    private ToolbarButtonRef inspBackBtnRef;
    private ToolbarButtonRef inspDeleteBtnRef;
    private InspectorSubPanel activeInspectorSubPanel = InspectorSubPanel.None;

    // Per-Tile Scale Sub-Panel UI
    private GameObject tileScaleSubPanelObj;
    private Slider tileScaleSlider;
    private TMP_Text tileScaleValueLabel;
    private Button tileScaleResetBtn;
    private bool suppressTileScaleSliderCallback;
    private float tileScaleDragStartValue = 1f;
    private string tileScaleDragTileId;

    // Interactive Single-Tile Radial Rotation Wheel Sub-Panel UI
    private GameObject rotationWheelSubPanelObj;
    private RectTransform rotationDialRect;
    private RectTransform rotationKnobRect;
    private TMP_Text rotationAngleReadoutLabel;
    private TMP_Text rotationStepMinusLabel;
    private TMP_Text rotationStepPlusLabel;
    private readonly List<SnapPresetButtonRef> snapPresetButtons = new List<SnapPresetButtonRef>();
    private TMP_Text customSnapValueLabel;
    private bool isDraggingRotationWheel;
    private float wheelDragStartAngle;
    private float lastSnappedWheelAngle;

    // Multi-Select Group Action Bar & Group Sub-Panels
    private GameObject groupActionBarObj;
    private RectTransform groupActionBarRect;
    private TMP_Text groupHeaderLabel;
    private RectTransform groupActionRowRect;
    private readonly List<ToolbarButtonRef> groupButtons = new List<ToolbarButtonRef>();
    private ToolbarButtonRef grpRotateBtnRef;
    private ToolbarButtonRef grpScaleBtnRef;
    private ToolbarButtonRef grpDeleteBtnRef;
    private ToolbarButtonRef grpDeselectBtnRef;
    private GroupSubPanel activeGroupSubPanel = GroupSubPanel.None;

    private GameObject groupRotateSubPanelObj;
    private RectTransform groupDialRect;
    private RectTransform groupKnobRect;
    private TMP_Text groupAngleReadoutLabel;
    private TMP_Text groupStepMinusLabel;
    private TMP_Text groupStepPlusLabel;
    private readonly List<SnapPresetButtonRef> groupSnapPresetButtons = new List<SnapPresetButtonRef>();

    private GameObject groupScaleSubPanelObj;
    private Slider groupScaleSlider;
    private TMP_Text groupScaleValueLabel;
    private bool suppressGroupScaleSliderCallback;

    // JSON Save / Load / Export Modal UI
    private GameObject layoutsModalObj;
    private RectTransform layoutsCardRect;
    private TMP_InputField layoutNameInput;
    private RectTransform layoutsListContent;
    private GameObject layoutsEmptyStateObj;
    private readonly List<GameObject> spawnedLayoutRows = new List<GameObject>();

    // Subtle non-blocking Toast Banner
    private GameObject toastObj;
    private CanvasGroup toastCanvasGroup;
    private TMP_Text toastLabel;
    private float toastTimer;

    // Collapsible 28-Tile Bottom Tray UI
    private RectTransform trayPanelRect;
    private GameObject trayBodyObj;
    private ScrollRect trayScrollRect;
    private TMP_Text trayCollapseChevronLabel;
    private TMP_Text trayCountBadgeLabel;
    private Image spawnerModePillBg;
    private Image spawnerModePillOutline;
    private TMP_Text spawnerModePillLabel;
    private bool trayExpanded = true;

    // Camera / Pan / Zoom state
    private float currentZoom = 1f;
    private float targetZoom = 1f;
    private Vector2 currentPan = Vector2.zero;
    private Vector2 targetPan = Vector2.zero;
    private Vector2 lastViewportSize = Vector2.zero;
    private bool isPinching;
    private float lastPinchDistance;
    private Vector2 lastPinchCenterVp;
    private bool isDraggingTile;
    private bool isDraggingFromTray;

    private class TileVisualRef
    {
        public string Id;
        public GameObject Root;
        public RectTransform Rect;
        public Image ShadowImg;
        public Image FaceImg;
        public Image SelectionOutlineImg;
        public GameObject LockBadgeObj;
        public SandboxTileInputHandler InputHandler;
    }

    private class ToolbarButtonRef
    {
        public Button Button;
        public CanvasGroup CanvasGroup;
        public Image Background;
        public Image Outline;
        public RectTransform ButtonRect;
        public RectTransform IconRect;
        public Image IconImage;
        public TMP_Text LabelText;
        public GameObject LabelObj;
    }

    private class StaticPresetButtonRef
    {
        public Vector2 SizeUnits;
        public Image Background;
        public Image Outline;
        public TMP_Text Label;
    }

    private class SnapPresetButtonRef
    {
        public float Degrees;
        public Image Background;
        public Image Outline;
        public TMP_Text Label;
    }

    private class TraySlotRef
    {
        public int PipA;
        public int PipB;
        public string CanonicalKey;
        public GameObject Root;
        public Image TileImg;
        public CanvasGroup CanvasGroup;
        public GameObject CountBadgeObj;
        public TMP_Text CountBadgeLabel;
        public SandboxTrayTileHandler InputHandler;
    }

    // ==================== LIFECYCLE ====================

    public void Initialize(RectTransform safeAreaParent, TMP_FontAsset font, Action onExit)
    {
        safeAreaRoot = safeAreaParent;
        uiFont = font != null ? font : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        onExitRequested = onExit;

        RoatanVisualAssets.EnsureInitialized();

        config = SandboxTableConfig.CreateDefaultWithPrefs();
        commandStack = new SandboxCommandStack(SandboxCommandStack.DefaultCapacity);
        commandStack.HistoryStateChanged += OnHistoryStateChanged;

        BuildSandboxUI();
        ApplyTableConfigVisuals(reframeCamera: false);
        ApplyToolbarLabelMode(config.ShowIconLabels);
        RefreshUndoRedoVisuals();
        RefreshClearButtonVisuals();
        RefreshTrayAvailability();
        RefreshSelectionOverlays();
        UpdateMetricsHud(force: true);

        sandboxRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (commandStack != null)
        {
            commandStack.HistoryStateChanged -= OnHistoryStateChanged;
        }
    }

    public void ShowSandbox()
    {
        if (sandboxRoot == null) return;
        sandboxRoot.transform.SetAsLastSibling();
        sandboxRoot.SetActive(true);
        CloseSettingsPopover();
        CloseLayoutsModal();
        SetMultiSelectMode(false);
        SelectTile(null);
        ApplyToolbarLabelMode(config.ShowIconLabels);
        ApplyTableConfigVisuals(reframeCamera: false);
        RefreshUndoRedoVisuals();
        RefreshClearButtonVisuals();
        RefreshTrayAvailability();
        RecenterCamera(playSound: false, immediate: true);
        UpdateMetricsHud(force: true);
    }

    public void HideSandbox()
    {
        if (sandboxRoot == null) return;
        EndTrayGhostDrag();
        HideSnapPreview();
        HideMarqueeBox();
        CloseSettingsPopover();
        CloseLayoutsModal();
        SelectTile(null);
        multiSelectedIds.Clear();
        multiSelectMode = false;
        isDraggingTile = false;
        isGroupDragging = false;
        isDraggingRotationWheel = false;
        isDraggingGroupWheel = false;
        isPinching = false;
        sandboxRoot.SetActive(false);
    }

    // ==================== UI CONSTRUCTION ====================

    private void BuildSandboxUI()
    {
        sandboxRoot = new GameObject("RoatanSandboxStudio");
        sandboxRoot.transform.SetParent(safeAreaRoot, false);
        RectTransform rootRect = sandboxRoot.AddComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        BuildTableViewport();
        BuildMatchHudGhostOverlay();
        BuildLiveMetricsChip();
        BuildTopToolbar();
        BuildTableSettingsPopover();
        BuildBottomTileTray();
        BuildContextualTileInspector();
        BuildGroupActionBar();
        BuildLayoutsModal();
        BuildToastBanner();
        BuildDragGhostLayer();
    }

    private void BuildTableViewport()
    {
        GameObject vpObj = new GameObject("SandboxTableViewport");
        vpObj.transform.SetParent(sandboxRoot.transform, false);
        tableViewport = vpObj.AddComponent<RectTransform>();
        tableViewport.anchorMin = Vector2.zero;
        tableViewport.anchorMax = Vector2.one;
        tableViewport.offsetMin = Vector2.zero;
        tableViewport.offsetMax = Vector2.zero;

        Image feltBg = vpObj.AddComponent<Image>();
        feltBg.sprite = RoatanVisualAssets.TableSurfaceSprite;
        feltBg.type = Image.Type.Simple;
        feltBg.color = Color.white;
        feltBg.raycastTarget = true;

        vpObj.AddComponent<RectMask2D>();

        SandboxFeltInputSurface feltInput = vpObj.AddComponent<SandboxFeltInputSurface>();
        feltInput.Bind(this);

        GameObject contentObj = new GameObject("SandboxBoardContent");
        contentObj.transform.SetParent(tableViewport, false);
        boardContent = contentObj.AddComponent<RectTransform>();
        boardContent.anchorMin = new Vector2(0.5f, 0.5f);
        boardContent.anchorMax = new Vector2(0.5f, 0.5f);
        boardContent.pivot = new Vector2(0.5f, 0.5f);
        boardContent.sizeDelta = new Vector2(100f, 100f);
        boardContent.anchoredPosition = Vector2.zero;

        BuildStaticTableFrame();
        BuildGridOverlay();

        GameObject tilesObj = new GameObject("SandboxTilesLayer");
        tilesObj.transform.SetParent(boardContent, false);
        tilesLayer = tilesObj.AddComponent<RectTransform>();
        tilesLayer.anchorMin = new Vector2(0.5f, 0.5f);
        tilesLayer.anchorMax = new Vector2(0.5f, 0.5f);
        tilesLayer.pivot = new Vector2(0.5f, 0.5f);
        tilesLayer.sizeDelta = Vector2.zero;
        tilesLayer.anchoredPosition = Vector2.zero;

        BuildSnapPreviewVisual();
        BuildMarqueeBoxVisual();
    }

    private void BuildSnapPreviewVisual()
    {
        snapPreviewObj = new GameObject("MagnetSnapPreviewGhost");
        snapPreviewObj.transform.SetParent(tilesLayer, false);
        snapPreviewRect = snapPreviewObj.AddComponent<RectTransform>();
        snapPreviewRect.anchorMin = new Vector2(0.5f, 0.5f);
        snapPreviewRect.anchorMax = new Vector2(0.5f, 0.5f);
        snapPreviewRect.pivot = new Vector2(0.5f, 0.5f);
        snapPreviewRect.sizeDelta = new Vector2(BaseTileW, BaseTileH);

        Image fill = snapPreviewObj.AddComponent<Image>();
        fill.sprite = RoatanVisualAssets.RoundedCardSprite;
        fill.type = Image.Type.Sliced;
        fill.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.22f);
        fill.raycastTarget = false;

        Image outline = CreateOutline(snapPreviewObj.transform, GoldAccent);
        outline.raycastTarget = false;

        snapPreviewObj.SetActive(false);
    }

    private void BuildMarqueeBoxVisual()
    {
        marqueeBoxObj = new GameObject("MultiSelectMarqueeBox");
        marqueeBoxObj.transform.SetParent(tableViewport, false);
        marqueeBoxRect = marqueeBoxObj.AddComponent<RectTransform>();
        marqueeBoxRect.anchorMin = new Vector2(0.5f, 0.5f);
        marqueeBoxRect.anchorMax = new Vector2(0.5f, 0.5f);
        marqueeBoxRect.pivot = new Vector2(0.5f, 0.5f);
        marqueeBoxRect.sizeDelta = Vector2.zero;

        Image fill = marqueeBoxObj.AddComponent<Image>();
        fill.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.16f);
        fill.raycastTarget = false;

        Image outline = CreateOutline(marqueeBoxObj.transform, GoldAccent);
        outline.raycastTarget = false;

        marqueeBoxObj.SetActive(false);
    }

    private void BuildStaticTableFrame()
    {
        staticTableFrameObj = new GameObject("StaticTableBounds");
        staticTableFrameObj.transform.SetParent(boardContent, false);
        staticTableFrameRect = staticTableFrameObj.AddComponent<RectTransform>();
        staticTableFrameRect.anchorMin = new Vector2(0.5f, 0.5f);
        staticTableFrameRect.anchorMax = new Vector2(0.5f, 0.5f);
        staticTableFrameRect.pivot = new Vector2(0.5f, 0.5f);
        staticTableFrameRect.anchoredPosition = Vector2.zero;

        Image fillImg = staticTableFrameObj.AddComponent<Image>();
        fillImg.color = new Color(0.05f, 0.34f, 0.38f, 0.24f);
        fillImg.raycastTarget = false;

        const float railThickness = 7f;
        CreateStaticRail(staticTableFrameObj.transform, "RailTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -railThickness), Vector2.zero, GoldAccent);
        CreateStaticRail(staticTableFrameObj.transform, "RailBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, railThickness), GoldAccent);
        CreateStaticRail(staticTableFrameObj.transform, "RailLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(railThickness, 0f), GoldAccent);
        CreateStaticRail(staticTableFrameObj.transform, "RailRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-railThickness, 0f), Vector2.zero, GoldAccent);

        Color innerGold = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.38f);
        CreateStaticRail(staticTableFrameObj.transform, "InnerTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -16f), new Vector2(-14f, -14f), innerGold);
        CreateStaticRail(staticTableFrameObj.transform, "InnerBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 14f), new Vector2(-14f, 16f), innerGold);
        CreateStaticRail(staticTableFrameObj.transform, "InnerLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(14f, 14f), new Vector2(16f, -14f), innerGold);
        CreateStaticRail(staticTableFrameObj.transform, "InnerRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-16f, 14f), new Vector2(-14f, -14f), innerGold);

        GameObject badgeObj = CreateRoundedCard(staticTableFrameObj.transform, "StaticSizeBadge", new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.90f), Vector2.zero, new Vector2(210f, 40f));
        RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(0f, 1f);
        badgeRect.anchorMax = new Vector2(0f, 1f);
        badgeRect.pivot = new Vector2(0f, 1f);
        badgeRect.anchoredPosition = new Vector2(20f, -20f);
        badgeObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(badgeObj.transform, new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.75f));
        staticTableBadgeLabel = CreateText(badgeObj.transform, "BadgeTxt", "STATIC • 6×10", 20, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(194f, 34f));
        staticTableBadgeLabel.raycastTarget = false;

        staticTableFrameObj.SetActive(false);
    }

    private static void CreateStaticRail(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject rail = new GameObject(name);
        rail.transform.SetParent(parent, false);
        RectTransform rt = rail.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = rail.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private void BuildGridOverlay()
    {
        gridOverlayObj = new GameObject("SandboxFeltGridOverlay");
        gridOverlayObj.transform.SetParent(boardContent, false);
        gridOverlayRect = gridOverlayObj.AddComponent<RectTransform>();
        gridOverlayRect.anchorMin = new Vector2(0.5f, 0.5f);
        gridOverlayRect.anchorMax = new Vector2(0.5f, 0.5f);
        gridOverlayRect.pivot = new Vector2(0.5f, 0.5f);
        gridOverlayRect.anchoredPosition = Vector2.zero;
        gridOverlayRect.sizeDelta = new Vector2(4960f, 4960f);

        gridOverlayImage = gridOverlayObj.AddComponent<Image>();
        gridOverlayImage.sprite = RoatanVisualAssets.SandboxGridTileSprite;
        gridOverlayImage.type = Image.Type.Tiled;
        gridOverlayImage.pixelsPerUnitMultiplier = 64f / BaseTileW;
        gridOverlayImage.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.24f);
        gridOverlayImage.raycastTarget = false;

        gridOverlayObj.SetActive(false);
    }

    // ==================== MATCH HUD GHOST OVERLAY & LIVE METRICS ====================

    private void BuildMatchHudGhostOverlay()
    {
        matchHudGhostObj = new GameObject("MatchHudGhostOverlay");
        matchHudGhostObj.transform.SetParent(sandboxRoot.transform, false);
        RectTransform rt = matchHudGhostObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        CanvasGroup cg = matchHudGhostObj.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        Color cyanWire = new Color(GhostCyan.r, GhostCyan.g, GhostCyan.b, 0.65f);
        Color goldWire = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.68f);
        Color coralWire = new Color(RoatanVisualAssets.SunsetCoral.r, RoatanVisualAssets.SunsetCoral.g, RoatanVisualAssets.SunsetCoral.b, 0.72f);

        // Exact regions matching BuildMatchScreen() in RoatanMobileApp.cs
        // 1. Top Score Bar
        CreateGhostRegion(matchHudGhostObj.transform, "GhostTopScoreBar", "MATCH TOP SCORE BAR", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-12f, 110f), cyanWire);
        // 2. Opponent Badges (Top, Left, Right)
        CreateGhostRegion(matchHudGhostObj.transform, "GhostSeatTop", "OPPONENT TOP", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -158f), new Vector2(312f, 86f), goldWire);
        CreateGhostRegion(matchHudGhostObj.transform, "GhostSeatLeft", "OPPONENT LEFT", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(120f, -222f), new Vector2(224f, 86f), goldWire);
        CreateGhostRegion(matchHudGhostObj.transform, "GhostSeatRight", "OPPONENT RIGHT", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-120f, -222f), new Vector2(224f, 86f), goldWire);
        // 3. SLAM Button & Status Banner
        CreateGhostRegion(matchHudGhostObj.transform, "GhostSlamButton", "SLAM BUTTON", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 434f), new Vector2(326f, 90f), coralWire);
        CreateGhostRegion(matchHudGhostObj.transform, "GhostStatusBanner", "MATCH STATUS BANNER", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 344f), new Vector2(980f, 76f), cyanWire);
        // 4. Bottom Hand Rack
        CreateGhostRegion(matchHudGhostObj.transform, "GhostBottomHandRack", "BOTTOM HAND RACK (330px)", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(-8f, 330f), goldWire);

        matchHudGhostObj.SetActive(config.ShowMatchHudGhost);
    }

    private void CreateGhostRegion(
        Transform parent,
        string name,
        string caption,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        Color wireColor)
    {
        GameObject box = new GameObject(name);
        box.transform.SetParent(parent, false);
        RectTransform rt = box.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        Image fill = box.AddComponent<Image>();
        fill.sprite = RoatanVisualAssets.RoundedCardSprite;
        fill.type = Image.Type.Sliced;
        fill.color = new Color(wireColor.r, wireColor.g, wireColor.b, 0.11f);
        fill.raycastTarget = false;

        Image outline = CreateOutline(box.transform, wireColor);
        outline.raycastTarget = false;

        TMP_Text lbl = CreateText(box.transform, "Label", caption, 18, FontStyles.Bold, new Color(wireColor.r, wireColor.g, wireColor.b, 0.88f), Vector2.zero, Vector2.zero);
        RectTransform lr = lbl.GetComponent<RectTransform>();
        lr.anchorMin = Vector2.zero;
        lr.anchorMax = Vector2.one;
        lr.offsetMin = new Vector2(8f, 4f);
        lr.offsetMax = new Vector2(-8f, -4f);
        lbl.enableAutoSizing = true;
        lbl.fontSizeMin = 12f;
        lbl.fontSizeMax = 19f;
        lbl.raycastTarget = false;
    }

    private void BuildLiveMetricsChip()
    {
        metricsChipObj = CreateRoundedCard(sandboxRoot.transform, "SandboxLiveMetricsChip", new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.90f), Vector2.zero, new Vector2(676f, 42f));
        metricsChipRect = metricsChipObj.GetComponent<RectTransform>();
        metricsChipRect.anchorMin = new Vector2(0f, 1f);
        metricsChipRect.anchorMax = new Vector2(0f, 1f);
        metricsChipRect.pivot = new Vector2(0f, 1f);
        metricsChipRect.anchoredPosition = new Vector2(12f, -100f);

        Image bg = metricsChipObj.GetComponent<Image>();
        bg.raycastTarget = false;
        CreateOutline(metricsChipObj.transform, SubtleGoldBorder);

        metricsChipLabel = CreateText(metricsChipObj.transform, "MetricsText", "Zoom 100%  •  Tile 1.00×  •  Tiles: 0/28  •  Bounds: 0.0×0.0", 18, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(656f, 34f));
        metricsChipLabel.alignment = TextAlignmentOptions.MidlineLeft;
        metricsChipLabel.enableWordWrapping = false;
        metricsChipLabel.enableAutoSizing = true;
        metricsChipLabel.fontSizeMin = 13f;
        metricsChipLabel.fontSizeMax = 18f;
        metricsChipLabel.raycastTarget = false;

        metricsChipObj.SetActive(config.ShowMetricsHud);
    }

    private void UpdateMetricsHud(bool force = false)
    {
        if (metricsChipObj == null || metricsChipLabel == null) return;
        metricsChipObj.SetActive(config.ShowMetricsHud);
        if (!config.ShowMetricsHud) return;

        ComputeTileOnlyBounds(out float minX, out float maxX, out float minY, out float maxY, out bool hasTiles);
        float boundsW = hasTiles ? (maxX - minX) / TileUnitSize : 0f;
        float boundsH = hasTiles ? (maxY - minY) / TileUnitSize : 0f;

        int zoomPct = Mathf.RoundToInt(currentZoom * 100f);
        string text = $"Zoom {zoomPct}%  •  Tile {config.GlobalTileScale:0.00}×  •  Tiles: {tilesById.Count}/28  •  Bounds: {boundsW:0.0}×{boundsH:0.0}";
        if (force || text != lastMetricsString)
        {
            lastMetricsString = text;
            metricsChipLabel.text = text;
        }
    }

    // ==================== TOP TOOLBAR (12 ICON-FIRST BUTTONS) ====================

    private void BuildTopToolbar()
    {
        GameObject barObj = new GameObject("SandboxTopToolbar");
        barObj.transform.SetParent(sandboxRoot.transform, false);
        topToolbarRect = barObj.AddComponent<RectTransform>();
        topToolbarRect.anchorMin = new Vector2(0f, 1f);
        topToolbarRect.anchorMax = new Vector2(1f, 1f);
        topToolbarRect.pivot = new Vector2(0.5f, 1f);
        topToolbarRect.anchoredPosition = new Vector2(0f, -6f);
        topToolbarRect.sizeDelta = new Vector2(-12f, 84f);

        Image barBg = barObj.AddComponent<Image>();
        barBg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        barBg.type = Image.Type.Sliced;
        barBg.color = Color.white;
        barBg.raycastTarget = true;

        HorizontalLayoutGroup hlg = barObj.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(6, 6, 7, 7);
        hlg.spacing = 4f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        toolbarButtons.Clear();
        CreateToolbarButton(barObj.transform, toolbarButtons, "BtnExit", RoatanVisualAssets.IconBackChevronSprite, "Exit", GoldAccent, OnExitClicked);
        undoBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnUndo", RoatanVisualAssets.IconUndoSprite, "Undo", Color.white, OnUndoClicked);
        redoBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnRedo", RoatanVisualAssets.IconRedoSprite, "Redo", Color.white, OnRedoClicked);
        multiSelectBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnMultiSelect", RoatanVisualAssets.IconMultiSelectSprite, "Select", Color.white, OnToggleMultiSelectClicked);
        magnetSnapBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnMagnetSnap", RoatanVisualAssets.IconMagnetSprite, "Snap", Color.white, OnToggleMagnetSnapClicked);
        ghostHudBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnGhostHud", RoatanVisualAssets.IconGhostHudSprite, "HUD", Color.white, OnToggleGhostHudClicked);
        settingsBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnSettings", RoatanVisualAssets.IconSlidersSprite, "Table", GoldAccent, ToggleSettingsPopover);
        gridBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnGrid", RoatanVisualAssets.IconGridLinesSprite, "Grid", Color.white, OnGridToggleClicked);
        CreateToolbarButton(barObj.transform, toolbarButtons, "BtnRecenter", RoatanVisualAssets.IconRecenterSprite, "Fit", Color.white, () => RecenterCamera(playSound: true, immediate: false));
        layoutsBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnLayouts", RoatanVisualAssets.IconSaveLoadSprite, "Save", GoldAccent, ToggleLayoutsModal);
        clearBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnClear", RoatanVisualAssets.IconTrashSprite, "Clear", RoatanVisualAssets.SunsetCoral, OnClearTableClicked);
        labelToggleBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnAaToggle", RoatanVisualAssets.IconLabelAaSprite, "Labels", GoldAccent, OnToggleIconLabelsClicked);
    }

    private ToolbarButtonRef CreateToolbarButton(
        Transform parent,
        List<ToolbarButtonRef> registry,
        string name,
        Sprite iconSprite,
        string labelText,
        Color iconTint,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();

        CanvasGroup cg = obj.AddComponent<CanvasGroup>();
        cg.alpha = 1f;

        Image bg = obj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.RoundedCardSprite;
        bg.type = Image.Type.Sliced;
        bg.color = NavyButtonFill;

        Image outline = CreateOutline(obj.transform, SubtleGoldBorder);

        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = bg;
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        cb.disabledColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(onClick);

        GameObject iconObj = new GameObject("Icon");
        iconObj.transform.SetParent(obj.transform, false);
        RectTransform iconRect = iconObj.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = Vector2.zero;
        iconRect.sizeDelta = new Vector2(32f, 32f);
        Image iconImg = iconObj.AddComponent<Image>();
        iconImg.sprite = iconSprite;
        iconImg.preserveAspect = true;
        iconImg.color = iconTint;
        iconImg.raycastTarget = false;

        GameObject lblObj = new GameObject("Label");
        lblObj.transform.SetParent(obj.transform, false);
        RectTransform lblRect = lblObj.AddComponent<RectTransform>();
        lblRect.anchorMin = new Vector2(0f, 0f);
        lblRect.anchorMax = new Vector2(1f, 0f);
        lblRect.pivot = new Vector2(0.5f, 0f);
        lblRect.anchoredPosition = new Vector2(0f, 4f);
        lblRect.sizeDelta = new Vector2(-4f, 22f);

        TextMeshProUGUI tmp = lblObj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = labelText;
        tmp.fontSize = 15f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = false;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 10f;
        tmp.fontSizeMax = 15f;
        tmp.raycastTarget = false;

        ToolbarButtonRef bRef = new ToolbarButtonRef
        {
            Button = btn,
            CanvasGroup = cg,
            Background = bg,
            Outline = outline,
            ButtonRect = rect,
            IconRect = iconRect,
            IconImage = iconImg,
            LabelText = tmp,
            LabelObj = lblObj
        };
        registry?.Add(bRef);
        return bRef;
    }

    // ==================== TABLE SETTINGS POPOVER (+ METRICS TOGGLE & QUICK-FILL PRESETS) ====================

    private void BuildTableSettingsPopover()
    {
        settingsPopoverObj = new GameObject("SandboxTableSettingsPopover");
        settingsPopoverObj.transform.SetParent(sandboxRoot.transform, false);
        settingsPopoverRect = settingsPopoverObj.AddComponent<RectTransform>();
        settingsPopoverRect.anchorMin = new Vector2(0.5f, 1f);
        settingsPopoverRect.anchorMax = new Vector2(0.5f, 1f);
        settingsPopoverRect.pivot = new Vector2(0.5f, 1f);
        settingsPopoverRect.anchoredPosition = new Vector2(0f, -100f);
        settingsPopoverRect.sizeDelta = new Vector2(780f, 650f);

        Image cardBg = settingsPopoverObj.AddComponent<Image>();
        cardBg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        cardBg.type = Image.Type.Sliced;
        cardBg.color = Color.white;
        cardBg.raycastTarget = true;

        CreateText(settingsPopoverObj.transform, "PopoverTitle", "TABLE SETTINGS & PRESETS", 26, FontStyles.Bold, GoldAccent, new Vector2(-30f, 286f), new Vector2(540f, 42f));

        Button closeBtn = CreatePillButton(settingsPopoverObj.transform, "BtnClosePopover", "X", NavyButtonFill, new Vector2(332f, 286f), new Vector2(56f, 48f), 23, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseSettingsPopover();
        });
        CreateOutline(closeBtn.transform, SubtleGoldBorder);

        // 1. Table Mode
        CreateText(settingsPopoverObj.transform, "ModeLbl", "TABLE MODE", 20, FontStyles.Bold, MutedTextCol, new Vector2(-240f, 224f), new Vector2(220f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        Button dynBtn = CreatePillButton(settingsPopoverObj.transform, "BtnModeDynamic", "Dynamic", NavyButtonFill, new Vector2(-176f, 174f), new Vector2(340f, 58f), 24, () => SetTableMode(SandboxTableMode.Dynamic));
        dynamicModeBtnBg = dynBtn.GetComponent<Image>();
        dynamicModeBtnOutline = CreateOutline(dynBtn.transform, SubtleGoldBorder);
        dynamicModeBtnText = dynBtn.GetComponentInChildren<TMP_Text>();

        Button staBtn = CreatePillButton(settingsPopoverObj.transform, "BtnModeStatic", "Static", NavyButtonFill, new Vector2(176f, 174f), new Vector2(340f, 58f), 24, () => SetTableMode(SandboxTableMode.Static));
        staticModeBtnBg = staBtn.GetComponent<Image>();
        staticModeBtnOutline = CreateOutline(staBtn.transform, SubtleGoldBorder);
        staticModeBtnText = staBtn.GetComponentInChildren<TMP_Text>();

        // 2. Static Presets
        CreateText(settingsPopoverObj.transform, "PresetLbl", "STATIC TABLE PRESETS (PORTRAIT)", 20, FontStyles.Bold, MutedTextCol, new Vector2(-140f, 114f), new Vector2(440f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        Vector2[] presets = { SandboxTableConfig.PresetSmall, SandboxTableConfig.PresetMedium, SandboxTableConfig.PresetLarge };
        string[] presetNames = { "6 × 10", "8 × 14", "10 × 16" };
        float[] presetXs = { -232f, 0f, 232f };
        presetButtons.Clear();
        for (int i = 0; i < presets.Length; i++)
        {
            Vector2 capturedSize = presets[i];
            Button pBtn = CreatePillButton(settingsPopoverObj.transform, $"BtnPreset_{i}", presetNames[i], NavyButtonFill, new Vector2(presetXs[i], 64f), new Vector2(216f, 56f), 23, () => SelectStaticPreset(capturedSize));
            Image pOutline = CreateOutline(pBtn.transform, SubtleGoldBorder);
            presetButtons.Add(new StaticPresetButtonRef
            {
                SizeUnits = capturedSize,
                Background = pBtn.GetComponent<Image>(),
                Outline = pOutline,
                Label = pBtn.GetComponentInChildren<TMP_Text>()
            });
        }

        // 3. Global Tile Scale
        CreateText(settingsPopoverObj.transform, "ScaleLbl", "GLOBAL TILE SIZE", 20, FontStyles.Bold, MutedTextCol, new Vector2(-216f, 4f), new Vector2(280f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        GameObject valPill = CreateRoundedCard(settingsPopoverObj.transform, "ScaleValuePill", NavyPanelDark, new Vector2(284f, 4f), new Vector2(132f, 38f));
        CreateOutline(valPill.transform, GoldAccent);
        globalScaleValueLabel = CreateText(valPill.transform, "ScaleValTxt", "1.00×", 22, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(120f, 34f));

        globalScaleSlider = BuildStyledSlider(settingsPopoverObj.transform, "GlobalScaleSlider", new Vector2(0f, -40f), new Vector2(692f, 42f), SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale, config.GlobalTileScale);
        globalScaleSlider.onValueChanged.AddListener(OnGlobalScaleSliderChanged);
        SandboxSliderCommitHook commitHook = globalScaleSlider.gameObject.AddComponent<SandboxSliderCommitHook>();
        commitHook.Bind(OnGlobalScaleSliderDragStart, OnGlobalScaleSliderDragEnd);

        // 4. Live Metrics HUD Toggle
        Button metricsBtn = CreatePillButton(settingsPopoverObj.transform, "BtnToggleMetricsHud", "Live Metrics HUD: ON", NavyButtonFill, new Vector2(0f, -104f), new Vector2(692f, 54f), 22, OnToggleMetricsHudClicked);
        metricsToggleBtnBg = metricsBtn.GetComponent<Image>();
        metricsToggleBtnOutline = CreateOutline(metricsBtn.transform, SubtleGoldBorder);
        metricsToggleBtnLabel = metricsBtn.GetComponentInChildren<TMP_Text>();

        // 5. Quick-Fill Presets
        CreateText(settingsPopoverObj.transform, "QuickFillLbl", "QUICK-FILL PRESETS (UNDOABLE)", 20, FontStyles.Bold, MutedTextCol, new Vector2(-140f, -162f), new Vector2(440f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        Button spawnAll28Btn = CreatePillButton(settingsPopoverObj.transform, "BtnSpawnAll28", "Spawn All 28 (Grid)", RoatanVisualAssets.DarkTealButton, new Vector2(-176f, -218f), new Vector2(340f, 64f), 22, OnSpawnAll28PresetClicked);
        CreateOutline(spawnAll28Btn.transform, GoldAccent);

        Button sCurveBtn = CreatePillButton(settingsPopoverObj.transform, "BtnAutoSCurve", "Auto-Layout S-Curve\n(6-Tile Runs)", RoatanVisualAssets.DarkTealButton, new Vector2(176f, -218f), new Vector2(340f, 64f), 20, OnAutoLayoutSCurveClicked);
        CreateOutline(sCurveBtn.transform, GoldAccent);

        settingsModeSummaryLabel = CreateText(settingsPopoverObj.transform, "ModeSummary", "Dynamic Mode • Auto-frames placed tiles", 19, FontStyles.Italic, MutedTextCol, new Vector2(0f, -282f), new Vector2(700f, 32f));

        settingsPopoverObj.SetActive(false);
    }

    // ==================== CONTEXTUAL SINGLE-TILE INSPECTOR & RADIAL WHEEL ====================

    private void BuildContextualTileInspector()
    {
        tileInspectorObj = new GameObject("ContextualTileInspector");
        tileInspectorObj.transform.SetParent(sandboxRoot.transform, false);
        tileInspectorRect = tileInspectorObj.AddComponent<RectTransform>();
        tileInspectorRect.anchorMin = new Vector2(0.5f, 0.5f);
        tileInspectorRect.anchorMax = new Vector2(0.5f, 0.5f);
        tileInspectorRect.pivot = new Vector2(0.5f, 0.5f);
        tileInspectorRect.anchoredPosition = Vector2.zero;
        tileInspectorRect.sizeDelta = new Vector2(InspectorWidth, 140f);

        Image bg = tileInspectorObj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = true;

        GameObject hdrObj = new GameObject("InspectorHeader");
        hdrObj.transform.SetParent(tileInspectorObj.transform, false);
        RectTransform hdrRect = hdrObj.AddComponent<RectTransform>();
        hdrRect.anchorMin = new Vector2(0f, 1f);
        hdrRect.anchorMax = new Vector2(1f, 1f);
        hdrRect.pivot = new Vector2(0.5f, 1f);
        hdrRect.anchoredPosition = new Vector2(0f, -8f);
        hdrRect.sizeDelta = new Vector2(-24f, 38f);

        inspectorHeaderLabel = CreateText(hdrObj.transform, "HeaderText", "[6|6] • 0° • 1.00×", 22, FontStyles.Bold, GoldAccent, Vector2.zero, Vector2.zero);
        RectTransform hdrLblRect = inspectorHeaderLabel.GetComponent<RectTransform>();
        hdrLblRect.anchorMin = new Vector2(0f, 0f);
        hdrLblRect.anchorMax = new Vector2(1f, 1f);
        hdrLblRect.offsetMin = new Vector2(6f, 0f);
        hdrLblRect.offsetMax = new Vector2(-46f, 0f);
        inspectorHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
        inspectorHeaderLabel.raycastTarget = false;

        Button dismissBtn = CreatePillButton(hdrObj.transform, "BtnDismissInspector", "X", NavyButtonFill, Vector2.zero, new Vector2(40f, 36f), 20, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectTile(null);
        });
        RectTransform dismissRect = dismissBtn.GetComponent<RectTransform>();
        dismissRect.anchorMin = new Vector2(1f, 0.5f);
        dismissRect.anchorMax = new Vector2(1f, 0.5f);
        dismissRect.pivot = new Vector2(1f, 0.5f);
        dismissRect.anchoredPosition = Vector2.zero;
        CreateOutline(dismissBtn.transform, SubtleGoldBorder);

        GameObject rowObj = new GameObject("InspectorActionRow");
        rowObj.transform.SetParent(tileInspectorObj.transform, false);
        inspectorActionRowRect = rowObj.AddComponent<RectTransform>();
        inspectorActionRowRect.anchorMin = new Vector2(0f, 1f);
        inspectorActionRowRect.anchorMax = new Vector2(1f, 1f);
        inspectorActionRowRect.pivot = new Vector2(0.5f, 1f);
        inspectorActionRowRect.anchoredPosition = new Vector2(0f, -50f);
        inspectorActionRowRect.sizeDelta = new Vector2(-20f, 74f);

        HorizontalLayoutGroup rowHlg = rowObj.AddComponent<HorizontalLayoutGroup>();
        rowHlg.padding = new RectOffset(4, 4, 2, 2);
        rowHlg.spacing = 7f;
        rowHlg.childAlignment = TextAnchor.MiddleCenter;
        rowHlg.childControlWidth = true;
        rowHlg.childControlHeight = true;
        rowHlg.childForceExpandWidth = true;
        rowHlg.childForceExpandHeight = true;

        inspectorButtons.Clear();
        inspRotateBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspRotate", RoatanVisualAssets.IconRotateCwSprite, "Rotate", GoldAccent, OnInspectorRotateClicked);
        inspScaleBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspScale", RoatanVisualAssets.IconScaleSprite, "Size", Color.white, OnInspectorScaleClicked);
        inspFlipBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspFlip", RoatanVisualAssets.IconFlipSprite, "Flip", Color.white, OnInspectorFlipClicked);
        inspDuplicateBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspDuplicate", RoatanVisualAssets.IconDuplicateSprite, "Copy", Color.white, OnInspectorDuplicateClicked);
        inspLockBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspLock", RoatanVisualAssets.IconLockSprite, "Lock", GoldAccent, OnInspectorLockToggleClicked);
        inspFrontBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspFront", RoatanVisualAssets.IconBringFrontSprite, "Front", Color.white, OnInspectorBringFrontClicked);
        inspBackBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspBack", RoatanVisualAssets.IconSendBackSprite, "Back", Color.white, OnInspectorSendBackClicked);
        inspDeleteBtnRef = CreateToolbarButton(rowObj.transform, inspectorButtons, "BtnInspDelete", RoatanVisualAssets.IconTrashSprite, "Delete", RoatanVisualAssets.SunsetCoral, OnInspectorDeleteClicked);

        BuildTileScaleSubPanel(tileInspectorObj.transform);
        BuildRadialRotationWheelSubPanel(tileInspectorObj.transform);

        tileInspectorObj.SetActive(false);
    }

    private void BuildTileScaleSubPanel(Transform parent)
    {
        tileScaleSubPanelObj = CreateRoundedCard(parent, "TileScaleSubPanel", NavyPanelDark, Vector2.zero, new Vector2(InspectorWidth - 28f, 114f));
        RectTransform rt = tileScaleSubPanelObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 12f);
        CreateOutline(tileScaleSubPanelObj.transform, SubtleGoldBorder);

        CreateText(tileScaleSubPanelObj.transform, "TileScaleTitle", "TILE SIZE", 20, FontStyles.Bold, MutedTextCol, new Vector2(-264f, 30f), new Vector2(180f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        GameObject pill = CreateRoundedCard(tileScaleSubPanelObj.transform, "TileScaleReadoutPill", NavyBg, new Vector2(166f, 30f), new Vector2(118f, 36f));
        CreateOutline(pill.transform, GoldAccent);
        tileScaleValueLabel = CreateText(pill.transform, "ValTxt", "1.00×", 21, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(108f, 32f));

        tileScaleResetBtn = CreatePillButton(tileScaleSubPanelObj.transform, "BtnResetTileScale", "1×", NavyButtonFill, new Vector2(292f, 30f), new Vector2(96f, 38f), 21, OnTileScaleResetClicked);
        CreateOutline(tileScaleResetBtn.transform, GoldAccent);
        TMP_Text resetLbl = tileScaleResetBtn.GetComponentInChildren<TMP_Text>();
        if (resetLbl != null) resetLbl.color = GoldAccent;

        tileScaleSlider = BuildStyledSlider(tileScaleSubPanelObj.transform, "TileScaleSlider", new Vector2(0f, -22f), new Vector2(692f, 44f), SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale, 1f);
        tileScaleSlider.onValueChanged.AddListener(OnTileScaleSliderChanged);
        SandboxSliderCommitHook hook = tileScaleSlider.gameObject.AddComponent<SandboxSliderCommitHook>();
        hook.Bind(OnTileScaleSliderDragStart, OnTileScaleSliderDragEnd);

        tileScaleSubPanelObj.SetActive(false);
    }

    private void BuildRadialRotationWheelSubPanel(Transform parent)
    {
        rotationWheelSubPanelObj = CreateRoundedCard(parent, "RadialRotationWheelPanel", NavyPanelDark, Vector2.zero, new Vector2(InspectorWidth - 28f, 376f));
        RectTransform rt = rotationWheelSubPanelObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 12f);
        CreateOutline(rotationWheelSubPanelObj.transform, SubtleGoldBorder);

        GameObject dialObj = new GameObject("RotationWheelDial");
        dialObj.transform.SetParent(rotationWheelSubPanelObj.transform, false);
        rotationDialRect = dialObj.AddComponent<RectTransform>();
        rotationDialRect.anchoredPosition = new Vector2(0f, 74f);
        rotationDialRect.sizeDelta = new Vector2(WheelDialDiameter, WheelDialDiameter);

        Image dialImg = dialObj.AddComponent<Image>();
        dialImg.sprite = RoatanVisualAssets.RotationWheelDialSprite;
        dialImg.color = Color.white;
        dialImg.raycastTarget = true;

        SandboxRotationWheelHandler wheelHandler = dialObj.AddComponent<SandboxRotationWheelHandler>();
        wheelHandler.Bind(rotationDialRect, BeginRotationWheelDrag, UpdateRotationWheelDrag, EndRotationWheelDrag);

        rotationKnobRect = BuildWheelKnob(dialObj.transform);

        rotationAngleReadoutLabel = CreateText(dialObj.transform, "AngleReadout", "0°", 36, FontStyles.Bold, GoldAccent, new Vector2(0f, 8f), new Vector2(124f, 48f));
        rotationAngleReadoutLabel.raycastTarget = false;
        TMP_Text dragHint = CreateText(dialObj.transform, "DialHint", "DRAG DIAL", 14, FontStyles.Bold, MutedTextCol, new Vector2(0f, -26f), new Vector2(116f, 24f));
        dragHint.raycastTarget = false;

        Button minusBtn = CreatePillButton(rotationWheelSubPanelObj.transform, "BtnWheelMinus", "-5°", NavyButtonFill, new Vector2(-214f, 74f), new Vector2(142f, 68f), 26, () => NudgeSelectedTileRotation(-1));
        CreateOutline(minusBtn.transform, GoldAccent);
        rotationStepMinusLabel = minusBtn.GetComponentInChildren<TMP_Text>();
        if (rotationStepMinusLabel != null) rotationStepMinusLabel.color = GoldAccent;

        Button plusBtn = CreatePillButton(rotationWheelSubPanelObj.transform, "BtnWheelPlus", "+5°", NavyButtonFill, new Vector2(214f, 74f), new Vector2(142f, 68f), 26, () => NudgeSelectedTileRotation(1));
        CreateOutline(plusBtn.transform, GoldAccent);
        rotationStepPlusLabel = plusBtn.GetComponentInChildren<TMP_Text>();
        if (rotationStepPlusLabel != null) rotationStepPlusLabel.color = GoldAccent;

        BuildSnapPresetRow(rotationWheelSubPanelObj.transform, snapPresetButtons, new Vector2(0f, -66f));

        CreateText(rotationWheelSubPanelObj.transform, "CustomStepLbl", "CUSTOM SNAP STEP (1°–180°)", 19, FontStyles.Bold, MutedTextCol, new Vector2(-176f, -138f), new Vector2(340f, 36f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        Button customMinus = CreatePillButton(rotationWheelSubPanelObj.transform, "BtnCustomStepMinus", "−", NavyButtonFill, new Vector2(88f, -138f), new Vector2(68f, 48f), 28, () => AdjustCustomSnapStep(-1f));
        CreateOutline(customMinus.transform, SubtleGoldBorder);

        GameObject customValPill = CreateRoundedCard(rotationWheelSubPanelObj.transform, "CustomStepValuePill", NavyBg, new Vector2(198f, -138f), new Vector2(124f, 48f));
        CreateOutline(customValPill.transform, GoldAccent);
        customSnapValueLabel = CreateText(customValPill.transform, "CustomStepVal", "5°", 23, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(114f, 40f));

        Button customPlus = CreatePillButton(rotationWheelSubPanelObj.transform, "BtnCustomStepPlus", "+", NavyButtonFill, new Vector2(308f, -138f), new Vector2(68f, 48f), 28, () => AdjustCustomSnapStep(1f));
        CreateOutline(customPlus.transform, SubtleGoldBorder);

        rotationWheelSubPanelObj.SetActive(false);
    }

    private RectTransform BuildWheelKnob(Transform dialParent)
    {
        GameObject knobObj = new GameObject("WheelPointerKnob");
        knobObj.transform.SetParent(dialParent, false);
        RectTransform knobRect = knobObj.AddComponent<RectTransform>();
        knobRect.anchorMin = new Vector2(0.5f, 0.5f);
        knobRect.anchorMax = new Vector2(0.5f, 0.5f);
        knobRect.pivot = new Vector2(0.5f, 0.5f);
        knobRect.anchoredPosition = new Vector2(0f, WheelKnobOrbitRadius);
        knobRect.sizeDelta = new Vector2(28f, 28f);

        Image knobImg = knobObj.AddComponent<Image>();
        knobImg.sprite = RoatanVisualAssets.CircleSprite;
        knobImg.color = GoldAccent;
        knobImg.raycastTarget = false;

        GameObject knobRing = new GameObject("Ring");
        knobRing.transform.SetParent(knobObj.transform, false);
        RectTransform krRt = knobRing.AddComponent<RectTransform>();
        krRt.anchorMin = Vector2.zero;
        krRt.anchorMax = Vector2.one;
        krRt.offsetMin = Vector2.zero;
        krRt.offsetMax = Vector2.zero;
        Image krImg = knobRing.AddComponent<Image>();
        krImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        krImg.color = Color.white;
        krImg.raycastTarget = false;
        return knobRect;
    }

    private void BuildSnapPresetRow(Transform parent, List<SnapPresetButtonRef> targetList, Vector2 anchoredPos)
    {
        GameObject snapRowObj = new GameObject("SnapPresetsRow");
        snapRowObj.transform.SetParent(parent, false);
        RectTransform snapRowRect = snapRowObj.AddComponent<RectTransform>();
        snapRowRect.anchoredPosition = anchoredPos;
        snapRowRect.sizeDelta = new Vector2(714f, 52f);

        HorizontalLayoutGroup snapHlg = snapRowObj.AddComponent<HorizontalLayoutGroup>();
        snapHlg.spacing = 8f;
        snapHlg.childAlignment = TextAnchor.MiddleCenter;
        snapHlg.childControlWidth = true;
        snapHlg.childControlHeight = true;
        snapHlg.childForceExpandWidth = true;
        snapHlg.childForceExpandHeight = true;

        targetList.Clear();
        for (int i = 0; i < SnapIncrementPresets.Length; i++)
        {
            float presetDeg = SnapIncrementPresets[i];
            Button sBtn = CreatePillButton(snapRowObj.transform, $"BtnSnap_{presetDeg}", $"{presetDeg:0}°", NavyButtonFill, Vector2.zero, new Vector2(108f, 48f), 22, () => SetRotationSnapDegrees(presetDeg));
            Image sOutline = CreateOutline(sBtn.transform, SubtleGoldBorder);
            targetList.Add(new SnapPresetButtonRef
            {
                Degrees = presetDeg,
                Background = sBtn.GetComponent<Image>(),
                Outline = sOutline,
                Label = sBtn.GetComponentInChildren<TMP_Text>()
            });
        }
    }

    // ==================== MULTI-SELECT GROUP ACTION BAR ====================

    private void BuildGroupActionBar()
    {
        groupActionBarObj = new GameObject("MultiSelectGroupActionBar");
        groupActionBarObj.transform.SetParent(sandboxRoot.transform, false);
        groupActionBarRect = groupActionBarObj.AddComponent<RectTransform>();
        groupActionBarRect.anchorMin = new Vector2(0.5f, 0f);
        groupActionBarRect.anchorMax = new Vector2(0.5f, 0f);
        groupActionBarRect.pivot = new Vector2(0.5f, 0f);
        groupActionBarRect.anchoredPosition = new Vector2(0f, TrayHeaderHeight + TrayBodyExpandedHeight + 16f);
        groupActionBarRect.sizeDelta = new Vector2(InspectorWidth, 140f);

        Image bg = groupActionBarObj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = true;

        GameObject hdrObj = new GameObject("GroupHeader");
        hdrObj.transform.SetParent(groupActionBarObj.transform, false);
        RectTransform hdrRect = hdrObj.AddComponent<RectTransform>();
        hdrRect.anchorMin = new Vector2(0f, 1f);
        hdrRect.anchorMax = new Vector2(1f, 1f);
        hdrRect.pivot = new Vector2(0.5f, 1f);
        hdrRect.anchoredPosition = new Vector2(0f, -8f);
        hdrRect.sizeDelta = new Vector2(-24f, 36f);

        groupHeaderLabel = CreateText(hdrObj.transform, "GroupTitle", "2 TILES SELECTED • DRAG ANY TO MOVE GROUP", 20, FontStyles.Bold, GoldAccent, Vector2.zero, Vector2.zero);
        RectTransform ghlRect = groupHeaderLabel.GetComponent<RectTransform>();
        ghlRect.anchorMin = Vector2.zero;
        ghlRect.anchorMax = Vector2.one;
        ghlRect.offsetMin = new Vector2(6f, 0f);
        ghlRect.offsetMax = new Vector2(-6f, 0f);
        groupHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
        groupHeaderLabel.raycastTarget = false;

        GameObject rowObj = new GameObject("GroupActionRow");
        rowObj.transform.SetParent(groupActionBarObj.transform, false);
        groupActionRowRect = rowObj.AddComponent<RectTransform>();
        groupActionRowRect.anchorMin = new Vector2(0f, 1f);
        groupActionRowRect.anchorMax = new Vector2(1f, 1f);
        groupActionRowRect.pivot = new Vector2(0.5f, 1f);
        groupActionRowRect.anchoredPosition = new Vector2(0f, -48f);
        groupActionRowRect.sizeDelta = new Vector2(-20f, 74f);

        HorizontalLayoutGroup rowHlg = rowObj.AddComponent<HorizontalLayoutGroup>();
        rowHlg.padding = new RectOffset(4, 4, 2, 2);
        rowHlg.spacing = 10f;
        rowHlg.childAlignment = TextAnchor.MiddleCenter;
        rowHlg.childControlWidth = true;
        rowHlg.childControlHeight = true;
        rowHlg.childForceExpandWidth = true;
        rowHlg.childForceExpandHeight = true;

        groupButtons.Clear();
        grpRotateBtnRef = CreateToolbarButton(rowObj.transform, groupButtons, "BtnGrpRotate", RoatanVisualAssets.IconRotateCwSprite, "Rotate", GoldAccent, OnGroupRotateClicked);
        grpScaleBtnRef = CreateToolbarButton(rowObj.transform, groupButtons, "BtnGrpScale", RoatanVisualAssets.IconScaleSprite, "Scale", Color.white, OnGroupScaleClicked);
        grpDeleteBtnRef = CreateToolbarButton(rowObj.transform, groupButtons, "BtnGrpDelete", RoatanVisualAssets.IconTrashSprite, "Delete", RoatanVisualAssets.SunsetCoral, OnGroupDeleteClicked);
        grpDeselectBtnRef = CreateToolbarButton(rowObj.transform, groupButtons, "BtnGrpDeselect", RoatanVisualAssets.IconBackChevronSprite, "Deselect", MutedTextCol, OnGroupDeselectAllClicked);

        // Group Rotate Sub-Panel (Radial Wheel around group centroid)
        groupRotateSubPanelObj = CreateRoundedCard(groupActionBarObj.transform, "GroupRotateSubPanel", NavyPanelDark, Vector2.zero, new Vector2(InspectorWidth - 28f, 304f));
        RectTransform grRt = groupRotateSubPanelObj.GetComponent<RectTransform>();
        grRt.anchorMin = new Vector2(0.5f, 0f);
        grRt.anchorMax = new Vector2(0.5f, 0f);
        grRt.pivot = new Vector2(0.5f, 0f);
        grRt.anchoredPosition = new Vector2(0f, 12f);
        CreateOutline(groupRotateSubPanelObj.transform, SubtleGoldBorder);

        GameObject gDialObj = new GameObject("GroupRotationWheelDial");
        gDialObj.transform.SetParent(groupRotateSubPanelObj.transform, false);
        groupDialRect = gDialObj.AddComponent<RectTransform>();
        groupDialRect.anchoredPosition = new Vector2(0f, 38f);
        groupDialRect.sizeDelta = new Vector2(WheelDialDiameter, WheelDialDiameter);

        Image gDialImg = gDialObj.AddComponent<Image>();
        gDialImg.sprite = RoatanVisualAssets.RotationWheelDialSprite;
        gDialImg.color = Color.white;
        gDialImg.raycastTarget = true;

        SandboxRotationWheelHandler gWheelHandler = gDialObj.AddComponent<SandboxRotationWheelHandler>();
        gWheelHandler.Bind(groupDialRect, BeginGroupWheelDrag, UpdateGroupWheelDrag, EndGroupWheelDrag);

        groupKnobRect = BuildWheelKnob(gDialObj.transform);

        groupAngleReadoutLabel = CreateText(gDialObj.transform, "GrpAngleReadout", "0°", 34, FontStyles.Bold, GoldAccent, new Vector2(0f, 8f), new Vector2(124f, 44f));
        groupAngleReadoutLabel.raycastTarget = false;
        TMP_Text gHint = CreateText(gDialObj.transform, "GrpDialHint", "GROUP PIVOT", 13, FontStyles.Bold, MutedTextCol, new Vector2(0f, -24f), new Vector2(120f, 22f));
        gHint.raycastTarget = false;

        Button gMinus = CreatePillButton(groupRotateSubPanelObj.transform, "BtnGrpWheelMinus", "-5°", NavyButtonFill, new Vector2(-214f, 38f), new Vector2(142f, 64f), 25, () => NudgeGroupRotation(-1));
        CreateOutline(gMinus.transform, GoldAccent);
        groupStepMinusLabel = gMinus.GetComponentInChildren<TMP_Text>();
        if (groupStepMinusLabel != null) groupStepMinusLabel.color = GoldAccent;

        Button gPlus = CreatePillButton(groupRotateSubPanelObj.transform, "BtnGrpWheelPlus", "+5°", NavyButtonFill, new Vector2(214f, 38f), new Vector2(142f, 64f), 25, () => NudgeGroupRotation(1));
        CreateOutline(gPlus.transform, GoldAccent);
        groupStepPlusLabel = gPlus.GetComponentInChildren<TMP_Text>();
        if (groupStepPlusLabel != null) groupStepPlusLabel.color = GoldAccent;

        BuildSnapPresetRow(groupRotateSubPanelObj.transform, groupSnapPresetButtons, new Vector2(0f, -104f));
        groupRotateSubPanelObj.SetActive(false);

        // Group Scale Sub-Panel
        groupScaleSubPanelObj = CreateRoundedCard(groupActionBarObj.transform, "GroupScaleSubPanel", NavyPanelDark, Vector2.zero, new Vector2(InspectorWidth - 28f, 114f));
        RectTransform gsRt = groupScaleSubPanelObj.GetComponent<RectTransform>();
        gsRt.anchorMin = new Vector2(0.5f, 0f);
        gsRt.anchorMax = new Vector2(0.5f, 0f);
        gsRt.pivot = new Vector2(0.5f, 0f);
        gsRt.anchoredPosition = new Vector2(0f, 12f);
        CreateOutline(groupScaleSubPanelObj.transform, SubtleGoldBorder);

        CreateText(groupScaleSubPanelObj.transform, "GrpScaleTitle", "GROUP SCALE", 20, FontStyles.Bold, MutedTextCol, new Vector2(-254f, 30f), new Vector2(200f, 32f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        GameObject gPill = CreateRoundedCard(groupScaleSubPanelObj.transform, "GrpScalePill", NavyBg, new Vector2(166f, 30f), new Vector2(118f, 36f));
        CreateOutline(gPill.transform, GoldAccent);
        groupScaleValueLabel = CreateText(gPill.transform, "ValTxt", "1.00×", 21, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(108f, 32f));

        Button gResetBtn = CreatePillButton(groupScaleSubPanelObj.transform, "BtnResetGrpScale", "1×", NavyButtonFill, new Vector2(292f, 30f), new Vector2(96f, 38f), 21, OnGroupScaleResetClicked);
        CreateOutline(gResetBtn.transform, GoldAccent);
        TMP_Text gResetLbl = gResetBtn.GetComponentInChildren<TMP_Text>();
        if (gResetLbl != null) gResetLbl.color = GoldAccent;

        groupScaleSlider = BuildStyledSlider(groupScaleSubPanelObj.transform, "GroupScaleSlider", new Vector2(0f, -22f), new Vector2(692f, 44f), SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale, 1f);
        groupScaleSlider.onValueChanged.AddListener(OnGroupScaleSliderChanged);
        SandboxSliderCommitHook gsHook = groupScaleSlider.gameObject.AddComponent<SandboxSliderCommitHook>();
        gsHook.Bind(OnGroupScaleSliderDragStart, OnGroupScaleSliderDragEnd);

        groupScaleSubPanelObj.SetActive(false);
        groupActionBarObj.SetActive(false);
    }

    // ==================== JSON SAVE / LOAD / EXPORT MODAL ====================

    private void BuildLayoutsModal()
    {
        layoutsModalObj = new GameObject("SandboxLayoutsModal");
        layoutsModalObj.transform.SetParent(sandboxRoot.transform, false);
        RectTransform scrimRect = layoutsModalObj.AddComponent<RectTransform>();
        scrimRect.anchorMin = Vector2.zero;
        scrimRect.anchorMax = Vector2.one;
        scrimRect.offsetMin = Vector2.zero;
        scrimRect.offsetMax = Vector2.zero;

        Image scrimImg = layoutsModalObj.AddComponent<Image>();
        scrimImg.color = new Color(0f, 0f, 0f, 0.72f);
        Button scrimBtn = layoutsModalObj.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(CloseLayoutsModal);

        GameObject cardObj = new GameObject("LayoutsModalCard");
        cardObj.transform.SetParent(layoutsModalObj.transform, false);
        layoutsCardRect = cardObj.AddComponent<RectTransform>();
        layoutsCardRect.anchoredPosition = Vector2.zero;
        layoutsCardRect.sizeDelta = new Vector2(880f, 1140f);

        Image cardImg = cardObj.AddComponent<Image>();
        cardImg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        cardImg.type = Image.Type.Sliced;
        cardImg.color = Color.white;
        cardImg.raycastTarget = true;

        CreateText(cardObj.transform, "ModalTitle", "SANDBOX LAYOUTS & JSON EXPORT", 28, FontStyles.Bold, GoldAccent, new Vector2(-36f, 522f), new Vector2(720f, 48f));

        Button closeBtn = CreatePillButton(cardObj.transform, "BtnCloseLayouts", "X", NavyButtonFill, new Vector2(384f, 522f), new Vector2(58f, 52f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseLayoutsModal();
        });
        CreateOutline(closeBtn.transform, SubtleGoldBorder);

        // Save Current Layout Input + Save Button
        CreateText(cardObj.transform, "SaveHdr", "SAVE CURRENT BOARD", 20, FontStyles.Bold, MutedTextCol, new Vector2(-240f, 452f), new Vector2(340f, 34f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        layoutNameInput = CreateInputField(cardObj.transform, "LayoutNameInput", "Layout name (e.g. S-Curve 6x10)", "", new Vector2(-118f, 392f), new Vector2(580f, 68f));

        Button saveBtn = CreatePillButton(cardObj.transform, "BtnSaveLayout", "Save", GoldAccent, new Vector2(292f, 392f), new Vector2(216f, 68f), 26, OnSaveLayoutClicked);
        TMP_Text saveTxt = saveBtn.GetComponentInChildren<TMP_Text>();
        if (saveTxt != null) saveTxt.color = NavyBg;

        // One-Tap Copy JSON to Clipboard Button
        Button copyJsonBtn = CreatePillButton(cardObj.transform, "BtnCopyLayoutJson", "Copy Board JSON to Clipboard (RoatanBoardView Calibration)", RoatanVisualAssets.DarkTealButton, new Vector2(0f, 304f), new Vector2(800f, 64f), 22, OnCopyJsonClicked);
        CreateOutline(copyJsonBtn.transform, GoldAccent);

        // Saved Layouts Scrollable List
        CreateText(cardObj.transform, "SavedListHdr", "SAVED LAYOUTS", 20, FontStyles.Bold, MutedTextCol, new Vector2(-240f, 236f), new Vector2(340f, 34f))
            .alignment = TextAlignmentOptions.MidlineLeft;

        GameObject listBox = CreateRoundedCard(cardObj.transform, "SavedLayoutsScrollBox", NavyPanelDark, new Vector2(0f, -152f), new Vector2(808f, 732f));
        CreateOutline(listBox.transform, SubtleGoldBorder);

        GameObject vpObj = new GameObject("Viewport");
        vpObj.transform.SetParent(listBox.transform, false);
        RectTransform vpRt = vpObj.AddComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(10f, 10f);
        vpRt.offsetMax = new Vector2(-10f, -10f);
        vpObj.AddComponent<RectMask2D>();
        Image vpHit = vpObj.AddComponent<Image>();
        vpHit.color = Color.clear;

        GameObject contentObj = new GameObject("Content");
        contentObj.transform.SetParent(vpObj.transform, false);
        layoutsListContent = contentObj.AddComponent<RectTransform>();
        layoutsListContent.anchorMin = new Vector2(0f, 1f);
        layoutsListContent.anchorMax = new Vector2(1f, 1f);
        layoutsListContent.pivot = new Vector2(0.5f, 1f);
        layoutsListContent.anchoredPosition = Vector2.zero;

        VerticalLayoutGroup vlg = contentObj.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(6, 6, 6, 6);
        vlg.spacing = 10f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = contentObj.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect sr = listBox.AddComponent<ScrollRect>();
        sr.viewport = vpRt;
        sr.content = layoutsListContent;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Elastic;
        sr.scrollSensitivity = 32f;

        layoutsEmptyStateObj = CreateText(listBox.transform, "EmptyState", "No saved layouts yet.\nEnter a name above and tap Save.", 24, FontStyles.Italic, MutedTextCol, Vector2.zero, new Vector2(720f, 120f)).gameObject;

        layoutsModalObj.SetActive(false);
    }

    private void RebuildSavedLayoutsList()
    {
        for (int i = 0; i < spawnedLayoutRows.Count; i++)
        {
            if (spawnedLayoutRows[i] != null) Destroy(spawnedLayoutRows[i]);
        }
        spawnedLayoutRows.Clear();

        List<SandboxSavedLayoutInfo> items = SandboxLayoutSerializer.ListSavedLayouts();
        if (layoutsEmptyStateObj != null)
        {
            layoutsEmptyStateObj.SetActive(items.Count == 0);
        }

        for (int i = 0; i < items.Count; i++)
        {
            SandboxSavedLayoutInfo info = items[i];
            GameObject row = CreateRoundedCard(layoutsListContent, $"SavedLayoutRow_{i}", NavyButtonFill, Vector2.zero, new Vector2(0f, 96f));
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 96f;
            CreateOutline(row.transform, SubtleGoldBorder);

            TMP_Text nameLbl = CreateText(row.transform, "Name", info.LayoutName, 24, FontStyles.Bold, Color.white, Vector2.zero, Vector2.zero);
            RectTransform nr = nameLbl.GetComponent<RectTransform>();
            nr.anchorMin = new Vector2(0f, 0.5f);
            nr.anchorMax = new Vector2(1f, 1f);
            nr.offsetMin = new Vector2(16f, 2f);
            nr.offsetMax = new Vector2(-278f, -6f);
            nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
            nameLbl.enableWordWrapping = false;
            nameLbl.raycastTarget = false;

            TMP_Text metaLbl = CreateText(row.transform, "Meta", $"{info.TileCount} tiles  •  {info.SavedAtUtc}", 17, FontStyles.Normal, MutedTextCol, Vector2.zero, Vector2.zero);
            RectTransform mr = metaLbl.GetComponent<RectTransform>();
            mr.anchorMin = new Vector2(0f, 0f);
            mr.anchorMax = new Vector2(1f, 0.5f);
            mr.offsetMin = new Vector2(16f, 6f);
            mr.offsetMax = new Vector2(-278f, -2f);
            metaLbl.alignment = TextAlignmentOptions.MidlineLeft;
            metaLbl.enableWordWrapping = false;
            metaLbl.raycastTarget = false;

            string capturedPath = info.FilePath;
            string capturedName = info.LayoutName;

            Button loadBtn = CreatePillButton(row.transform, "BtnLoad", "Load", RoatanVisualAssets.VibrantGreen, Vector2.zero, new Vector2(130f, 58f), 22, () => OnLoadLayoutClicked(capturedPath));
            RectTransform lr = loadBtn.GetComponent<RectTransform>();
            lr.anchorMin = new Vector2(1f, 0.5f);
            lr.anchorMax = new Vector2(1f, 0.5f);
            lr.pivot = new Vector2(1f, 0.5f);
            lr.anchoredPosition = new Vector2(-134f, 0f);

            Button delBtn = CreatePillButton(row.transform, "BtnDelete", "Delete", new Color(0.55f, 0.18f, 0.20f, 1f), Vector2.zero, new Vector2(114f, 58f), 20, () => OnDeleteSavedLayoutClicked(capturedPath, capturedName));
            RectTransform dr = delBtn.GetComponent<RectTransform>();
            dr.anchorMin = new Vector2(1f, 0.5f);
            dr.anchorMax = new Vector2(1f, 0.5f);
            dr.pivot = new Vector2(1f, 0.5f);
            dr.anchoredPosition = new Vector2(-12f, 0f);

            spawnedLayoutRows.Add(row);
        }
    }

    private SandboxLayoutSnapshot BuildCurrentLayoutSnapshot(string layoutName)
    {
        List<SandboxTileData> sortedTiles = new List<SandboxTileData>(tilesById.Values);
        sortedTiles.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        List<SandboxTileData> cloned = new List<SandboxTileData>(sortedTiles.Count);
        for (int i = 0; i < sortedTiles.Count; i++) cloned.Add(sortedTiles[i].Clone());

        return new SandboxLayoutSnapshot
        {
            LayoutName = string.IsNullOrWhiteSpace(layoutName) ? $"Layout {DateTime.UtcNow:MMdd-HHmm}" : layoutName.Trim(),
            SavedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"),
            TableConfig = config.Clone(),
            CameraZoom = currentZoom,
            CameraPan = currentPan,
            Tiles = cloned
        };
    }

    private void ToggleLayoutsModal()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (layoutsModalObj == null) return;
        bool willOpen = !layoutsModalObj.activeSelf;
        if (willOpen)
        {
            CloseSettingsPopover();
            SelectTile(null);
            RebuildSavedLayoutsList();
            layoutsModalObj.transform.SetAsLastSibling();
            if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        }
        layoutsModalObj.SetActive(willOpen);
        RefreshToolbarActiveHighlights();
    }

    private void CloseLayoutsModal()
    {
        if (layoutsModalObj != null && layoutsModalObj.activeSelf)
        {
            layoutsModalObj.SetActive(false);
            RefreshToolbarActiveHighlights();
        }
    }

    private void OnSaveLayoutClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        string desiredName = layoutNameInput != null ? layoutNameInput.text.Trim() : string.Empty;
        SandboxLayoutSnapshot snapshot = BuildCurrentLayoutSnapshot(desiredName);
        if (SandboxLayoutSerializer.SaveLayout(snapshot, out _, out string err))
        {
            if (layoutNameInput != null) layoutNameInput.text = string.Empty;
            RebuildSavedLayoutsList();
            ShowToast($"Saved layout \"{snapshot.LayoutName}\" ({snapshot.Tiles.Count} tiles)");
        }
        else
        {
            ShowToast($"Save failed: {err}");
        }
    }

    private void OnCopyJsonClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        string desiredName = layoutNameInput != null && !string.IsNullOrWhiteSpace(layoutNameInput.text)
            ? layoutNameInput.text.Trim()
            : $"Sandbox_{tilesById.Count}Tiles";
        SandboxLayoutSnapshot snapshot = BuildCurrentLayoutSnapshot(desiredName);
        SandboxLayoutSerializer.CopySnapshotJsonToClipboard(snapshot);
        ShowToast($"Copied JSON to clipboard ({snapshot.Tiles.Count} tiles • Zoom {Mathf.RoundToInt(snapshot.CameraZoom * 100f)}%)");
    }

    private void OnLoadLayoutClicked(string filePath)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!SandboxLayoutSerializer.TryLoadLayout(filePath, out SandboxLayoutSnapshot loaded, out string err))
        {
            ShowToast($"Load failed: {err}");
            return;
        }

        List<SandboxTileData> prevTiles = new List<SandboxTileData>(tilesById.Values);
        SandboxTableConfig prevConfig = config.Clone();
        SandboxTableConfig loadedConfig = loaded.TableConfig != null ? loaded.TableConfig.Clone() : config.Clone();
        // Preserve user UI toggles when loading a layout
        loadedConfig.ShowIconLabels = config.ShowIconLabels;
        loadedConfig.ShowMetricsHud = config.ShowMetricsHud;

        commandStack.ExecuteCommand(new BulkSpawnCommand(
            this,
            prevTiles,
            loaded.Tiles,
            prevConfig,
            loadedConfig,
            $"Load Layout '{loaded.LayoutName}'"));

        targetZoom = Mathf.Clamp(loaded.CameraZoom > 0.05f ? loaded.CameraZoom : 1f, MinZoom, MaxZoom);
        targetPan = loaded.CameraPan;
        ClampTargetPan();

        CloseLayoutsModal();
        ShowToast($"Loaded \"{loaded.LayoutName}\" ({loaded.Tiles.Count} tiles)");
    }

    private void OnDeleteSavedLayoutClicked(string filePath, string layoutName)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (SandboxLayoutSerializer.DeleteLayout(filePath, out string err))
        {
            RebuildSavedLayoutsList();
            ShowToast($"Deleted \"{layoutName}\"");
        }
        else
        {
            ShowToast($"Delete failed: {err}");
        }
    }

    // ==================== QUICK-FILL PRESETS ====================

    private void OnSpawnAll28PresetClicked()
    {
        RoatanSoundFX.Instance?.PlayTilePlace();
        CloseSettingsPopover();
        SetMultiSelectMode(false);
        SelectTile(null);

        List<SandboxTileData> existing = new List<SandboxTileData>(tilesById.Values);
        List<SandboxTileData> spawned = new List<SandboxTileData>(28);

        float s = config.GlobalTileScale;
        float colStep = (BaseTileW + 24f) * s;
        float rowStep = (BaseTileH + 24f) * s;
        const int cols = 7;
        const int rows = 4;

        int idx = 0;
        for (int a = 0; a <= 6; a++)
        {
            for (int b = a; b <= 6; b++)
            {
                int col = idx % cols;
                int row = idx / cols;
                float x = (col - (cols - 1) * 0.5f) * colStep;
                float y = ((rows - 1) * 0.5f - row) * rowStep;

                spawned.Add(new SandboxTileData(
                    id: Guid.NewGuid().ToString("N"),
                    pipA: a,
                    pipB: b,
                    position: new Vector2(x, y),
                    angleDegrees: 0f,
                    scale: 1f,
                    isFaceDown: false,
                    isLocked: false,
                    zOrder: ++nextZOrder));
                idx++;
            }
        }

        commandStack.ExecuteCommand(new BulkSpawnCommand(this, existing, spawned, description: "Spawn All 28 (Grid)"));
        RecenterCamera(playSound: false, immediate: false);
        ShowToast("Spawned all 28 domino tiles");
    }

    private void OnAutoLayoutSCurveClicked()
    {
        RoatanSoundFX.Instance?.PlayTilePlace();
        CloseSettingsPopover();
        SetMultiSelectMode(false);
        SelectTile(null);

        List<SandboxTileData> existing = new List<SandboxTileData>(tilesById.Values);
        List<SandboxTileData> tiles = BuildCompactSCurve28Tiles();

        commandStack.ExecuteCommand(new BulkSpawnCommand(this, existing, tiles, description: "Auto-Layout S-Curve (6-Tile Runs)"));
        RecenterCamera(playSound: false, immediate: false);
        ShowToast("Auto-Layout S-Curve (6-Tile Runs • 28 tiles)");
    }

    /// <summary>
    /// Builds a clean 28-tile S-shaped domino snake capping horizontal runs at 6 tiles
    /// with 90-degree vertical turn bridges and opposite open ends, centered at (0, 0).
    /// </summary>
    private List<SandboxTileData> BuildCompactSCurve28Tiles()
    {
        List<Vector2Int> deck = new List<Vector2Int>(28);
        for (int a = 6; a >= 0; a--)
        {
            for (int b = a; b >= 0; b--)
            {
                deck.Add(new Vector2Int(a, b));
            }
        }

        float s = config.GlobalTileScale;
        float w = BaseTileW * s;
        float h = BaseTileH * s;
        float gap = 4f * s;
        const int maxHorizRun = 6;

        List<SandboxTileData> result = new List<SandboxTileData>(28);
        Vector2 cursor = Vector2.zero;
        int dir = 1; // +1 right, -1 left
        int runCount = 0;

        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;

        for (int i = 0; i < deck.Count; i++)
        {
            Vector2Int pips = deck[i];
            Vector2 pos;
            float angle;

            if (runCount < maxHorizRun)
            {
                // Horizontal tile along current row (angle 90 deg = horizontal)
                pos = cursor;
                angle = dir > 0 ? 90f : 270f;
                runCount++;

                if (runCount < maxHorizRun)
                {
                    cursor = new Vector2(pos.x + dir * (h + gap), pos.y);
                }
                else
                {
                    // Next tile is the 90-degree downward turn bridge flush with outer edge
                    cursor = new Vector2(
                        pos.x + dir * (h * 0.5f - w * 0.5f),
                        pos.y - (w * 0.5f + h * 0.5f + gap));
                }
            }
            else
            {
                // Vertical 90-degree turn bridge going down
                pos = cursor;
                angle = 0f;
                dir = -dir;
                runCount = 0;

                // First horizontal tile of the reversed row sits cleanly underneath with outer edge flush
                cursor = new Vector2(
                    pos.x + dir * (h * 0.5f - w * 0.5f),
                    pos.y - (h * 0.5f + w * 0.5f + gap));
            }

            result.Add(new SandboxTileData(
                id: Guid.NewGuid().ToString("N"),
                pipA: pips.x,
                pipB: pips.y,
                position: pos,
                angleDegrees: angle,
                scale: 1f,
                isFaceDown: false,
                isLocked: false,
                zOrder: ++nextZOrder));

            minX = Mathf.Min(minX, pos.x);
            maxX = Mathf.Max(maxX, pos.x);
            minY = Mathf.Min(minY, pos.y);
            maxY = Mathf.Max(maxY, pos.y);
        }

        // Center the entire S-curve cleanly around (0, 0)
        Vector2 offset = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        for (int i = 0; i < result.Count; i++)
        {
            result[i].Position -= offset;
        }

        return result;
    }

    // ==================== TOAST, SLIDER, TRAY & DRAG GHOST ====================

    private void BuildToastBanner()
    {
        toastObj = CreateRoundedCard(sandboxRoot.transform, "SandboxToastBanner", NavyBg, Vector2.zero, new Vector2(640f, 52f));
        RectTransform rt = toastObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -152f);

        Image bg = toastObj.GetComponent<Image>();
        bg.raycastTarget = false;
        CreateOutline(toastObj.transform, GoldAccent);

        toastCanvasGroup = toastObj.AddComponent<CanvasGroup>();
        toastCanvasGroup.blocksRaycasts = false;
        toastCanvasGroup.interactable = false;

        toastLabel = CreateText(toastObj.transform, "ToastText", "", 20, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(610f, 40f));
        toastLabel.enableAutoSizing = true;
        toastLabel.fontSizeMin = 14f;
        toastLabel.fontSizeMax = 20f;
        toastLabel.raycastTarget = false;
        toastObj.SetActive(false);
    }

    private void ShowToast(string message, float duration = 2.2f)
    {
        if (toastObj == null || toastLabel == null) return;
        toastLabel.text = message;
        toastTimer = duration;
        toastCanvasGroup.alpha = 1f;
        toastObj.transform.SetAsLastSibling();
        toastObj.SetActive(true);
    }

    private Slider BuildStyledSlider(Transform parent, string name, Vector2 pos, Vector2 size, float minVal, float maxVal, float initialVal)
    {
        GameObject sliderObj = new GameObject(name);
        sliderObj.transform.SetParent(parent, false);
        RectTransform sRect = sliderObj.AddComponent<RectTransform>();
        sRect.anchoredPosition = pos;
        sRect.sizeDelta = size;

        GameObject bgObj = new GameObject("Background");
        bgObj.transform.SetParent(sliderObj.transform, false);
        RectTransform bgRect = bgObj.AddComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0f, 0.5f);
        bgRect.anchorMax = new Vector2(1f, 0.5f);
        bgRect.pivot = new Vector2(0.5f, 0.5f);
        bgRect.sizeDelta = new Vector2(0f, 14f);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.sprite = RoatanVisualAssets.RoundedCardSprite;
        bgImg.type = Image.Type.Sliced;
        bgImg.color = new Color(0.06f, 0.14f, 0.22f, 1f);

        GameObject fillArea = new GameObject("FillArea");
        fillArea.transform.SetParent(sliderObj.transform, false);
        RectTransform faRect = fillArea.AddComponent<RectTransform>();
        faRect.anchorMin = new Vector2(0f, 0.5f);
        faRect.anchorMax = new Vector2(1f, 0.5f);
        faRect.sizeDelta = new Vector2(-24f, 14f);

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fillObj.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.sprite = RoatanVisualAssets.RoundedCardSprite;
        fillImg.type = Image.Type.Sliced;
        fillImg.color = GoldAccent;

        GameObject handleArea = new GameObject("HandleSlideArea");
        handleArea.transform.SetParent(sliderObj.transform, false);
        RectTransform haRect = handleArea.AddComponent<RectTransform>();
        haRect.anchorMin = Vector2.zero;
        haRect.anchorMax = Vector2.one;
        haRect.offsetMin = new Vector2(18f, 0f);
        haRect.offsetMax = new Vector2(-18f, 0f);

        GameObject handleObj = new GameObject("Handle");
        handleObj.transform.SetParent(handleArea.transform, false);
        RectTransform hRect = handleObj.AddComponent<RectTransform>();
        hRect.sizeDelta = new Vector2(36f, 36f);
        Image hImg = handleObj.AddComponent<Image>();
        hImg.sprite = RoatanVisualAssets.CircleSprite;
        hImg.color = GoldAccent;

        GameObject hRing = new GameObject("Ring");
        hRing.transform.SetParent(handleObj.transform, false);
        RectTransform hrRect = hRing.AddComponent<RectTransform>();
        hrRect.anchorMin = Vector2.zero;
        hrRect.anchorMax = Vector2.one;
        hrRect.offsetMin = Vector2.zero;
        hrRect.offsetMax = Vector2.zero;
        Image hrImg = hRing.AddComponent<Image>();
        hrImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        hrImg.color = Color.white;
        hrImg.raycastTarget = false;

        Slider slider = sliderObj.AddComponent<Slider>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.fillRect = fillRect;
        slider.handleRect = hRect;
        slider.targetGraphic = hImg;
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.wholeNumbers = false;
        slider.value = Mathf.Clamp(initialVal, minVal, maxVal);
        return slider;
    }

    private void BuildBottomTileTray()
    {
        GameObject trayObj = new GameObject("SandboxTileTray");
        trayObj.transform.SetParent(sandboxRoot.transform, false);
        trayPanelRect = trayObj.AddComponent<RectTransform>();
        trayPanelRect.anchorMin = new Vector2(0f, 0f);
        trayPanelRect.anchorMax = new Vector2(1f, 0f);
        trayPanelRect.pivot = new Vector2(0.5f, 0f);
        trayPanelRect.anchoredPosition = new Vector2(0f, 6f);
        trayPanelRect.sizeDelta = new Vector2(-12f, TrayHeaderHeight + TrayBodyExpandedHeight);

        Image trayBg = trayObj.AddComponent<Image>();
        trayBg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        trayBg.type = Image.Type.Sliced;
        trayBg.color = Color.white;
        trayBg.raycastTarget = true;

        GameObject headerObj = new GameObject("TrayHeader");
        headerObj.transform.SetParent(trayObj.transform, false);
        RectTransform headerRect = headerObj.AddComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = Vector2.zero;
        headerRect.sizeDelta = new Vector2(0f, TrayHeaderHeight);

        Button collapseBtn = CreatePillButton(headerObj.transform, "BtnToggleTray", "", NavyButtonFill, Vector2.zero, Vector2.zero, 22, ToggleTrayExpanded);
        RectTransform cbRect = collapseBtn.GetComponent<RectTransform>();
        cbRect.anchorMin = new Vector2(0f, 0.5f);
        cbRect.anchorMax = new Vector2(0f, 0.5f);
        cbRect.pivot = new Vector2(0f, 0.5f);
        cbRect.anchoredPosition = new Vector2(14f, 0f);
        cbRect.sizeDelta = new Vector2(468f, 48f);
        CreateOutline(collapseBtn.transform, SubtleGoldBorder);

        trayCollapseChevronLabel = CreateText(collapseBtn.transform, "Chevron", "▼", 22, FontStyles.Bold, GoldAccent, new Vector2(-204f, 0f), new Vector2(38f, 36f));
        trayCollapseChevronLabel.raycastTarget = false;
        TMP_Text trayTitle = CreateText(collapseBtn.transform, "Title", "28-TILE TRAY", 23, FontStyles.Bold, Color.white, new Vector2(-56f, 0f), new Vector2(224f, 36f));
        trayTitle.alignment = TextAlignmentOptions.MidlineLeft;
        trayTitle.raycastTarget = false;

        GameObject countPill = CreateRoundedCard(collapseBtn.transform, "CountPill", NavyPanelDark, new Vector2(150f, 0f), new Vector2(132f, 34f));
        countPill.GetComponent<Image>().raycastTarget = false;
        trayCountBadgeLabel = CreateText(countPill.transform, "CountTxt", "28 left", 19, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(124f, 30f));
        trayCountBadgeLabel.raycastTarget = false;

        Button spawnerBtn = CreatePillButton(headerObj.transform, "BtnSpawnerMode", "", NavyButtonFill, Vector2.zero, Vector2.zero, 21, OnToggleSpawnerModeClicked);
        RectTransform sbRect = spawnerBtn.GetComponent<RectTransform>();
        sbRect.anchorMin = new Vector2(1f, 0.5f);
        sbRect.anchorMax = new Vector2(1f, 0.5f);
        sbRect.pivot = new Vector2(1f, 0.5f);
        sbRect.anchoredPosition = new Vector2(-14f, 0f);
        sbRect.sizeDelta = new Vector2(360f, 48f);
        spawnerModePillBg = spawnerBtn.GetComponent<Image>();
        spawnerModePillOutline = CreateOutline(spawnerBtn.transform, GoldAccent);
        spawnerModePillLabel = CreateText(spawnerBtn.transform, "SpawnerTxt", "Deck: UNIQUE (28)", 21, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(340f, 38f));
        spawnerModePillLabel.raycastTarget = false;

        trayBodyObj = new GameObject("TrayScrollBody");
        trayBodyObj.transform.SetParent(trayObj.transform, false);
        RectTransform bodyRect = trayBodyObj.AddComponent<RectTransform>();
        bodyRect.anchorMin = new Vector2(0f, 0f);
        bodyRect.anchorMax = new Vector2(1f, 1f);
        bodyRect.offsetMin = new Vector2(10f, 10f);
        bodyRect.offsetMax = new Vector2(-10f, -TrayHeaderHeight);

        Image bodyBg = trayBodyObj.AddComponent<Image>();
        bodyBg.sprite = RoatanVisualAssets.RoundedCardSprite;
        bodyBg.type = Image.Type.Sliced;
        bodyBg.color = NavyPanelDark;

        GameObject viewportObj = new GameObject("TrayViewport");
        viewportObj.transform.SetParent(trayBodyObj.transform, false);
        RectTransform vpRect = viewportObj.AddComponent<RectTransform>();
        vpRect.anchorMin = Vector2.zero;
        vpRect.anchorMax = Vector2.one;
        vpRect.offsetMin = new Vector2(6f, 6f);
        vpRect.offsetMax = new Vector2(-6f, -6f);
        viewportObj.AddComponent<RectMask2D>();
        Image vpHit = viewportObj.AddComponent<Image>();
        vpHit.color = Color.clear;

        GameObject contentObj = new GameObject("TrayGridContent");
        contentObj.transform.SetParent(viewportObj.transform, false);
        RectTransform contentRect = contentObj.AddComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 0.5f);
        contentRect.anchorMax = new Vector2(0f, 0.5f);
        contentRect.pivot = new Vector2(0f, 0.5f);
        contentRect.anchoredPosition = Vector2.zero;

        GridLayoutGroup grid = contentObj.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(74f, 130f);
        grid.spacing = new Vector2(12f, 10f);
        grid.padding = new RectOffset(10, 10, 6, 6);
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.MiddleLeft;
        grid.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        grid.constraintCount = 2;

        ContentSizeFitter fitter = contentObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        trayScrollRect = trayBodyObj.AddComponent<ScrollRect>();
        trayScrollRect.viewport = vpRect;
        trayScrollRect.content = contentRect;
        trayScrollRect.horizontal = true;
        trayScrollRect.vertical = false;
        trayScrollRect.movementType = ScrollRect.MovementType.Elastic;
        trayScrollRect.elasticity = 0.08f;
        trayScrollRect.inertia = true;
        trayScrollRect.decelerationRate = 0.12f;
        trayScrollRect.scrollSensitivity = 30f;

        traySlots.Clear();
        for (int a = 0; a <= 6; a++)
        {
            for (int b = a; b <= 6; b++)
            {
                BuildTrayTileSlot(contentObj.transform, a, b);
            }
        }
    }

    private void BuildTrayTileSlot(Transform parent, int pipA, int pipB)
    {
        GameObject slotObj = new GameObject($"TrayTile_{pipA}_{pipB}");
        slotObj.transform.SetParent(parent, false);
        slotObj.AddComponent<RectTransform>();

        CanvasGroup cg = slotObj.AddComponent<CanvasGroup>();
        cg.alpha = 1f;

        Image slotBg = slotObj.AddComponent<Image>();
        slotBg.sprite = RoatanVisualAssets.RoundedCardSprite;
        slotBg.type = Image.Type.Sliced;
        slotBg.color = new Color(0.08f, 0.17f, 0.27f, 0.88f);

        GameObject tileObj = new GameObject("DominoFace");
        tileObj.transform.SetParent(slotObj.transform, false);
        RectTransform tileRect = tileObj.AddComponent<RectTransform>();
        tileRect.anchorMin = new Vector2(0.5f, 0.5f);
        tileRect.anchorMax = new Vector2(0.5f, 0.5f);
        tileRect.pivot = new Vector2(0.5f, 0.5f);
        tileRect.anchoredPosition = Vector2.zero;
        tileRect.sizeDelta = new Vector2(58f, 116f);

        Image tileImg = tileObj.AddComponent<Image>();
        tileImg.sprite = RoatanVisualAssets.GetDominoSprite(pipA, pipB);
        tileImg.preserveAspect = true;
        tileImg.color = Color.white;
        tileImg.raycastTarget = false;

        GameObject badgeObj = CreateRoundedCard(slotObj.transform, "CountBadge", NavyBg, Vector2.zero, new Vector2(36f, 24f));
        RectTransform bRect = badgeObj.GetComponent<RectTransform>();
        bRect.anchorMin = new Vector2(1f, 1f);
        bRect.anchorMax = new Vector2(1f, 1f);
        bRect.pivot = new Vector2(1f, 1f);
        bRect.anchoredPosition = new Vector2(-2f, -2f);
        badgeObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(badgeObj.transform, GoldAccent);
        TMP_Text bTxt = CreateText(badgeObj.transform, "Txt", "×1", 14, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(34f, 22f));
        bTxt.raycastTarget = false;
        badgeObj.SetActive(false);

        SandboxTrayTileHandler handler = slotObj.AddComponent<SandboxTrayTileHandler>();
        handler.Bind(this, trayScrollRect, pipA, pipB);

        traySlots.Add(new TraySlotRef
        {
            PipA = pipA,
            PipB = pipB,
            CanonicalKey = SandboxTileData.GetCanonicalDeckKey(pipA, pipB),
            Root = slotObj,
            TileImg = tileImg,
            CanvasGroup = cg,
            CountBadgeObj = badgeObj,
            CountBadgeLabel = bTxt,
            InputHandler = handler
        });
    }

    private void BuildDragGhostLayer()
    {
        GameObject ghostLayerObj = new GameObject("SandboxDragGhostLayer");
        ghostLayerObj.transform.SetParent(sandboxRoot.transform, false);
        dragGhostLayer = ghostLayerObj.AddComponent<RectTransform>();
        dragGhostLayer.anchorMin = Vector2.zero;
        dragGhostLayer.anchorMax = Vector2.one;
        dragGhostLayer.offsetMin = Vector2.zero;
        dragGhostLayer.offsetMax = Vector2.zero;

        dragGhostObj = new GameObject("DragGhostTile");
        dragGhostObj.transform.SetParent(dragGhostLayer, false);
        dragGhostRect = dragGhostObj.AddComponent<RectTransform>();
        dragGhostRect.anchorMin = new Vector2(0.5f, 0.5f);
        dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
        dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
        dragGhostRect.sizeDelta = new Vector2(BaseTileW, BaseTileH);

        GameObject shObj = new GameObject("Shadow");
        shObj.transform.SetParent(dragGhostObj.transform, false);
        RectTransform shRt = shObj.AddComponent<RectTransform>();
        shRt.anchorMin = Vector2.zero;
        shRt.anchorMax = Vector2.one;
        shRt.offsetMin = new Vector2(6f, -10f);
        shRt.offsetMax = new Vector2(6f, -10f);
        dragGhostShadowImg = shObj.AddComponent<Image>();
        dragGhostShadowImg.color = new Color(0f, 0f, 0f, 0.40f);
        dragGhostShadowImg.raycastTarget = false;

        GameObject faceObj = new GameObject("Face");
        faceObj.transform.SetParent(dragGhostObj.transform, false);
        RectTransform fRt = faceObj.AddComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;
        dragGhostFaceImg = faceObj.AddComponent<Image>();
        dragGhostFaceImg.color = new Color(1f, 1f, 1f, 0.92f);
        dragGhostFaceImg.raycastTarget = false;

        dragGhostObj.SetActive(false);
    }

    // ==================== TOOLBAR & SETTINGS ACTIONS ====================

    private void OnExitClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        HideSandbox();
        onExitRequested?.Invoke();
    }

    private void OnUndoClicked()
    {
        if (commandStack == null || !commandStack.CanUndo) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.Undo();
    }

    private void OnRedoClicked()
    {
        if (commandStack == null || !commandStack.CanRedo) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.Redo();
    }

    private void OnToggleMultiSelectClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        SetMultiSelectMode(!multiSelectMode);
        if (multiSelectMode)
        {
            ShowToast("Multi-Select ON • Tap tiles or drag marquee box");
        }
    }

    private void SetMultiSelectMode(bool enabled)
    {
        multiSelectMode = enabled;
        HideMarqueeBox();

        if (enabled)
        {
            CloseSettingsPopover();
            CloseLayoutsModal();
            if (!string.IsNullOrEmpty(selectedTileId) &&
                tilesById.TryGetValue(selectedTileId, out SandboxTileData sel) &&
                !sel.IsLocked)
            {
                multiSelectedIds.Add(selectedTileId);
            }
        }
        else
        {
            multiSelectedIds.Clear();
            activeGroupSubPanel = GroupSubPanel.None;
            isDraggingGroupWheel = false;
        }

        RefreshSelectionOverlays();
        RefreshToolbarActiveHighlights();
    }

    private void OnToggleMagnetSnapClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.MagnetSnapEnabled = !config.MagnetSnapEnabled;
        SandboxTableConfig.SaveMagnetSnapPref(config.MagnetSnapEnabled);
        if (!config.MagnetSnapEnabled) HideSnapPreview();
        RefreshToolbarActiveHighlights();
        ShowToast(config.MagnetSnapEnabled ? "Magnet Snap ON" : "Magnet Snap OFF", 1.5f);
    }

    private void OnToggleGhostHudClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.ShowMatchHudGhost = !config.ShowMatchHudGhost;
        SandboxTableConfig.SaveShowMatchHudGhostPref(config.ShowMatchHudGhost);
        if (matchHudGhostObj != null) matchHudGhostObj.SetActive(config.ShowMatchHudGhost);
        RefreshToolbarActiveHighlights();
        ShowToast(config.ShowMatchHudGhost ? "Match HUD Ghost Overlay ON" : "Match HUD Ghost Overlay OFF", 1.5f);
    }

    private void OnToggleMetricsHudClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.ShowMetricsHud = !config.ShowMetricsHud;
        SandboxTableConfig.SaveShowMetricsHudPref(config.ShowMetricsHud);
        SyncSettingsPopoverUI();
        UpdateMetricsHud(force: true);
    }

    private void ToggleSettingsPopover()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (settingsPopoverObj == null) return;
        bool willOpen = !settingsPopoverObj.activeSelf;
        settingsPopoverObj.SetActive(willOpen);
        if (willOpen)
        {
            CloseLayoutsModal();
            SelectTile(null);
            settingsPopoverObj.transform.SetAsLastSibling();
            SyncSettingsPopoverUI();
        }
        RefreshToolbarActiveHighlights();
    }

    private void CloseSettingsPopover()
    {
        if (settingsPopoverObj != null && settingsPopoverObj.activeSelf)
        {
            settingsPopoverObj.SetActive(false);
            RefreshToolbarActiveHighlights();
        }
    }

    private void OnGridToggleClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        SandboxTableConfig next = config.Clone();
        next.ShowGrid = !next.ShowGrid;
        CommitTableConfigChange(config.Clone(), next);
    }

    private void OnClearTableClicked()
    {
        if (tilesById.Count == 0) return;
        RoatanSoundFX.Instance?.PlayTap();
        List<SandboxTileData> snapshot = new List<SandboxTileData>(tilesById.Values);
        commandStack.ExecuteCommand(new ClearTableCommand(this, snapshot));
    }

    private void OnToggleIconLabelsClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.ShowIconLabels = !config.ShowIconLabels;
        SandboxTableConfig.SaveShowIconLabelsPref(config.ShowIconLabels);
        ApplyToolbarLabelMode(config.ShowIconLabels);
        RefreshSelectionOverlays();
    }

    private void SetTableMode(SandboxTableMode mode)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (config.Mode == mode) return;
        SandboxTableConfig next = config.Clone();
        next.Mode = mode;
        CommitTableConfigChange(config.Clone(), next);
    }

    private void SelectStaticPreset(Vector2 presetSize)
    {
        RoatanSoundFX.Instance?.PlayTap();
        SandboxTableConfig next = config.Clone();
        next.Mode = SandboxTableMode.Static;
        next.StaticSizeTileUnits = presetSize;
        if (config.ValueEquals(next)) return;
        CommitTableConfigChange(config.Clone(), next);
    }

    private void OnGlobalScaleSliderDragStart()
    {
        sliderDragStartConfig = config.Clone();
    }

    private void OnGlobalScaleSliderChanged(float value)
    {
        if (suppressSliderCallback) return;
        float clamped = Mathf.Clamp(Mathf.Round(value * 20f) / 20f, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
        config.GlobalTileScale = clamped;
        if (globalScaleValueLabel != null)
        {
            globalScaleValueLabel.text = $"{clamped:0.00}×";
        }
        RefreshAllTileVisualTransforms();
        UpdateMetricsHud(force: true);
    }

    private void OnGlobalScaleSliderDragEnd()
    {
        if (sliderDragStartConfig == null) return;
        SandboxTableConfig before = sliderDragStartConfig;
        sliderDragStartConfig = null;
        SandboxTableConfig after = config.Clone();
        if (!before.ValueEquals(after))
        {
            commandStack.ExecuteCommand(new UpdateTableConfigCommand(this, before, after));
        }
    }

    private void OnToggleSpawnerModeClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        SandboxTableConfig next = config.Clone();
        next.InfiniteSpawner = !next.InfiniteSpawner;
        CommitTableConfigChange(config.Clone(), next);
    }

    private void ToggleTrayExpanded()
    {
        RoatanSoundFX.Instance?.PlayTap();
        trayExpanded = !trayExpanded;
        if (trayBodyObj != null) trayBodyObj.SetActive(trayExpanded);
        if (trayPanelRect != null)
        {
            trayPanelRect.sizeDelta = new Vector2(-12f, trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight);
        }
        if (trayCollapseChevronLabel != null)
        {
            trayCollapseChevronLabel.text = trayExpanded ? "▼" : "▲";
        }
        PositionTileInspector();
        PositionGroupActionBar();
        RecenterCamera(playSound: false, immediate: false);
    }

    private void CommitTableConfigChange(SandboxTableConfig before, SandboxTableConfig after)
    {
        if (before.ValueEquals(after)) return;
        commandStack.ExecuteCommand(new UpdateTableConfigCommand(this, before, after));
    }

    // ==================== SINGLE-TILE INSPECTOR & WHEEL ACTIONS ====================

    private void OnInspectorRotateClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        RoatanSoundFX.Instance?.PlayTap();
        activeInspectorSubPanel = activeInspectorSubPanel == InspectorSubPanel.Rotate
            ? InspectorSubPanel.None
            : InspectorSubPanel.Rotate;
        RefreshTileInspector();
    }

    private void OnInspectorScaleClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        RoatanSoundFX.Instance?.PlayTap();
        activeInspectorSubPanel = activeInspectorSubPanel == InspectorSubPanel.Scale
            ? InspectorSubPanel.None
            : InspectorSubPanel.Scale;
        RefreshTileInspector();
    }

    private void OnInspectorFlipClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.ExecuteCommand(new FlipTileCommand(this, tile.Id, tile.IsFaceDown, !tile.IsFaceDown));
    }

    private void OnInspectorDuplicateClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile)) return;
        RoatanSoundFX.Instance?.PlayTilePlace();

        SandboxTileData clone = tile.Clone();
        clone.Id = Guid.NewGuid().ToString("N");
        clone.Position = tile.Position + new Vector2(36f, -36f);
        clone.IsLocked = false;
        clone.ZOrder = ++nextZOrder;

        commandStack.ExecuteCommand(new DuplicateTileCommand(this, clone));
        SelectTile(clone.Id);

        if (!config.InfiniteSpawner)
        {
            ShowToast($"Cloned [{clone.PipA}|{clone.PipB}] • Extra copy in Unique Deck");
        }
    }

    private void OnInspectorLockToggleClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile)) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.ExecuteCommand(new LockTileCommand(this, tile.Id, tile.IsLocked, !tile.IsLocked));
    }

    private void OnInspectorBringFrontClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile)) return;
        int maxOtherZ = int.MinValue;
        foreach (SandboxTileData other in tilesById.Values)
        {
            if (other.Id != tile.Id && other.ZOrder > maxOtherZ) maxOtherZ = other.ZOrder;
        }
        if (maxOtherZ == int.MinValue || tile.ZOrder > maxOtherZ)
        {
            RoatanSoundFX.Instance?.PlayTap();
            return;
        }
        RoatanSoundFX.Instance?.PlayTap();
        int newZ = Mathf.Max(maxOtherZ + 1, ++nextZOrder);
        commandStack.ExecuteCommand(new ReorderTileCommand(this, tile.Id, tile.ZOrder, newZ));
    }

    private void OnInspectorSendBackClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile)) return;
        int minOtherZ = int.MaxValue;
        foreach (SandboxTileData other in tilesById.Values)
        {
            if (other.Id != tile.Id && other.ZOrder < minOtherZ) minOtherZ = other.ZOrder;
        }
        if (minOtherZ == int.MaxValue || tile.ZOrder < minOtherZ)
        {
            RoatanSoundFX.Instance?.PlayTap();
            return;
        }
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.ExecuteCommand(new ReorderTileCommand(this, tile.Id, tile.ZOrder, minOtherZ - 1));
    }

    private void OnInspectorDeleteClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.ExecuteCommand(new DeleteTileCommand(this, tile));
    }

    private void OnTileScaleSliderDragStart()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked)
        {
            tileScaleDragTileId = null;
            return;
        }
        tileScaleDragTileId = tile.Id;
        tileScaleDragStartValue = tile.Scale;
    }

    private void OnTileScaleSliderChanged(float value)
    {
        if (suppressTileScaleSliderCallback) return;
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;

        float clamped = Mathf.Clamp(Mathf.Round(value * 20f) / 20f, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
        tile.Scale = clamped;
        CreateOrUpdateTileVisual(tile);
        SyncTileScaleSubPanelUI(tile);
        SyncInspectorHeaderText(tile);
        UpdateMetricsHud(force: false);
    }

    private void OnTileScaleSliderDragEnd()
    {
        if (string.IsNullOrEmpty(tileScaleDragTileId)) return;
        string id = tileScaleDragTileId;
        float startScale = tileScaleDragStartValue;
        tileScaleDragTileId = null;

        if (!tilesById.TryGetValue(id, out SandboxTileData tile) || tile.IsLocked) return;
        float finalScale = tile.Scale;
        if (!Mathf.Approximately(startScale, finalScale))
        {
            commandStack.ExecuteCommand(new ScaleTileCommand(this, id, startScale, finalScale));
        }
    }

    private void OnTileScaleResetClicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        RoatanSoundFX.Instance?.PlayTap();
        if (Mathf.Approximately(tile.Scale, 1f)) return;
        commandStack.ExecuteCommand(new ScaleTileCommand(this, tile.Id, tile.Scale, 1f));
    }

    private void SetRotationSnapDegrees(float degrees)
    {
        float clamped = Mathf.Clamp(Mathf.Round(degrees), SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        RoatanSoundFX.Instance?.PlayTap();
        config.RotationSnapDegrees = clamped;
        SandboxTableConfig.SaveRotationSnapDegreesPref(clamped);
        SyncRotationWheelSnapUI();
    }

    private void AdjustCustomSnapStep(float delta)
    {
        float next = Mathf.Clamp(Mathf.Round(config.RotationSnapDegrees + delta), SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        if (Mathf.Approximately(next, config.RotationSnapDegrees)) return;
        RoatanSoundFX.Instance?.PlayPipTick();
        config.RotationSnapDegrees = next;
        SandboxTableConfig.SaveRotationSnapDegreesPref(next);
        SyncRotationWheelSnapUI();
    }

    private void NudgeSelectedTileRotation(int direction)
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        float step = Mathf.Clamp(config.RotationSnapDegrees, SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        float oldAngle = tile.AngleDegrees;
        float newAngle = SandboxTileData.NormalizeAngle(oldAngle + direction * step);
        if (newAngle >= 359.99f) newAngle = 0f;

        RoatanGameSettings.TriggerHapticFeedback(heavy: false);
        RoatanSoundFX.Instance?.PlayPipTick();
        commandStack.ExecuteCommand(new RotateTileCommand(this, tile.Id, oldAngle, newAngle));
    }

    private bool BeginRotationWheelDrag(Vector2 localDialPoint)
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return false;
        isDraggingRotationWheel = true;
        wheelDragStartAngle = tile.AngleDegrees;
        lastSnappedWheelAngle = tile.AngleDegrees;
        UpdateRotationWheelDrag(localDialPoint);
        return true;
    }

    private void UpdateRotationWheelDrag(Vector2 localDialPoint)
    {
        if (!isDraggingRotationWheel || !TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        if (localDialPoint.sqrMagnitude < 16f) return;

        float rawCompassDeg = Mathf.Atan2(localDialPoint.x, localDialPoint.y) * Mathf.Rad2Deg;
        if (rawCompassDeg < 0f) rawCompassDeg += 360f;

        float step = Mathf.Clamp(config.RotationSnapDegrees, SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        float snapped = Mathf.Round(rawCompassDeg / step) * step;
        snapped = SandboxTileData.NormalizeAngle(snapped);
        if (snapped >= 359.99f) snapped = 0f;

        if (!Mathf.Approximately(snapped, lastSnappedWheelAngle))
        {
            lastSnappedWheelAngle = snapped;
            tile.AngleDegrees = snapped;
            CreateOrUpdateTileVisual(tile);
            SyncRotationWheelAngleVisuals(snapped);
            SyncInspectorHeaderText(tile);
            RoatanGameSettings.TriggerHapticFeedback(heavy: false);
            RoatanSoundFX.Instance?.PlayPipTick();
        }
    }

    private void EndRotationWheelDrag()
    {
        if (!isDraggingRotationWheel) return;
        isDraggingRotationWheel = false;

        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        float finalAngle = SandboxTileData.NormalizeAngle(tile.AngleDegrees);
        if (finalAngle >= 359.99f) finalAngle = 0f;

        if (!Mathf.Approximately(wheelDragStartAngle, finalAngle))
        {
            commandStack.ExecuteCommand(new RotateTileCommand(this, tile.Id, wheelDragStartAngle, finalAngle));
        }
    }

    // ==================== MULTI-SELECT GROUP ACTIONS & MARQUEE ====================

    private List<SandboxTileTransformState> CaptureMultiSelectedUnlockedStates(out Vector2 centroid)
    {
        List<SandboxTileTransformState> states = new List<SandboxTileTransformState>(multiSelectedIds.Count);
        Vector2 sum = Vector2.zero;
        foreach (string id in multiSelectedIds)
        {
            if (tilesById.TryGetValue(id, out SandboxTileData tile) && !tile.IsLocked)
            {
                states.Add(SandboxTileTransformState.FromTile(tile));
                sum += tile.Position;
            }
        }
        centroid = states.Count > 0 ? sum / states.Count : Vector2.zero;
        return states;
    }

    private static Vector2 RotateVectorClockwise(Vector2 v, float clockwiseDegrees)
    {
        float rad = -clockwiseDegrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad);
        float s = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    private void OnGroupRotateClicked()
    {
        if (multiSelectedIds.Count < 2) return;
        RoatanSoundFX.Instance?.PlayTap();
        activeGroupSubPanel = activeGroupSubPanel == GroupSubPanel.Rotate ? GroupSubPanel.None : GroupSubPanel.Rotate;
        RefreshGroupActionBar();
    }

    private void OnGroupScaleClicked()
    {
        if (multiSelectedIds.Count < 2) return;
        RoatanSoundFX.Instance?.PlayTap();
        activeGroupSubPanel = activeGroupSubPanel == GroupSubPanel.Scale ? GroupSubPanel.None : GroupSubPanel.Scale;
        groupScaleMultiplier = 1f;
        RefreshGroupActionBar();
    }

    private void OnGroupDeleteClicked()
    {
        if (multiSelectedIds.Count == 0) return;
        List<SandboxTileData> toDelete = new List<SandboxTileData>();
        foreach (string id in multiSelectedIds)
        {
            if (tilesById.TryGetValue(id, out SandboxTileData tile) && !tile.IsLocked)
            {
                toDelete.Add(tile.Clone());
            }
        }
        if (toDelete.Count == 0) return;
        RoatanSoundFX.Instance?.PlayTap();
        multiSelectedIds.Clear();
        activeGroupSubPanel = GroupSubPanel.None;
        commandStack.ExecuteCommand(new BulkDeleteCommand(this, toDelete));
    }

    private void OnGroupDeselectAllClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        multiSelectedIds.Clear();
        selectedTileId = null;
        activeGroupSubPanel = GroupSubPanel.None;
        RefreshSelectionOverlays();
    }

    private void NudgeGroupRotation(int direction)
    {
        List<SandboxTileTransformState> before = CaptureMultiSelectedUnlockedStates(out Vector2 centroid);
        if (before.Count < 2) return;

        float step = Mathf.Clamp(config.RotationSnapDegrees, SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        float deltaDeg = direction * step;

        List<SandboxTileTransformState> after = new List<SandboxTileTransformState>(before.Count);
        for (int i = 0; i < before.Count; i++)
        {
            SandboxTileTransformState s = before[i];
            Vector2 rotatedPos = centroid + RotateVectorClockwise(s.Position - centroid, deltaDeg);
            float newAngle = SandboxTileData.NormalizeAngle(s.AngleDegrees + deltaDeg);
            if (newAngle >= 359.99f) newAngle = 0f;
            after.Add(new SandboxTileTransformState(s.TileId, rotatedPos, newAngle, s.Scale));
        }

        RoatanGameSettings.TriggerHapticFeedback(heavy: false);
        RoatanSoundFX.Instance?.PlayPipTick();
        commandStack.ExecuteCommand(new BulkTransformCommand(this, before, after, $"Rotate Group ({before.Count} tiles)"));
    }

    private bool BeginGroupWheelDrag(Vector2 localDialPoint)
    {
        if (multiSelectedIds.Count < 2) return false;
        groupDragStartStates.Clear();
        groupDragStartStates.AddRange(CaptureMultiSelectedUnlockedStates(out groupPivotCentroid));
        if (groupDragStartStates.Count < 2) return false;

        isDraggingGroupWheel = true;
        groupWheelStartDelta = 0f;
        groupWheelLastSnappedDelta = 0f;
        UpdateGroupWheelDrag(localDialPoint);
        return true;
    }

    private void UpdateGroupWheelDrag(Vector2 localDialPoint)
    {
        if (!isDraggingGroupWheel || groupDragStartStates.Count < 2) return;
        if (localDialPoint.sqrMagnitude < 16f) return;

        float rawCompassDeg = Mathf.Atan2(localDialPoint.x, localDialPoint.y) * Mathf.Rad2Deg;
        if (rawCompassDeg < 0f) rawCompassDeg += 360f;

        float step = Mathf.Clamp(config.RotationSnapDegrees, SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        float snapped = Mathf.Round(rawCompassDeg / step) * step;
        snapped = SandboxTileData.NormalizeAngle(snapped);
        if (snapped >= 359.99f) snapped = 0f;

        if (!Mathf.Approximately(snapped, groupWheelLastSnappedDelta))
        {
            groupWheelLastSnappedDelta = snapped;
            ApplyGroupRotationPreview(snapped);
            SyncGroupWheelVisuals(snapped);
            RoatanGameSettings.TriggerHapticFeedback(heavy: false);
            RoatanSoundFX.Instance?.PlayPipTick();
        }
    }

    private void ApplyGroupRotationPreview(float deltaDegrees)
    {
        for (int i = 0; i < groupDragStartStates.Count; i++)
        {
            SandboxTileTransformState start = groupDragStartStates[i];
            if (!tilesById.TryGetValue(start.TileId, out SandboxTileData tile)) continue;
            tile.Position = groupPivotCentroid + RotateVectorClockwise(start.Position - groupPivotCentroid, deltaDegrees);
            tile.AngleDegrees = SandboxTileData.NormalizeAngle(start.AngleDegrees + deltaDegrees);
            if (tile.AngleDegrees >= 359.99f) tile.AngleDegrees = 0f;
            CreateOrUpdateTileVisual(tile);
        }
    }

    private void EndGroupWheelDrag()
    {
        if (!isDraggingGroupWheel) return;
        isDraggingGroupWheel = false;

        if (groupDragStartStates.Count < 2) return;
        if (!Mathf.Approximately(groupWheelLastSnappedDelta, groupWheelStartDelta))
        {
            List<SandboxTileTransformState> after = new List<SandboxTileTransformState>(groupDragStartStates.Count);
            for (int i = 0; i < groupDragStartStates.Count; i++)
            {
                if (tilesById.TryGetValue(groupDragStartStates[i].TileId, out SandboxTileData tile))
                {
                    after.Add(SandboxTileTransformState.FromTile(tile));
                }
            }
            commandStack.ExecuteCommand(new BulkTransformCommand(this, groupDragStartStates, after, $"Rotate Group ({after.Count} tiles)"));
        }
        SyncGroupWheelVisuals(0f);
    }

    private void OnGroupScaleSliderDragStart()
    {
        groupScaleStartStates.Clear();
        groupScaleStartStates.AddRange(CaptureMultiSelectedUnlockedStates(out groupPivotCentroid));
    }

    private void OnGroupScaleSliderChanged(float value)
    {
        if (suppressGroupScaleSliderCallback || groupScaleStartStates.Count < 2) return;
        float mult = Mathf.Clamp(Mathf.Round(value * 20f) / 20f, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
        groupScaleMultiplier = mult;
        if (groupScaleValueLabel != null) groupScaleValueLabel.text = $"{mult:0.00}×";

        for (int i = 0; i < groupScaleStartStates.Count; i++)
        {
            SandboxTileTransformState start = groupScaleStartStates[i];
            if (!tilesById.TryGetValue(start.TileId, out SandboxTileData tile)) continue;
            tile.Scale = Mathf.Clamp(start.Scale * mult, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
            tile.Position = groupPivotCentroid + (start.Position - groupPivotCentroid) * mult;
            CreateOrUpdateTileVisual(tile);
        }
        UpdateMetricsHud(force: false);
    }

    private void OnGroupScaleSliderDragEnd()
    {
        if (groupScaleStartStates.Count < 2) return;
        if (!Mathf.Approximately(groupScaleMultiplier, 1f))
        {
            List<SandboxTileTransformState> after = new List<SandboxTileTransformState>(groupScaleStartStates.Count);
            for (int i = 0; i < groupScaleStartStates.Count; i++)
            {
                if (tilesById.TryGetValue(groupScaleStartStates[i].TileId, out SandboxTileData tile))
                {
                    after.Add(SandboxTileTransformState.FromTile(tile));
                }
            }
            commandStack.ExecuteCommand(new BulkTransformCommand(this, groupScaleStartStates, after, $"Scale Group ({after.Count} tiles)"));
        }

        groupScaleMultiplier = 1f;
        groupScaleStartStates.Clear();
        SyncGroupScaleSubPanelUI();
    }

    private void OnGroupScaleResetClicked()
    {
        List<SandboxTileTransformState> before = CaptureMultiSelectedUnlockedStates(out _);
        if (before.Count < 2) return;
        RoatanSoundFX.Instance?.PlayTap();

        bool anyChanged = false;
        List<SandboxTileTransformState> after = new List<SandboxTileTransformState>(before.Count);
        for (int i = 0; i < before.Count; i++)
        {
            SandboxTileTransformState s = before[i];
            if (!Mathf.Approximately(s.Scale, 1f)) anyChanged = true;
            after.Add(new SandboxTileTransformState(s.TileId, s.Position, s.AngleDegrees, 1f));
        }

        if (anyChanged)
        {
            commandStack.ExecuteCommand(new BulkTransformCommand(this, before, after, $"Reset Scale ({after.Count} tiles)"));
        }
    }

    internal bool IsMultiSelectMarqueeActive => multiSelectMode;

    internal void BeginMarquee(PointerEventData eventData)
    {
        if (!multiSelectMode || tableViewport == null || marqueeBoxObj == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(tableViewport, eventData.position, eventData.pressEventCamera, out marqueeStartVp))
        {
            return;
        }
        isDrawingMarquee = true;
        marqueeBoxRect.anchoredPosition = marqueeStartVp;
        marqueeBoxRect.sizeDelta = Vector2.zero;
        marqueeBoxObj.transform.SetAsLastSibling();
        marqueeBoxObj.SetActive(true);
    }

    internal void UpdateMarquee(PointerEventData eventData)
    {
        if (!isDrawingMarquee || tableViewport == null || marqueeBoxRect == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(tableViewport, eventData.position, eventData.pressEventCamera, out Vector2 currentVp))
        {
            return;
        }
        Vector2 min = Vector2.Min(marqueeStartVp, currentVp);
        Vector2 max = Vector2.Max(marqueeStartVp, currentVp);
        marqueeBoxRect.anchoredPosition = (min + max) * 0.5f;
        marqueeBoxRect.sizeDelta = max - min;
    }

    internal void EndMarquee(PointerEventData eventData)
    {
        if (!isDrawingMarquee) return;
        isDrawingMarquee = false;

        if (tableViewport != null &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(tableViewport, eventData.position, eventData.pressEventCamera, out Vector2 endVp))
        {
            Vector2 min = Vector2.Min(marqueeStartVp, endVp);
            Vector2 max = Vector2.Max(marqueeStartVp, endVp);
            if ((max - min).sqrMagnitude > 144f)
            {
                multiSelectedIds.Clear();
                foreach (SandboxTileData tile in tilesById.Values)
                {
                    if (tile.IsLocked) continue;
                    Vector2 tileVp = currentPan + tile.Position * currentZoom;
                    if (tileVp.x >= min.x && tileVp.x <= max.x && tileVp.y >= min.y && tileVp.y <= max.y)
                    {
                        multiSelectedIds.Add(tile.Id);
                    }
                }
                selectedTileId = multiSelectedIds.Count == 1 ? GetSingleMultiSelectedId() : null;
                RoatanSoundFX.Instance?.PlayTap();
                RefreshSelectionOverlays();
            }
        }

        HideMarqueeBox();
    }

    private void HideMarqueeBox()
    {
        isDrawingMarquee = false;
        if (marqueeBoxObj != null) marqueeBoxObj.SetActive(false);
    }

    private string GetSingleMultiSelectedId()
    {
        foreach (string id in multiSelectedIds) return id;
        return null;
    }

    // ==================== SMART DOMINO MAGNET SNAPPING ====================

    private bool TryFindMagnetSnapPose(
        SandboxTileData dragged,
        Vector2 rawPos,
        out Vector2 snapPos,
        out float snapAngle,
        out string snapKey)
    {
        snapPos = rawPos;
        snapAngle = dragged != null ? dragged.AngleDegrees : 0f;
        snapKey = null;

        if (!config.MagnetSnapEnabled || dragged == null || tilesById.Count < 2) return false;

        float gScale = config.GlobalTileScale;
        float dW = BaseTileW * dragged.Scale * gScale;
        float dH = BaseTileH * dragged.Scale * gScale;
        float gap = 3.5f * gScale;
        float snapRadius = BaseTileH * gScale * 0.72f;
        bool draggedIsDouble = dragged.PipA == dragged.PipB;

        float bestDistSq = snapRadius * snapRadius;
        bool found = false;

        foreach (SandboxTileData other in tilesById.Values)
        {
            if (other.Id == dragged.Id) continue;

            float oW = BaseTileW * other.Scale * gScale;
            float oH = BaseTileH * other.Scale * gScale;
            bool otherIsDouble = other.PipA == other.PipB;

            float rad = other.AngleDegrees * Mathf.Deg2Rad;
            Vector2 up = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            Vector2 right = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));

            // 1. Top & Bottom open ends along longitudinal axis
            float endDist = oH * 0.5f + (draggedIsDouble ? dW : dH) * 0.5f + gap;
            float endAngle = draggedIsDouble
                ? SandboxTileData.NormalizeAngle(other.AngleDegrees + 90f)
                : SandboxTileData.NormalizeAngle(other.AngleDegrees);

            EvaluateSnapCandidate(rawPos, other.Position + up * endDist, endAngle, other.Id + "_U", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
            EvaluateSnapCandidate(rawPos, other.Position - up * endDist, endAngle, other.Id + "_D", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);

            // 2. Perpendicular center snap on Left & Right sides (classic double-tile junction or perpendicular join)
            if (otherIsDouble || draggedIsDouble)
            {
                float sideDist = oW * 0.5f + (draggedIsDouble ? dW : dH) * 0.5f + gap;
                float sideAngle = draggedIsDouble
                    ? SandboxTileData.NormalizeAngle(other.AngleDegrees)
                    : SandboxTileData.NormalizeAngle(other.AngleDegrees + 90f);

                EvaluateSnapCandidate(rawPos, other.Position + right * sideDist, sideAngle, other.Id + "_R", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
                EvaluateSnapCandidate(rawPos, other.Position - right * sideDist, sideAngle, other.Id + "_L", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
            }
            else
            {
                // 3. 90-degree L-turn corner snaps at both open ends when dragged tile is already near perpendicular
                float perpDiff = Mathf.Abs(Mathf.DeltaAngle(dragged.AngleDegrees, other.AngleDegrees + 90f));
                if (perpDiff <= 40f || Mathf.Abs(Mathf.DeltaAngle(dragged.AngleDegrees, other.AngleDegrees - 90f)) <= 40f)
                {
                    float turnAngle = SandboxTileData.NormalizeAngle(other.AngleDegrees + 90f);
                    float turnForward = oH * 0.5f + dW * 0.5f + gap;
                    float turnShift = (dH - oW) * 0.5f;
                    EvaluateSnapCandidate(rawPos, other.Position + up * turnForward + right * turnShift, turnAngle, other.Id + "_UR", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
                    EvaluateSnapCandidate(rawPos, other.Position + up * turnForward - right * turnShift, turnAngle, other.Id + "_UL", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
                    EvaluateSnapCandidate(rawPos, other.Position - up * turnForward + right * turnShift, turnAngle, other.Id + "_DR", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
                    EvaluateSnapCandidate(rawPos, other.Position - up * turnForward - right * turnShift, turnAngle, other.Id + "_DL", ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey);
                }
            }
        }

        return found;
    }

    private static void EvaluateSnapCandidate(
        Vector2 rawPos,
        Vector2 candidatePos,
        float candidateAngle,
        string candidateKey,
        ref float bestDistSq,
        ref bool found,
        ref Vector2 bestPos,
        ref float bestAngle,
        ref string bestKey)
    {
        float dSq = (candidatePos - rawPos).sqrMagnitude;
        if (dSq < bestDistSq)
        {
            bestDistSq = dSq;
            found = true;
            bestPos = candidatePos;
            bestAngle = candidateAngle >= 359.99f ? 0f : candidateAngle;
            bestKey = candidateKey;
        }
    }

    private void UpdateSnapPreviewForDrag(SandboxTileData dragged, Vector2 rawPos)
    {
        if (TryFindMagnetSnapPose(dragged, rawPos, out Vector2 sPos, out float sAngle, out string sKey))
        {
            bool newlyLocked = !hasActiveSnapCandidate || sKey != activeSnapKey;
            hasActiveSnapCandidate = true;
            activeSnapPos = sPos;
            activeSnapAngle = sAngle;
            activeSnapKey = sKey;

            if (snapPreviewObj != null && snapPreviewRect != null)
            {
                float effScale = Mathf.Max(0.2f, dragged.Scale * config.GlobalTileScale);
                snapPreviewRect.sizeDelta = new Vector2(BaseTileW * effScale, BaseTileH * effScale);
                snapPreviewRect.anchoredPosition = sPos;
                snapPreviewRect.localRotation = Quaternion.Euler(0f, 0f, -sAngle);
                snapPreviewObj.SetActive(true);
                snapPreviewObj.transform.SetAsLastSibling();
                if (tileViewsById.TryGetValue(dragged.Id, out TileVisualRef draggedView) && draggedView.Root != null)
                {
                    draggedView.Root.transform.SetAsLastSibling();
                }
            }

            if (newlyLocked)
            {
                RoatanGameSettings.TriggerHapticFeedback(heavy: false);
                RoatanSoundFX.Instance?.PlayPipTick();
            }
        }
        else
        {
            HideSnapPreview();
        }
    }

    private void HideSnapPreview()
    {
        hasActiveSnapCandidate = false;
        activeSnapKey = null;
        if (snapPreviewObj != null) snapPreviewObj.SetActive(false);
    }

    // ==================== ISandboxStateTarget (COMMAND EXECUTION) ====================

    public void ApplyPlaceTile(SandboxTileData tile)
    {
        if (tile == null) return;
        SandboxTileData copy = tile.Clone();
        if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
        else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;

        tilesById[copy.Id] = copy;
        CreateOrUpdateTileVisual(copy);
        SortTileSiblingsByZOrder();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyRemoveTile(string tileId)
    {
        if (string.IsNullOrEmpty(tileId)) return;
        tilesById.Remove(tileId);
        multiSelectedIds.Remove(tileId);
        if (tileViewsById.TryGetValue(tileId, out TileVisualRef view))
        {
            if (view.Root != null) Destroy(view.Root);
            tileViewsById.Remove(tileId);
        }
        if (selectedTileId == tileId) selectedTileId = null;

        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyMoveTile(string tileId, Vector2 position, float angleDegrees, int zOrder)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;

        data.Position = position;
        data.AngleDegrees = SandboxTileData.NormalizeAngle(angleDegrees);
        if (data.AngleDegrees >= 359.99f) data.AngleDegrees = 0f;
        data.ZOrder = zOrder;
        if (zOrder >= nextZOrder) nextZOrder = zOrder + 1;

        CreateOrUpdateTileVisual(data);
        SortTileSiblingsByZOrder();
        if (selectedTileId == tileId) RefreshTileInspector();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyRotateTile(string tileId, float angleDegrees)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        data.AngleDegrees = SandboxTileData.NormalizeAngle(angleDegrees);
        if (data.AngleDegrees >= 359.99f) data.AngleDegrees = 0f;

        CreateOrUpdateTileVisual(data);
        if (selectedTileId == tileId) RefreshTileInspector();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyScaleTile(string tileId, float scale)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        data.Scale = Mathf.Clamp(scale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);

        CreateOrUpdateTileVisual(data);
        if (selectedTileId == tileId) RefreshTileInspector();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyFlipTile(string tileId, bool isFaceDown)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        data.IsFaceDown = isFaceDown;

        CreateOrUpdateTileVisual(data);
        if (selectedTileId == tileId) RefreshTileInspector();
    }

    public void ApplyLockTile(string tileId, bool isLocked)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        data.IsLocked = isLocked;
        if (isLocked)
        {
            multiSelectedIds.Remove(tileId);
            if (selectedTileId == tileId) activeInspectorSubPanel = InspectorSubPanel.None;
        }

        CreateOrUpdateTileVisual(data);
        RefreshSelectionOverlays();
    }

    public void ApplyReorderTile(string tileId, int zOrder)
    {
        if (string.IsNullOrEmpty(tileId) || !tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        data.ZOrder = zOrder;
        if (zOrder >= nextZOrder) nextZOrder = zOrder + 1;

        SortTileSiblingsByZOrder();
        if (selectedTileId == tileId) RefreshTileInspector();
    }

    public void ApplyBulkTransform(List<SandboxTileTransformState> states)
    {
        if (states == null) return;
        for (int i = 0; i < states.Count; i++)
        {
            SandboxTileTransformState st = states[i];
            if (!tilesById.TryGetValue(st.TileId, out SandboxTileData tile)) continue;
            tile.Position = st.Position;
            tile.AngleDegrees = SandboxTileData.NormalizeAngle(st.AngleDegrees);
            if (tile.AngleDegrees >= 359.99f) tile.AngleDegrees = 0f;
            tile.Scale = Mathf.Clamp(st.Scale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
            CreateOrUpdateTileVisual(tile);
        }

        RefreshSelectionOverlays();
        UpdateMetricsHud(force: true);
        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyBulkPlaceTiles(List<SandboxTileData> tiles)
    {
        if (tiles != null)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i] == null) continue;
                SandboxTileData copy = tiles[i].Clone();
                if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
                else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;
                tilesById[copy.Id] = copy;
                CreateOrUpdateTileVisual(copy);
            }
            SortTileSiblingsByZOrder();
        }
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        RefreshSelectionOverlays();
        UpdateMetricsHud(force: true);
        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyBulkRemoveTiles(List<string> tileIds)
    {
        if (tileIds != null)
        {
            for (int i = 0; i < tileIds.Count; i++)
            {
                string id = tileIds[i];
                if (string.IsNullOrEmpty(id)) continue;
                tilesById.Remove(id);
                multiSelectedIds.Remove(id);
                if (selectedTileId == id) selectedTileId = null;
                if (tileViewsById.TryGetValue(id, out TileVisualRef view))
                {
                    if (view.Root != null) Destroy(view.Root);
                    tileViewsById.Remove(id);
                }
            }
        }
        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);
        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyClearTable()
    {
        foreach (TileVisualRef view in tileViewsById.Values)
        {
            if (view.Root != null) Destroy(view.Root);
        }
        tileViewsById.Clear();
        tilesById.Clear();
        multiSelectedIds.Clear();
        selectedTileId = null;
        spawnCascadeIndex = 0;
        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyRestoreTiles(List<SandboxTileData> tiles)
    {
        ApplyClearTable();
        if (tiles != null)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i] == null) continue;
                SandboxTileData copy = tiles[i].Clone();
                tilesById[copy.Id] = copy;
                if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;
                CreateOrUpdateTileVisual(copy);
            }
            SortTileSiblingsByZOrder();
        }
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyTableConfig(SandboxTableConfig newConfig)
    {
        if (newConfig == null) return;
        bool modeOrSizeChanged = config.Mode != newConfig.Mode ||
                                 !Mathf.Approximately(config.StaticSizeTileUnits.x, newConfig.StaticSizeTileUnits.x) ||
                                 !Mathf.Approximately(config.StaticSizeTileUnits.y, newConfig.StaticSizeTileUnits.y);

        bool currentLabelPref = config.ShowIconLabels;
        float currentSnapPref = config.RotationSnapDegrees;
        bool currentMagnetPref = config.MagnetSnapEnabled;
        bool currentGhostPref = config.ShowMatchHudGhost;
        bool currentMetricsPref = config.ShowMetricsHud;

        config = newConfig.Clone();
        config.ShowIconLabels = currentLabelPref;
        config.RotationSnapDegrees = currentSnapPref;
        config.MagnetSnapEnabled = currentMagnetPref;
        config.ShowMatchHudGhost = currentGhostPref;
        config.ShowMetricsHud = currentMetricsPref;

        ApplyTableConfigVisuals(reframeCamera: modeOrSizeChanged || config.Mode == SandboxTableMode.Dynamic);
    }

    // ==================== TILE VISUALS & SELECTION ====================

    private bool TryGetSelectedTile(out SandboxTileData data)
    {
        data = null;
        return !string.IsNullOrEmpty(selectedTileId) && tilesById.TryGetValue(selectedTileId, out data);
    }

    private bool IsTileHighlighted(string tileId)
    {
        return tileId == selectedTileId || multiSelectedIds.Contains(tileId);
    }

    private void CreateOrUpdateTileVisual(SandboxTileData data)
    {
        if (!tileViewsById.TryGetValue(data.Id, out TileVisualRef view) || view.Root == null)
        {
            GameObject tileObj = new GameObject($"SandboxTile_{data.PipA}_{data.PipB}_{data.Id.Substring(0, Math.Min(6, data.Id.Length))}");
            tileObj.transform.SetParent(tilesLayer, false);
            RectTransform rt = tileObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            GameObject shadowObj = new GameObject("Shadow");
            shadowObj.transform.SetParent(tileObj.transform, false);
            RectTransform shRt = shadowObj.AddComponent<RectTransform>();
            shRt.anchorMin = Vector2.zero;
            shRt.anchorMax = Vector2.one;
            shRt.offsetMin = new Vector2(5f, -7f);
            shRt.offsetMax = new Vector2(5f, -7f);
            Image shImg = shadowObj.AddComponent<Image>();
            shImg.color = new Color(0f, 0f, 0f, 0.36f);
            shImg.raycastTarget = false;

            GameObject faceObj = new GameObject("Face");
            faceObj.transform.SetParent(tileObj.transform, false);
            RectTransform fRt = faceObj.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            Image fImg = faceObj.AddComponent<Image>();
            fImg.color = Color.white;
            fImg.raycastTarget = true;

            GameObject selObj = new GameObject("SelectionOutline");
            selObj.transform.SetParent(tileObj.transform, false);
            RectTransform selRt = selObj.AddComponent<RectTransform>();
            selRt.anchorMin = Vector2.zero;
            selRt.anchorMax = Vector2.one;
            selRt.offsetMin = new Vector2(-7f, -7f);
            selRt.offsetMax = new Vector2(7f, 7f);
            Image selImg = selObj.AddComponent<Image>();
            selImg.sprite = RoatanVisualAssets.RoundedOutlineSprite;
            selImg.type = Image.Type.Sliced;
            selImg.color = GoldAccent;
            selImg.raycastTarget = false;
            selObj.SetActive(false);

            GameObject lockBadgeObj = new GameObject("LockBadge");
            lockBadgeObj.transform.SetParent(tileObj.transform, false);
            RectTransform lbRt = lockBadgeObj.AddComponent<RectTransform>();
            lbRt.anchorMin = new Vector2(1f, 1f);
            lbRt.anchorMax = new Vector2(1f, 1f);
            lbRt.pivot = new Vector2(0.5f, 0.5f);
            lbRt.anchoredPosition = new Vector2(-4f, -4f);
            lbRt.sizeDelta = new Vector2(26f, 26f);

            Image lbDisc = lockBadgeObj.AddComponent<Image>();
            lbDisc.sprite = RoatanVisualAssets.CircleSprite;
            lbDisc.color = NavyBg;
            lbDisc.raycastTarget = false;

            GameObject lbRingObj = new GameObject("Ring");
            lbRingObj.transform.SetParent(lockBadgeObj.transform, false);
            RectTransform lbrRt = lbRingObj.AddComponent<RectTransform>();
            lbrRt.anchorMin = Vector2.zero;
            lbrRt.anchorMax = Vector2.one;
            lbrRt.offsetMin = Vector2.zero;
            lbrRt.offsetMax = Vector2.zero;
            Image lbrImg = lbRingObj.AddComponent<Image>();
            lbrImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
            lbrImg.color = GoldAccent;
            lbrImg.raycastTarget = false;

            CreateIcon(lockBadgeObj.transform, "LockIco", RoatanVisualAssets.IconLockSprite, GoldAccent, Vector2.zero, new Vector2(15f, 15f));
            lockBadgeObj.SetActive(false);

            SandboxTileInputHandler input = tileObj.AddComponent<SandboxTileInputHandler>();
            input.Bind(this, data.Id);

            view = new TileVisualRef
            {
                Id = data.Id,
                Root = tileObj,
                Rect = rt,
                ShadowImg = shImg,
                FaceImg = fImg,
                SelectionOutlineImg = selImg,
                LockBadgeObj = lockBadgeObj,
                InputHandler = input
            };
            tileViewsById[data.Id] = view;
        }

        Sprite sprite = data.IsFaceDown
            ? RoatanVisualAssets.DominoBackSprite
            : RoatanVisualAssets.GetDominoSprite(data.PipA, data.PipB);

        view.FaceImg.sprite = sprite;
        view.ShadowImg.sprite = sprite;

        float effectiveScale = Mathf.Max(0.2f, data.Scale * config.GlobalTileScale);
        view.Rect.sizeDelta = new Vector2(BaseTileW * effectiveScale, BaseTileH * effectiveScale);
        view.Rect.anchoredPosition = data.Position;
        view.Rect.localRotation = Quaternion.Euler(0f, 0f, -data.AngleDegrees);
        view.Rect.localScale = Vector3.one;

        if (view.SelectionOutlineImg != null)
        {
            view.SelectionOutlineImg.gameObject.SetActive(IsTileHighlighted(data.Id));
        }
        if (view.LockBadgeObj != null)
        {
            view.LockBadgeObj.SetActive(data.IsLocked);
        }
    }

    private void RefreshAllTileVisualTransforms()
    {
        foreach (KeyValuePair<string, SandboxTileData> kv in tilesById)
        {
            CreateOrUpdateTileVisual(kv.Value);
        }
    }

    private void SortTileSiblingsByZOrder()
    {
        List<SandboxTileData> sorted = new List<SandboxTileData>(tilesById.Values);
        sorted.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        for (int i = 0; i < sorted.Count; i++)
        {
            if (tileViewsById.TryGetValue(sorted[i].Id, out TileVisualRef view) && view.Root != null)
            {
                view.Root.transform.SetSiblingIndex(i);
            }
        }
    }

    private void SelectTile(string tileId)
    {
        string prevId = selectedTileId;
        selectedTileId = (!string.IsNullOrEmpty(tileId) && tilesById.ContainsKey(tileId)) ? tileId : null;
        if (selectedTileId != prevId)
        {
            activeInspectorSubPanel = InspectorSubPanel.None;
            isDraggingRotationWheel = false;
        }
        RefreshSelectionOverlays();
    }

    private void RefreshSelectionOverlays()
    {
        // Prune stale ids
        multiSelectedIds.RemoveWhere(id => !tilesById.ContainsKey(id));
        if (!string.IsNullOrEmpty(selectedTileId) && !tilesById.ContainsKey(selectedTileId))
        {
            selectedTileId = null;
        }

        foreach (KeyValuePair<string, TileVisualRef> kv in tileViewsById)
        {
            if (kv.Value.SelectionOutlineImg != null)
            {
                kv.Value.SelectionOutlineImg.gameObject.SetActive(IsTileHighlighted(kv.Key));
            }
        }

        RefreshGroupActionBar();
        RefreshTileInspector();
    }

    private void RefreshGroupActionBar()
    {
        if (groupActionBarObj == null) return;
        bool showGroup = !isDraggingTile && !isGroupDragging && multiSelectedIds.Count >= 2;
        groupActionBarObj.SetActive(showGroup);
        if (!showGroup)
        {
            activeGroupSubPanel = GroupSubPanel.None;
            return;
        }

        groupHeaderLabel.text = $"{multiSelectedIds.Count} TILES SELECTED  •  DRAG ANY TO MOVE GROUP";
        ApplyButtonListLabelMode(groupButtons, config.ShowIconLabels, 32f, 28f, 12f);

        ApplyToggleHighlight(grpRotateBtnRef, activeGroupSubPanel == GroupSubPanel.Rotate);
        ApplyToggleHighlight(grpScaleBtnRef, activeGroupSubPanel == GroupSubPanel.Scale);

        bool showRot = activeGroupSubPanel == GroupSubPanel.Rotate;
        bool showScale = activeGroupSubPanel == GroupSubPanel.Scale;
        if (groupRotateSubPanelObj != null) groupRotateSubPanelObj.SetActive(showRot);
        if (groupScaleSubPanelObj != null) groupScaleSubPanelObj.SetActive(showScale);

        float rowH = config.ShowIconLabels ? 90f : 70f;
        if (groupActionRowRect != null) groupActionRowRect.sizeDelta = new Vector2(-20f, rowH);

        float totalH = 54f + rowH + 14f;
        if (showRot) totalH += 316f;
        else if (showScale) totalH += 126f;

        groupActionBarRect.sizeDelta = new Vector2(InspectorWidth, totalH);
        if (showRot)
        {
            SyncGroupWheelVisuals(0f);
            SyncRotationWheelSnapUI();
        }
        if (showScale)
        {
            SyncGroupScaleSubPanelUI();
        }

        groupActionBarObj.transform.SetAsLastSibling();
        if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        PositionGroupActionBar();
    }

    private void PositionGroupActionBar()
    {
        if (groupActionBarRect == null) return;
        float trayH = trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight;
        groupActionBarRect.anchoredPosition = new Vector2(0f, trayH + 16f);
    }

    private void SyncGroupWheelVisuals(float deltaDegrees)
    {
        float norm = SandboxTileData.NormalizeAngle(deltaDegrees);
        if (norm >= 359.99f) norm = 0f;
        if (groupAngleReadoutLabel != null)
        {
            groupAngleReadoutLabel.text = $"{Mathf.RoundToInt(norm)}°";
        }
        if (groupKnobRect != null)
        {
            float rad = norm * Mathf.Deg2Rad;
            groupKnobRect.anchoredPosition = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * WheelKnobOrbitRadius;
        }
    }

    private void SyncGroupScaleSubPanelUI()
    {
        if (groupScaleSlider != null)
        {
            suppressGroupScaleSliderCallback = true;
            groupScaleSlider.value = Mathf.Clamp(groupScaleMultiplier, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
            suppressGroupScaleSliderCallback = false;
        }
        if (groupScaleValueLabel != null)
        {
            groupScaleValueLabel.text = $"{groupScaleMultiplier:0.00}×";
        }
    }

    private void RefreshTileInspector()
    {
        if (tileInspectorObj == null) return;

        SandboxTileData tile = null;
        bool show = !isDraggingTile && !isGroupDragging && multiSelectedIds.Count < 2 && TryGetSelectedTile(out tile);
        tileInspectorObj.SetActive(show);
        if (!show || tile == null) return;

        if (tile.IsLocked && activeInspectorSubPanel != InspectorSubPanel.None)
        {
            activeInspectorSubPanel = InspectorSubPanel.None;
        }

        SyncInspectorHeaderText(tile);
        ApplyInspectorLabelMode(config.ShowIconLabels);

        if (inspLockBtnRef != null)
        {
            inspLockBtnRef.IconImage.sprite = tile.IsLocked ? RoatanVisualAssets.IconUnlockSprite : RoatanVisualAssets.IconLockSprite;
            inspLockBtnRef.LabelText.text = tile.IsLocked ? "Unlock" : "Lock";
            ApplyToggleHighlight(inspLockBtnRef, tile.IsLocked);
        }

        SetInspectorButtonEnabled(inspRotateBtnRef, !tile.IsLocked);
        SetInspectorButtonEnabled(inspScaleBtnRef, !tile.IsLocked);
        SetInspectorButtonEnabled(inspFlipBtnRef, !tile.IsLocked);
        SetInspectorButtonEnabled(inspDeleteBtnRef, !tile.IsLocked);

        if (!tile.IsLocked)
        {
            ApplyToggleHighlight(inspRotateBtnRef, activeInspectorSubPanel == InspectorSubPanel.Rotate);
            ApplyToggleHighlight(inspScaleBtnRef, activeInspectorSubPanel == InspectorSubPanel.Scale);
            ApplyToggleHighlight(inspFlipBtnRef, tile.IsFaceDown);
        }

        bool showScale = activeInspectorSubPanel == InspectorSubPanel.Scale && !tile.IsLocked;
        bool showWheel = activeInspectorSubPanel == InspectorSubPanel.Rotate && !tile.IsLocked;

        if (tileScaleSubPanelObj != null) tileScaleSubPanelObj.SetActive(showScale);
        if (rotationWheelSubPanelObj != null) rotationWheelSubPanelObj.SetActive(showWheel);

        float rowHeight = config.ShowIconLabels ? 92f : 72f;
        if (inspectorActionRowRect != null) inspectorActionRowRect.sizeDelta = new Vector2(-20f, rowHeight);

        float totalHeight = 56f + rowHeight + 14f;
        if (showScale) totalHeight += 126f;
        else if (showWheel) totalHeight += 388f;

        tileInspectorRect.sizeDelta = new Vector2(InspectorWidth, totalHeight);

        if (showScale) SyncTileScaleSubPanelUI(tile);
        if (showWheel)
        {
            SyncRotationWheelAngleVisuals(tile.AngleDegrees);
            SyncRotationWheelSnapUI();
        }

        tileInspectorObj.transform.SetAsLastSibling();
        if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        PositionTileInspector();
    }

    private void SyncInspectorHeaderText(SandboxTileData tile)
    {
        if (inspectorHeaderLabel == null || tile == null) return;
        string stateTag = tile.IsLocked ? " • LOCKED" : (tile.IsFaceDown ? " • FACE-DOWN" : "");
        inspectorHeaderLabel.text = $"[{tile.PipA}|{tile.PipB}]  •  {Mathf.RoundToInt(tile.AngleDegrees)}°  •  {tile.Scale:0.00}×{stateTag}";
    }

    private void SyncTileScaleSubPanelUI(SandboxTileData tile)
    {
        if (tile == null) return;
        if (tileScaleSlider != null)
        {
            suppressTileScaleSliderCallback = true;
            tileScaleSlider.value = Mathf.Clamp(tile.Scale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
            suppressTileScaleSliderCallback = false;
        }
        if (tileScaleValueLabel != null) tileScaleValueLabel.text = $"{tile.Scale:0.00}×";
    }

    private void SyncRotationWheelAngleVisuals(float angleDegrees)
    {
        float normalized = SandboxTileData.NormalizeAngle(angleDegrees);
        if (normalized >= 359.99f) normalized = 0f;

        if (rotationAngleReadoutLabel != null)
        {
            rotationAngleReadoutLabel.text = $"{Mathf.RoundToInt(normalized)}°";
        }
        if (rotationKnobRect != null)
        {
            float rad = normalized * Mathf.Deg2Rad;
            rotationKnobRect.anchoredPosition = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * WheelKnobOrbitRadius;
        }
    }

    private void SyncRotationWheelSnapUI()
    {
        float snap = Mathf.Clamp(Mathf.Round(config.RotationSnapDegrees), SandboxTableConfig.MinRotationSnapDegrees, SandboxTableConfig.MaxRotationSnapDegrees);
        if (rotationStepMinusLabel != null) rotationStepMinusLabel.text = $"−{snap:0}°";
        if (rotationStepPlusLabel != null) rotationStepPlusLabel.text = $"+{snap:0}°";
        if (groupStepMinusLabel != null) groupStepMinusLabel.text = $"−{snap:0}°";
        if (groupStepPlusLabel != null) groupStepPlusLabel.text = $"+{snap:0}°";
        if (customSnapValueLabel != null) customSnapValueLabel.text = $"{snap:0}°";

        SyncSnapPresetButtons(snapPresetButtons, snap);
        SyncSnapPresetButtons(groupSnapPresetButtons, snap);
    }

    private static void SyncSnapPresetButtons(List<SnapPresetButtonRef> buttons, float activeSnap)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            SnapPresetButtonRef p = buttons[i];
            bool active = Mathf.Approximately(p.Degrees, activeSnap);
            p.Background.color = active ? GoldAccent : NavyButtonFill;
            p.Outline.color = active ? Color.white : SubtleGoldBorder;
            p.Label.color = active ? NavyBg : Color.white;
        }
    }

    private static void SetInspectorButtonEnabled(ToolbarButtonRef btnRef, bool enabled)
    {
        if (btnRef == null) return;
        btnRef.Button.interactable = enabled;
        btnRef.CanvasGroup.alpha = enabled ? 1f : 0.30f;
    }

    private void PositionTileInspector()
    {
        if (tileInspectorObj == null || !tileInspectorObj.activeSelf || tableViewport == null) return;
        if (!TryGetSelectedTile(out SandboxTileData tile)) return;

        Rect vp = tableViewport.rect;
        if (vp.width <= 10f || vp.height <= 10f) return;

        float topBarH = (config.ShowIconLabels ? 112f : 84f) + 18f;
        float bottomTrayH = (trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight) + 18f;

        float inspHalfW = tileInspectorRect.sizeDelta.x * 0.5f;
        float inspHalfH = tileInspectorRect.sizeDelta.y * 0.5f;

        float minX = vp.xMin + 12f + inspHalfW;
        float maxX = vp.xMax - 12f - inspHalfW;
        float minY = vp.yMin + bottomTrayH + inspHalfH;
        float maxY = vp.yMax - topBarH - inspHalfH;

        Vector2 tileVp = currentPan + tile.Position * currentZoom;
        float tileVisualHalfH = (BaseTileH * tile.Scale * config.GlobalTileScale * 0.5f) * currentZoom + 26f;

        float aboveY = tileVp.y + tileVisualHalfH + inspHalfH;
        float belowY = tileVp.y - tileVisualHalfH - inspHalfH;

        float desiredY;
        if (aboveY <= maxY) desiredY = aboveY;
        else if (belowY >= minY) desiredY = belowY;
        else desiredY = (maxY - tileVp.y) >= (tileVp.y - minY) ? maxY : minY;

        float clampedX = minX <= maxX ? Mathf.Clamp(tileVp.x, minX, maxX) : 0f;
        float clampedY = minY <= maxY ? Mathf.Clamp(desiredY, minY, maxY) : (minY + maxY) * 0.5f;
        tileInspectorRect.anchoredPosition = new Vector2(clampedX, clampedY);
    }

    // ==================== TRAY SPAWNING & DRAG-ONTO-FELT ====================

    internal bool CanSpawnTileFromTray(int pipA, int pipB)
    {
        if (config.InfiniteSpawner) return true;
        string key = SandboxTileData.GetCanonicalDeckKey(pipA, pipB);
        foreach (SandboxTileData tile in tilesById.Values)
        {
            if (tile.CanonicalDeckKey == key) return false;
        }
        return true;
    }

    internal void SpawnTileAtViewportCenter(int pipA, int pipB)
    {
        if (!CanSpawnTileFromTray(pipA, pipB)) return;
        CloseSettingsPopover();

        Vector2 centerBoardPos = GetViewportCenterInBoardSpace();
        Vector2 spawnPos = FindNonOverlappingCenterOffset(centerBoardPos);
        SandboxTileData newTile = new SandboxTileData(
            id: Guid.NewGuid().ToString("N"),
            pipA: pipA,
            pipB: pipB,
            position: spawnPos,
            angleDegrees: 0f,
            scale: 1f,
            isFaceDown: false,
            isLocked: false,
            zOrder: ++nextZOrder);

        RoatanSoundFX.Instance?.PlayTilePlace();
        commandStack.ExecuteCommand(new PlaceTileCommand(this, newTile));
        SelectTile(newTile.Id);
    }

    private Vector2 FindNonOverlappingCenterOffset(Vector2 basePos)
    {
        bool occupied = false;
        foreach (SandboxTileData tile in tilesById.Values)
        {
            if (Vector2.Distance(tile.Position, basePos) < 26f)
            {
                occupied = true;
                break;
            }
        }
        if (!occupied)
        {
            spawnCascadeIndex = 0;
            return basePos;
        }

        spawnCascadeIndex++;
        float angle = spawnCascadeIndex * 0.95f;
        float radius = 34f + (spawnCascadeIndex % 6) * 20f;
        return basePos + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
    }

    internal void BeginTrayGhostDrag(int pipA, int pipB, PointerEventData eventData)
    {
        if (!CanSpawnTileFromTray(pipA, pipB)) return;
        CloseSettingsPopover();
        isDraggingFromTray = true;

        Sprite sp = RoatanVisualAssets.GetDominoSprite(pipA, pipB);
        dragGhostFaceImg.sprite = sp;
        dragGhostShadowImg.sprite = sp;
        float visualScale = Mathf.Clamp(currentZoom * config.GlobalTileScale, 0.55f, 1.85f);
        dragGhostRect.sizeDelta = new Vector2(BaseTileW * visualScale, BaseTileH * visualScale);
        dragGhostRect.localScale = Vector3.one * 1.08f;
        dragGhostObj.SetActive(true);
        dragGhostLayer.SetAsLastSibling();
        UpdateTrayGhostDrag(eventData);
    }

    internal void UpdateTrayGhostDrag(PointerEventData eventData)
    {
        if (!isDraggingFromTray || dragGhostObj == null || !dragGhostObj.activeSelf) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dragGhostLayer, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
        {
            dragGhostRect.anchoredPosition = localPt;
        }
    }

    internal void CommitTrayGhostDrag(int pipA, int pipB, PointerEventData eventData)
    {
        bool wasDragging = isDraggingFromTray;
        EndTrayGhostDrag();
        if (!wasDragging || !CanSpawnTileFromTray(pipA, pipB)) return;

        if (trayPanelRect != null && RectTransformUtility.RectangleContainsScreenPoint(trayPanelRect, eventData.position, eventData.pressEventCamera))
        {
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 boardPos))
        {
            SandboxTileData newTile = new SandboxTileData(
                id: Guid.NewGuid().ToString("N"),
                pipA: pipA,
                pipB: pipB,
                position: boardPos,
                angleDegrees: 0f,
                scale: 1f,
                isFaceDown: false,
                isLocked: false,
                zOrder: ++nextZOrder);

            RoatanSoundFX.Instance?.PlayTilePlace();
            commandStack.ExecuteCommand(new PlaceTileCommand(this, newTile));
            SelectTile(newTile.Id);
        }
    }

    internal void EndTrayGhostDrag()
    {
        isDraggingFromTray = false;
        if (dragGhostObj != null) dragGhostObj.SetActive(false);
    }

    // ==================== FREE TILE & GROUP DRAG ON FELT ====================

    internal void OnPlacedTileTapped(string tileId)
    {
        CloseSettingsPopover();
        RoatanSoundFX.Instance?.PlayTap();

        if (multiSelectMode)
        {
            if (tilesById.TryGetValue(tileId, out SandboxTileData t) && t.IsLocked)
            {
                ShowToast("Locked tile — unlock first to multi-select", 1.6f);
                return;
            }
            if (!multiSelectedIds.Add(tileId))
            {
                multiSelectedIds.Remove(tileId);
            }
            selectedTileId = multiSelectedIds.Count == 1 ? GetSingleMultiSelectedId() : null;
            RefreshSelectionOverlays();
            return;
        }

        multiSelectedIds.Clear();
        SelectTile(selectedTileId == tileId ? null : tileId);
    }

    internal bool BeginPlacedTileDrag(string tileId, PointerEventData eventData, out Vector2 startBoardPos, out Vector2 pointerStartBoardPos, out float startAngle, out int startZ, out int dragZ)
    {
        startBoardPos = Vector2.zero;
        pointerStartBoardPos = Vector2.zero;
        startAngle = 0f;
        startZ = 0;
        dragZ = 0;

        if (!tilesById.TryGetValue(tileId, out SandboxTileData data) || data.IsLocked) return false;
        CloseSettingsPopover();

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out pointerStartBoardPos))
        {
            return false;
        }

        // Group Drag when dragging a tile inside a 2+ Multi-Selection
        if (multiSelectedIds.Count >= 2 && multiSelectedIds.Contains(tileId))
        {
            groupDragStartStates.Clear();
            groupDragStartStates.AddRange(CaptureMultiSelectedUnlockedStates(out _));
            if (groupDragStartStates.Count >= 2)
            {
                isGroupDragging = true;
                isDraggingTile = true;
                startBoardPos = data.Position;
                startAngle = data.AngleDegrees;
                startZ = data.ZOrder;
                dragZ = data.ZOrder;
                HideSnapPreview();
                RefreshSelectionOverlays();
                for (int i = 0; i < groupDragStartStates.Count; i++)
                {
                    if (tileViewsById.TryGetValue(groupDragStartStates[i].TileId, out TileVisualRef v) && v.Rect != null)
                    {
                        v.Rect.localScale = Vector3.one * 1.05f;
                    }
                }
                return true;
            }
        }

        // Single-Tile Drag
        isGroupDragging = false;
        isDraggingTile = true;
        startBoardPos = data.Position;
        startAngle = data.AngleDegrees;
        startZ = data.ZOrder;
        dragZ = ++nextZOrder;

        if (!multiSelectMode)
        {
            multiSelectedIds.Clear();
            SelectTile(tileId);
        }
        RefreshSelectionOverlays();

        if (tileViewsById.TryGetValue(tileId, out TileVisualRef view) && view.Root != null)
        {
            view.Root.transform.SetAsLastSibling();
            view.Rect.localScale = Vector3.one * 1.07f;
        }
        return true;
    }

    internal void UpdatePlacedTileDrag(string tileId, Vector2 startTilePos, Vector2 pointerStartBoardPos, PointerEventData eventData)
    {
        if (!isDraggingTile) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 currentBoardPt))
        {
            return;
        }

        Vector2 boardDelta = currentBoardPt - pointerStartBoardPos;

        if (isGroupDragging)
        {
            for (int i = 0; i < groupDragStartStates.Count; i++)
            {
                SandboxTileTransformState st = groupDragStartStates[i];
                if (tileViewsById.TryGetValue(st.TileId, out TileVisualRef v) && v.Rect != null)
                {
                    v.Rect.anchoredPosition = st.Position + boardDelta;
                }
            }
            return;
        }

        if (!tileViewsById.TryGetValue(tileId, out TileVisualRef view) || view.Rect == null) return;
        Vector2 rawPos = startTilePos + boardDelta;
        view.Rect.anchoredPosition = rawPos;

        if (config.MagnetSnapEnabled && tilesById.TryGetValue(tileId, out SandboxTileData dragged))
        {
            UpdateSnapPreviewForDrag(dragged, rawPos);
        }
    }

    internal void EndPlacedTileDrag(string tileId, Vector2 startTilePos, float startAngle, int startZ, int dragZ)
    {
        if (isGroupDragging)
        {
            isGroupDragging = false;
            isDraggingTile = false;

            List<SandboxTileTransformState> afterStates = new List<SandboxTileTransformState>(groupDragStartStates.Count);
            bool anyMoved = false;
            for (int i = 0; i < groupDragStartStates.Count; i++)
            {
                SandboxTileTransformState st = groupDragStartStates[i];
                Vector2 finalPos = st.Position;
                if (tileViewsById.TryGetValue(st.TileId, out TileVisualRef v) && v.Rect != null)
                {
                    v.Rect.localScale = Vector3.one;
                    finalPos = v.Rect.anchoredPosition;
                }
                if ((finalPos - st.Position).sqrMagnitude > 0.25f) anyMoved = true;
                afterStates.Add(new SandboxTileTransformState(st.TileId, finalPos, st.AngleDegrees, st.Scale));
            }

            if (anyMoved)
            {
                RoatanSoundFX.Instance?.PlayTilePlace();
                commandStack.ExecuteCommand(new BulkTransformCommand(this, groupDragStartStates, afterStates, $"Move Group ({afterStates.Count} tiles)"));
            }
            groupDragStartStates.Clear();
            RefreshSelectionOverlays();
            return;
        }

        isDraggingTile = false;
        bool snapped = hasActiveSnapCandidate;
        Vector2 snapTargetPos = activeSnapPos;
        float snapTargetAngle = activeSnapAngle;
        HideSnapPreview();

        if (!tilesById.TryGetValue(tileId, out SandboxTileData data)) return;
        if (!tileViewsById.TryGetValue(tileId, out TileVisualRef view) || view.Rect == null) return;

        view.Rect.localScale = Vector3.one;
        Vector2 endPos = snapped ? snapTargetPos : view.Rect.anchoredPosition;
        float endAngle = snapped ? snapTargetAngle : startAngle;

        if ((endPos - startTilePos).sqrMagnitude > 0.25f || !Mathf.Approximately(endAngle, startAngle))
        {
            RoatanSoundFX.Instance?.PlayTilePlace();
            commandStack.ExecuteCommand(new MoveTileCommand(
                this,
                tileId,
                startTilePos,
                startAngle,
                startZ,
                endPos,
                endAngle,
                dragZ));
        }
        else
        {
            view.Rect.anchoredPosition = startTilePos;
            SortTileSiblingsByZOrder();
        }

        RefreshSelectionOverlays();
    }

    // ==================== CAMERA, PAN, PINCH-ZOOM & RECENTER ====================

    private void Update()
    {
        if (!IsOpen || boardContent == null || tableViewport == null) return;

        if (toastObj != null && toastObj.activeSelf)
        {
            toastTimer -= Time.unscaledDeltaTime;
            if (toastTimer <= 0f) toastObj.SetActive(false);
            else if (toastTimer < 0.45f) toastCanvasGroup.alpha = Mathf.Clamp01(toastTimer / 0.45f);
        }

        Vector2 vpSize = tableViewport.rect.size;
        if (vpSize.x > 10f && vpSize.y > 10f &&
            (Mathf.Abs(vpSize.x - lastViewportSize.x) > 1f || Mathf.Abs(vpSize.y - lastViewportSize.y) > 1f))
        {
            lastViewportSize = vpSize;
            RecenterCamera(playSound: false, immediate: true);
        }

        if (Input.touchCount == 2 && !isDraggingTile && !isDraggingFromTray && !isDraggingRotationWheel && !isDraggingGroupWheel)
        {
            Touch t0 = Input.GetTouch(0);
            Touch t1 = Input.GetTouch(1);
            float dist = Vector2.Distance(t0.position, t1.position);
            Vector2 midScreen = (t0.position + t1.position) * 0.5f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(tableViewport, midScreen, null, out Vector2 midVp);

            if (!isPinching)
            {
                isPinching = true;
                lastPinchDistance = dist;
                lastPinchCenterVp = midVp;
            }
            else if (lastPinchDistance > 1f)
            {
                float ratio = dist / lastPinchDistance;
                ApplyZoomAroundViewportPoint(targetZoom * ratio, midVp);
                targetPan += (midVp - lastPinchCenterVp);
                ClampTargetPan();
                lastPinchDistance = dist;
                lastPinchCenterVp = midVp;
            }
        }
        else
        {
            isPinching = false;
        }

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f && !IsPointerOverHudControls(Input.mousePosition))
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(tableViewport, Input.mousePosition, null) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(tableViewport, Input.mousePosition, null, out Vector2 cursorVp))
            {
                ApplyZoomAroundViewportPoint(targetZoom * (1f + scroll * 0.12f), cursorVp);
            }
        }

        float damp = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
        currentZoom = Mathf.Lerp(currentZoom, targetZoom, damp);
        currentPan = Vector2.Lerp(currentPan, targetPan, damp);

        boardContent.localScale = Vector3.one * currentZoom;
        boardContent.anchoredPosition = currentPan;

        if (tileInspectorObj != null && tileInspectorObj.activeSelf)
        {
            PositionTileInspector();
        }
        UpdateMetricsHud(force: false);
    }

    private void ApplyZoomAroundViewportPoint(float newZoom, Vector2 vpPoint)
    {
        float clampedZoom = Mathf.Clamp(newZoom, MinZoom, MaxZoom);
        if (Mathf.Approximately(clampedZoom, targetZoom)) return;

        Vector2 boardPointUnderCursor = (vpPoint - targetPan) / Mathf.Max(0.05f, targetZoom);
        targetZoom = clampedZoom;
        targetPan = vpPoint - boardPointUnderCursor * targetZoom;
        ClampTargetPan();
    }

    internal void PanCameraByScreenDelta(Vector2 screenDelta)
    {
        if (isPinching || isDraggingTile || isDraggingFromTray || isDraggingRotationWheel || isDraggingGroupWheel || isDrawingMarquee || tableViewport == null) return;
        float canvasScale = tableViewport.lossyScale.x > 0.001f ? tableViewport.lossyScale.x : 1f;
        targetPan += screenDelta / canvasScale;
        ClampTargetPan();
    }

    internal void OnEmptyFeltSingleTap()
    {
        CloseSettingsPopover();
        if (multiSelectMode)
        {
            multiSelectedIds.Clear();
            selectedTileId = null;
            RefreshSelectionOverlays();
        }
        else
        {
            SelectTile(null);
        }
    }

    internal void OnEmptyFeltDoubleTap()
    {
        CloseSettingsPopover();
        RecenterCamera(playSound: true, immediate: false);
    }

    private void ClampTargetPan()
    {
        const float maxPan = 4200f;
        targetPan.x = Mathf.Clamp(targetPan.x, -maxPan, maxPan);
        targetPan.y = Mathf.Clamp(targetPan.y, -maxPan, maxPan);
    }

    private void ReframeForDynamicMode(bool immediate)
    {
        if (config.Mode != SandboxTableMode.Dynamic) return;
        RecenterCamera(playSound: false, immediate: immediate);
    }

    public void RecenterCamera(bool playSound, bool immediate = false)
    {
        if (playSound) RoatanSoundFX.Instance?.PlayTap();
        if (tableViewport == null || boardContent == null) return;

        ComputeSafeViewportMetrics(out float safeW, out float safeH, out Vector2 safeCenter);
        ComputeTargetFrameBounds(out float minX, out float maxX, out float minY, out float maxY, out bool hasBounds);

        if (!hasBounds)
        {
            targetZoom = 1f;
            targetPan = safeCenter;
        }
        else
        {
            float margin = config.Mode == SandboxTableMode.Static ? 64f : (TileUnitSize * 1.45f);
            float contentW = Mathf.Max(TileUnitSize * 4.0f, (maxX - minX) + margin * 2f);
            float contentH = Mathf.Max(TileUnitSize * 4.5f, (maxY - minY) + margin * 2f);

            float fit = Mathf.Min(safeW / contentW, safeH / contentH);
            float maxAutoZoom = config.Mode == SandboxTableMode.Static ? 1.55f : 1.25f;
            targetZoom = Mathf.Clamp(fit, MinZoom, maxAutoZoom);

            Vector2 contentCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            targetPan = safeCenter - contentCenter * targetZoom;
        }

        if (immediate)
        {
            currentZoom = targetZoom;
            currentPan = targetPan;
            boardContent.localScale = Vector3.one * currentZoom;
            boardContent.anchoredPosition = currentPan;
            PositionTileInspector();
            UpdateMetricsHud(force: true);
        }
    }

    private void ComputeSafeViewportMetrics(out float safeW, out float safeH, out Vector2 safeCenter)
    {
        float vpW = tableViewport != null && tableViewport.rect.width > 10f ? tableViewport.rect.width : 1040f;
        float vpH = tableViewport != null && tableViewport.rect.height > 10f ? tableViewport.rect.height : 1880f;

        float topMargin = (config.ShowIconLabels ? 114f : 86f) + (config.ShowMetricsHud ? 58f : 22f);
        float bottomMargin = (trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight) + 22f;
        const float sideMargin = 28f;

        safeW = Mathf.Max(240f, vpW - sideMargin * 2f);
        safeH = Mathf.Max(240f, vpH - topMargin - bottomMargin);
        safeCenter = new Vector2(0f, (bottomMargin - topMargin) * 0.5f);
    }

    private Vector2 GetViewportCenterInBoardSpace()
    {
        ComputeSafeViewportMetrics(out _, out _, out Vector2 safeCenter);
        return (safeCenter - targetPan) / Mathf.Max(0.1f, targetZoom);
    }

    private void ComputeTileOnlyBounds(out float minX, out float maxX, out float minY, out float maxY, out bool hasBounds)
    {
        hasBounds = false;
        minX = maxX = minY = maxY = 0f;
        foreach (SandboxTileData tile in tilesById.Values)
        {
            float effectiveScale = Mathf.Max(0.2f, tile.Scale * config.GlobalTileScale);
            float w = BaseTileW * effectiveScale;
            float h = BaseTileH * effectiveScale;
            float rad = tile.AngleDegrees * Mathf.Deg2Rad;
            float absCos = Mathf.Abs(Mathf.Cos(rad));
            float absSin = Mathf.Abs(Mathf.Sin(rad));
            float halfX = 0.5f * (w * absCos + h * absSin);
            float halfY = 0.5f * (w * absSin + h * absCos);

            float x0 = tile.Position.x - halfX;
            float x1 = tile.Position.x + halfX;
            float y0 = tile.Position.y - halfY;
            float y1 = tile.Position.y + halfY;

            if (!hasBounds)
            {
                hasBounds = true;
                minX = x0; maxX = x1; minY = y0; maxY = y1;
            }
            else
            {
                minX = Mathf.Min(minX, x0);
                maxX = Mathf.Max(maxX, x1);
                minY = Mathf.Min(minY, y0);
                maxY = Mathf.Max(maxY, y1);
            }
        }
    }

    private void ComputeTargetFrameBounds(out float minX, out float maxX, out float minY, out float maxY, out bool hasBounds)
    {
        if (config.Mode == SandboxTableMode.Static)
        {
            float halfW = config.StaticSizeTileUnits.x * TileUnitSize * 0.5f;
            float halfH = config.StaticSizeTileUnits.y * TileUnitSize * 0.5f;
            minX = -halfW; maxX = halfW; minY = -halfH; maxY = halfH;
            hasBounds = true;
            return;
        }
        ComputeTileOnlyBounds(out minX, out maxX, out minY, out maxY, out hasBounds);
    }

    private bool IsPointerOverHudControls(Vector2 screenPos)
    {
        if (layoutsModalObj != null && layoutsModalObj.activeSelf) return true;
        if (trayPanelRect != null && RectTransformUtility.RectangleContainsScreenPoint(trayPanelRect, screenPos, null))
            return true;
        if (topToolbarRect != null && RectTransformUtility.RectangleContainsScreenPoint(topToolbarRect, screenPos, null))
            return true;
        if (settingsPopoverObj != null && settingsPopoverObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(settingsPopoverRect, screenPos, null))
            return true;
        if (tileInspectorObj != null && tileInspectorObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(tileInspectorRect, screenPos, null))
            return true;
        if (groupActionBarObj != null && groupActionBarObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(groupActionBarRect, screenPos, null))
            return true;
        return false;
    }

    // ==================== VISUAL SYNC HELPERS ====================

    private void ApplyTableConfigVisuals(bool reframeCamera)
    {
        bool isStatic = config.Mode == SandboxTableMode.Static;
        Vector2 staticPx = config.StaticSizeTileUnits * TileUnitSize;

        if (staticTableFrameObj != null)
        {
            staticTableFrameObj.SetActive(isStatic);
            if (isStatic && staticTableFrameRect != null) staticTableFrameRect.sizeDelta = staticPx;
        }

        if (staticTableBadgeLabel != null)
        {
            staticTableBadgeLabel.text = $"STATIC • {Mathf.RoundToInt(config.StaticSizeTileUnits.x)}×{Mathf.RoundToInt(config.StaticSizeTileUnits.y)}";
        }

        if (gridOverlayObj != null)
        {
            gridOverlayObj.SetActive(config.ShowGrid);
            if (gridOverlayRect != null) gridOverlayRect.sizeDelta = isStatic ? staticPx : new Vector2(4960f, 4960f);
        }

        if (matchHudGhostObj != null) matchHudGhostObj.SetActive(config.ShowMatchHudGhost);

        RefreshAllTileVisualTransforms();
        RefreshTrayAvailability();
        RefreshToolbarActiveHighlights();
        SyncSettingsPopoverUI();
        UpdateMetricsHud(force: true);

        if (reframeCamera) RecenterCamera(playSound: false, immediate: false);
    }

    private void ApplyToolbarLabelMode(bool showLabels)
    {
        float barH = showLabels ? 110f : 84f;
        if (topToolbarRect != null) topToolbarRect.sizeDelta = new Vector2(-12f, barH);
        if (metricsChipRect != null) metricsChipRect.anchoredPosition = new Vector2(12f, -(barH + 14f));

        ApplyButtonListLabelMode(toolbarButtons, showLabels, 32f, 28f, 13f);
        ApplyInspectorLabelMode(showLabels);
        ApplyButtonListLabelMode(groupButtons, showLabels, 32f, 28f, 12f);

        PositionSettingsPopover();
        RefreshToolbarActiveHighlights();
    }

    private void ApplyInspectorLabelMode(bool showLabels)
    {
        ApplyButtonListLabelMode(inspectorButtons, showLabels, 34f, 30f, 13f);
    }

    private static void ApplyButtonListLabelMode(List<ToolbarButtonRef> list, bool showLabels, float iconOnlySize, float iconLabeledSize, float iconShiftY)
    {
        for (int i = 0; i < list.Count; i++)
        {
            ToolbarButtonRef b = list[i];
            if (b == null) continue;
            if (b.LabelObj != null) b.LabelObj.SetActive(showLabels);
            if (b.IconRect != null)
            {
                b.IconRect.anchoredPosition = showLabels ? new Vector2(0f, iconShiftY) : Vector2.zero;
                float sz = showLabels ? iconLabeledSize : iconOnlySize;
                b.IconRect.sizeDelta = new Vector2(sz, sz);
            }
        }
    }

    private void PositionSettingsPopover()
    {
        if (settingsPopoverRect != null)
        {
            float topOffset = config.ShowIconLabels ? -124f : -98f;
            settingsPopoverRect.anchoredPosition = new Vector2(0f, topOffset);
        }
    }

    private void SyncSettingsPopoverUI()
    {
        bool isStatic = config.Mode == SandboxTableMode.Static;

        if (dynamicModeBtnBg != null)
        {
            dynamicModeBtnBg.color = !isStatic ? GoldAccent : NavyButtonFill;
            dynamicModeBtnOutline.color = !isStatic ? Color.white : SubtleGoldBorder;
            dynamicModeBtnText.color = !isStatic ? NavyBg : Color.white;
        }
        if (staticModeBtnBg != null)
        {
            staticModeBtnBg.color = isStatic ? GoldAccent : NavyButtonFill;
            staticModeBtnOutline.color = isStatic ? Color.white : SubtleGoldBorder;
            staticModeBtnText.color = isStatic ? NavyBg : Color.white;
        }

        for (int i = 0; i < presetButtons.Count; i++)
        {
            StaticPresetButtonRef p = presetButtons[i];
            bool selected = isStatic &&
                            Mathf.Approximately(p.SizeUnits.x, config.StaticSizeTileUnits.x) &&
                            Mathf.Approximately(p.SizeUnits.y, config.StaticSizeTileUnits.y);
            p.Background.color = selected ? GoldAccent : NavyButtonFill;
            p.Outline.color = selected ? Color.white : SubtleGoldBorder;
            p.Label.color = selected ? NavyBg : (isStatic ? Color.white : MutedTextCol);
        }

        if (globalScaleSlider != null)
        {
            suppressSliderCallback = true;
            globalScaleSlider.value = Mathf.Clamp(config.GlobalTileScale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
            suppressSliderCallback = false;
        }
        if (globalScaleValueLabel != null) globalScaleValueLabel.text = $"{config.GlobalTileScale:0.00}×";

        if (metricsToggleBtnBg != null && metricsToggleBtnLabel != null)
        {
            metricsToggleBtnBg.color = config.ShowMetricsHud ? ActiveGoldFill : NavyButtonFill;
            metricsToggleBtnOutline.color = config.ShowMetricsHud ? GoldAccent : SubtleGoldBorder;
            metricsToggleBtnLabel.color = config.ShowMetricsHud ? GoldAccent : MutedTextCol;
            metricsToggleBtnLabel.text = config.ShowMetricsHud ? "Live Metrics Readout HUD: ON" : "Live Metrics Readout HUD: OFF";
        }

        if (settingsModeSummaryLabel != null)
        {
            settingsModeSummaryLabel.text = isStatic
                ? $"Static Mode • Fixed {Mathf.RoundToInt(config.StaticSizeTileUnits.x)}×{Mathf.RoundToInt(config.StaticSizeTileUnits.y)} portrait rails"
                : "Dynamic Mode • Auto-frames all placed tiles";
        }
    }

    private void RefreshToolbarActiveHighlights()
    {
        bool settingsOpen = settingsPopoverObj != null && settingsPopoverObj.activeSelf;
        bool layoutsOpen = layoutsModalObj != null && layoutsModalObj.activeSelf;
        ApplyToggleHighlight(multiSelectBtnRef, multiSelectMode);
        ApplyToggleHighlight(magnetSnapBtnRef, config.MagnetSnapEnabled);
        ApplyToggleHighlight(ghostHudBtnRef, config.ShowMatchHudGhost);
        ApplyToggleHighlight(settingsBtnRef, settingsOpen);
        ApplyToggleHighlight(gridBtnRef, config.ShowGrid);
        ApplyToggleHighlight(layoutsBtnRef, layoutsOpen);
        ApplyToggleHighlight(labelToggleBtnRef, config.ShowIconLabels);
    }

    private static void ApplyToggleHighlight(ToolbarButtonRef btnRef, bool active)
    {
        if (btnRef == null) return;
        btnRef.Background.color = active ? ActiveGoldFill : NavyButtonFill;
        btnRef.Outline.color = active ? GoldAccent : SubtleGoldBorder;
        if (btnRef.IconImage != null) btnRef.IconImage.color = active ? GoldAccent : Color.white;
    }

    private void OnHistoryStateChanged(bool canUndo, bool canRedo)
    {
        RefreshUndoRedoVisuals();
    }

    private void RefreshUndoRedoVisuals()
    {
        bool canUndo = commandStack != null && commandStack.CanUndo;
        bool canRedo = commandStack != null && commandStack.CanRedo;

        if (undoBtnRef != null)
        {
            undoBtnRef.Button.interactable = canUndo;
            undoBtnRef.CanvasGroup.alpha = canUndo ? 1f : 0.34f;
        }
        if (redoBtnRef != null)
        {
            redoBtnRef.Button.interactable = canRedo;
            redoBtnRef.CanvasGroup.alpha = canRedo ? 1f : 0.34f;
        }
    }

    private void RefreshClearButtonVisuals()
    {
        bool hasTiles = tilesById.Count > 0;
        if (clearBtnRef != null)
        {
            clearBtnRef.Button.interactable = hasTiles;
            clearBtnRef.CanvasGroup.alpha = hasTiles ? 1f : 0.34f;
        }
    }

    private void RefreshTrayAvailability()
    {
        Dictionary<string, int> countsByKey = new Dictionary<string, int>();
        foreach (SandboxTileData tile in tilesById.Values)
        {
            string key = tile.CanonicalDeckKey;
            countsByKey[key] = countsByKey.TryGetValue(key, out int c) ? c + 1 : 1;
        }

        int remainingUnique = 0;
        for (int i = 0; i < traySlots.Count; i++)
        {
            TraySlotRef slot = traySlots[i];
            int placedCount = countsByKey.TryGetValue(slot.CanonicalKey, out int c) ? c : 0;

            if (config.InfiniteSpawner)
            {
                slot.CanvasGroup.alpha = 1f;
                slot.TileImg.color = Color.white;
                if (slot.CountBadgeObj != null)
                {
                    slot.CountBadgeObj.SetActive(placedCount > 0);
                    if (placedCount > 0 && slot.CountBadgeLabel != null) slot.CountBadgeLabel.text = $"×{placedCount}";
                }
            }
            else
            {
                bool available = placedCount == 0;
                if (available) remainingUnique++;
                slot.CanvasGroup.alpha = available ? 1f : 0.24f;
                slot.TileImg.color = available ? Color.white : new Color(0.70f, 0.75f, 0.80f, 1f);
                if (slot.CountBadgeObj != null)
                {
                    slot.CountBadgeObj.SetActive(placedCount > 1);
                    if (placedCount > 1 && slot.CountBadgeLabel != null) slot.CountBadgeLabel.text = $"×{placedCount}";
                }
            }
        }

        if (trayCountBadgeLabel != null)
        {
            trayCountBadgeLabel.text = config.InfiniteSpawner ? $"{tilesById.Count} placed" : $"{remainingUnique}/28 left";
        }

        if (spawnerModePillLabel != null && spawnerModePillBg != null)
        {
            if (config.InfiniteSpawner)
            {
                spawnerModePillBg.color = GoldAccent;
                spawnerModePillOutline.color = Color.white;
                spawnerModePillLabel.color = NavyBg;
                spawnerModePillLabel.text = "Spawner: INFINITE ∞";
            }
            else
            {
                spawnerModePillBg.color = NavyButtonFill;
                spawnerModePillOutline.color = GoldAccent;
                spawnerModePillLabel.color = GoldAccent;
                spawnerModePillLabel.text = "Deck: UNIQUE (28)";
            }
        }
    }

    // ==================== SMALL UI HELPERS ====================

    private GameObject CreateRoundedCard(Transform parent, string name, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        Image img = obj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.RoundedCardSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        return obj;
    }

    private Button CreatePillButton(Transform parent, string name, string label, Color color, Vector2 pos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = CreateRoundedCard(parent, name, color, pos, size);
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = obj.GetComponent<Image>();
        btn.onClick.AddListener(onClick);

        if (!string.IsNullOrEmpty(label))
        {
            TMP_Text txt = CreateText(obj.transform, "Label", label, fontSize, FontStyles.Bold, Color.white, Vector2.zero, size - new Vector2(14f, 8f));
            txt.raycastTarget = false;
        }
        return btn;
    }

    private TMP_InputField CreateInputField(Transform parent, string name, string placeholder, string initialValue, Vector2 pos, Vector2 size)
    {
        GameObject obj = CreateRoundedCard(parent, name, NavyPanelDark, pos, size);
        CreateOutline(obj.transform, SubtleGoldBorder);

        GameObject textArea = new GameObject("TextArea");
        textArea.transform.SetParent(obj.transform, false);
        RectTransform taRect = textArea.AddComponent<RectTransform>();
        taRect.anchorMin = Vector2.zero;
        taRect.anchorMax = Vector2.one;
        taRect.offsetMin = new Vector2(16f, 6f);
        taRect.offsetMax = new Vector2(-16f, -6f);
        textArea.AddComponent<RectMask2D>();

        TMP_Text ph = CreateText(textArea.transform, "Placeholder", placeholder, 22, FontStyles.Italic, new Color(0.55f, 0.68f, 0.76f, 0.85f), Vector2.zero, Vector2.zero);
        RectTransform phRect = ph.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = Vector2.zero;
        phRect.offsetMax = Vector2.zero;
        ph.alignment = TextAlignmentOptions.MidlineLeft;
        ph.enableWordWrapping = false;

        TMP_Text txt = CreateText(textArea.transform, "Text", "", 23, FontStyles.Normal, Color.white, Vector2.zero, Vector2.zero);
        RectTransform tRect = txt.GetComponent<RectTransform>();
        tRect.anchorMin = Vector2.zero;
        tRect.anchorMax = Vector2.one;
        tRect.offsetMin = Vector2.zero;
        tRect.offsetMax = Vector2.zero;
        txt.alignment = TextAlignmentOptions.MidlineLeft;
        txt.enableWordWrapping = false;

        TMP_InputField input = obj.AddComponent<TMP_InputField>();
        input.textViewport = taRect;
        input.textComponent = txt;
        input.placeholder = ph;
        input.text = initialValue ?? string.Empty;
        return input;
    }

    private static Image CreateOutline(Transform parent, Color color)
    {
        GameObject outlineObj = new GameObject("Outline");
        outlineObj.transform.SetParent(parent, false);
        RectTransform rect = outlineObj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image img = outlineObj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.RoundedOutlineSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Image CreateIcon(Transform parent, string name, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        Image img = obj.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private TMP_Text CreateText(Transform parent, string name, string content, int fontSize, FontStyles style, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = true;
        return tmp;
    }

    // ==================== INPUT HELPER COMPONENTS ====================

    private sealed class SandboxFeltInputSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private Vector2 pointerDownPos;
        private bool movedTooFar;
        private bool marqueeDragging;
        private float lastTapTime = -10f;
        private Vector2 lastTapPos;

        public void Bind(RoatanSandboxController controller)
        {
            owner = controller;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Input.touchCount >= 2)
            {
                movedTooFar = true;
                return;
            }
            pointerDownPos = eventData.position;
            movedTooFar = false;
            marqueeDragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            movedTooFar = true;
            if (owner.IsMultiSelectMarqueeActive)
            {
                marqueeDragging = true;
                owner.BeginMarquee(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            if (Vector2.Distance(eventData.position, pointerDownPos) > TapCancelDragDistancePx)
            {
                movedTooFar = true;
            }
            if (marqueeDragging)
            {
                owner.UpdateMarquee(eventData);
            }
            else
            {
                owner.PanCameraByScreenDelta(eventData.delta);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (marqueeDragging && owner != null)
            {
                marqueeDragging = false;
                owner.EndMarquee(eventData);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (marqueeDragging && owner != null)
            {
                marqueeDragging = false;
                owner.EndMarquee(eventData);
                return;
            }
            if (owner == null || movedTooFar || Input.touchCount > 1) return;
            if (Vector2.Distance(eventData.position, pointerDownPos) > TapCancelDragDistancePx) return;

            float now = Time.unscaledTime;
            bool isDoubleTap = eventData.clickCount >= 2 ||
                               ((now - lastTapTime) <= DoubleTapMaxInterval &&
                                Vector2.Distance(eventData.position, lastTapPos) <= DoubleTapMaxDistancePx);

            if (isDoubleTap)
            {
                lastTapTime = -10f;
                owner.OnEmptyFeltDoubleTap();
            }
            else
            {
                lastTapTime = now;
                lastTapPos = eventData.position;
                owner.OnEmptyFeltSingleTap();
            }
        }
    }

    private sealed class SandboxTileInputHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private string tileId;
        private Vector2 pointerDownPos;
        private bool isDragging;
        private Vector2 dragStartTilePos;
        private Vector2 dragPointerStartBoardPos;
        private float dragStartAngle;
        private int dragStartZ;
        private int dragActiveZ;

        public void Bind(RoatanSandboxController controller, string id)
        {
            owner = controller;
            tileId = id;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointerDownPos = eventData.position;
            isDragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            isDragging = owner.BeginPlacedTileDrag(
                tileId,
                eventData,
                out dragStartTilePos,
                out dragPointerStartBoardPos,
                out dragStartAngle,
                out dragStartZ,
                out dragActiveZ);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            owner.UpdatePlacedTileDrag(tileId, dragStartTilePos, dragPointerStartBoardPos, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            isDragging = false;
            owner.EndPlacedTileDrag(tileId, dragStartTilePos, dragStartAngle, dragStartZ, dragActiveZ);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (isDragging || owner == null) return;
            if (Vector2.Distance(eventData.position, pointerDownPos) <= TapCancelDragDistancePx)
            {
                owner.OnPlacedTileTapped(tileId);
            }
        }
    }

    private sealed class SandboxRotationWheelHandler : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerUpHandler
    {
        private RectTransform dialRect;
        private Func<Vector2, bool> onBegin;
        private Action<Vector2> onUpdate;
        private Action onEnd;
        private bool activeDrag;

        public void Bind(RectTransform dial, Func<Vector2, bool> beginCb, Action<Vector2> updateCb, Action endCb)
        {
            dialRect = dial;
            onBegin = beginCb;
            onUpdate = updateCb;
            onEnd = endCb;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (dialRect == null || onBegin == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dialRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                activeDrag = onBegin(localPt);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!activeDrag) OnPointerDown(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!activeDrag || dialRect == null || onUpdate == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dialRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                onUpdate(localPt);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            FinishDrag();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            FinishDrag();
        }

        private void FinishDrag()
        {
            if (!activeDrag) return;
            activeDrag = false;
            onEnd?.Invoke();
        }
    }

    private sealed class SandboxTrayTileHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private ScrollRect parentScroll;
        private int pipA;
        private int pipB;

        private Vector2 pointerDownPos;
        private bool dragStarted;
        private bool draggingToFelt;
        private bool forwardingToScroll;

        public void Bind(RoatanSandboxController controller, ScrollRect scrollRect, int a, int b)
        {
            owner = controller;
            parentScroll = scrollRect;
            pipA = a;
            pipB = b;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointerDownPos = eventData.position;
            dragStarted = false;
            draggingToFelt = false;
            forwardingToScroll = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null) return;
            dragStarted = true;

            Vector2 delta = eventData.position - pointerDownPos;
            bool upwardIntent = delta.y > 10f && Mathf.Abs(delta.y) >= Mathf.Abs(delta.x) * 0.75f;

            if (upwardIntent && owner.CanSpawnTileFromTray(pipA, pipB))
            {
                draggingToFelt = true;
                owner.BeginTrayGhostDrag(pipA, pipB, eventData);
            }
            else if (parentScroll != null)
            {
                forwardingToScroll = true;
                parentScroll.OnBeginDrag(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner == null) return;

            if (forwardingToScroll &&
                owner.CanSpawnTileFromTray(pipA, pipB) &&
                owner.trayPanelRect != null &&
                !RectTransformUtility.RectangleContainsScreenPoint(owner.trayPanelRect, eventData.position, eventData.pressEventCamera))
            {
                parentScroll?.OnEndDrag(eventData);
                forwardingToScroll = false;
                draggingToFelt = true;
                owner.BeginTrayGhostDrag(pipA, pipB, eventData);
            }

            if (draggingToFelt) owner.UpdateTrayGhostDrag(eventData);
            else if (forwardingToScroll && parentScroll != null) parentScroll.OnDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (draggingToFelt && owner != null) owner.CommitTrayGhostDrag(pipA, pipB, eventData);
            else if (forwardingToScroll && parentScroll != null) parentScroll.OnEndDrag(eventData);
            draggingToFelt = false;
            forwardingToScroll = false;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (dragStarted || draggingToFelt || forwardingToScroll || owner == null) return;
            if (Vector2.Distance(eventData.position, pointerDownPos) <= TapCancelDragDistancePx)
            {
                owner.SpawnTileAtViewportCenter(pipA, pipB);
            }
        }
    }

    private sealed class SandboxSliderCommitHook : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private Action onDown;
        private Action onUp;

        public void Bind(Action onPointerDown, Action onPointerUp)
        {
            onDown = onPointerDown;
            onUp = onPointerUp;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            onDown?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            onUp?.Invoke();
        }
    }
}
