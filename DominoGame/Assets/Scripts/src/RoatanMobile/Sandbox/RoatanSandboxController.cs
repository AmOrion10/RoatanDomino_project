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
    private const float EdgeRulerThickness = 36f;
    private const float PocketRulerBodyHeight = 74f;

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
    public int TextBoxCount => textBoxesById.Count;
    public int DrawStrokeCount => drawStrokesById.Count;

    // Procedurally generated Sandbox tool icons (cached across sessions)
    private static Sprite iconTextToolSprite;
    private static Sprite iconDrawPenSprite;
    private static Sprite iconEraserSprite;
    private static Sprite iconPillBgSprite;
    private static Sprite iconRulerSprite;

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

    // Draggable board-space text boxes
    private readonly Dictionary<string, SandboxTextBoxData> textBoxesById = new Dictionary<string, SandboxTextBoxData>();
    private readonly Dictionary<string, TextBoxVisualRef> textBoxViewsById = new Dictionary<string, TextBoxVisualRef>();
    private string selectedTextBoxId;
    private bool isDraggingTextBox;
    private string activeTextColorHex = SandboxAnnotationPalette.GoldHex;
    private string editingTextBoxId;
    private int textBoxCascadeIndex;

    // Freehand pen/pencil drawing strokes
    private readonly Dictionary<string, SandboxDrawStrokeData> drawStrokesById = new Dictionary<string, SandboxDrawStrokeData>();
    private readonly Dictionary<string, DrawStrokeVisualRef> drawStrokeViewsById = new Dictionary<string, DrawStrokeVisualRef>();
    private bool drawMode;
    private bool drawEraserMode;
    private string activeDrawColorHex = SandboxAnnotationPalette.GoldHex;
    private float activeDrawThickness = SandboxDrawStrokeData.PresetMediumThickness;
    private bool isDrawingStroke;
    private SandboxDrawStrokeData activeStrokeDraft;
    private DrawStrokeVisualRef activeStrokeDraftView;
    private bool isErasingStrokes;
    private Vector2 lastEraseBoardPos;
    private readonly List<SandboxDrawStrokeData> pendingErasedStrokes = new List<SandboxDrawStrokeData>();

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
    private Image snapPreviewFillImg;
    private Image snapPreviewFaceImg;
    private Image snapPreviewOutlineImg;
    private bool hasActiveSnapCandidate;
    private Vector2 activeSnapPos;
    private float activeSnapAngle;
    private string activeSnapKey;
    private int trayDragPipA;
    private int trayDragPipB;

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
    private CanvasGroup tilesLayerCanvasGroup;
    private RectTransform drawStrokesLayer;
    private RectTransform textBoxesLayer;
    private CanvasGroup textBoxesLayerCanvasGroup;
    private RectTransform pocketRulerLayer;
    private CanvasGroup pocketRulerCanvasGroup;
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

    // Compact Auto-Match Pips Sub-Pill (shown beneath top toolbar when Magnet Snap is active)
    private GameObject snapMatchSubPillObj;
    private RectTransform snapMatchSubPillRect;
    private Image snapMatchSubPillBg;
    private Image snapMatchSubPillOutline;
    private Image snapMatchSubPillIcon;
    private TMP_Text snapMatchSubPillLabel;

    // Top Icon-First Toolbar UI (15 buttons)
    private RectTransform topToolbarRect;
    private readonly List<ToolbarButtonRef> toolbarButtons = new List<ToolbarButtonRef>();
    private ToolbarButtonRef undoBtnRef;
    private ToolbarButtonRef redoBtnRef;
    private ToolbarButtonRef multiSelectBtnRef;
    private ToolbarButtonRef textToolBtnRef;
    private ToolbarButtonRef drawToolBtnRef;
    private ToolbarButtonRef magnetSnapBtnRef;
    private ToolbarButtonRef ghostHudBtnRef;
    private ToolbarButtonRef settingsBtnRef;
    private ToolbarButtonRef gridBtnRef;
    private ToolbarButtonRef rulerBtnRef;
    private ToolbarButtonRef layoutsBtnRef;
    private ToolbarButtonRef clearBtnRef;
    private ToolbarButtonRef labelToggleBtnRef;

    // Floating Ruler Controls Pill UI
    private GameObject rulerControlsPillObj;
    private RectTransform rulerControlsPillRect;
    private Image rulerEdgeToggleBg;
    private Image rulerEdgeToggleOutline;
    private TMP_Text rulerEdgeToggleLabel;
    private Image rulerPocketToggleBg;
    private Image rulerPocketToggleOutline;
    private TMP_Text rulerPocketToggleLabel;
    private Image rulerUnitsToggleBg;
    private Image rulerUnitsToggleOutline;
    private TMP_Text rulerUnitsToggleLabel;

    // Table Edge Rulers (Microsoft Word / Excel style) UI & Render Cache
    private GameObject edgeRulersRootObj;
    private RectTransform edgeRulerCornerRect;
    private TMP_Text edgeRulerCornerUnitLabel;
    private RectTransform topEdgeRulerRect;
    private SandboxEdgeRulerGraphic topEdgeRulerGraphic;
    private RectTransform topEdgeRulerLabelsRoot;
    private readonly List<TMP_Text> topEdgeRulerLabels = new List<TMP_Text>();
    private RectTransform leftEdgeRulerRect;
    private SandboxEdgeRulerGraphic leftEdgeRulerGraphic;
    private RectTransform leftEdgeRulerLabelsRoot;
    private readonly List<TMP_Text> leftEdgeRulerLabels = new List<TMP_Text>();
    private float lastRulerZoom = -1f;
    private Vector2 lastRulerPan = new Vector2(float.NaN, float.NaN);
    private Vector2 lastRulerVpSize = Vector2.zero;
    private float lastRulerTopInset = -1f;
    private float lastRulerBottomInset = -1f;
    private SandboxRulerUnitMode lastRulerUnitMode = SandboxRulerUnitMode.Tiles;
    private bool lastRulerHasGuide;
    private bool lastRulerGuideEmphasis;
    private Vector4 lastRulerGuideX;
    private Vector4 lastRulerGuideY;
    private bool edgeRulersDirty = true;

    // Active Tile Drag Guide tracking for Edge Ruler crosshairs
    private bool hasActiveTileDragGuide;
    private Vector2 activeTileDragGuideCenter;
    private Vector2 activeTileDragGuideHalfExtents;

    // Draggable, Rotatable & Resizable Board-Space Pocket Ruler
    private SandboxPocketRulerData pocketRulerState;
    private GameObject pocketRulerRootObj;
    private RectTransform pocketRulerRect;
    private RectTransform pocketRulerBodyRect;
    private Image pocketRulerBodyBg;
    private Image pocketRulerBodyOutline;
    private SandboxPocketRulerGraphic pocketRulerGraphic;
    private RectTransform pocketRulerLabelsRoot;
    private readonly List<TMP_Text> pocketRulerLabels = new List<TMP_Text>();
    private RectTransform pocketRulerFlipBtnRect;
    private TMP_Text pocketRulerFlipBtnLabel;
    private RectTransform pocketRulerResizeGripRect;
    private Image pocketRulerResizeGripBg;
    private Image pocketRulerResizeGripOutline;
    private RectTransform pocketRulerRotateStemRect;
    private RectTransform pocketRulerRotateHandleRect;
    private Image pocketRulerRotateHandleBg;
    private Image pocketRulerRotateHandleOutline;
    private RectTransform pocketRulerReadoutBadgeRect;
    private TMP_Text pocketRulerReadoutLabel;
    private bool isDraggingPocketRuler;
    private bool isResizingPocketRuler;
    private bool isRotatingPocketRuler;
    private float lastPocketRulerHandleZoom = -1f;

    // Floating Freehand Draw Palette Bar UI
    private GameObject drawPaletteBarObj;
    private RectTransform drawPaletteBarRect;
    private readonly List<ColorSwatchButtonRef> drawColorSwatches = new List<ColorSwatchButtonRef>();
    private readonly List<StrokePresetButtonRef> drawWeightPresets = new List<StrokePresetButtonRef>();
    private RectTransform drawPreviewDotRect;
    private Image drawPreviewDotImg;
    private Image drawPreviewDotContrastRing;
    private TMP_Text drawThicknessValueLabel;
    private Image drawEraserBtnBg;
    private Image drawEraserBtnOutline;
    private Image drawEraserBtnIcon;
    private TMP_Text drawEraserBtnLabel;
    private Button drawClearStrokesBtn;
    private CanvasGroup drawClearStrokesCg;

    // Text Box Input Modal & Contextual Text Inspector UI
    private GameObject textInputModalObj;
    private TMP_Text textInputModalTitle;
    private TMP_InputField textInputModalField;
    private TMP_Text textInputModalConfirmLabel;
    private readonly List<ColorSwatchButtonRef> modalTextColorSwatches = new List<ColorSwatchButtonRef>();

    private GameObject textBoxInspectorObj;
    private RectTransform textBoxInspectorRect;
    private TMP_Text textInspectorHeaderLabel;
    private RectTransform textInspectorActionRowRect;
    private readonly List<ToolbarButtonRef> textInspectorButtons = new List<ToolbarButtonRef>();
    private ToolbarButtonRef textInspEditBtnRef;
    private ToolbarButtonRef textInspPillBtnRef;
    private ToolbarButtonRef textInspDuplicateBtnRef;
    private ToolbarButtonRef textInspDeleteBtnRef;
    private TMP_Text textInspSizeValueLabel;
    private readonly List<ColorSwatchButtonRef> textInspColorSwatches = new List<ColorSwatchButtonRef>();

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
    private Button inspQuickFlip180Btn;
    private CanvasGroup inspQuickFlip180Cg;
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

    private class TextBoxVisualRef
    {
        public string Id;
        public GameObject Root;
        public RectTransform Rect;
        public Image PillBg;
        public Image PillBorder;
        public TMP_Text Label;
        public SandboxTextBoxInputHandler InputHandler;
    }

    private class DrawStrokeVisualRef
    {
        public string Id;
        public GameObject Root;
        public RectTransform Rect;
        public SandboxStrokeGraphic Graphic;
    }

    private class ColorSwatchButtonRef
    {
        public string ColorHex;
        public Image FillImg;
        public Image ActiveRingImg;
    }

    private class StrokePresetButtonRef
    {
        public float Thickness;
        public Image Background;
        public Image Outline;
        public Image DotImg;
        public TMP_Text Label;
    }

    // ==================== LIFECYCLE ====================

    public void Initialize(RectTransform safeAreaParent, TMP_FontAsset font, Action onExit)
    {
        safeAreaRoot = safeAreaParent;
        uiFont = font != null ? font : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        onExitRequested = onExit;

        RoatanVisualAssets.EnsureInitialized();
        EnsureSandboxToolIcons();

        config = SandboxTableConfig.CreateDefaultWithPrefs();
        pocketRulerState = SandboxPocketRulerData.LoadFromPrefs();
        commandStack = new SandboxCommandStack(SandboxCommandStack.DefaultCapacity);
        commandStack.HistoryStateChanged += OnHistoryStateChanged;

        BuildSandboxUI();
        ApplyTableConfigVisuals(reframeCamera: false);
        ApplyToolbarLabelMode(config.ShowIconLabels);
        RefreshUndoRedoVisuals();
        RefreshClearButtonVisuals();
        RefreshTrayAvailability();
        RefreshSelectionOverlays();
        SyncDrawPaletteUI();
        SyncRulerControlsPillUI();
        SyncPocketRulerVisual(force: true);
        UpdateEdgeRulersLayout();
        UpdateEdgeRulers(force: true);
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
        CloseRulerControlsPill();
        CloseLayoutsModal();
        CloseTextInputModal();
        SetDrawMode(false);
        SetMultiSelectMode(false);
        SelectTile(null);
        SelectTextBox(null);
        isDraggingPocketRuler = false;
        isResizingPocketRuler = false;
        isRotatingPocketRuler = false;
        hasActiveTileDragGuide = false;
        ApplyToolbarLabelMode(config.ShowIconLabels);
        ApplyTableConfigVisuals(reframeCamera: false);
        RefreshUndoRedoVisuals();
        RefreshClearButtonVisuals();
        RefreshTrayAvailability();
        RecenterCamera(playSound: false, immediate: true);
        SyncRulerControlsPillUI();
        SyncPocketRulerVisual(force: true);
        UpdateEdgeRulersLayout();
        UpdateEdgeRulers(force: true);
        UpdateMetricsHud(force: true);
    }

    public void HideSandbox()
    {
        if (sandboxRoot == null) return;
        EndTrayGhostDrag();
        CancelActiveStrokeDraft();
        FinishPendingEraseSwipe();
        HideSnapPreview();
        HideMarqueeBox();
        CloseSettingsPopover();
        CloseRulerControlsPill();
        CloseLayoutsModal();
        CloseTextInputModal();
        SelectTile(null);
        SelectTextBox(null);
        SetDrawMode(false);
        multiSelectedIds.Clear();
        multiSelectMode = false;
        isDraggingTile = false;
        isDraggingTextBox = false;
        isGroupDragging = false;
        isDraggingRotationWheel = false;
        isDraggingGroupWheel = false;
        isDraggingPocketRuler = false;
        isResizingPocketRuler = false;
        isRotatingPocketRuler = false;
        hasActiveTileDragGuide = false;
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
        BuildTableEdgeRulers();
        BuildLiveMetricsChip();
        BuildSnapMatchSubPill();
        BuildRulerControlsPill();
        BuildDrawPaletteBar();
        BuildTopToolbar();
        BuildTableSettingsPopover();
        BuildBottomTileTray();
        BuildContextualTileInspector();
        BuildContextualTextBoxInspector();
        BuildGroupActionBar();
        BuildLayoutsModal();
        BuildTextInputModal();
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
        tilesLayerCanvasGroup = tilesObj.AddComponent<CanvasGroup>();
        tilesLayerCanvasGroup.blocksRaycasts = true;

        GameObject strokesObj = new GameObject("SandboxDrawStrokesLayer");
        strokesObj.transform.SetParent(boardContent, false);
        drawStrokesLayer = strokesObj.AddComponent<RectTransform>();
        drawStrokesLayer.anchorMin = new Vector2(0.5f, 0.5f);
        drawStrokesLayer.anchorMax = new Vector2(0.5f, 0.5f);
        drawStrokesLayer.pivot = new Vector2(0.5f, 0.5f);
        drawStrokesLayer.sizeDelta = Vector2.zero;
        drawStrokesLayer.anchoredPosition = Vector2.zero;

        GameObject textBoxesObj = new GameObject("SandboxTextBoxesLayer");
        textBoxesObj.transform.SetParent(boardContent, false);
        textBoxesLayer = textBoxesObj.AddComponent<RectTransform>();
        textBoxesLayer.anchorMin = new Vector2(0.5f, 0.5f);
        textBoxesLayer.anchorMax = new Vector2(0.5f, 0.5f);
        textBoxesLayer.pivot = new Vector2(0.5f, 0.5f);
        textBoxesLayer.sizeDelta = Vector2.zero;
        textBoxesLayer.anchoredPosition = Vector2.zero;
        textBoxesLayerCanvasGroup = textBoxesObj.AddComponent<CanvasGroup>();
        textBoxesLayerCanvasGroup.blocksRaycasts = true;

        GameObject pocketRulerLayerObj = new GameObject("SandboxPocketRulerLayer");
        pocketRulerLayerObj.transform.SetParent(boardContent, false);
        pocketRulerLayer = pocketRulerLayerObj.AddComponent<RectTransform>();
        pocketRulerLayer.anchorMin = new Vector2(0.5f, 0.5f);
        pocketRulerLayer.anchorMax = new Vector2(0.5f, 0.5f);
        pocketRulerLayer.pivot = new Vector2(0.5f, 0.5f);
        pocketRulerLayer.sizeDelta = Vector2.zero;
        pocketRulerLayer.anchoredPosition = Vector2.zero;
        pocketRulerCanvasGroup = pocketRulerLayerObj.AddComponent<CanvasGroup>();
        pocketRulerCanvasGroup.blocksRaycasts = false;
        BuildPocketRulerVisual();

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

        snapPreviewFillImg = snapPreviewObj.AddComponent<Image>();
        snapPreviewFillImg.sprite = RoatanVisualAssets.RoundedCardSprite;
        snapPreviewFillImg.type = Image.Type.Sliced;
        snapPreviewFillImg.color = new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.22f);
        snapPreviewFillImg.raycastTarget = false;

        GameObject facePreviewObj = new GameObject("FacePreview");
        facePreviewObj.transform.SetParent(snapPreviewObj.transform, false);
        RectTransform fpRt = facePreviewObj.AddComponent<RectTransform>();
        fpRt.anchorMin = Vector2.zero;
        fpRt.anchorMax = Vector2.one;
        fpRt.offsetMin = Vector2.zero;
        fpRt.offsetMax = Vector2.zero;
        snapPreviewFaceImg = facePreviewObj.AddComponent<Image>();
        snapPreviewFaceImg.color = new Color(1f, 1f, 1f, 0.48f);
        snapPreviewFaceImg.raycastTarget = false;

        snapPreviewOutlineImg = CreateOutline(snapPreviewObj.transform, GoldAccent);
        snapPreviewOutlineImg.raycastTarget = false;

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

    private void BuildSnapMatchSubPill()
    {
        snapMatchSubPillObj = CreateRoundedCard(sandboxRoot.transform, "SandboxSnapMatchSubPill", NavyButtonFill, Vector2.zero, new Vector2(292f, 42f));
        snapMatchSubPillRect = snapMatchSubPillObj.GetComponent<RectTransform>();
        snapMatchSubPillRect.anchorMin = new Vector2(1f, 1f);
        snapMatchSubPillRect.anchorMax = new Vector2(1f, 1f);
        snapMatchSubPillRect.pivot = new Vector2(1f, 1f);
        snapMatchSubPillRect.anchoredPosition = new Vector2(-12f, -100f);

        snapMatchSubPillBg = snapMatchSubPillObj.GetComponent<Image>();
        snapMatchSubPillBg.raycastTarget = true;
        snapMatchSubPillOutline = CreateOutline(snapMatchSubPillObj.transform, GoldAccent);

        Button pillBtn = snapMatchSubPillObj.AddComponent<Button>();
        pillBtn.targetGraphic = snapMatchSubPillBg;
        pillBtn.onClick.AddListener(OnToggleMagnetAutoMatchClicked);

        snapMatchSubPillIcon = CreateIcon(snapMatchSubPillObj.transform, "MatchIcon", RoatanVisualAssets.IconDominoMiniSprite, GoldAccent, Vector2.zero, new Vector2(22f, 22f));
        RectTransform iconRt = snapMatchSubPillIcon.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0f, 0.5f);
        iconRt.anchorMax = new Vector2(0f, 0.5f);
        iconRt.pivot = new Vector2(0f, 0.5f);
        iconRt.anchoredPosition = new Vector2(12f, 0f);

        snapMatchSubPillLabel = CreateText(snapMatchSubPillObj.transform, "MatchLabel", "Match Pips: ON", 18, FontStyles.Bold, GoldAccent, Vector2.zero, Vector2.zero);
        RectTransform lblRt = snapMatchSubPillLabel.GetComponent<RectTransform>();
        lblRt.anchorMin = Vector2.zero;
        lblRt.anchorMax = Vector2.one;
        lblRt.offsetMin = new Vector2(40f, 2f);
        lblRt.offsetMax = new Vector2(-10f, -2f);
        snapMatchSubPillLabel.alignment = TextAlignmentOptions.MidlineLeft;
        snapMatchSubPillLabel.enableWordWrapping = false;
        snapMatchSubPillLabel.enableAutoSizing = true;
        snapMatchSubPillLabel.fontSizeMin = 13f;
        snapMatchSubPillLabel.fontSizeMax = 18f;
        snapMatchSubPillLabel.raycastTarget = false;

        SyncSnapMatchSubPillUI();
    }

    private void SyncSnapMatchSubPillUI()
    {
        if (snapMatchSubPillObj == null) return;
        snapMatchSubPillObj.SetActive(config.MagnetSnapEnabled);
        if (!config.MagnetSnapEnabled) return;

        bool matchOn = config.MagnetAutoMatchPips;
        if (snapMatchSubPillBg != null) snapMatchSubPillBg.color = matchOn ? ActiveGoldFill : NavyButtonFill;
        if (snapMatchSubPillOutline != null) snapMatchSubPillOutline.color = matchOn ? GoldAccent : SubtleGoldBorder;
        if (snapMatchSubPillIcon != null) snapMatchSubPillIcon.color = matchOn ? GoldAccent : MutedTextCol;
        if (snapMatchSubPillLabel != null)
        {
            snapMatchSubPillLabel.color = matchOn ? GoldAccent : MutedTextCol;
            snapMatchSubPillLabel.text = matchOn ? "Match Pips: ON" : "Match Pips: OFF (Free)";
        }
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

    // ==================== TOP TOOLBAR (14 ICON-FIRST BUTTONS) ====================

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
        hlg.padding = new RectOffset(5, 5, 6, 6);
        hlg.spacing = 3f;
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
        textToolBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnTextTool", iconTextToolSprite, "Text", Color.white, OnTextToolClicked);
        drawToolBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnDrawTool", iconDrawPenSprite, "Draw", Color.white, OnToggleDrawModeClicked);
        magnetSnapBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnMagnetSnap", RoatanVisualAssets.IconMagnetSprite, "Snap", Color.white, OnToggleMagnetSnapClicked);
        ghostHudBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnGhostHud", RoatanVisualAssets.IconGhostHudSprite, "HUD", Color.white, OnToggleGhostHudClicked);
        settingsBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnSettings", RoatanVisualAssets.IconSlidersSprite, "Table", GoldAccent, ToggleSettingsPopover);
        gridBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnGrid", RoatanVisualAssets.IconGridLinesSprite, "Grid", Color.white, OnGridToggleClicked);
        rulerBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnRuler", iconRulerSprite, "Ruler", GoldAccent, ToggleRulerControlsPill);
        CreateToolbarButton(barObj.transform, toolbarButtons, "BtnRecenter", RoatanVisualAssets.IconRecenterSprite, "Fit", Color.white, () => RecenterCamera(playSound: true, immediate: false));
        layoutsBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnLayouts", RoatanVisualAssets.IconSaveLoadSprite, "Save", GoldAccent, ToggleLayoutsModal);
        clearBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnClear", RoatanVisualAssets.IconTrashSprite, "Clear", RoatanVisualAssets.SunsetCoral, OnClearTableClicked);
        labelToggleBtnRef = CreateToolbarButton(barObj.transform, toolbarButtons, "BtnAaToggle", RoatanVisualAssets.IconLabelAaSprite, "Labels", GoldAccent, OnToggleIconLabelsClicked);
    }

    // ==================== FLOATING DRAW PALETTE BAR ====================

    private void BuildDrawPaletteBar()
    {
        drawPaletteBarObj = new GameObject("SandboxDrawPaletteBar");
        drawPaletteBarObj.transform.SetParent(sandboxRoot.transform, false);
        drawPaletteBarRect = drawPaletteBarObj.AddComponent<RectTransform>();
        drawPaletteBarRect.anchorMin = new Vector2(0f, 1f);
        drawPaletteBarRect.anchorMax = new Vector2(1f, 1f);
        drawPaletteBarRect.pivot = new Vector2(0.5f, 1f);
        drawPaletteBarRect.anchoredPosition = new Vector2(0f, -150f);
        drawPaletteBarRect.sizeDelta = new Vector2(-24f, 144f);

        Image barBg = drawPaletteBarObj.AddComponent<Image>();
        barBg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        barBg.type = Image.Type.Sliced;
        barBg.color = Color.white;
        barBg.raycastTarget = true;

        // Top Row: Color Swatches + Eraser Toggle + Clear Strokes
        GameObject topRow = new GameObject("DrawColorsAndToolsRow");
        topRow.transform.SetParent(drawPaletteBarObj.transform, false);
        RectTransform topRowRt = topRow.AddComponent<RectTransform>();
        topRowRt.anchorMin = new Vector2(0f, 1f);
        topRowRt.anchorMax = new Vector2(1f, 1f);
        topRowRt.pivot = new Vector2(0.5f, 1f);
        topRowRt.anchoredPosition = new Vector2(0f, -8f);
        topRowRt.sizeDelta = new Vector2(-20f, 58f);

        HorizontalLayoutGroup topHlg = topRow.AddComponent<HorizontalLayoutGroup>();
        topHlg.padding = new RectOffset(6, 6, 4, 4);
        topHlg.spacing = 10f;
        topHlg.childAlignment = TextAnchor.MiddleLeft;
        topHlg.childControlWidth = true;
        topHlg.childControlHeight = true;
        topHlg.childForceExpandWidth = false;
        topHlg.childForceExpandHeight = false;

        drawColorSwatches.Clear();
        for (int i = 0; i < SandboxAnnotationPalette.DrawColorHexes.Length; i++)
        {
            string hex = SandboxAnnotationPalette.DrawColorHexes[i];
            ColorSwatchButtonRef sw = CreateColorSwatchButton(topRow.transform, $"DrawColor_{i}", hex, 48f, () => OnSelectDrawColorClicked(hex));
            drawColorSwatches.Add(sw);
        }

        GameObject spacerObj = new GameObject("FlexSpacer");
        spacerObj.transform.SetParent(topRow.transform, false);
        spacerObj.AddComponent<RectTransform>();
        LayoutElement spacerLe = spacerObj.AddComponent<LayoutElement>();
        spacerLe.flexibleWidth = 1f;
        spacerLe.minWidth = 8f;

        // Eraser Toggle Button
        Button eraserBtn = CreatePillButton(topRow.transform, "BtnDrawEraser", "", NavyButtonFill, Vector2.zero, new Vector2(146f, 48f), 19, OnToggleDrawEraserClicked);
        LayoutElement eraserLe = eraserBtn.gameObject.AddComponent<LayoutElement>();
        eraserLe.preferredWidth = 146f;
        eraserLe.preferredHeight = 48f;
        drawEraserBtnBg = eraserBtn.GetComponent<Image>();
        drawEraserBtnOutline = CreateOutline(eraserBtn.transform, SubtleGoldBorder);
        drawEraserBtnIcon = CreateIcon(eraserBtn.transform, "EraserIcon", iconEraserSprite, Color.white, new Vector2(-42f, 0f), new Vector2(26f, 26f));
        drawEraserBtnLabel = CreateText(eraserBtn.transform, "EraserLbl", "Eraser", 19, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(88f, 36f));
        drawEraserBtnLabel.alignment = TextAlignmentOptions.MidlineLeft;
        drawEraserBtnLabel.raycastTarget = false;

        // Clear Strokes Button
        drawClearStrokesBtn = CreatePillButton(topRow.transform, "BtnClearStrokes", "", NavyButtonFill, Vector2.zero, new Vector2(138f, 48f), 19, OnClearStrokesClicked);
        LayoutElement clearLe = drawClearStrokesBtn.gameObject.AddComponent<LayoutElement>();
        clearLe.preferredWidth = 138f;
        clearLe.preferredHeight = 48f;
        drawClearStrokesCg = drawClearStrokesBtn.gameObject.AddComponent<CanvasGroup>();
        CreateOutline(drawClearStrokesBtn.transform, new Color(RoatanVisualAssets.SunsetCoral.r, RoatanVisualAssets.SunsetCoral.g, RoatanVisualAssets.SunsetCoral.b, 0.70f));
        CreateIcon(drawClearStrokesBtn.transform, "TrashIcon", RoatanVisualAssets.IconTrashSprite, RoatanVisualAssets.SunsetCoral, new Vector2(-38f, 0f), new Vector2(24f, 24f));
        TMP_Text clearTxt = CreateText(drawClearStrokesBtn.transform, "ClearLbl", "Clear", 19, FontStyles.Bold, RoatanVisualAssets.SunsetCoral, new Vector2(18f, 0f), new Vector2(78f, 36f));
        clearTxt.alignment = TextAlignmentOptions.MidlineLeft;
        clearTxt.raycastTarget = false;

        // Bottom Row: Weight Presets (Fine, Med, Bold, Heavy) + Minus / Live Preview Circle / Plus
        GameObject botRow = new GameObject("DrawStrokeWeightsRow");
        botRow.transform.SetParent(drawPaletteBarObj.transform, false);
        RectTransform botRowRt = botRow.AddComponent<RectTransform>();
        botRowRt.anchorMin = new Vector2(0f, 0f);
        botRowRt.anchorMax = new Vector2(1f, 0f);
        botRowRt.pivot = new Vector2(0.5f, 0f);
        botRowRt.anchoredPosition = new Vector2(0f, 10f);
        botRowRt.sizeDelta = new Vector2(-20f, 60f);

        HorizontalLayoutGroup botHlg = botRow.AddComponent<HorizontalLayoutGroup>();
        botHlg.padding = new RectOffset(6, 6, 4, 4);
        botHlg.spacing = 8f;
        botHlg.childAlignment = TextAnchor.MiddleCenter;
        botHlg.childControlWidth = true;
        botHlg.childControlHeight = true;
        botHlg.childForceExpandWidth = false;
        botHlg.childForceExpandHeight = true;

        float[] presetThicknesses =
        {
            SandboxDrawStrokeData.PresetFineThickness,
            SandboxDrawStrokeData.PresetMediumThickness,
            SandboxDrawStrokeData.PresetBoldThickness,
            SandboxDrawStrokeData.PresetHeavyThickness
        };
        string[] presetLabels = { "Fine", "Med", "Bold", "Heavy" };
        float[] dotVisualSizes = { 7f, 12f, 18f, 24f };

        drawWeightPresets.Clear();
        for (int i = 0; i < presetThicknesses.Length; i++)
        {
            float capturedThick = presetThicknesses[i];
            Button pBtn = CreatePillButton(botRow.transform, $"BtnWeightPreset_{presetLabels[i]}", "", NavyButtonFill, Vector2.zero, new Vector2(118f, 50f), 18, () => OnSelectDrawThicknessPreset(capturedThick));
            LayoutElement pLe = pBtn.gameObject.AddComponent<LayoutElement>();
            pLe.flexibleWidth = 1f;
            pLe.minWidth = 88f;
            pLe.preferredHeight = 50f;
            Image pOutline = CreateOutline(pBtn.transform, SubtleGoldBorder);

            GameObject dotObj = new GameObject("WeightDot");
            dotObj.transform.SetParent(pBtn.transform, false);
            RectTransform dotRt = dotObj.AddComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0f, 0.5f);
            dotRt.anchorMax = new Vector2(0f, 0.5f);
            dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.anchoredPosition = new Vector2(22f, 0f);
            dotRt.sizeDelta = new Vector2(dotVisualSizes[i], dotVisualSizes[i]);
            Image dotImg = dotObj.AddComponent<Image>();
            dotImg.sprite = RoatanVisualAssets.CircleSprite;
            dotImg.color = Color.white;
            dotImg.raycastTarget = false;

            TMP_Text pLbl = CreateText(pBtn.transform, "PresetLbl", presetLabels[i], 18, FontStyles.Bold, Color.white, Vector2.zero, Vector2.zero);
            RectTransform pLblRt = pLbl.GetComponent<RectTransform>();
            pLblRt.anchorMin = Vector2.zero;
            pLblRt.anchorMax = Vector2.one;
            pLblRt.offsetMin = new Vector2(40f, 2f);
            pLblRt.offsetMax = new Vector2(-6f, -2f);
            pLbl.alignment = TextAlignmentOptions.MidlineLeft;
            pLbl.enableWordWrapping = false;
            pLbl.enableAutoSizing = true;
            pLbl.fontSizeMin = 12f;
            pLbl.fontSizeMax = 18f;
            pLbl.raycastTarget = false;

            drawWeightPresets.Add(new StrokePresetButtonRef
            {
                Thickness = capturedThick,
                Background = pBtn.GetComponent<Image>(),
                Outline = pOutline,
                DotImg = dotImg,
                Label = pLbl
            });
        }

        // Fine thickness stepper: Minus + Live Preview Badge + Plus
        Button thickMinusBtn = CreatePillButton(botRow.transform, "BtnThicknessMinus", "−", NavyButtonFill, Vector2.zero, new Vector2(52f, 50f), 26, () => AdjustDrawThickness(-SandboxDrawStrokeData.ThicknessStep));
        LayoutElement tmLe = thickMinusBtn.gameObject.AddComponent<LayoutElement>();
        tmLe.preferredWidth = 52f;
        tmLe.preferredHeight = 50f;
        CreateOutline(thickMinusBtn.transform, SubtleGoldBorder);
        TMP_Text tmTxt = thickMinusBtn.GetComponentInChildren<TMP_Text>();
        if (tmTxt != null) tmTxt.color = GoldAccent;

        GameObject previewCard = CreateRoundedCard(botRow.transform, "StrokePreviewPill", NavyPanelDark, Vector2.zero, new Vector2(114f, 50f));
        LayoutElement pvLe = previewCard.AddComponent<LayoutElement>();
        pvLe.preferredWidth = 114f;
        pvLe.preferredHeight = 50f;
        previewCard.GetComponent<Image>().raycastTarget = false;
        CreateOutline(previewCard.transform, GoldAccent);

        GameObject pvWell = new GameObject("PreviewWell");
        pvWell.transform.SetParent(previewCard.transform, false);
        RectTransform pvWellRt = pvWell.AddComponent<RectTransform>();
        pvWellRt.anchorMin = new Vector2(0f, 0.5f);
        pvWellRt.anchorMax = new Vector2(0f, 0.5f);
        pvWellRt.pivot = new Vector2(0.5f, 0.5f);
        pvWellRt.anchoredPosition = new Vector2(28f, 0f);
        pvWellRt.sizeDelta = new Vector2(44f, 44f);

        GameObject pvDotObj = new GameObject("PreviewDot");
        pvDotObj.transform.SetParent(pvWell.transform, false);
        drawPreviewDotRect = pvDotObj.AddComponent<RectTransform>();
        drawPreviewDotRect.anchoredPosition = Vector2.zero;
        drawPreviewDotRect.sizeDelta = new Vector2(12f, 12f);
        drawPreviewDotImg = pvDotObj.AddComponent<Image>();
        drawPreviewDotImg.sprite = RoatanVisualAssets.CircleSprite;
        drawPreviewDotImg.color = GoldAccent;
        drawPreviewDotImg.raycastTarget = false;

        GameObject pvRingObj = new GameObject("ContrastRing");
        pvRingObj.transform.SetParent(pvDotObj.transform, false);
        RectTransform pvrRt = pvRingObj.AddComponent<RectTransform>();
        pvrRt.anchorMin = Vector2.zero;
        pvrRt.anchorMax = Vector2.one;
        pvrRt.offsetMin = new Vector2(-2f, -2f);
        pvrRt.offsetMax = new Vector2(2f, 2f);
        drawPreviewDotContrastRing = pvRingObj.AddComponent<Image>();
        drawPreviewDotContrastRing.sprite = RoatanVisualAssets.CircleOutlineSprite;
        drawPreviewDotContrastRing.color = new Color(1f, 1f, 1f, 0.55f);
        drawPreviewDotContrastRing.raycastTarget = false;

        drawThicknessValueLabel = CreateText(previewCard.transform, "ThicknessTxt", "10px", 17, FontStyles.Bold, GoldAccent, Vector2.zero, Vector2.zero);
        RectTransform tvRt = drawThicknessValueLabel.GetComponent<RectTransform>();
        tvRt.anchorMin = Vector2.zero;
        tvRt.anchorMax = Vector2.one;
        tvRt.offsetMin = new Vector2(54f, 2f);
        tvRt.offsetMax = new Vector2(-6f, -2f);
        drawThicknessValueLabel.alignment = TextAlignmentOptions.MidlineLeft;
        drawThicknessValueLabel.enableWordWrapping = false;
        drawThicknessValueLabel.enableAutoSizing = true;
        drawThicknessValueLabel.fontSizeMin = 12f;
        drawThicknessValueLabel.fontSizeMax = 17f;
        drawThicknessValueLabel.raycastTarget = false;

        Button thickPlusBtn = CreatePillButton(botRow.transform, "BtnThicknessPlus", "+", NavyButtonFill, Vector2.zero, new Vector2(52f, 50f), 26, () => AdjustDrawThickness(SandboxDrawStrokeData.ThicknessStep));
        LayoutElement tpLe = thickPlusBtn.gameObject.AddComponent<LayoutElement>();
        tpLe.preferredWidth = 52f;
        tpLe.preferredHeight = 50f;
        CreateOutline(thickPlusBtn.transform, SubtleGoldBorder);
        TMP_Text tpTxt = thickPlusBtn.GetComponentInChildren<TMP_Text>();
        if (tpTxt != null) tpTxt.color = GoldAccent;

        drawPaletteBarObj.SetActive(false);
    }

    private ColorSwatchButtonRef CreateColorSwatchButton(Transform parent, string name, string colorHex, float diameter, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(diameter, diameter);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredWidth = diameter;
        le.preferredHeight = diameter;

        Image hitBg = obj.AddComponent<Image>();
        hitBg.sprite = RoatanVisualAssets.CircleSprite;
        hitBg.color = new Color(1f, 1f, 1f, 0.001f);
        hitBg.raycastTarget = true;

        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = hitBg;
        btn.onClick.AddListener(onClick);

        Color swatchColor = SandboxAnnotationPalette.ParseHex(colorHex, GoldAccent);
        bool isVeryDark = (swatchColor.r * 0.299f + swatchColor.g * 0.587f + swatchColor.b * 0.114f) < 0.22f;

        GameObject fillObj = new GameObject("SwatchFill");
        fillObj.transform.SetParent(obj.transform, false);
        RectTransform fillRt = fillObj.AddComponent<RectTransform>();
        fillRt.anchorMin = new Vector2(0.5f, 0.5f);
        fillRt.anchorMax = new Vector2(0.5f, 0.5f);
        fillRt.pivot = new Vector2(0.5f, 0.5f);
        fillRt.sizeDelta = new Vector2(diameter - 10f, diameter - 10f);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.sprite = RoatanVisualAssets.CircleSprite;
        fillImg.color = swatchColor;
        fillImg.raycastTarget = false;

        // Subtle inner rim so dark ink / black swatches stay clearly visible on dark navy
        GameObject rimObj = new GameObject("SubtleRim");
        rimObj.transform.SetParent(fillObj.transform, false);
        RectTransform rimRt = rimObj.AddComponent<RectTransform>();
        rimRt.anchorMin = Vector2.zero;
        rimRt.anchorMax = Vector2.one;
        rimRt.offsetMin = Vector2.zero;
        rimRt.offsetMax = Vector2.zero;
        Image rimImg = rimObj.AddComponent<Image>();
        rimImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        rimImg.color = isVeryDark ? new Color(0.75f, 0.84f, 0.94f, 0.65f) : new Color(0f, 0f, 0f, 0.28f);
        rimImg.raycastTarget = false;

        GameObject ringObj = new GameObject("ActiveRing");
        ringObj.transform.SetParent(obj.transform, false);
        RectTransform ringRt = ringObj.AddComponent<RectTransform>();
        ringRt.anchorMin = Vector2.zero;
        ringRt.anchorMax = Vector2.one;
        ringRt.offsetMin = Vector2.zero;
        ringRt.offsetMax = Vector2.zero;
        Image ringImg = ringObj.AddComponent<Image>();
        ringImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        ringImg.color = string.Equals(colorHex, SandboxAnnotationPalette.GoldHex, StringComparison.OrdinalIgnoreCase) ? Color.white : GoldAccent;
        ringImg.raycastTarget = false;
        ringObj.SetActive(false);

        return new ColorSwatchButtonRef
        {
            ColorHex = colorHex,
            FillImg = fillImg,
            ActiveRingImg = ringImg
        };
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
        tmp.fontSize = 14f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = false;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 9f;
        tmp.fontSizeMax = 14f;
        tmp.overflowMode = TextOverflowModes.Truncate;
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
        hdrLblRect.offsetMax = new Vector2(-176f, 0f);
        inspectorHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
        inspectorHeaderLabel.raycastTarget = false;

        inspQuickFlip180Btn = CreatePillButton(hdrObj.transform, "BtnQuickFlip180", "Flip 180°", NavyButtonFill, Vector2.zero, new Vector2(118f, 36f), 18, OnInspectorQuickFlip180Clicked);
        RectTransform qfRect = inspQuickFlip180Btn.GetComponent<RectTransform>();
        qfRect.anchorMin = new Vector2(1f, 0.5f);
        qfRect.anchorMax = new Vector2(1f, 0.5f);
        qfRect.pivot = new Vector2(1f, 0.5f);
        qfRect.anchoredPosition = new Vector2(-48f, 0f);
        inspQuickFlip180Cg = inspQuickFlip180Btn.gameObject.AddComponent<CanvasGroup>();
        CreateOutline(inspQuickFlip180Btn.transform, GoldAccent);
        TMP_Text qfTxt = inspQuickFlip180Btn.GetComponentInChildren<TMP_Text>();
        if (qfTxt != null) qfTxt.color = GoldAccent;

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

    // ==================== CONTEXTUAL TEXT BOX INSPECTOR POPOVER ====================

    private void BuildContextualTextBoxInspector()
    {
        const float textInspWidth = 760f;
        textBoxInspectorObj = new GameObject("ContextualTextBoxInspector");
        textBoxInspectorObj.transform.SetParent(sandboxRoot.transform, false);
        textBoxInspectorRect = textBoxInspectorObj.AddComponent<RectTransform>();
        textBoxInspectorRect.anchorMin = new Vector2(0.5f, 0.5f);
        textBoxInspectorRect.anchorMax = new Vector2(0.5f, 0.5f);
        textBoxInspectorRect.pivot = new Vector2(0.5f, 0.5f);
        textBoxInspectorRect.anchoredPosition = Vector2.zero;
        textBoxInspectorRect.sizeDelta = new Vector2(textInspWidth, 198f);

        Image bg = textBoxInspectorObj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        bg.type = Image.Type.Sliced;
        bg.color = Color.white;
        bg.raycastTarget = true;

        // Header Row
        GameObject hdrObj = new GameObject("TextInspectorHeader");
        hdrObj.transform.SetParent(textBoxInspectorObj.transform, false);
        RectTransform hdrRect = hdrObj.AddComponent<RectTransform>();
        hdrRect.anchorMin = new Vector2(0f, 1f);
        hdrRect.anchorMax = new Vector2(1f, 1f);
        hdrRect.pivot = new Vector2(0.5f, 1f);
        hdrRect.anchoredPosition = new Vector2(0f, -8f);
        hdrRect.sizeDelta = new Vector2(-24f, 36f);

        textInspectorHeaderLabel = CreateText(hdrObj.transform, "HeaderText", "TEXT BOX  •  36pt  •  PILL ON", 21, FontStyles.Bold, GoldAccent, Vector2.zero, Vector2.zero);
        RectTransform hdrLblRect = textInspectorHeaderLabel.GetComponent<RectTransform>();
        hdrLblRect.anchorMin = Vector2.zero;
        hdrLblRect.anchorMax = Vector2.one;
        hdrLblRect.offsetMin = new Vector2(6f, 0f);
        hdrLblRect.offsetMax = new Vector2(-50f, 0f);
        textInspectorHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
        textInspectorHeaderLabel.raycastTarget = false;

        Button dismissBtn = CreatePillButton(hdrObj.transform, "BtnDismissTextInspector", "X", NavyButtonFill, Vector2.zero, new Vector2(40f, 34f), 19, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectTextBox(null);
        });
        RectTransform dismissRect = dismissBtn.GetComponent<RectTransform>();
        dismissRect.anchorMin = new Vector2(1f, 0.5f);
        dismissRect.anchorMax = new Vector2(1f, 0.5f);
        dismissRect.pivot = new Vector2(1f, 0.5f);
        dismissRect.anchoredPosition = Vector2.zero;
        CreateOutline(dismissBtn.transform, SubtleGoldBorder);

        // Action Row: Edit | Size - | Size Val | Size + | Pill | Duplicate | Delete
        GameObject rowObj = new GameObject("TextInspectorActionRow");
        rowObj.transform.SetParent(textBoxInspectorObj.transform, false);
        textInspectorActionRowRect = rowObj.AddComponent<RectTransform>();
        textInspectorActionRowRect.anchorMin = new Vector2(0f, 1f);
        textInspectorActionRowRect.anchorMax = new Vector2(1f, 1f);
        textInspectorActionRowRect.pivot = new Vector2(0.5f, 1f);
        textInspectorActionRowRect.anchoredPosition = new Vector2(0f, -48f);
        textInspectorActionRowRect.sizeDelta = new Vector2(-20f, 70f);

        HorizontalLayoutGroup rowHlg = rowObj.AddComponent<HorizontalLayoutGroup>();
        rowHlg.padding = new RectOffset(4, 4, 2, 2);
        rowHlg.spacing = 7f;
        rowHlg.childAlignment = TextAnchor.MiddleCenter;
        rowHlg.childControlWidth = true;
        rowHlg.childControlHeight = true;
        rowHlg.childForceExpandWidth = false;
        rowHlg.childForceExpandHeight = true;

        textInspectorButtons.Clear();
        textInspEditBtnRef = CreateToolbarButton(rowObj.transform, textInspectorButtons, "BtnTextEdit", iconDrawPenSprite, "Edit", GoldAccent, OnTextInspectorEditClicked);
        textInspEditBtnRef.Button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        Button sizeMinusBtn = CreatePillButton(rowObj.transform, "BtnTextSizeMinus", "A−", NavyButtonFill, Vector2.zero, new Vector2(76f, 66f), 22, () => OnTextInspectorAdjustSizeClicked(-SandboxTextBoxData.FontSizeStep));
        LayoutElement smLe = sizeMinusBtn.gameObject.AddComponent<LayoutElement>();
        smLe.preferredWidth = 76f;
        CreateOutline(sizeMinusBtn.transform, SubtleGoldBorder);
        TMP_Text smTxt = sizeMinusBtn.GetComponentInChildren<TMP_Text>();
        if (smTxt != null) smTxt.color = GoldAccent;

        GameObject sizeValPill = CreateRoundedCard(rowObj.transform, "TextSizeValuePill", NavyPanelDark, Vector2.zero, new Vector2(82f, 66f));
        LayoutElement svLe = sizeValPill.AddComponent<LayoutElement>();
        svLe.preferredWidth = 82f;
        sizeValPill.GetComponent<Image>().raycastTarget = false;
        CreateOutline(sizeValPill.transform, GoldAccent);
        textInspSizeValueLabel = CreateText(sizeValPill.transform, "SizeVal", "36pt", 20, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(76f, 44f));
        textInspSizeValueLabel.raycastTarget = false;

        Button sizePlusBtn = CreatePillButton(rowObj.transform, "BtnTextSizePlus", "A+", NavyButtonFill, Vector2.zero, new Vector2(76f, 66f), 22, () => OnTextInspectorAdjustSizeClicked(SandboxTextBoxData.FontSizeStep));
        LayoutElement spLe = sizePlusBtn.gameObject.AddComponent<LayoutElement>();
        spLe.preferredWidth = 76f;
        CreateOutline(sizePlusBtn.transform, SubtleGoldBorder);
        TMP_Text spTxt = sizePlusBtn.GetComponentInChildren<TMP_Text>();
        if (spTxt != null) spTxt.color = GoldAccent;

        textInspPillBtnRef = CreateToolbarButton(rowObj.transform, textInspectorButtons, "BtnTextPillToggle", iconPillBgSprite, "Pill", GoldAccent, OnTextInspectorTogglePillClicked);
        textInspPillBtnRef.Button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        textInspDuplicateBtnRef = CreateToolbarButton(rowObj.transform, textInspectorButtons, "BtnTextDuplicate", RoatanVisualAssets.IconDuplicateSprite, "Copy", Color.white, OnTextInspectorDuplicateClicked);
        textInspDuplicateBtnRef.Button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        textInspDeleteBtnRef = CreateToolbarButton(rowObj.transform, textInspectorButtons, "BtnTextDelete", RoatanVisualAssets.IconTrashSprite, "Delete", RoatanVisualAssets.SunsetCoral, OnTextInspectorDeleteClicked);
        textInspDeleteBtnRef.Button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        // Color Swatch Row
        GameObject colorRowCard = CreateRoundedCard(textBoxInspectorObj.transform, "TextColorSwatchRow", NavyPanelDark, Vector2.zero, new Vector2(textInspWidth - 24f, 58f));
        RectTransform crRt = colorRowCard.GetComponent<RectTransform>();
        crRt.anchorMin = new Vector2(0.5f, 0f);
        crRt.anchorMax = new Vector2(0.5f, 0f);
        crRt.pivot = new Vector2(0.5f, 0f);
        crRt.anchoredPosition = new Vector2(0f, 12f);
        CreateOutline(colorRowCard.transform, SubtleGoldBorder);

        HorizontalLayoutGroup crHlg = colorRowCard.AddComponent<HorizontalLayoutGroup>();
        crHlg.padding = new RectOffset(14, 14, 5, 5);
        crHlg.spacing = 14f;
        crHlg.childAlignment = TextAnchor.MiddleLeft;
        crHlg.childControlWidth = true;
        crHlg.childControlHeight = true;
        crHlg.childForceExpandWidth = false;
        crHlg.childForceExpandHeight = false;

        TMP_Text colorLbl = CreateText(colorRowCard.transform, "ColorLbl", "TEXT COLOR", 18, FontStyles.Bold, MutedTextCol, Vector2.zero, new Vector2(138f, 36f));
        colorLbl.alignment = TextAlignmentOptions.MidlineLeft;
        colorLbl.raycastTarget = false;
        LayoutElement clLe = colorLbl.gameObject.AddComponent<LayoutElement>();
        clLe.preferredWidth = 138f;
        clLe.preferredHeight = 36f;

        textInspColorSwatches.Clear();
        for (int i = 0; i < SandboxAnnotationPalette.TextColorHexes.Length; i++)
        {
            string hex = SandboxAnnotationPalette.TextColorHexes[i];
            ColorSwatchButtonRef sw = CreateColorSwatchButton(colorRowCard.transform, $"TextColorSwatch_{i}", hex, 46f, () => OnTextInspectorColorClicked(hex));
            textInspColorSwatches.Add(sw);
        }

        textBoxInspectorObj.SetActive(false);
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

    // ==================== QUICK TEXT INPUT MODAL ====================

    private void BuildTextInputModal()
    {
        textInputModalObj = new GameObject("SandboxTextInputModal");
        textInputModalObj.transform.SetParent(sandboxRoot.transform, false);
        RectTransform scrimRect = textInputModalObj.AddComponent<RectTransform>();
        scrimRect.anchorMin = Vector2.zero;
        scrimRect.anchorMax = Vector2.one;
        scrimRect.offsetMin = Vector2.zero;
        scrimRect.offsetMax = Vector2.zero;

        Image scrimImg = textInputModalObj.AddComponent<Image>();
        scrimImg.color = new Color(0f, 0f, 0f, 0.72f);
        Button scrimBtn = textInputModalObj.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(CloseTextInputModal);

        GameObject cardObj = new GameObject("TextInputModalCard");
        cardObj.transform.SetParent(textInputModalObj.transform, false);
        RectTransform cardRect = cardObj.AddComponent<RectTransform>();
        // Slightly elevated so mobile soft keyboard does not cover the input card
        cardRect.anchoredPosition = new Vector2(0f, 200f);
        cardRect.sizeDelta = new Vector2(820f, 430f);

        Image cardImg = cardObj.AddComponent<Image>();
        cardImg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        cardImg.type = Image.Type.Sliced;
        cardImg.color = Color.white;
        cardImg.raycastTarget = true;

        textInputModalTitle = CreateText(cardObj.transform, "ModalTitle", "ADD TEXT BOX", 26, FontStyles.Bold, GoldAccent, new Vector2(-30f, 174f), new Vector2(640f, 44f));
        textInputModalTitle.alignment = TextAlignmentOptions.MidlineLeft;
        textInputModalTitle.raycastTarget = false;

        Button closeBtn = CreatePillButton(cardObj.transform, "BtnCloseTextModal", "X", NavyButtonFill, new Vector2(354f, 174f), new Vector2(54f, 48f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseTextInputModal();
        });
        CreateOutline(closeBtn.transform, SubtleGoldBorder);

        textInputModalField = CreateMultilineInputField(cardObj.transform, "TextBoxInputField", "Enter note, label, or callout...", "", new Vector2(0f, 54f), new Vector2(752f, 152f));

        // Color quick-pick row inside modal
        GameObject colorRowObj = CreateRoundedCard(cardObj.transform, "ModalColorRow", NavyPanelDark, new Vector2(0f, -66f), new Vector2(752f, 62f));
        CreateOutline(colorRowObj.transform, SubtleGoldBorder);
        HorizontalLayoutGroup colorHlg = colorRowObj.AddComponent<HorizontalLayoutGroup>();
        colorHlg.padding = new RectOffset(16, 16, 6, 6);
        colorHlg.spacing = 14f;
        colorHlg.childAlignment = TextAnchor.MiddleLeft;
        colorHlg.childControlWidth = true;
        colorHlg.childControlHeight = true;
        colorHlg.childForceExpandWidth = false;
        colorHlg.childForceExpandHeight = false;

        TMP_Text colorCaption = CreateText(colorRowObj.transform, "ColorCaption", "COLOR", 19, FontStyles.Bold, MutedTextCol, Vector2.zero, new Vector2(104f, 36f));
        colorCaption.alignment = TextAlignmentOptions.MidlineLeft;
        colorCaption.raycastTarget = false;
        LayoutElement ccLe = colorCaption.gameObject.AddComponent<LayoutElement>();
        ccLe.preferredWidth = 104f;
        ccLe.preferredHeight = 36f;

        modalTextColorSwatches.Clear();
        for (int i = 0; i < SandboxAnnotationPalette.TextColorHexes.Length; i++)
        {
            string hex = SandboxAnnotationPalette.TextColorHexes[i];
            ColorSwatchButtonRef sw = CreateColorSwatchButton(colorRowObj.transform, $"ModalTextColor_{i}", hex, 46f, () => OnModalSelectTextColorClicked(hex));
            modalTextColorSwatches.Add(sw);
        }

        Button cancelBtn = CreatePillButton(cardObj.transform, "BtnCancelText", "Cancel", NavyButtonFill, new Vector2(-194f, -154f), new Vector2(360f, 66f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseTextInputModal();
        });
        CreateOutline(cancelBtn.transform, SubtleGoldBorder);

        Button confirmBtn = CreatePillButton(cardObj.transform, "BtnConfirmText", "Add Text", GoldAccent, new Vector2(194f, -154f), new Vector2(360f, 66f), 24, OnConfirmTextInputModalClicked);
        textInputModalConfirmLabel = confirmBtn.GetComponentInChildren<TMP_Text>();
        if (textInputModalConfirmLabel != null) textInputModalConfirmLabel.color = NavyBg;

        textInputModalObj.SetActive(false);
    }

    private TMP_InputField CreateMultilineInputField(Transform parent, string name, string placeholder, string initialValue, Vector2 pos, Vector2 size)
    {
        GameObject obj = CreateRoundedCard(parent, name, NavyPanelDark, pos, size);
        CreateOutline(obj.transform, GoldAccent);

        GameObject textArea = new GameObject("TextArea");
        textArea.transform.SetParent(obj.transform, false);
        RectTransform taRect = textArea.AddComponent<RectTransform>();
        taRect.anchorMin = Vector2.zero;
        taRect.anchorMax = Vector2.one;
        taRect.offsetMin = new Vector2(18f, 12f);
        taRect.offsetMax = new Vector2(-18f, -12f);
        textArea.AddComponent<RectMask2D>();

        TMP_Text ph = CreateText(textArea.transform, "Placeholder", placeholder, 24, FontStyles.Italic, new Color(0.55f, 0.68f, 0.76f, 0.85f), Vector2.zero, Vector2.zero);
        RectTransform phRect = ph.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = Vector2.zero;
        phRect.offsetMax = Vector2.zero;
        ph.alignment = TextAlignmentOptions.TopLeft;
        ph.enableWordWrapping = true;

        TMP_Text txt = CreateText(textArea.transform, "Text", "", 25, FontStyles.Bold, Color.white, Vector2.zero, Vector2.zero);
        RectTransform tRect = txt.GetComponent<RectTransform>();
        tRect.anchorMin = Vector2.zero;
        tRect.anchorMax = Vector2.one;
        tRect.offsetMin = Vector2.zero;
        tRect.offsetMax = Vector2.zero;
        txt.alignment = TextAlignmentOptions.TopLeft;
        txt.enableWordWrapping = true;

        TMP_InputField input = obj.AddComponent<TMP_InputField>();
        input.textViewport = taRect;
        input.textComponent = txt;
        input.placeholder = ph;
        input.lineType = TMP_InputField.LineType.MultiLineNewline;
        input.characterLimit = 240;
        input.text = initialValue ?? string.Empty;
        return input;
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

            string metaSummary = $"{info.TileCount} tiles";
            if (info.TextBoxCount > 0) metaSummary += $"  •  {info.TextBoxCount} notes";
            if (info.DrawStrokeCount > 0) metaSummary += $"  •  {info.DrawStrokeCount} strokes";
            TMP_Text metaLbl = CreateText(row.transform, "Meta", $"{metaSummary}  •  {info.SavedAtUtc}", 17, FontStyles.Normal, MutedTextCol, Vector2.zero, Vector2.zero);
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
        List<SandboxTileData> clonedTiles = new List<SandboxTileData>(sortedTiles.Count);
        for (int i = 0; i < sortedTiles.Count; i++) clonedTiles.Add(sortedTiles[i].Clone());

        List<SandboxTextBoxData> sortedTextBoxes = new List<SandboxTextBoxData>(textBoxesById.Values);
        sortedTextBoxes.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        List<SandboxTextBoxData> clonedTextBoxes = new List<SandboxTextBoxData>(sortedTextBoxes.Count);
        for (int i = 0; i < sortedTextBoxes.Count; i++) clonedTextBoxes.Add(sortedTextBoxes[i].Clone());

        List<SandboxDrawStrokeData> sortedStrokes = new List<SandboxDrawStrokeData>(drawStrokesById.Values);
        sortedStrokes.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        List<SandboxDrawStrokeData> clonedStrokes = new List<SandboxDrawStrokeData>(sortedStrokes.Count);
        for (int i = 0; i < sortedStrokes.Count; i++) clonedStrokes.Add(sortedStrokes[i].Clone());

        SandboxPocketRulerData pocketSnapshot = pocketRulerState != null
            ? pocketRulerState.Clone()
            : new SandboxPocketRulerData();
        pocketSnapshot.HasSavedState = true;

        return new SandboxLayoutSnapshot
        {
            LayoutName = string.IsNullOrWhiteSpace(layoutName) ? $"Layout {DateTime.UtcNow:MMdd-HHmm}" : layoutName.Trim(),
            SavedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"),
            TableConfig = config.Clone(),
            CameraZoom = currentZoom,
            CameraPan = currentPan,
            Tiles = clonedTiles,
            TextBoxes = clonedTextBoxes,
            DrawStrokes = clonedStrokes,
            PocketRuler = pocketSnapshot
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
            CloseRulerControlsPill();
            CloseTextInputModal();
            SelectTile(null);
            SelectTextBox(null);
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

    private static string FormatLayoutCountsSummary(int tiles, int textBoxes, int strokes)
    {
        string summary = $"{tiles} tiles";
        if (textBoxes > 0) summary += $", {textBoxes} notes";
        if (strokes > 0) summary += $", {strokes} strokes";
        return summary;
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
            string counts = FormatLayoutCountsSummary(snapshot.Tiles.Count, snapshot.TextBoxes.Count, snapshot.DrawStrokes.Count);
            ShowToast($"Saved layout \"{snapshot.LayoutName}\" ({counts})");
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
        string counts = FormatLayoutCountsSummary(snapshot.Tiles.Count, snapshot.TextBoxes.Count, snapshot.DrawStrokes.Count);
        ShowToast($"Copied JSON to clipboard ({counts} • Zoom {Mathf.RoundToInt(snapshot.CameraZoom * 100f)}%)");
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
        List<SandboxTextBoxData> prevTextBoxes = new List<SandboxTextBoxData>(textBoxesById.Values);
        List<SandboxDrawStrokeData> prevStrokes = new List<SandboxDrawStrokeData>(drawStrokesById.Values);
        SandboxTableConfig prevConfig = config.Clone();
        SandboxTableConfig loadedConfig = loaded.TableConfig != null ? loaded.TableConfig.Clone() : config.Clone();
        // Preserve user UI toggles when loading a layout
        loadedConfig.ShowIconLabels = config.ShowIconLabels;
        loadedConfig.ShowMetricsHud = config.ShowMetricsHud;
        loadedConfig.ShowEdgeRulers = config.ShowEdgeRulers;
        loadedConfig.RulerUnitMode = config.RulerUnitMode;

        commandStack.ExecuteCommand(new BulkSpawnCommand(
            this,
            prevTiles,
            loaded.Tiles,
            prevTextBoxes,
            loaded.TextBoxes,
            prevStrokes,
            loaded.DrawStrokes,
            prevConfig,
            loadedConfig,
            $"Load Layout '{loaded.LayoutName}'"));

        if (loaded.PocketRuler != null && loaded.PocketRuler.HasSavedState)
        {
            pocketRulerState = loaded.PocketRuler.Clone();
            pocketRulerState.HasSavedState = true;
            pocketRulerState.SaveToPrefs();
            SyncPocketRulerVisual(force: true);
            SyncRulerControlsPillUI();
            RefreshToolbarActiveHighlights();
            edgeRulersDirty = true;
        }

        targetZoom = Mathf.Clamp(loaded.CameraZoom > 0.05f ? loaded.CameraZoom : 1f, MinZoom, MaxZoom);
        targetPan = loaded.CameraPan;
        ClampTargetPan();

        CloseLayoutsModal();
        string counts = FormatLayoutCountsSummary(loaded.Tiles.Count, loaded.TextBoxes.Count, loaded.DrawStrokes.Count);
        ShowToast($"Loaded \"{loaded.LayoutName}\" ({counts})");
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
            if (drawMode) SetDrawMode(false);
            CloseSettingsPopover();
            CloseLayoutsModal();
            CloseTextInputModal();
            SelectTextBox(null);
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

    private void OnTextToolClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (drawMode) SetDrawMode(false);
        if (multiSelectMode) SetMultiSelectMode(false);
        CloseSettingsPopover();
        CloseRulerControlsPill();
        CloseLayoutsModal();
        SelectTile(null);
        OpenTextInputModal(existingTextBoxId: null);
    }

    private void OnToggleDrawModeClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        SetDrawMode(!drawMode);
        if (drawMode)
        {
            ShowToast(drawEraserMode ? "Draw Mode ON • Tap or swipe strokes to erase" : "Draw Mode ON • Drag on table to draw", 1.8f);
        }
    }

    private void SetDrawMode(bool enabled)
    {
        if (drawMode == enabled)
        {
            if (drawPaletteBarObj != null) drawPaletteBarObj.SetActive(drawMode);
            if (tilesLayerCanvasGroup != null) tilesLayerCanvasGroup.blocksRaycasts = !drawMode;
            if (textBoxesLayerCanvasGroup != null) textBoxesLayerCanvasGroup.blocksRaycasts = !drawMode;
            if (pocketRulerCanvasGroup != null) pocketRulerCanvasGroup.blocksRaycasts = !drawMode && pocketRulerState != null && pocketRulerState.IsVisible;
            RefreshToolbarActiveHighlights();
            return;
        }

        drawMode = enabled;
        if (enabled)
        {
            if (multiSelectMode) SetMultiSelectMode(false);
            CloseSettingsPopover();
            CloseRulerControlsPill();
            CloseLayoutsModal();
            CloseTextInputModal();
            SelectTile(null);
            SelectTextBox(null);
        }
        else
        {
            CancelActiveStrokeDraft();
            FinishPendingEraseSwipe();
        }

        if (tilesLayerCanvasGroup != null) tilesLayerCanvasGroup.blocksRaycasts = !drawMode;
        if (textBoxesLayerCanvasGroup != null) textBoxesLayerCanvasGroup.blocksRaycasts = !drawMode;
        if (pocketRulerCanvasGroup != null) pocketRulerCanvasGroup.blocksRaycasts = !drawMode && pocketRulerState != null && pocketRulerState.IsVisible;

        if (drawPaletteBarObj != null)
        {
            drawPaletteBarObj.SetActive(drawMode);
            if (drawMode)
            {
                PositionDrawPaletteBar();
                SyncDrawPaletteUI();
                drawPaletteBarObj.transform.SetAsLastSibling();
                if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
            }
        }

        PositionToastBanner();
        RefreshToolbarActiveHighlights();
    }

    private void OnToggleMagnetSnapClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.MagnetSnapEnabled = !config.MagnetSnapEnabled;
        SandboxTableConfig.SaveMagnetSnapPref(config.MagnetSnapEnabled);
        if (!config.MagnetSnapEnabled) HideSnapPreview();
        SyncSnapMatchSubPillUI();
        UpdateEdgeRulersLayout();
        PositionRulerControlsPill();
        PositionDrawPaletteBar();
        PositionToastBanner();
        RefreshToolbarActiveHighlights();
        string msg = config.MagnetSnapEnabled
            ? (config.MagnetAutoMatchPips ? "Magnet Snap ON • Match Pips: ON" : "Magnet Snap ON • Free Orientation")
            : "Magnet Snap OFF";
        ShowToast(msg, 1.8f);
    }

    private void OnToggleMagnetAutoMatchClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.MagnetAutoMatchPips = !config.MagnetAutoMatchPips;
        SandboxTableConfig.SaveMagnetAutoMatchPipsPref(config.MagnetAutoMatchPips);
        SyncSnapMatchSubPillUI();
        ShowToast(
            config.MagnetAutoMatchPips
                ? "Auto-Match Pips ON • Equal pips auto-align"
                : "Auto-Match Pips OFF • Free orientation snap",
            1.8f);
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
        UpdateEdgeRulersLayout();
        PositionRulerControlsPill();
        PositionDrawPaletteBar();
        PositionToastBanner();
    }

    private void ToggleSettingsPopover()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (settingsPopoverObj == null) return;
        bool willOpen = !settingsPopoverObj.activeSelf;
        settingsPopoverObj.SetActive(willOpen);
        if (willOpen)
        {
            CloseRulerControlsPill();
            CloseLayoutsModal();
            CloseTextInputModal();
            SelectTile(null);
            SelectTextBox(null);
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
        if (tilesById.Count == 0 && textBoxesById.Count == 0 && drawStrokesById.Count == 0) return;
        RoatanSoundFX.Instance?.PlayTap();
        List<SandboxTileData> tileSnapshot = new List<SandboxTileData>(tilesById.Values);
        List<SandboxTextBoxData> textSnapshot = new List<SandboxTextBoxData>(textBoxesById.Values);
        List<SandboxDrawStrokeData> strokeSnapshot = new List<SandboxDrawStrokeData>(drawStrokesById.Values);
        commandStack.ExecuteCommand(new ClearTableCommand(this, tileSnapshot, textSnapshot, strokeSnapshot));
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
        PositionTextBoxInspector();
        PositionGroupActionBar();
        UpdateEdgeRulersLayout();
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

    private void OnInspectorQuickFlip180Clicked()
    {
        if (!TryGetSelectedTile(out SandboxTileData tile) || tile.IsLocked) return;
        float oldAngle = tile.AngleDegrees;
        float newAngle = NormalizeSnapAngle(oldAngle + 180f);
        RoatanGameSettings.TriggerHapticFeedback(heavy: false);
        RoatanSoundFX.Instance?.PlayPipTick();
        commandStack.ExecuteCommand(new RotateTileCommand(this, tile.Id, oldAngle, newAngle));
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

    private static float NormalizeSnapAngle(float degrees)
    {
        float a = SandboxTileData.NormalizeAngle(degrees);
        return a >= 359.99f ? 0f : a;
    }

    private static float PickClosestAxisAngle(float referenceAngle, float primaryAngle, float oppositeAngle)
    {
        float diffPrimary = Mathf.Abs(Mathf.DeltaAngle(referenceAngle, primaryAngle));
        float diffOpposite = Mathf.Abs(Mathf.DeltaAngle(referenceAngle, oppositeAngle));
        return diffPrimary <= diffOpposite + 0.01f ? primaryAngle : oppositeAngle;
    }

    /// <summary>
    /// Computes the snapped tile rotation along a snap axis.
    /// - When <see cref="SandboxTableConfig.MagnetAutoMatchPips"/> is ON and the dragged tile shares a pip
    ///   with the target attachment face, automatically orients the matching pip flush against that face.
    /// - When OFF (Free Orientation) or when the tiles share no matching pip, aligns cleanly to the snap axis
    ///   while preserving whichever 180-degree facing is closest to the user's current rotation.
    /// </summary>
    private float ResolveSnapOrientation(
        SandboxTileData dragged,
        SandboxTileData other,
        bool hasTargetPip,
        int targetPip,
        float angleWherePipATouches,
        float angleWherePipBTouches,
        float defaultFreeAngle,
        out bool pipMatched)
    {
        float normA = NormalizeSnapAngle(angleWherePipATouches);
        float normB = NormalizeSnapAngle(angleWherePipBTouches);
        float normDefault = NormalizeSnapAngle(defaultFreeAngle);

        bool draggedIsDouble = dragged.PipA == dragged.PipB;
        bool pipsVisible = !dragged.IsFaceDown && !other.IsFaceDown;

        if (draggedIsDouble)
        {
            pipMatched = hasTargetPip && pipsVisible && dragged.PipA == targetPip;
            float oppDefault = NormalizeSnapAngle(normDefault + 180f);
            return PickClosestAxisAngle(dragged.AngleDegrees, normDefault, oppDefault);
        }

        bool aMatches = hasTargetPip && pipsVisible && dragged.PipA == targetPip;
        bool bMatches = hasTargetPip && pipsVisible && dragged.PipB == targetPip;
        pipMatched = aMatches || bMatches;

        if (config.MagnetAutoMatchPips && pipMatched)
        {
            return aMatches ? normA : normB;
        }

        float oppFree = NormalizeSnapAngle(normDefault + 180f);
        return PickClosestAxisAngle(dragged.AngleDegrees, normDefault, oppFree);
    }

    private bool TryFindMagnetSnapPose(
        SandboxTileData dragged,
        Vector2 rawPos,
        out Vector2 snapPos,
        out float snapAngle,
        out string snapKey,
        out bool pipMatched)
    {
        snapPos = rawPos;
        snapAngle = dragged != null ? NormalizeSnapAngle(dragged.AngleDegrees) : 0f;
        snapKey = null;
        pipMatched = false;

        if (!config.MagnetSnapEnabled || dragged == null || tilesById.Count == 0) return false;
        bool draggedIsPlaced = !string.IsNullOrEmpty(dragged.Id) && tilesById.ContainsKey(dragged.Id);
        if (draggedIsPlaced && tilesById.Count < 2) return false;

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
            if (draggedIsPlaced && other.Id == dragged.Id) continue;

            float oW = BaseTileW * other.Scale * gScale;
            float oH = BaseTileH * other.Scale * gScale;
            bool otherIsDouble = other.PipA == other.PipB;

            float rad = other.AngleDegrees * Mathf.Deg2Rad;
            // In local tile space, +Y (up) holds PipA and -Y (-up) holds PipB; rotation is Euler(0, 0, -AngleDegrees).
            Vector2 up = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            Vector2 right = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));

            // 1. Top (+up, exposes other.PipA) & Bottom (-up, exposes other.PipB) open ends along longitudinal axis
            float endDist = oH * 0.5f + (draggedIsDouble ? dW : dH) * 0.5f + gap;
            float endDefaultFreeAngle = draggedIsDouble ? other.AngleDegrees + 90f : other.AngleDegrees;

            float upAngle = ResolveSnapOrientation(
                dragged, other,
                hasTargetPip: true, targetPip: other.PipA,
                angleWherePipATouches: other.AngleDegrees + 180f,
                angleWherePipBTouches: other.AngleDegrees,
                defaultFreeAngle: endDefaultFreeAngle,
                out bool upMatched);
            EvaluateSnapCandidate(rawPos, other.Position + up * endDist, upAngle, other.Id + "_U", upMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

            float downAngle = ResolveSnapOrientation(
                dragged, other,
                hasTargetPip: true, targetPip: other.PipB,
                angleWherePipATouches: other.AngleDegrees,
                angleWherePipBTouches: other.AngleDegrees + 180f,
                defaultFreeAngle: endDefaultFreeAngle,
                out bool downMatched);
            EvaluateSnapCandidate(rawPos, other.Position - up * endDist, downAngle, other.Id + "_D", downMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

            // 2. Perpendicular center snap on Right (+right) & Left (-right) sides (classic double-tile junction or perpendicular join)
            if (otherIsDouble || draggedIsDouble)
            {
                float sideDist = oW * 0.5f + (draggedIsDouble ? dW : dH) * 0.5f + gap;
                float rightDefaultFree = draggedIsDouble ? other.AngleDegrees : other.AngleDegrees + 90f;
                float leftDefaultFree = draggedIsDouble ? other.AngleDegrees : other.AngleDegrees + 270f;

                float rightAngle = ResolveSnapOrientation(
                    dragged, other,
                    hasTargetPip: otherIsDouble, targetPip: other.PipA,
                    angleWherePipATouches: other.AngleDegrees + 270f,
                    angleWherePipBTouches: other.AngleDegrees + 90f,
                    defaultFreeAngle: rightDefaultFree,
                    out bool rightMatched);
                EvaluateSnapCandidate(rawPos, other.Position + right * sideDist, rightAngle, other.Id + "_R", rightMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

                float leftAngle = ResolveSnapOrientation(
                    dragged, other,
                    hasTargetPip: otherIsDouble, targetPip: other.PipA,
                    angleWherePipATouches: other.AngleDegrees + 90f,
                    angleWherePipBTouches: other.AngleDegrees + 270f,
                    defaultFreeAngle: leftDefaultFree,
                    out bool leftMatched);
                EvaluateSnapCandidate(rawPos, other.Position - right * sideDist, leftAngle, other.Id + "_L", leftMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);
            }
            else
            {
                // 3. 90-degree L-turn corner snaps at both open ends when dragged tile is already near perpendicular
                float perpDiff = Mathf.Abs(Mathf.DeltaAngle(dragged.AngleDegrees, other.AngleDegrees + 90f));
                if (perpDiff <= 40f || Mathf.Abs(Mathf.DeltaAngle(dragged.AngleDegrees, other.AngleDegrees - 90f)) <= 40f)
                {
                    float turnDefaultFree = other.AngleDegrees + 90f;
                    float turnForward = oH * 0.5f + dW * 0.5f + gap;
                    float turnShift = (dH - oW) * 0.5f;

                    // _UR: dragged sits on +up (PipA) end shifted +right, so dragged's -right half touches other.PipA
                    float urAngle = ResolveSnapOrientation(
                        dragged, other,
                        hasTargetPip: true, targetPip: other.PipA,
                        angleWherePipATouches: other.AngleDegrees + 270f,
                        angleWherePipBTouches: other.AngleDegrees + 90f,
                        defaultFreeAngle: turnDefaultFree,
                        out bool urMatched);
                    EvaluateSnapCandidate(rawPos, other.Position + up * turnForward + right * turnShift, urAngle, other.Id + "_UR", urMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

                    // _UL: dragged sits on +up (PipA) end shifted -right, so dragged's +right half touches other.PipA
                    float ulAngle = ResolveSnapOrientation(
                        dragged, other,
                        hasTargetPip: true, targetPip: other.PipA,
                        angleWherePipATouches: other.AngleDegrees + 90f,
                        angleWherePipBTouches: other.AngleDegrees + 270f,
                        defaultFreeAngle: turnDefaultFree,
                        out bool ulMatched);
                    EvaluateSnapCandidate(rawPos, other.Position + up * turnForward - right * turnShift, ulAngle, other.Id + "_UL", ulMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

                    // _DR: dragged sits on -up (PipB) end shifted +right, so dragged's -right half touches other.PipB
                    float drAngle = ResolveSnapOrientation(
                        dragged, other,
                        hasTargetPip: true, targetPip: other.PipB,
                        angleWherePipATouches: other.AngleDegrees + 270f,
                        angleWherePipBTouches: other.AngleDegrees + 90f,
                        defaultFreeAngle: turnDefaultFree,
                        out bool drMatched);
                    EvaluateSnapCandidate(rawPos, other.Position - up * turnForward + right * turnShift, drAngle, other.Id + "_DR", drMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);

                    // _DL: dragged sits on -up (PipB) end shifted -right, so dragged's +right half touches other.PipB
                    float dlAngle = ResolveSnapOrientation(
                        dragged, other,
                        hasTargetPip: true, targetPip: other.PipB,
                        angleWherePipATouches: other.AngleDegrees + 90f,
                        angleWherePipBTouches: other.AngleDegrees + 270f,
                        defaultFreeAngle: turnDefaultFree,
                        out bool dlMatched);
                    EvaluateSnapCandidate(rawPos, other.Position - up * turnForward - right * turnShift, dlAngle, other.Id + "_DL", dlMatched, ref bestDistSq, ref found, ref snapPos, ref snapAngle, ref snapKey, ref pipMatched);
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
        bool candidatePipMatched,
        ref float bestDistSq,
        ref bool found,
        ref Vector2 bestPos,
        ref float bestAngle,
        ref string bestKey,
        ref bool bestPipMatched)
    {
        float dSq = (candidatePos - rawPos).sqrMagnitude;
        if (dSq < bestDistSq)
        {
            bestDistSq = dSq;
            found = true;
            bestPos = candidatePos;
            bestAngle = NormalizeSnapAngle(candidateAngle);
            bestKey = candidateKey;
            bestPipMatched = candidatePipMatched;
        }
    }

    private void UpdateSnapPreviewForDrag(SandboxTileData dragged, Vector2 rawPos)
    {
        if (TryFindMagnetSnapPose(dragged, rawPos, out Vector2 sPos, out float sAngle, out string sKey, out bool sPipMatched))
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

                if (snapPreviewFaceImg != null)
                {
                    snapPreviewFaceImg.sprite = dragged.IsFaceDown
                        ? RoatanVisualAssets.DominoBackSprite
                        : RoatanVisualAssets.GetDominoSprite(dragged.PipA, dragged.PipB);
                }

                // Bright gold when equal pips match (or in Free Orientation mode); soft cool slate when geometric-only snap with no matching pip
                bool highlightGold = !config.MagnetAutoMatchPips || sPipMatched;
                Color outlineCol = highlightGold ? GoldAccent : new Color(0.70f, 0.84f, 0.94f, 0.85f);
                Color fillCol = highlightGold
                    ? new Color(GoldAccent.r, GoldAccent.g, GoldAccent.b, 0.22f)
                    : new Color(0.55f, 0.72f, 0.86f, 0.14f);
                if (snapPreviewOutlineImg != null) snapPreviewOutlineImg.color = outlineCol;
                if (snapPreviewFillImg != null) snapPreviewFillImg.color = fillCol;

                snapPreviewObj.SetActive(true);
                snapPreviewObj.transform.SetAsLastSibling();
                if (!string.IsNullOrEmpty(dragged.Id) &&
                    tileViewsById.TryGetValue(dragged.Id, out TileVisualRef draggedView) &&
                    draggedView.Root != null)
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

    private void ClearTilesOnly()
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
    }

    private void ClearTextBoxesOnly()
    {
        foreach (TextBoxVisualRef view in textBoxViewsById.Values)
        {
            if (view.Root != null) Destroy(view.Root);
        }
        textBoxViewsById.Clear();
        textBoxesById.Clear();
        selectedTextBoxId = null;
        textBoxCascadeIndex = 0;
    }

    private void ClearDrawStrokesOnly()
    {
        CancelActiveStrokeDraft();
        foreach (DrawStrokeVisualRef view in drawStrokeViewsById.Values)
        {
            if (view.Root != null) Destroy(view.Root);
        }
        drawStrokeViewsById.Clear();
        drawStrokesById.Clear();
    }

    public void ApplyClearTable()
    {
        ClearTilesOnly();
        ClearTextBoxesOnly();
        ClearDrawStrokesOnly();
        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyRestoreTiles(List<SandboxTileData> tiles)
    {
        ClearTilesOnly();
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
        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyRestoreAll(
        List<SandboxTileData> tiles,
        List<SandboxTextBoxData> textBoxes,
        List<SandboxDrawStrokeData> drawStrokes)
    {
        ClearTilesOnly();
        ClearTextBoxesOnly();
        ClearDrawStrokesOnly();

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

        if (textBoxes != null)
        {
            for (int i = 0; i < textBoxes.Count; i++)
            {
                if (textBoxes[i] == null) continue;
                SandboxTextBoxData copy = textBoxes[i].Clone();
                textBoxesById[copy.Id] = copy;
                if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;
                CreateOrUpdateTextBoxVisual(copy);
            }
            SortTextBoxSiblingsByZOrder();
        }

        if (drawStrokes != null)
        {
            for (int i = 0; i < drawStrokes.Count; i++)
            {
                if (drawStrokes[i] == null) continue;
                SandboxDrawStrokeData copy = drawStrokes[i].Clone();
                drawStrokesById[copy.Id] = copy;
                if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;
                CreateOrUpdateDrawStrokeVisual(copy);
            }
            SortDrawStrokeSiblingsByZOrder();
        }

        RefreshSelectionOverlays();
        RefreshTrayAvailability();
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
        UpdateMetricsHud(force: true);

        if (config.Mode == SandboxTableMode.Dynamic) ReframeForDynamicMode(immediate: false);
    }

    public void ApplyAddTextBox(SandboxTextBoxData textBox)
    {
        if (textBox == null) return;
        SandboxTextBoxData copy = textBox.Clone();
        if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
        else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;

        textBoxesById[copy.Id] = copy;
        CreateOrUpdateTextBoxVisual(copy);
        SortTextBoxSiblingsByZOrder();
        RefreshClearButtonVisuals();
        RefreshSelectionOverlays();
    }

    public void ApplyRemoveTextBox(string textBoxId)
    {
        if (string.IsNullOrEmpty(textBoxId)) return;
        textBoxesById.Remove(textBoxId);
        if (textBoxViewsById.TryGetValue(textBoxId, out TextBoxVisualRef view))
        {
            if (view.Root != null) Destroy(view.Root);
            textBoxViewsById.Remove(textBoxId);
        }
        if (selectedTextBoxId == textBoxId) selectedTextBoxId = null;

        RefreshClearButtonVisuals();
        RefreshSelectionOverlays();
    }

    public void ApplyUpdateTextBox(SandboxTextBoxData textBox)
    {
        if (textBox == null || string.IsNullOrEmpty(textBox.Id)) return;
        SandboxTextBoxData copy = textBox.Clone();
        if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
        else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;

        textBoxesById[copy.Id] = copy;
        CreateOrUpdateTextBoxVisual(copy);
        SortTextBoxSiblingsByZOrder();
        RefreshSelectionOverlays();
    }

    public void ApplyMoveTextBox(string textBoxId, Vector2 position, int zOrder)
    {
        if (string.IsNullOrEmpty(textBoxId) || !textBoxesById.TryGetValue(textBoxId, out SandboxTextBoxData data)) return;
        data.Position = position;
        data.ZOrder = zOrder;
        if (zOrder >= nextZOrder) nextZOrder = zOrder + 1;

        CreateOrUpdateTextBoxVisual(data);
        SortTextBoxSiblingsByZOrder();
        if (selectedTextBoxId == textBoxId) RefreshTextBoxInspector();
    }

    public void ApplyAddDrawStroke(SandboxDrawStrokeData stroke)
    {
        if (stroke == null) return;
        SandboxDrawStrokeData copy = stroke.Clone();
        if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
        else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;

        drawStrokesById[copy.Id] = copy;
        CreateOrUpdateDrawStrokeVisual(copy);
        SortDrawStrokeSiblingsByZOrder();
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
    }

    public void ApplyRemoveDrawStroke(string strokeId)
    {
        if (string.IsNullOrEmpty(strokeId)) return;
        drawStrokesById.Remove(strokeId);
        if (drawStrokeViewsById.TryGetValue(strokeId, out DrawStrokeVisualRef view))
        {
            if (view.Root != null) Destroy(view.Root);
            drawStrokeViewsById.Remove(strokeId);
        }
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
    }

    public void ApplyBulkRemoveDrawStrokes(List<string> strokeIds)
    {
        if (strokeIds != null)
        {
            for (int i = 0; i < strokeIds.Count; i++)
            {
                string id = strokeIds[i];
                if (string.IsNullOrEmpty(id)) continue;
                drawStrokesById.Remove(id);
                if (drawStrokeViewsById.TryGetValue(id, out DrawStrokeVisualRef view))
                {
                    if (view.Root != null) Destroy(view.Root);
                    drawStrokeViewsById.Remove(id);
                }
            }
        }
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
    }

    public void ApplyBulkRestoreDrawStrokes(List<SandboxDrawStrokeData> strokes)
    {
        if (strokes != null)
        {
            for (int i = 0; i < strokes.Count; i++)
            {
                if (strokes[i] == null) continue;
                SandboxDrawStrokeData copy = strokes[i].Clone();
                if (copy.ZOrder <= 0) copy.ZOrder = ++nextZOrder;
                else if (copy.ZOrder >= nextZOrder) nextZOrder = copy.ZOrder + 1;

                drawStrokesById[copy.Id] = copy;
                CreateOrUpdateDrawStrokeVisual(copy);
            }
            SortDrawStrokeSiblingsByZOrder();
        }
        RefreshClearButtonVisuals();
        SyncDrawPaletteUI();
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
        bool currentAutoMatchPref = config.MagnetAutoMatchPips;
        bool currentGhostPref = config.ShowMatchHudGhost;
        bool currentMetricsPref = config.ShowMetricsHud;
        bool currentEdgeRulersPref = config.ShowEdgeRulers;
        SandboxRulerUnitMode currentRulerUnitsPref = config.RulerUnitMode;

        config = newConfig.Clone();
        config.ShowIconLabels = currentLabelPref;
        config.RotationSnapDegrees = currentSnapPref;
        config.MagnetSnapEnabled = currentMagnetPref;
        config.MagnetAutoMatchPips = currentAutoMatchPref;
        config.ShowMatchHudGhost = currentGhostPref;
        config.ShowMetricsHud = currentMetricsPref;
        config.ShowEdgeRulers = currentEdgeRulersPref;
        config.RulerUnitMode = currentRulerUnitsPref;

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
        if (!string.IsNullOrEmpty(selectedTileId))
        {
            selectedTextBoxId = null;
        }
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
        if (!string.IsNullOrEmpty(selectedTextBoxId) && !textBoxesById.ContainsKey(selectedTextBoxId))
        {
            selectedTextBoxId = null;
        }

        foreach (KeyValuePair<string, TileVisualRef> kv in tileViewsById)
        {
            if (kv.Value.SelectionOutlineImg != null)
            {
                kv.Value.SelectionOutlineImg.gameObject.SetActive(IsTileHighlighted(kv.Key));
            }
        }

        foreach (KeyValuePair<string, TextBoxVisualRef> kv in textBoxViewsById)
        {
            if (textBoxesById.TryGetValue(kv.Key, out SandboxTextBoxData tb))
            {
                ApplyTextBoxSelectionStyle(kv.Value, tb, kv.Key == selectedTextBoxId);
            }
        }

        RefreshGroupActionBar();
        RefreshTileInspector();
        RefreshTextBoxInspector();
        RefreshToolbarActiveHighlights();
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
        if (inspQuickFlip180Btn != null) inspQuickFlip180Btn.interactable = !tile.IsLocked;
        if (inspQuickFlip180Cg != null) inspQuickFlip180Cg.alpha = tile.IsLocked ? 0.30f : 1f;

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

        float topBarH = (config.ShowIconLabels ? 112f : 84f) + ((config.ShowMetricsHud || config.MagnetSnapEnabled) ? 62f : 18f);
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

    // ==================== BOARD-SPACE TEXT BOXES & CONTEXTUAL INSPECTOR ====================

    private bool TryGetSelectedTextBox(out SandboxTextBoxData data)
    {
        data = null;
        return !string.IsNullOrEmpty(selectedTextBoxId) && textBoxesById.TryGetValue(selectedTextBoxId, out data);
    }

    private void SelectTextBox(string textBoxId)
    {
        selectedTextBoxId = (!string.IsNullOrEmpty(textBoxId) && textBoxesById.ContainsKey(textBoxId)) ? textBoxId : null;
        if (!string.IsNullOrEmpty(selectedTextBoxId))
        {
            selectedTileId = null;
            multiSelectedIds.Clear();
            activeInspectorSubPanel = InspectorSubPanel.None;
        }
        RefreshSelectionOverlays();
    }

    private void OpenTextInputModal(string existingTextBoxId)
    {
        if (textInputModalObj == null || textInputModalField == null) return;
        editingTextBoxId = existingTextBoxId;

        if (!string.IsNullOrEmpty(existingTextBoxId) && textBoxesById.TryGetValue(existingTextBoxId, out SandboxTextBoxData existing))
        {
            activeTextColorHex = existing.ColorHex;
            if (textInputModalTitle != null) textInputModalTitle.text = "EDIT TEXT BOX";
            if (textInputModalConfirmLabel != null) textInputModalConfirmLabel.text = "Save";
            textInputModalField.text = existing.Text ?? string.Empty;
        }
        else
        {
            if (textInputModalTitle != null) textInputModalTitle.text = "ADD TEXT BOX";
            if (textInputModalConfirmLabel != null) textInputModalConfirmLabel.text = "Add Text";
            textInputModalField.text = string.Empty;
        }

        SyncColorSwatches(modalTextColorSwatches, activeTextColorHex, showActive: true);
        textInputModalObj.SetActive(true);
        textInputModalObj.transform.SetAsLastSibling();
        if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        textInputModalField.ActivateInputField();
        textInputModalField.Select();
        RefreshToolbarActiveHighlights();
    }

    private void CloseTextInputModal()
    {
        if (textInputModalObj != null && textInputModalObj.activeSelf)
        {
            if (textInputModalField != null) textInputModalField.DeactivateInputField();
            textInputModalObj.SetActive(false);
            editingTextBoxId = null;
            RefreshToolbarActiveHighlights();
        }
    }

    private void OnModalSelectTextColorClicked(string colorHex)
    {
        RoatanSoundFX.Instance?.PlayTap();
        activeTextColorHex = SandboxAnnotationPalette.NormalizeHex(colorHex, SandboxAnnotationPalette.GoldHex);
        SyncColorSwatches(modalTextColorSwatches, activeTextColorHex, showActive: true);
    }

    private void OnConfirmTextInputModalClicked()
    {
        string entered = textInputModalField != null ? textInputModalField.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(entered))
        {
            RoatanSoundFX.Instance?.PlayTap();
            ShowToast("Enter text for the box first", 1.6f);
            return;
        }

        RoatanSoundFX.Instance?.PlayTilePlace();
        string editId = editingTextBoxId;
        CloseTextInputModal();

        if (!string.IsNullOrEmpty(editId) && textBoxesById.TryGetValue(editId, out SandboxTextBoxData existing))
        {
            SandboxTextBoxData before = existing.Clone();
            SandboxTextBoxData after = existing.Clone();
            after.Text = entered;
            after.ColorHex = activeTextColorHex;
            if (!before.ValueEquals(after))
            {
                commandStack.ExecuteCommand(new EditTextBoxCommand(this, before, after, "Edit Text Box"));
            }
            SelectTextBox(editId);
        }
        else
        {
            Vector2 centerBoardPos = GetViewportCenterInBoardSpace();
            Vector2 spawnPos = FindNonOverlappingTextBoxPosition(centerBoardPos);
            if (config.MagnetSnapEnabled)
            {
                spawnPos = SnapBoardPositionToGrid(spawnPos);
            }

            SandboxTextBoxData newBox = new SandboxTextBoxData(
                id: Guid.NewGuid().ToString("N"),
                text: entered,
                position: spawnPos,
                fontSize: SandboxTextBoxData.DefaultFontSize,
                colorHex: activeTextColorHex,
                showBackgroundPill: true,
                zOrder: ++nextZOrder);

            commandStack.ExecuteCommand(new AddTextBoxCommand(this, newBox, "Add Text Box"));
            SelectTextBox(newBox.Id);
        }
    }

    private Vector2 FindNonOverlappingTextBoxPosition(Vector2 basePos)
    {
        bool occupied = false;
        foreach (SandboxTextBoxData tb in textBoxesById.Values)
        {
            if (Vector2.Distance(tb.Position, basePos) < 34f)
            {
                occupied = true;
                break;
            }
        }
        if (!occupied)
        {
            textBoxCascadeIndex = 0;
            return basePos;
        }

        textBoxCascadeIndex++;
        float offset = 42f * ((textBoxCascadeIndex % 5) + 1);
        return basePos + new Vector2(offset * 0.65f, -offset);
    }

    private static Vector2 SnapBoardPositionToGrid(Vector2 boardPos)
    {
        float gridStep = BaseTileW * 0.5f; // Half-tile grid alignment (31 board units)
        return new Vector2(
            Mathf.Round(boardPos.x / gridStep) * gridStep,
            Mathf.Round(boardPos.y / gridStep) * gridStep);
    }

    private void CreateOrUpdateTextBoxVisual(SandboxTextBoxData data)
    {
        if (textBoxesLayer == null || data == null) return;

        if (!textBoxViewsById.TryGetValue(data.Id, out TextBoxVisualRef view) || view.Root == null)
        {
            GameObject boxObj = new GameObject($"SandboxTextBox_{data.Id.Substring(0, Math.Min(6, data.Id.Length))}");
            boxObj.transform.SetParent(textBoxesLayer, false);
            RectTransform rt = boxObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            Image pillBg = boxObj.AddComponent<Image>();
            pillBg.sprite = RoatanVisualAssets.RoundedCardSprite;
            pillBg.type = Image.Type.Sliced;
            pillBg.color = new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.86f);
            pillBg.raycastTarget = true;

            Image pillBorder = CreateOutline(boxObj.transform, SubtleGoldBorder);
            pillBorder.raycastTarget = false;

            TMP_Text lbl = CreateText(boxObj.transform, "Text", "", Mathf.RoundToInt(data.FontSize), FontStyles.Bold, data.GetColor(), Vector2.zero, Vector2.zero);
            RectTransform lblRt = lbl.GetComponent<RectTransform>();
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(18f, 10f);
            lblRt.offsetMax = new Vector2(-18f, -10f);
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableWordWrapping = true;
            lbl.raycastTarget = false;

            SandboxTextBoxInputHandler input = boxObj.AddComponent<SandboxTextBoxInputHandler>();
            input.Bind(this, data.Id);

            view = new TextBoxVisualRef
            {
                Id = data.Id,
                Root = boxObj,
                Rect = rt,
                PillBg = pillBg,
                PillBorder = pillBorder,
                Label = lbl,
                InputHandler = input
            };
            textBoxViewsById[data.Id] = view;
        }

        string displayText = string.IsNullOrEmpty(data.Text) ? "Text" : data.Text;
        view.Label.text = displayText;
        view.Label.fontSize = data.FontSize;
        view.Label.color = data.GetColor();

        const float maxTextWidth = 540f;
        Vector2 preferred = view.Label.GetPreferredValues(displayText, maxTextWidth, 0f);
        float boxW = Mathf.Clamp(preferred.x + 38f, 96f, maxTextWidth + 38f);
        float boxH = Mathf.Max(data.FontSize + 24f, preferred.y + 22f);

        view.Rect.sizeDelta = new Vector2(boxW, boxH);
        view.Rect.anchoredPosition = data.Position;
        view.Rect.localScale = Vector3.one;

        ApplyTextBoxSelectionStyle(view, data, data.Id == selectedTextBoxId);
    }

    private static void ApplyTextBoxSelectionStyle(TextBoxVisualRef view, SandboxTextBoxData data, bool isSelected)
    {
        if (view == null || data == null) return;
        if (view.PillBg != null)
        {
            view.PillBg.color = data.ShowBackgroundPill
                ? new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.86f)
                : new Color(0f, 0f, 0f, 0.001f); // Transparent but keeps tap/drag hit area active
        }
        if (view.PillBorder != null)
        {
            if (isSelected)
            {
                view.PillBorder.gameObject.SetActive(true);
                view.PillBorder.color = GoldAccent;
            }
            else if (data.ShowBackgroundPill)
            {
                view.PillBorder.gameObject.SetActive(true);
                view.PillBorder.color = SubtleGoldBorder;
            }
            else
            {
                view.PillBorder.gameObject.SetActive(false);
            }
        }
    }

    private void SortTextBoxSiblingsByZOrder()
    {
        List<SandboxTextBoxData> sorted = new List<SandboxTextBoxData>(textBoxesById.Values);
        sorted.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        for (int i = 0; i < sorted.Count; i++)
        {
            if (textBoxViewsById.TryGetValue(sorted[i].Id, out TextBoxVisualRef view) && view.Root != null)
            {
                view.Root.transform.SetSiblingIndex(i);
            }
        }
    }

    private void RefreshTextBoxInspector()
    {
        if (textBoxInspectorObj == null) return;

        SandboxTextBoxData tb = null;
        bool show = !isDraggingTextBox && !isDraggingTile && !drawMode && TryGetSelectedTextBox(out tb);
        textBoxInspectorObj.SetActive(show);
        if (!show || tb == null) return;

        if (textInspectorHeaderLabel != null)
        {
            string pillTag = tb.ShowBackgroundPill ? "PILL ON" : "FLOATING";
            textInspectorHeaderLabel.text = $"TEXT BOX  •  {Mathf.RoundToInt(tb.FontSize)}pt  •  {pillTag}";
        }
        if (textInspSizeValueLabel != null)
        {
            textInspSizeValueLabel.text = $"{Mathf.RoundToInt(tb.FontSize)}pt";
        }

        ApplyButtonListLabelMode(textInspectorButtons, config.ShowIconLabels, 30f, 26f, 12f);
        ApplyToggleHighlight(textInspPillBtnRef, tb.ShowBackgroundPill);
        SyncColorSwatches(textInspColorSwatches, tb.ColorHex, showActive: true);

        float rowH = config.ShowIconLabels ? 86f : 68f;
        if (textInspectorActionRowRect != null) textInspectorActionRowRect.sizeDelta = new Vector2(-20f, rowH);
        float totalH = 52f + rowH + 80f;
        textBoxInspectorRect.sizeDelta = new Vector2(760f, totalH);

        textBoxInspectorObj.transform.SetAsLastSibling();
        if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        PositionTextBoxInspector();
    }

    private void PositionTextBoxInspector()
    {
        if (textBoxInspectorObj == null || !textBoxInspectorObj.activeSelf || tableViewport == null) return;
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;

        Rect vp = tableViewport.rect;
        if (vp.width <= 10f || vp.height <= 10f) return;

        float topBarH = (config.ShowIconLabels ? 112f : 84f) + ((config.ShowMetricsHud || config.MagnetSnapEnabled) ? 62f : 18f);
        float bottomTrayH = (trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight) + 18f;

        float inspHalfW = textBoxInspectorRect.sizeDelta.x * 0.5f;
        float inspHalfH = textBoxInspectorRect.sizeDelta.y * 0.5f;

        float minX = vp.xMin + 12f + inspHalfW;
        float maxX = vp.xMax - 12f - inspHalfW;
        float minY = vp.yMin + bottomTrayH + inspHalfH;
        float maxY = vp.yMax - topBarH - inspHalfH;

        Vector2 boxVp = currentPan + tb.Position * currentZoom;
        float boxHalfH = 44f;
        if (textBoxViewsById.TryGetValue(tb.Id, out TextBoxVisualRef view) && view.Rect != null)
        {
            boxHalfH = (view.Rect.sizeDelta.y * 0.5f) * currentZoom + 22f;
        }

        float aboveY = boxVp.y + boxHalfH + inspHalfH;
        float belowY = boxVp.y - boxHalfH - inspHalfH;

        float desiredY;
        if (aboveY <= maxY) desiredY = aboveY;
        else if (belowY >= minY) desiredY = belowY;
        else desiredY = (maxY - boxVp.y) >= (boxVp.y - minY) ? maxY : minY;

        float clampedX = minX <= maxX ? Mathf.Clamp(boxVp.x, minX, maxX) : 0f;
        float clampedY = minY <= maxY ? Mathf.Clamp(desiredY, minY, maxY) : (minY + maxY) * 0.5f;
        textBoxInspectorRect.anchoredPosition = new Vector2(clampedX, clampedY);
    }

    private void OnTextInspectorEditClicked()
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        RoatanSoundFX.Instance?.PlayTap();
        OpenTextInputModal(tb.Id);
    }

    private void OnTextInspectorAdjustSizeClicked(float delta)
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        float nextSize = Mathf.Clamp(tb.FontSize + delta, SandboxTextBoxData.MinFontSize, SandboxTextBoxData.MaxFontSize);
        if (Mathf.Approximately(nextSize, tb.FontSize)) return;

        RoatanSoundFX.Instance?.PlayPipTick();
        SandboxTextBoxData before = tb.Clone();
        SandboxTextBoxData after = tb.Clone();
        after.FontSize = nextSize;
        commandStack.ExecuteCommand(new EditTextBoxCommand(this, before, after, $"Resize Text ({Mathf.RoundToInt(nextSize)}pt)"));
    }

    private void OnTextInspectorTogglePillClicked()
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        RoatanSoundFX.Instance?.PlayTap();
        SandboxTextBoxData before = tb.Clone();
        SandboxTextBoxData after = tb.Clone();
        after.ShowBackgroundPill = !tb.ShowBackgroundPill;
        commandStack.ExecuteCommand(new EditTextBoxCommand(this, before, after, after.ShowBackgroundPill ? "Enable Text Pill" : "Disable Text Pill"));
    }

    private void OnTextInspectorColorClicked(string colorHex)
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        string normalized = SandboxAnnotationPalette.NormalizeHex(colorHex, SandboxAnnotationPalette.GoldHex);
        if (string.Equals(tb.ColorHex, normalized, StringComparison.OrdinalIgnoreCase)) return;

        RoatanSoundFX.Instance?.PlayTap();
        activeTextColorHex = normalized;
        SandboxTextBoxData before = tb.Clone();
        SandboxTextBoxData after = tb.Clone();
        after.ColorHex = normalized;
        commandStack.ExecuteCommand(new EditTextBoxCommand(this, before, after, "Change Text Color"));
    }

    private void OnTextInspectorDuplicateClicked()
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        RoatanSoundFX.Instance?.PlayTilePlace();

        SandboxTextBoxData clone = tb.Clone();
        clone.Id = Guid.NewGuid().ToString("N");
        clone.Position = tb.Position + new Vector2(36f, -36f);
        clone.ZOrder = ++nextZOrder;

        commandStack.ExecuteCommand(new AddTextBoxCommand(this, clone, "Duplicate Text Box"));
        SelectTextBox(clone.Id);
    }

    private void OnTextInspectorDeleteClicked()
    {
        if (!TryGetSelectedTextBox(out SandboxTextBoxData tb)) return;
        RoatanSoundFX.Instance?.PlayTap();
        commandStack.ExecuteCommand(new DeleteTextBoxCommand(this, tb));
    }

    internal void OnTextBoxTapped(string textBoxId)
    {
        if (drawMode) return;
        CloseSettingsPopover();
        RoatanSoundFX.Instance?.PlayTap();
        SelectTextBox(selectedTextBoxId == textBoxId ? null : textBoxId);
    }

    internal void OnTextBoxDoubleTapped(string textBoxId)
    {
        if (drawMode) return;
        CloseSettingsPopover();
        RoatanSoundFX.Instance?.PlayTap();
        SelectTextBox(textBoxId);
        OpenTextInputModal(textBoxId);
    }

    internal bool BeginTextBoxDrag(string textBoxId, PointerEventData eventData, out Vector2 startPos, out Vector2 pointerStartBoardPos, out int startZ, out int dragZ)
    {
        startPos = Vector2.zero;
        pointerStartBoardPos = Vector2.zero;
        startZ = 0;
        dragZ = 0;

        if (drawMode || !textBoxesById.TryGetValue(textBoxId, out SandboxTextBoxData data)) return false;
        CloseSettingsPopover();
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out pointerStartBoardPos))
        {
            return false;
        }

        isDraggingTextBox = true;
        startPos = data.Position;
        startZ = data.ZOrder;
        dragZ = ++nextZOrder;

        SelectTextBox(textBoxId);
        if (textBoxViewsById.TryGetValue(textBoxId, out TextBoxVisualRef view) && view.Root != null)
        {
            view.Root.transform.SetAsLastSibling();
            view.Rect.localScale = Vector3.one * 1.04f;
        }
        return true;
    }

    internal void UpdateTextBoxDrag(string textBoxId, Vector2 startBoxPos, Vector2 pointerStartBoardPos, PointerEventData eventData)
    {
        if (!isDraggingTextBox) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 currentBoardPt))
        {
            return;
        }

        if (!textBoxViewsById.TryGetValue(textBoxId, out TextBoxVisualRef view) || view.Rect == null) return;
        Vector2 candidatePos = startBoxPos + (currentBoardPt - pointerStartBoardPos);
        if (config.MagnetSnapEnabled)
        {
            candidatePos = SnapBoardPositionToGrid(candidatePos);
        }
        view.Rect.anchoredPosition = candidatePos;
    }

    internal void EndTextBoxDrag(string textBoxId, Vector2 startBoxPos, int startZ, int dragZ)
    {
        if (!isDraggingTextBox) return;
        isDraggingTextBox = false;

        if (!textBoxesById.TryGetValue(textBoxId, out SandboxTextBoxData _))
        {
            RefreshSelectionOverlays();
            return;
        }
        if (!textBoxViewsById.TryGetValue(textBoxId, out TextBoxVisualRef view) || view.Rect == null)
        {
            RefreshSelectionOverlays();
            return;
        }

        view.Rect.localScale = Vector3.one;
        Vector2 endPos = view.Rect.anchoredPosition;
        if ((endPos - startBoxPos).sqrMagnitude > 0.25f)
        {
            RoatanSoundFX.Instance?.PlayTilePlace();
            commandStack.ExecuteCommand(new MoveTextBoxCommand(this, textBoxId, startBoxPos, startZ, endPos, dragZ));
        }
        else
        {
            view.Rect.anchoredPosition = startBoxPos;
            SortTextBoxSiblingsByZOrder();
        }

        RefreshSelectionOverlays();
    }

    // ==================== FREEHAND PEN/PENCIL DRAW MODE & PALETTE ====================

    internal bool IsDrawModeActive => drawMode;

    private void PositionDrawPaletteBar()
    {
        if (drawPaletteBarRect == null) return;
        float barH = config.ShowIconLabels ? 110f : 84f;
        bool hasSubRow = config.ShowMetricsHud || config.MagnetSnapEnabled;
        float topY = hasSubRow ? -(barH + 64f) : -(barH + 14f);
        if (config.ShowEdgeRulers) topY -= (EdgeRulerThickness + 4f);
        drawPaletteBarRect.anchoredPosition = new Vector2(0f, topY);
    }

    private void PositionToastBanner()
    {
        if (toastObj == null) return;
        RectTransform rt = toastObj.GetComponent<RectTransform>();
        if (rt == null) return;
        float barH = config.ShowIconLabels ? 110f : 84f;
        bool hasSubRow = config.ShowMetricsHud || config.MagnetSnapEnabled;
        float y = barH + (hasSubRow ? 64f : 16f);
        if (config.ShowEdgeRulers) y += EdgeRulerThickness + 4f;
        if (rulerControlsPillObj != null && rulerControlsPillObj.activeSelf) y += 68f;
        if (drawMode) y += 154f;
        rt.anchoredPosition = new Vector2(0f, -y);
    }

    private void SyncDrawPaletteUI()
    {
        SyncColorSwatches(drawColorSwatches, activeDrawColorHex, showActive: !drawEraserMode);

        Color activeCol = SandboxAnnotationPalette.ParseHex(activeDrawColorHex, GoldAccent);
        bool isVeryDark = (activeCol.r * 0.299f + activeCol.g * 0.587f + activeCol.b * 0.114f) < 0.22f;

        for (int i = 0; i < drawWeightPresets.Count; i++)
        {
            StrokePresetButtonRef p = drawWeightPresets[i];
            bool active = !drawEraserMode && Mathf.Abs(p.Thickness - activeDrawThickness) < 0.6f;
            if (p.Background != null) p.Background.color = active ? ActiveGoldFill : NavyButtonFill;
            if (p.Outline != null) p.Outline.color = active ? GoldAccent : SubtleGoldBorder;
            if (p.Label != null) p.Label.color = active ? GoldAccent : Color.white;
            if (p.DotImg != null) p.DotImg.color = active ? GoldAccent : Color.white;
        }

        if (drawPreviewDotRect != null)
        {
            float previewDia = Mathf.Clamp(activeDrawThickness, 4f, 40f);
            drawPreviewDotRect.sizeDelta = new Vector2(previewDia, previewDia);
        }
        if (drawPreviewDotImg != null)
        {
            drawPreviewDotImg.color = activeCol;
        }
        if (drawPreviewDotContrastRing != null)
        {
            drawPreviewDotContrastRing.gameObject.SetActive(isVeryDark);
        }
        if (drawThicknessValueLabel != null)
        {
            drawThicknessValueLabel.text = $"{Mathf.RoundToInt(activeDrawThickness)}px";
        }

        if (drawEraserBtnBg != null) drawEraserBtnBg.color = drawEraserMode ? ActiveGoldFill : NavyButtonFill;
        if (drawEraserBtnOutline != null) drawEraserBtnOutline.color = drawEraserMode ? GoldAccent : SubtleGoldBorder;
        if (drawEraserBtnIcon != null) drawEraserBtnIcon.color = drawEraserMode ? GoldAccent : Color.white;
        if (drawEraserBtnLabel != null) drawEraserBtnLabel.color = drawEraserMode ? GoldAccent : Color.white;

        bool hasStrokes = drawStrokesById.Count > 0;
        if (drawClearStrokesBtn != null) drawClearStrokesBtn.interactable = hasStrokes;
        if (drawClearStrokesCg != null) drawClearStrokesCg.alpha = hasStrokes ? 1f : 0.34f;
    }

    private static void SyncColorSwatches(List<ColorSwatchButtonRef> swatches, string activeHex, bool showActive)
    {
        for (int i = 0; i < swatches.Count; i++)
        {
            ColorSwatchButtonRef sw = swatches[i];
            if (sw == null || sw.ActiveRingImg == null) continue;
            bool selected = showActive && string.Equals(sw.ColorHex, activeHex, StringComparison.OrdinalIgnoreCase);
            sw.ActiveRingImg.gameObject.SetActive(selected);
        }
    }

    private void OnSelectDrawColorClicked(string colorHex)
    {
        RoatanSoundFX.Instance?.PlayTap();
        activeDrawColorHex = SandboxAnnotationPalette.NormalizeHex(colorHex, SandboxAnnotationPalette.GoldHex);
        drawEraserMode = false;
        SyncDrawPaletteUI();
    }

    private void OnSelectDrawThicknessPreset(float thickness)
    {
        RoatanSoundFX.Instance?.PlayPipTick();
        activeDrawThickness = Mathf.Clamp(thickness, SandboxDrawStrokeData.MinThickness, SandboxDrawStrokeData.MaxThickness);
        drawEraserMode = false;
        SyncDrawPaletteUI();
    }

    private void AdjustDrawThickness(float delta)
    {
        float next = Mathf.Clamp(Mathf.Round(activeDrawThickness + delta), SandboxDrawStrokeData.MinThickness, SandboxDrawStrokeData.MaxThickness);
        if (Mathf.Approximately(next, activeDrawThickness)) return;
        RoatanSoundFX.Instance?.PlayPipTick();
        activeDrawThickness = next;
        drawEraserMode = false;
        SyncDrawPaletteUI();
    }

    private void OnToggleDrawEraserClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        drawEraserMode = !drawEraserMode;
        SyncDrawPaletteUI();
        ShowToast(drawEraserMode ? "Eraser ON • Tap or swipe over strokes" : "Pen ON • Drag on table to draw", 1.5f);
    }

    private void OnClearStrokesClicked()
    {
        if (drawStrokesById.Count == 0) return;
        RoatanSoundFX.Instance?.PlayTap();
        List<SandboxDrawStrokeData> allStrokes = new List<SandboxDrawStrokeData>(drawStrokesById.Values);
        commandStack.ExecuteCommand(new EraseDrawStrokeCommand(this, allStrokes, $"Clear Strokes ({allStrokes.Count})"));
        ShowToast($"Cleared {allStrokes.Count} stroke(s)", 1.5f);
    }

    internal void BeginDrawOrErase(PointerEventData eventData)
    {
        if (!drawMode || boardContent == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 boardPt))
        {
            return;
        }

        if (drawEraserMode)
        {
            isErasingStrokes = true;
            lastEraseBoardPos = boardPt;
            pendingErasedStrokes.Clear();
            TryEraseStrokesAlongSegment(boardPt, boardPt);
            return;
        }

        CancelActiveStrokeDraft();
        isDrawingStroke = true;
        activeStrokeDraft = new SandboxDrawStrokeData(
            id: Guid.NewGuid().ToString("N"),
            points: new List<Vector2> { boardPt },
            colorHex: activeDrawColorHex,
            thickness: activeDrawThickness,
            zOrder: ++nextZOrder);

        activeStrokeDraftView = BuildDrawStrokeVisualObject(activeStrokeDraft);
        activeStrokeDraftView.Graphic.SetStrokeData(activeStrokeDraft.Points, activeStrokeDraft.Thickness, activeStrokeDraft.GetColor());
    }

    internal void UpdateDrawOrErase(PointerEventData eventData)
    {
        if (!drawMode || boardContent == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 boardPt))
        {
            return;
        }

        if (isErasingStrokes)
        {
            TryEraseStrokesAlongSegment(lastEraseBoardPos, boardPt);
            lastEraseBoardPos = boardPt;
            return;
        }

        if (!isDrawingStroke || activeStrokeDraft == null || activeStrokeDraftView == null) return;

        // Dynamic spacing keeps strokes crisp while bounding vertex count on very long scribbles
        float minStep = activeStrokeDraft.Points.Count > 450 ? 9f : 3f;
        if (activeStrokeDraft.Points.Count < 1100)
        {
            Vector2 lastPt = activeStrokeDraft.Points[activeStrokeDraft.Points.Count - 1];
            if ((boardPt - lastPt).sqrMagnitude >= minStep * minStep)
            {
                activeStrokeDraft.Points.Add(boardPt);
                activeStrokeDraftView.Graphic.SetStrokeData(activeStrokeDraft.Points, activeStrokeDraft.Thickness, activeStrokeDraft.GetColor());
            }
        }
    }

    internal void EndDrawOrErase(PointerEventData eventData)
    {
        if (isErasingStrokes)
        {
            FinishPendingEraseSwipe();
            return;
        }

        if (!isDrawingStroke || activeStrokeDraft == null) return;
        isDrawingStroke = false;

        SandboxDrawStrokeData committed = activeStrokeDraft;
        activeStrokeDraft = null;
        if (activeStrokeDraftView != null)
        {
            if (activeStrokeDraftView.Root != null) Destroy(activeStrokeDraftView.Root);
            activeStrokeDraftView = null;
        }

        if (committed.Points != null && committed.Points.Count > 0)
        {
            commandStack.ExecuteCommand(new AddDrawStrokeCommand(this, committed));
        }
    }

    private void CancelActiveStrokeDraft()
    {
        isDrawingStroke = false;
        activeStrokeDraft = null;
        if (activeStrokeDraftView != null)
        {
            if (activeStrokeDraftView.Root != null) Destroy(activeStrokeDraftView.Root);
            activeStrokeDraftView = null;
        }
    }

    private void FinishPendingEraseSwipe()
    {
        isErasingStrokes = false;
        if (pendingErasedStrokes.Count > 0)
        {
            List<SandboxDrawStrokeData> batch = new List<SandboxDrawStrokeData>(pendingErasedStrokes);
            pendingErasedStrokes.Clear();
            commandStack.ExecuteCommand(new EraseDrawStrokeCommand(this, batch));
        }
    }

    private void TryEraseStrokesAlongSegment(Vector2 segA, Vector2 segB)
    {
        if (drawStrokesById.Count == 0) return;

        float zoomScale = Mathf.Max(0.25f, currentZoom);
        float baseHitMargin = 20f / zoomScale;
        List<string> hitIds = null;

        foreach (KeyValuePair<string, SandboxDrawStrokeData> kv in drawStrokesById)
        {
            SandboxDrawStrokeData stroke = kv.Value;
            if (stroke == null || stroke.Points == null || stroke.Points.Count == 0) continue;

            float hitRadius = Mathf.Max(baseHitMargin, stroke.Thickness * 0.5f + 12f / zoomScale);
            float hitRadiusSq = hitRadius * hitRadius;
            bool hit = false;

            if (stroke.Points.Count == 1)
            {
                hit = DistanceSquaredPointToSegment(stroke.Points[0], segA, segB) <= hitRadiusSq;
            }
            else
            {
                for (int i = 0; i < stroke.Points.Count - 1; i++)
                {
                    if (DistanceSquaredSegmentToSegment(segA, segB, stroke.Points[i], stroke.Points[i + 1]) <= hitRadiusSq)
                    {
                        hit = true;
                        break;
                    }
                }
            }

            if (hit)
            {
                if (hitIds == null) hitIds = new List<string>();
                hitIds.Add(kv.Key);
            }
        }

        if (hitIds == null) return;
        for (int i = 0; i < hitIds.Count; i++)
        {
            string id = hitIds[i];
            if (drawStrokesById.TryGetValue(id, out SandboxDrawStrokeData removed))
            {
                pendingErasedStrokes.Add(removed.Clone());
                drawStrokesById.Remove(id);
                if (drawStrokeViewsById.TryGetValue(id, out DrawStrokeVisualRef view))
                {
                    if (view.Root != null) Destroy(view.Root);
                    drawStrokeViewsById.Remove(id);
                }
                RoatanSoundFX.Instance?.PlayPipTick();
            }
        }
        SyncDrawPaletteUI();
        RefreshClearButtonVisuals();
    }

    private static float DistanceSquaredPointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f) return (p - a).sqrMagnitude;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        Vector2 proj = a + ab * t;
        return (p - proj).sqrMagnitude;
    }

    private static float DistanceSquaredSegmentToSegment(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1)
    {
        // Check proper segment intersection first
        if (SegmentsIntersect(a0, a1, b0, b1)) return 0f;
        float d0 = DistanceSquaredPointToSegment(a0, b0, b1);
        float d1 = DistanceSquaredPointToSegment(a1, b0, b1);
        float d2 = DistanceSquaredPointToSegment(b0, a0, a1);
        float d3 = DistanceSquaredPointToSegment(b1, a0, a1);
        return Mathf.Min(Mathf.Min(d0, d1), Mathf.Min(d2, d3));
    }

    private static bool SegmentsIntersect(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
    {
        float d1 = Cross2D(p4 - p3, p1 - p3);
        float d2 = Cross2D(p4 - p3, p2 - p3);
        float d3 = Cross2D(p2 - p1, p3 - p1);
        float d4 = Cross2D(p2 - p1, p4 - p1);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
               ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    private static float Cross2D(Vector2 u, Vector2 v)
    {
        return u.x * v.y - u.y * v.x;
    }

    private DrawStrokeVisualRef BuildDrawStrokeVisualObject(SandboxDrawStrokeData data)
    {
        GameObject strokeObj = new GameObject($"SandboxStroke_{data.Id.Substring(0, Math.Min(6, data.Id.Length))}");
        strokeObj.transform.SetParent(drawStrokesLayer, false);
        RectTransform rt = strokeObj.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;

        SandboxStrokeGraphic graphic = strokeObj.AddComponent<SandboxStrokeGraphic>();
        graphic.raycastTarget = false;

        return new DrawStrokeVisualRef
        {
            Id = data.Id,
            Root = strokeObj,
            Rect = rt,
            Graphic = graphic
        };
    }

    private void CreateOrUpdateDrawStrokeVisual(SandboxDrawStrokeData data)
    {
        if (drawStrokesLayer == null || data == null) return;
        if (!drawStrokeViewsById.TryGetValue(data.Id, out DrawStrokeVisualRef view) || view.Root == null)
        {
            view = BuildDrawStrokeVisualObject(data);
            drawStrokeViewsById[data.Id] = view;
        }
        view.Graphic.SetStrokeData(data.Points, data.Thickness, data.GetColor());
    }

    private void SortDrawStrokeSiblingsByZOrder()
    {
        List<SandboxDrawStrokeData> sorted = new List<SandboxDrawStrokeData>(drawStrokesById.Values);
        sorted.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        for (int i = 0; i < sorted.Count; i++)
        {
            if (drawStrokeViewsById.TryGetValue(sorted[i].Id, out DrawStrokeVisualRef view) && view.Root != null)
            {
                view.Root.transform.SetSiblingIndex(i);
            }
        }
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
        trayDragPipA = pipA;
        trayDragPipB = pipB;
        HideSnapPreview();

        Sprite sp = RoatanVisualAssets.GetDominoSprite(pipA, pipB);
        dragGhostFaceImg.sprite = sp;
        dragGhostShadowImg.sprite = sp;
        float visualScale = Mathf.Clamp(currentZoom * config.GlobalTileScale, 0.55f, 1.85f);
        dragGhostRect.sizeDelta = new Vector2(BaseTileW * visualScale, BaseTileH * visualScale);
        dragGhostRect.localScale = Vector3.one * 1.08f;
        dragGhostRect.localRotation = Quaternion.identity;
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

        Vector2 boardPos = Vector2.zero;
        bool overFelt = (trayPanelRect == null || !RectTransformUtility.RectangleContainsScreenPoint(trayPanelRect, eventData.position, eventData.pressEventCamera)) &&
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out boardPos);

        if (config.MagnetSnapEnabled && overFelt)
        {
            SandboxTileData previewTile = new SandboxTileData
            {
                Id = null,
                PipA = trayDragPipA,
                PipB = trayDragPipB,
                Position = boardPos,
                AngleDegrees = 0f,
                Scale = 1f,
                IsFaceDown = false
            };
            UpdateSnapPreviewForDrag(previewTile, boardPos);
            dragGhostRect.localRotation = hasActiveSnapCandidate
                ? Quaternion.Euler(0f, 0f, -activeSnapAngle)
                : Quaternion.identity;
        }
        else
        {
            HideSnapPreview();
            dragGhostRect.localRotation = Quaternion.identity;
        }

        if (overFelt)
        {
            Vector2 guidePos = hasActiveSnapCandidate ? activeSnapPos : boardPos;
            float guideAngle = hasActiveSnapCandidate ? activeSnapAngle : 0f;
            SetActiveTileDragGuide(guidePos, guideAngle, 1f);
        }
        else
        {
            ClearActiveTileDragGuide();
        }
    }

    internal void CommitTrayGhostDrag(int pipA, int pipB, PointerEventData eventData)
    {
        bool wasDragging = isDraggingFromTray;
        bool snapped = hasActiveSnapCandidate;
        Vector2 snapPos = activeSnapPos;
        float snapAngle = activeSnapAngle;
        EndTrayGhostDrag();
        if (!wasDragging || !CanSpawnTileFromTray(pipA, pipB)) return;

        if (trayPanelRect != null && RectTransformUtility.RectangleContainsScreenPoint(trayPanelRect, eventData.position, eventData.pressEventCamera))
        {
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 boardPos))
        {
            Vector2 finalPos = snapped ? snapPos : boardPos;
            float finalAngle = snapped ? snapAngle : 0f;

            SandboxTileData newTile = new SandboxTileData(
                id: Guid.NewGuid().ToString("N"),
                pipA: pipA,
                pipB: pipB,
                position: finalPos,
                angleDegrees: finalAngle,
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
        ClearActiveTileDragGuide();
        HideSnapPreview();
        if (dragGhostRect != null) dragGhostRect.localRotation = Quaternion.identity;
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
            bool hasBounds = false;
            float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
            for (int i = 0; i < groupDragStartStates.Count; i++)
            {
                SandboxTileTransformState st = groupDragStartStates[i];
                Vector2 newPos = st.Position + boardDelta;
                if (tileViewsById.TryGetValue(st.TileId, out TileVisualRef v) && v.Rect != null)
                {
                    v.Rect.anchoredPosition = newPos;
                }
                Vector2 half = ComputeTileHalfExtents(st.AngleDegrees, st.Scale);
                ExpandBounds(newPos.x - half.x, newPos.x + half.x, newPos.y - half.y, newPos.y + half.y, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
            }
            if (hasBounds)
            {
                SetActiveBoundsDragGuide(new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f), new Vector2((maxX - minX) * 0.5f, (maxY - minY) * 0.5f));
            }
            return;
        }

        if (!tileViewsById.TryGetValue(tileId, out TileVisualRef view) || view.Rect == null) return;
        Vector2 rawPos = startTilePos + boardDelta;
        view.Rect.anchoredPosition = rawPos;

        if (tilesById.TryGetValue(tileId, out SandboxTileData dragged))
        {
            if (config.MagnetSnapEnabled)
            {
                UpdateSnapPreviewForDrag(dragged, rawPos);
            }
            Vector2 guidePos = hasActiveSnapCandidate ? activeSnapPos : rawPos;
            float guideAngle = hasActiveSnapCandidate ? activeSnapAngle : dragged.AngleDegrees;
            SetActiveTileDragGuide(guidePos, guideAngle, dragged.Scale);
        }
    }

    internal void EndPlacedTileDrag(string tileId, Vector2 startTilePos, float startAngle, int startZ, int dragZ)
    {
        ClearActiveTileDragGuide();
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

        if (Input.touchCount == 2 && !isDraggingTile && !isDraggingTextBox && !isDraggingFromTray && !isDraggingRotationWheel && !isDraggingGroupWheel && !isDraggingPocketRuler && !isResizingPocketRuler && !isRotatingPocketRuler)
        {
            if (isDrawingStroke) CancelActiveStrokeDraft();
            if (isErasingStrokes) FinishPendingEraseSwipe();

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
        if (textBoxInspectorObj != null && textBoxInspectorObj.activeSelf)
        {
            PositionTextBoxInspector();
        }
        UpdatePocketRulerZoomAdaptiveHandles();
        UpdateEdgeRulers(force: false);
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
        if (drawMode || isPinching || isDraggingTile || isDraggingTextBox || isDraggingFromTray || isDraggingRotationWheel || isDraggingGroupWheel || isDrawingMarquee || isDraggingPocketRuler || isResizingPocketRuler || isRotatingPocketRuler || tableViewport == null) return;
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
            selectedTextBoxId = null;
            RefreshSelectionOverlays();
        }
        else
        {
            SelectTile(null);
            SelectTextBox(null);
        }
    }

    internal void OnEmptyFeltDoubleTap()
    {
        if (drawMode) return;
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
            PositionTextBoxInspector();
            UpdatePocketRulerZoomAdaptiveHandles();
            UpdateEdgeRulers(force: true);
            UpdateMetricsHud(force: true);
        }
    }

    private void ComputeSafeViewportMetrics(out float safeW, out float safeH, out Vector2 safeCenter)
    {
        float vpW = tableViewport != null && tableViewport.rect.width > 10f ? tableViewport.rect.width : 1040f;
        float vpH = tableViewport != null && tableViewport.rect.height > 10f ? tableViewport.rect.height : 1880f;

        bool hasSubBar = config.ShowMetricsHud || config.MagnetSnapEnabled;
        float edgeTopExtra = config.ShowEdgeRulers ? EdgeRulerThickness : 0f;
        float edgeLeftExtra = config.ShowEdgeRulers ? EdgeRulerThickness : 0f;
        float topMargin = (config.ShowIconLabels ? 114f : 86f) + (hasSubBar ? 58f : 22f) + edgeTopExtra + (drawMode ? 152f : 0f);
        float bottomMargin = (trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight) + 22f;
        const float sideMargin = 28f;

        safeW = Mathf.Max(240f, vpW - sideMargin * 2f - edgeLeftExtra);
        safeH = Mathf.Max(240f, vpH - topMargin - bottomMargin);
        safeCenter = new Vector2(edgeLeftExtra * 0.5f, (bottomMargin - topMargin) * 0.5f);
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

        // Also include board-space text boxes and drawing strokes so Fit frames annotations cleanly
        foreach (SandboxTextBoxData tb in textBoxesById.Values)
        {
            float halfW = 80f;
            float halfH = 30f;
            if (textBoxViewsById.TryGetValue(tb.Id, out TextBoxVisualRef view) && view.Rect != null)
            {
                halfW = view.Rect.sizeDelta.x * 0.5f;
                halfH = view.Rect.sizeDelta.y * 0.5f;
            }
            ExpandBounds(tb.Position.x - halfW, tb.Position.x + halfW, tb.Position.y - halfH, tb.Position.y + halfH, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
        }

        foreach (SandboxDrawStrokeData stroke in drawStrokesById.Values)
        {
            if (stroke == null || stroke.Points == null || stroke.Points.Count == 0) continue;
            float pad = stroke.Thickness * 0.5f;
            for (int i = 0; i < stroke.Points.Count; i++)
            {
                Vector2 pt = stroke.Points[i];
                ExpandBounds(pt.x - pad, pt.x + pad, pt.y - pad, pt.y + pad, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
            }
        }
    }

    private static void ExpandBounds(float x0, float x1, float y0, float y1, ref float minX, ref float maxX, ref float minY, ref float maxY, ref bool hasBounds)
    {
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

    private bool IsPointerOverHudControls(Vector2 screenPos)
    {
        if (layoutsModalObj != null && layoutsModalObj.activeSelf) return true;
        if (textInputModalObj != null && textInputModalObj.activeSelf) return true;
        if (trayPanelRect != null && RectTransformUtility.RectangleContainsScreenPoint(trayPanelRect, screenPos, null))
            return true;
        if (topToolbarRect != null && RectTransformUtility.RectangleContainsScreenPoint(topToolbarRect, screenPos, null))
            return true;
        if (snapMatchSubPillObj != null && snapMatchSubPillObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(snapMatchSubPillRect, screenPos, null))
            return true;
        if (rulerControlsPillObj != null && rulerControlsPillObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(rulerControlsPillRect, screenPos, null))
            return true;
        if (drawPaletteBarObj != null && drawPaletteBarObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(drawPaletteBarRect, screenPos, null))
            return true;
        if (settingsPopoverObj != null && settingsPopoverObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(settingsPopoverRect, screenPos, null))
            return true;
        if (tileInspectorObj != null && tileInspectorObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(tileInspectorRect, screenPos, null))
            return true;
        if (textBoxInspectorObj != null && textBoxInspectorObj.activeSelf &&
            RectTransformUtility.RectangleContainsScreenPoint(textBoxInspectorRect, screenPos, null))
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
        SyncSnapMatchSubPillUI();
        SyncRulerControlsPillUI();
        UpdateEdgeRulersLayout();
        SyncSettingsPopoverUI();
        UpdateMetricsHud(force: true);

        if (reframeCamera) RecenterCamera(playSound: false, immediate: false);
    }

    private void ApplyToolbarLabelMode(bool showLabels)
    {
        float barH = showLabels ? 110f : 84f;
        if (topToolbarRect != null) topToolbarRect.sizeDelta = new Vector2(-12f, barH);
        if (metricsChipRect != null) metricsChipRect.anchoredPosition = new Vector2(12f, -(barH + 14f));
        if (snapMatchSubPillRect != null) snapMatchSubPillRect.anchoredPosition = new Vector2(-12f, -(barH + 14f));

        ApplyButtonListLabelMode(toolbarButtons, showLabels, 30f, 26f, 13f);
        ApplyInspectorLabelMode(showLabels);
        ApplyButtonListLabelMode(textInspectorButtons, showLabels, 30f, 26f, 12f);
        ApplyButtonListLabelMode(groupButtons, showLabels, 32f, 28f, 12f);

        UpdateEdgeRulersLayout();
        PositionRulerControlsPill();
        PositionDrawPaletteBar();
        PositionToastBanner();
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
        bool textActive = (textInputModalObj != null && textInputModalObj.activeSelf) || !string.IsNullOrEmpty(selectedTextBoxId);
        bool rulerActive = (rulerControlsPillObj != null && rulerControlsPillObj.activeSelf) ||
                           config.ShowEdgeRulers ||
                           (pocketRulerState != null && pocketRulerState.IsVisible);
        ApplyToggleHighlight(multiSelectBtnRef, multiSelectMode);
        ApplyToggleHighlight(textToolBtnRef, textActive);
        ApplyToggleHighlight(drawToolBtnRef, drawMode);
        ApplyToggleHighlight(magnetSnapBtnRef, config.MagnetSnapEnabled);
        ApplyToggleHighlight(ghostHudBtnRef, config.ShowMatchHudGhost);
        ApplyToggleHighlight(settingsBtnRef, settingsOpen);
        ApplyToggleHighlight(gridBtnRef, config.ShowGrid);
        ApplyToggleHighlight(rulerBtnRef, rulerActive);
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
        bool hasContent = tilesById.Count > 0 || textBoxesById.Count > 0 || drawStrokesById.Count > 0;
        if (clearBtnRef != null)
        {
            clearBtnRef.Button.interactable = hasContent;
            clearBtnRef.CanvasGroup.alpha = hasContent ? 1f : 0.34f;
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

    // ==================== PROCEDURAL SANDBOX TOOL ICONS ====================

    private static void EnsureSandboxToolIcons()
    {
        if (iconTextToolSprite == null) iconTextToolSprite = CreateTextToolIconSprite(96);
        if (iconDrawPenSprite == null) iconDrawPenSprite = CreateDrawPenIconSprite(96);
        if (iconEraserSprite == null) iconEraserSprite = CreateEraserIconSprite(96);
        if (iconPillBgSprite == null) iconPillBgSprite = CreatePillBgIconSprite(96);
        if (iconRulerSprite == null) iconRulerSprite = CreateRulerIconSprite(96);
    }

    private static float SdfRoundedRect(Vector2 p, Vector2 center, Vector2 halfSize, float radius)
    {
        Vector2 d = new Vector2(Mathf.Abs(p.x - center.x), Mathf.Abs(p.y - center.y)) - (halfSize - Vector2.one * radius);
        return Mathf.Sqrt(Mathf.Max(d.x, 0f) * Mathf.Max(d.x, 0f) + Mathf.Max(d.y, 0f) * Mathf.Max(d.y, 0f))
               + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - radius;
    }

    private static float SdfSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 pa = p - a;
        Vector2 ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.0001f, Vector2.Dot(ba, ba)));
        return (pa - ba * h).magnitude;
    }

    private static Sprite CreateIconSpriteFromPixels(int size, Color[] pixels)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateTextToolIconSprite(int size)
    {
        Color[] px = new Color[size * size];
        float s = size / 96f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                // Top crossbar of bold T
                float dTop = SdfRoundedRect(p, new Vector2(48f, 72f), new Vector2(31f, 6.5f), 3f);
                // Left & right subtle serif drops
                float dSerifL = SdfRoundedRect(p, new Vector2(21f, 65f), new Vector2(4.2f, 9f), 2.5f);
                float dSerifR = SdfRoundedRect(p, new Vector2(75f, 65f), new Vector2(4.2f, 9f), 2.5f);
                // Center vertical stem
                float dStem = SdfRoundedRect(p, new Vector2(48f, 46f), new Vector2(6.5f, 28f), 2.5f);
                // Bottom serif foot
                float dFoot = SdfRoundedRect(p, new Vector2(48f, 20f), new Vector2(16f, 4.5f), 2.5f);

                float d = Mathf.Min(dTop, Mathf.Min(Mathf.Min(dSerifL, dSerifR), Mathf.Min(dStem, dFoot)));
                float a = Mathf.Clamp01(0.5f - d * 0.85f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        return CreateIconSpriteFromPixels(size, px);
    }

    private static Sprite CreateDrawPenIconSprite(int size)
    {
        Color[] px = new Color[size * size];
        float s = size / 96f;
        const float invSqrt2 = 0.70710678f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s) - new Vector2(48f, 48f);
                // Rotate into pencil-local coords: u along diagonal (+ = eraser end, - = tip), v perpendicular
                float u = (p.x + p.y) * invSqrt2;
                float v = (-p.x + p.y) * invSqrt2;

                // Main barrel body (u in [-16, 20], |v| <= 10)
                float dBody = SdfRoundedRect(new Vector2(u, v), new Vector2(2f, 0f), new Vector2(18f, 10f), 2f);
                // Eraser cap separated by a clean ferrule gap (u in [24, 34], |v| <= 10)
                float dCap = SdfRoundedRect(new Vector2(u, v), new Vector2(29.5f, 0f), new Vector2(5.5f, 10f), 3.5f);
                // Sharp triangular nib tip tapering from u = -18 to u = -37
                float tNib = Mathf.Clamp01((u + 37f) / 19f);
                float halfNibW = tNib * 9.5f;
                float dNib = Mathf.Max(Mathf.Abs(v) - halfNibW, Mathf.Max(-37f - u, u + 17.5f));

                float d = Mathf.Min(dBody, Mathf.Min(dCap, dNib));
                // Clean subtle horizontal ink underline at bottom-right
                float dLine = SdfSegment(new Vector2((x + 0.5f) / s, (y + 0.5f) / s), new Vector2(40f, 18f), new Vector2(78f, 18f)) - 3.6f;
                d = Mathf.Min(d, dLine);

                float a = Mathf.Clamp01(0.5f - d * 0.85f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        return CreateIconSpriteFromPixels(size, px);
    }

    private static Sprite CreateEraserIconSprite(int size)
    {
        Color[] px = new Color[size * size];
        float s = size / 96f;
        const float invSqrt2 = 0.70710678f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 raw = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                Vector2 p = raw - new Vector2(46f, 50f);
                float u = (p.x + p.y) * invSqrt2;
                float v = (-p.x + p.y) * invSqrt2;

                // Outer tilted eraser block
                float dOuter = SdfRoundedRect(new Vector2(u, v), Vector2.zero, new Vector2(27f, 15.5f), 5.5f);
                // Hollow out lower-left half to create a classic two-tone eraser look
                float dHollow = SdfRoundedRect(new Vector2(u, v), new Vector2(-12f, 0f), new Vector2(11.5f, 10.5f), 2.5f);
                float dEraser = Mathf.Max(dOuter, -dHollow);

                // Clean baseline below eraser
                float dBase = SdfSegment(raw, new Vector2(34f, 20f), new Vector2(80f, 20f)) - 3.6f;
                float d = Mathf.Min(dEraser, dBase);

                float a = Mathf.Clamp01(0.5f - d * 0.85f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        return CreateIconSpriteFromPixels(size, px);
    }

    private static Sprite CreatePillBgIconSprite(int size)
    {
        Color[] px = new Color[size * size];
        float s = size / 96f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float dOuter = SdfRoundedRect(p, new Vector2(48f, 48f), new Vector2(36f, 22f), 14f);
                float dInnerCut = SdfRoundedRect(p, new Vector2(48f, 48f), new Vector2(29f, 15f), 9f);
                float dFrame = Mathf.Max(dOuter, -dInnerCut);
                float dBar = SdfRoundedRect(p, new Vector2(48f, 48f), new Vector2(18f, 4.5f), 3f);
                float d = Mathf.Min(dFrame, dBar);

                float a = Mathf.Clamp01(0.5f - d * 0.85f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        return CreateIconSpriteFromPixels(size, px);
    }

    private static Sprite CreateRulerIconSprite(int size)
    {
        Color[] px = new Color[size * size];
        float s = size / 96f;
        const float invSqrt2 = 0.70710678f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s) - new Vector2(48f, 48f);
                // Diagonal straightedge coordinates: u along ruler length, v across ruler width
                float u = (p.x + p.y) * invSqrt2;
                float v = (-p.x + p.y) * invSqrt2;

                float dBar = SdfRoundedRect(new Vector2(u, v), Vector2.zero, new Vector2(36f, 13.5f), 4f);
                float dInner = SdfRoundedRect(new Vector2(u, v), Vector2.zero, new Vector2(31f, 8.8f), 2f);
                float dFrame = Mathf.Max(dBar, -dInner);

                // Crisp graduation ticks along the upper edge (v > 0) extending inward
                float dTicks = 100f;
                for (int i = -3; i <= 3; i++)
                {
                    float tickU = i * 9f;
                    bool isMajor = (i & 1) == 0;
                    float tickLen = isMajor ? 10.5f : 6.5f;
                    float tickCenterV = 12.5f - tickLen * 0.5f;
                    float dTick = SdfRoundedRect(new Vector2(u, v), new Vector2(tickU, tickCenterV), new Vector2(1.8f, tickLen * 0.5f), 0.7f);
                    if (dTick < dTicks) dTicks = dTick;
                }

                float d = Mathf.Min(dFrame, dTicks);
                float a = Mathf.Clamp01(0.5f - d * 0.85f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        return CreateIconSpriteFromPixels(size, px);
    }

    // ==================== INPUT HELPER COMPONENTS ====================

    private sealed class SandboxFeltInputSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private Vector2 pointerDownPos;
        private bool movedTooFar;
        private bool marqueeDragging;
        private bool drawingActive;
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
                if (drawingActive && owner != null)
                {
                    drawingActive = false;
                    owner.CancelActiveStrokeDraft();
                    owner.FinishPendingEraseSwipe();
                }
                return;
            }
            pointerDownPos = eventData.position;
            movedTooFar = false;
            marqueeDragging = false;
            drawingActive = false;

            if (owner != null && owner.IsDrawModeActive)
            {
                drawingActive = true;
                movedTooFar = true;
                owner.BeginDrawOrErase(eventData);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            movedTooFar = true;
            if (drawingActive || owner.IsDrawModeActive)
            {
                if (!drawingActive)
                {
                    drawingActive = true;
                    owner.BeginDrawOrErase(eventData);
                }
                return;
            }
            if (owner.IsMultiSelectMarqueeActive)
            {
                marqueeDragging = true;
                owner.BeginMarquee(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            if (drawingActive)
            {
                owner.UpdateDrawOrErase(eventData);
                return;
            }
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
            if (drawingActive && owner != null)
            {
                drawingActive = false;
                owner.EndDrawOrErase(eventData);
                return;
            }
            if (marqueeDragging && owner != null)
            {
                marqueeDragging = false;
                owner.EndMarquee(eventData);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (drawingActive && owner != null)
            {
                drawingActive = false;
                owner.EndDrawOrErase(eventData);
                return;
            }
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

    private sealed class SandboxTextBoxInputHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private string textBoxId;
        private Vector2 pointerDownPos;
        private bool isDragging;
        private Vector2 dragStartBoxPos;
        private Vector2 dragPointerStartBoardPos;
        private int dragStartZ;
        private int dragActiveZ;
        private float lastTapTime = -10f;
        private Vector2 lastTapPos;

        public void Bind(RoatanSandboxController controller, string id)
        {
            owner = controller;
            textBoxId = id;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointerDownPos = eventData.position;
            isDragging = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            isDragging = owner.BeginTextBoxDrag(
                textBoxId,
                eventData,
                out dragStartBoxPos,
                out dragPointerStartBoardPos,
                out dragStartZ,
                out dragActiveZ);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            owner.UpdateTextBoxDrag(textBoxId, dragStartBoxPos, dragPointerStartBoardPos, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            isDragging = false;
            owner.EndTextBoxDrag(textBoxId, dragStartBoxPos, dragStartZ, dragActiveZ);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (isDragging || owner == null) return;
            if (Vector2.Distance(eventData.position, pointerDownPos) <= TapCancelDragDistancePx)
            {
                float now = Time.unscaledTime;
                bool isDoubleTap = eventData.clickCount >= 2 ||
                                   ((now - lastTapTime) <= DoubleTapMaxInterval &&
                                    Vector2.Distance(eventData.position, lastTapPos) <= DoubleTapMaxDistancePx);
                if (isDoubleTap)
                {
                    lastTapTime = -10f;
                    owner.OnTextBoxDoubleTapped(textBoxId);
                }
                else
                {
                    lastTapTime = now;
                    lastTapPos = eventData.position;
                    owner.OnTextBoxTapped(textBoxId);
                }
            }
        }
    }

    /// <summary>
    /// Procedural board-space UI polyline renderer with Chaikin smoothing, rounded end caps,
    /// rounded joints, and tight RectTransform bounds so RectMask2D never clips off-origin strokes.
    /// </summary>
    private sealed class SandboxStrokeGraphic : MaskableGraphic
    {
        private readonly List<Vector2> rawPoints = new List<Vector2>();
        private readonly List<Vector2> renderPoints = new List<Vector2>();
        private float strokeThickness = SandboxDrawStrokeData.PresetMediumThickness;
        private Vector2 boundsCenter = Vector2.zero;

        public void SetStrokeData(IList<Vector2> points, float thickness, Color strokeColor)
        {
            rawPoints.Clear();
            if (points != null)
            {
                for (int i = 0; i < points.Count; i++) rawPoints.Add(points[i]);
            }

            strokeThickness = Mathf.Clamp(thickness, SandboxDrawStrokeData.MinThickness, SandboxDrawStrokeData.MaxThickness);
            color = strokeColor;

            UpdateBoundsRect();
            SetVerticesDirty();
        }

        private void UpdateBoundsRect()
        {
            if (rawPoints.Count == 0)
            {
                boundsCenter = Vector2.zero;
                rectTransform.anchoredPosition = Vector2.zero;
                rectTransform.sizeDelta = Vector2.zero;
                return;
            }

            float minX = rawPoints[0].x;
            float maxX = rawPoints[0].x;
            float minY = rawPoints[0].y;
            float maxY = rawPoints[0].y;
            for (int i = 1; i < rawPoints.Count; i++)
            {
                Vector2 p = rawPoints[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            float pad = strokeThickness * 0.5f + 6f;
            boundsCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            rectTransform.anchoredPosition = boundsCenter;
            rectTransform.sizeDelta = new Vector2((maxX - minX) + pad * 2f, (maxY - minY) + pad * 2f);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (rawPoints.Count == 0) return;

            BuildSmoothedPoints();
            Color32 col32 = color;
            float radius = Mathf.Max(1.5f, strokeThickness * 0.5f);

            if (renderPoints.Count == 1)
            {
                AddCircle(vh, renderPoints[0] - boundsCenter, radius, 14, col32);
                return;
            }

            // Start cap
            AddCircle(vh, renderPoints[0] - boundsCenter, radius, 12, col32);

            int lastIdx = renderPoints.Count - 1;
            for (int i = 0; i < lastIdx; i++)
            {
                Vector2 p0 = renderPoints[i] - boundsCenter;
                Vector2 p1 = renderPoints[i + 1] - boundsCenter;
                Vector2 diff = p1 - p0;
                float len = diff.magnitude;
                if (len < 0.01f) continue;

                Vector2 normal = new Vector2(-diff.y / len, diff.x / len) * radius;
                int baseVert = vh.currentVertCount;

                UIVertex v = UIVertex.simpleVert;
                v.color = col32;

                v.position = p0 - normal; vh.AddVert(v);
                v.position = p0 + normal; vh.AddVert(v);
                v.position = p1 + normal; vh.AddVert(v);
                v.position = p1 - normal; vh.AddVert(v);

                vh.AddTriangle(baseVert, baseVert + 1, baseVert + 2);
                vh.AddTriangle(baseVert, baseVert + 2, baseVert + 3);

                // Rounded joint / end cap
                int capSegs = (i == lastIdx - 1) ? 12 : 8;
                AddCircle(vh, p1, radius, capSegs, col32);
            }
        }

        private void BuildSmoothedPoints()
        {
            renderPoints.Clear();
            int count = rawPoints.Count;
            if (count < 3 || count > 480)
            {
                for (int i = 0; i < count; i++) renderPoints.Add(rawPoints[i]);
                return;
            }

            // Single Chaikin corner-cutting pass keeping exact start & end points
            renderPoints.Add(rawPoints[0]);
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 a = rawPoints[i];
                Vector2 b = rawPoints[i + 1];
                if (i > 0) renderPoints.Add(Vector2.Lerp(a, b, 0.25f));
                if (i < count - 2) renderPoints.Add(Vector2.Lerp(a, b, 0.75f));
            }
            renderPoints.Add(rawPoints[count - 1]);
        }

        private static void AddCircle(VertexHelper vh, Vector2 center, float radius, int segments, Color32 col32)
        {
            int centerIdx = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col32;
            v.position = center;
            vh.AddVert(v);

            float step = (Mathf.PI * 2f) / segments;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * step;
                v.position = new Vector2(center.x + Mathf.Cos(angle) * radius, center.y + Mathf.Sin(angle) * radius);
                vh.AddVert(v);
                if (i > 0)
                {
                    vh.AddTriangle(centerIdx, centerIdx + i, centerIdx + i + 1);
                }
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

    // ==================== PRECISION MEASURING TOOLS (EDGE RULERS & POCKET RULER) ====================

    private void BuildRulerControlsPill()
    {
        rulerControlsPillObj = CreateRoundedCard(sandboxRoot.transform, "SandboxRulerControlsPill", new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.96f), Vector2.zero, new Vector2(-24f, 60f));
        rulerControlsPillRect = rulerControlsPillObj.GetComponent<RectTransform>();
        rulerControlsPillRect.anchorMin = new Vector2(0f, 1f);
        rulerControlsPillRect.anchorMax = new Vector2(1f, 1f);
        rulerControlsPillRect.pivot = new Vector2(0.5f, 1f);
        rulerControlsPillRect.anchoredPosition = new Vector2(0f, -150f);

        Image pillBg = rulerControlsPillObj.GetComponent<Image>();
        pillBg.raycastTarget = true;
        CreateOutline(rulerControlsPillObj.transform, GoldAccent);

        HorizontalLayoutGroup hlg = rulerControlsPillObj.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 8, 6, 6);
        hlg.spacing = 8f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        // 1. Edge Rulers ON/OFF toggle
        Button edgeBtn = CreatePillButton(rulerControlsPillObj.transform, "BtnEdgeRulersToggle", "", NavyButtonFill, Vector2.zero, new Vector2(220f, 46f), 18, OnToggleEdgeRulersClicked);
        LayoutElement edgeLe = edgeBtn.gameObject.AddComponent<LayoutElement>();
        edgeLe.flexibleWidth = 1f;
        edgeLe.minWidth = 150f;
        edgeLe.preferredHeight = 46f;
        rulerEdgeToggleBg = edgeBtn.GetComponent<Image>();
        rulerEdgeToggleOutline = CreateOutline(edgeBtn.transform, SubtleGoldBorder);
        rulerEdgeToggleLabel = CreateRulerPillButtonLabel(edgeBtn.transform, "Edge Rulers: OFF");

        // 2. Pocket Ruler Show/Hide toggle
        Button pocketBtn = CreatePillButton(rulerControlsPillObj.transform, "BtnPocketRulerToggle", "", NavyButtonFill, Vector2.zero, new Vector2(230f, 46f), 18, OnTogglePocketRulerClicked);
        LayoutElement pocketLe = pocketBtn.gameObject.AddComponent<LayoutElement>();
        pocketLe.flexibleWidth = 1f;
        pocketLe.minWidth = 155f;
        pocketLe.preferredHeight = 46f;
        rulerPocketToggleBg = pocketBtn.GetComponent<Image>();
        rulerPocketToggleOutline = CreateOutline(pocketBtn.transform, SubtleGoldBorder);
        rulerPocketToggleLabel = CreateRulerPillButtonLabel(pocketBtn.transform, "Pocket Ruler: Show");

        // 3. Unit Mode toggle (Tiles vs Grid Units)
        Button unitsBtn = CreatePillButton(rulerControlsPillObj.transform, "BtnRulerUnitsToggle", "", NavyButtonFill, Vector2.zero, new Vector2(204f, 46f), 18, OnToggleRulerUnitsClicked);
        LayoutElement unitsLe = unitsBtn.gameObject.AddComponent<LayoutElement>();
        unitsLe.flexibleWidth = 0.9f;
        unitsLe.minWidth = 140f;
        unitsLe.preferredHeight = 46f;
        rulerUnitsToggleBg = unitsBtn.GetComponent<Image>();
        rulerUnitsToggleOutline = CreateOutline(unitsBtn.transform, GoldAccent);
        rulerUnitsToggleLabel = CreateRulerPillButtonLabel(unitsBtn.transform, "Units: Tiles");

        // 4. Compact dismiss button
        Button closeBtn = CreatePillButton(rulerControlsPillObj.transform, "BtnCloseRulerPill", "×", NavyPanelDark, Vector2.zero, new Vector2(46f, 46f), 26, CloseRulerControlsPill);
        LayoutElement closeLe = closeBtn.gameObject.AddComponent<LayoutElement>();
        closeLe.preferredWidth = 46f;
        closeLe.minWidth = 44f;
        closeLe.preferredHeight = 46f;
        CreateOutline(closeBtn.transform, SubtleGoldBorder);
        TMP_Text closeTxt = closeBtn.GetComponentInChildren<TMP_Text>();
        if (closeTxt != null) closeTxt.color = GoldAccent;

        rulerControlsPillObj.SetActive(false);
    }

    private TMP_Text CreateRulerPillButtonLabel(Transform parent, string initialText)
    {
        TMP_Text lbl = CreateText(parent, "Label", initialText, 18, FontStyles.Bold, Color.white, Vector2.zero, Vector2.zero);
        RectTransform rt = lbl.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(8f, 2f);
        rt.offsetMax = new Vector2(-8f, -2f);
        lbl.alignment = TextAlignmentOptions.Center;
        lbl.enableWordWrapping = false;
        lbl.enableAutoSizing = true;
        lbl.fontSizeMin = 12f;
        lbl.fontSizeMax = 18f;
        lbl.raycastTarget = false;
        return lbl;
    }

    private void PositionRulerControlsPill()
    {
        if (rulerControlsPillRect == null) return;
        float barH = config.ShowIconLabels ? 110f : 84f;
        bool hasSubRow = config.ShowMetricsHud || config.MagnetSnapEnabled;
        float topY = hasSubRow ? -(barH + 64f) : -(barH + 14f);
        if (config.ShowEdgeRulers) topY -= (EdgeRulerThickness + 4f);
        float leftOffset = config.ShowEdgeRulers ? (EdgeRulerThickness + 8f) : 12f;
        rulerControlsPillRect.anchoredPosition = new Vector2((leftOffset - 12f) * 0.5f, topY);
        rulerControlsPillRect.sizeDelta = new Vector2(-(leftOffset + 12f), 60f);
    }

    private void ToggleRulerControlsPill()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (rulerControlsPillObj == null) return;
        bool willOpen = !rulerControlsPillObj.activeSelf;
        if (willOpen)
        {
            CloseSettingsPopover();
            CloseLayoutsModal();
            CloseTextInputModal();
            if (drawMode) SetDrawMode(false);
            rulerControlsPillObj.SetActive(true);
            PositionRulerControlsPill();
            SyncRulerControlsPillUI();
            rulerControlsPillObj.transform.SetAsLastSibling();
            if (toastObj != null && toastObj.activeSelf) toastObj.transform.SetAsLastSibling();
        }
        else
        {
            rulerControlsPillObj.SetActive(false);
        }
        PositionToastBanner();
        RefreshToolbarActiveHighlights();
    }

    private void CloseRulerControlsPill()
    {
        if (rulerControlsPillObj != null && rulerControlsPillObj.activeSelf)
        {
            rulerControlsPillObj.SetActive(false);
            PositionToastBanner();
            RefreshToolbarActiveHighlights();
        }
    }

    private void SyncRulerControlsPillUI()
    {
        if (rulerEdgeToggleBg != null && rulerEdgeToggleLabel != null)
        {
            bool on = config.ShowEdgeRulers;
            rulerEdgeToggleBg.color = on ? ActiveGoldFill : NavyButtonFill;
            rulerEdgeToggleOutline.color = on ? GoldAccent : SubtleGoldBorder;
            rulerEdgeToggleLabel.color = on ? GoldAccent : MutedTextCol;
            rulerEdgeToggleLabel.text = on ? "Edge Rulers: ON" : "Edge Rulers: OFF";
        }

        if (rulerPocketToggleBg != null && rulerPocketToggleLabel != null)
        {
            bool visible = pocketRulerState != null && pocketRulerState.IsVisible;
            rulerPocketToggleBg.color = visible ? ActiveGoldFill : NavyButtonFill;
            rulerPocketToggleOutline.color = visible ? GoldAccent : SubtleGoldBorder;
            rulerPocketToggleLabel.color = visible ? GoldAccent : MutedTextCol;
            rulerPocketToggleLabel.text = visible ? "Pocket Ruler: Hide" : "Pocket Ruler: Show";
        }

        if (rulerUnitsToggleBg != null && rulerUnitsToggleLabel != null)
        {
            bool tilesMode = config.RulerUnitMode == SandboxRulerUnitMode.Tiles;
            rulerUnitsToggleBg.color = NavyPanelDark;
            rulerUnitsToggleOutline.color = GoldAccent;
            rulerUnitsToggleLabel.color = GoldAccent;
            rulerUnitsToggleLabel.text = tilesMode ? "Units: Tiles" : "Units: Grid Units";
        }

        if (edgeRulerCornerUnitLabel != null)
        {
            edgeRulerCornerUnitLabel.text = config.RulerUnitMode == SandboxRulerUnitMode.Tiles ? "×" : "u";
        }
    }

    private void OnToggleEdgeRulersClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.ShowEdgeRulers = !config.ShowEdgeRulers;
        SandboxTableConfig.SaveShowEdgeRulersPref(config.ShowEdgeRulers);
        SyncRulerControlsPillUI();
        UpdateEdgeRulersLayout();
        UpdateEdgeRulers(force: true);
        PositionRulerControlsPill();
        PositionDrawPaletteBar();
        PositionToastBanner();
        RefreshToolbarActiveHighlights();
        ShowToast(config.ShowEdgeRulers ? "Table Edge Rulers ON" : "Table Edge Rulers OFF", 1.4f);
    }

    private void OnTogglePocketRulerClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (pocketRulerState == null) pocketRulerState = new SandboxPocketRulerData();
        pocketRulerState.HasSavedState = true;
        pocketRulerState.IsVisible = !pocketRulerState.IsVisible;
        if (pocketRulerState.IsVisible)
        {
            BringPocketRulerIntoViewportIfOffscreen();
        }
        pocketRulerState.SaveToPrefs();
        SyncPocketRulerVisual(force: true);
        SyncRulerControlsPillUI();
        edgeRulersDirty = true;
        UpdateEdgeRulers(force: false);
        RefreshToolbarActiveHighlights();
        ShowToast(pocketRulerState.IsVisible ? "Pocket Ruler Shown • Drag body, end grip, or rotate handle" : "Pocket Ruler Hidden", 1.8f);
    }

    private void OnToggleRulerUnitsClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        config.RulerUnitMode = config.RulerUnitMode == SandboxRulerUnitMode.Tiles
            ? SandboxRulerUnitMode.GridUnits
            : SandboxRulerUnitMode.Tiles;
        SandboxTableConfig.SaveRulerUnitModePref(config.RulerUnitMode);
        SyncRulerControlsPillUI();
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
        UpdateEdgeRulers(force: true);
        ShowToast(
            config.RulerUnitMode == SandboxRulerUnitMode.Tiles
                ? "Ruler Units: Tiles (1.00× = 1 domino length)"
                : "Ruler Units: Raw Board Grid Units (124 u = 1 tile)",
            1.7f);
    }

    // ==================== TABLE EDGE RULERS (WORD / EXCEL STYLE) ====================

    private void BuildTableEdgeRulers()
    {
        edgeRulersRootObj = new GameObject("SandboxTableEdgeRulers");
        edgeRulersRootObj.transform.SetParent(sandboxRoot.transform, false);
        RectTransform rootRt = edgeRulersRootObj.AddComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        CanvasGroup cg = edgeRulersRootObj.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        Color stripBg = new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.94f);

        // 1. Top-Left Corner Unit Origin Square
        GameObject cornerObj = new GameObject("EdgeRulerCorner");
        cornerObj.transform.SetParent(edgeRulersRootObj.transform, false);
        edgeRulerCornerRect = cornerObj.AddComponent<RectTransform>();
        edgeRulerCornerRect.anchorMin = new Vector2(0f, 1f);
        edgeRulerCornerRect.anchorMax = new Vector2(0f, 1f);
        edgeRulerCornerRect.pivot = new Vector2(0f, 1f);
        edgeRulerCornerRect.sizeDelta = new Vector2(EdgeRulerThickness, EdgeRulerThickness);

        Image cornerBg = cornerObj.AddComponent<Image>();
        cornerBg.color = new Color(NavyPanelDark.r, NavyPanelDark.g, NavyPanelDark.b, 0.97f);
        cornerBg.raycastTarget = false;

        CreateStaticRail(cornerObj.transform, "CornerBottomBorder", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1.5f), GoldAccent);
        CreateStaticRail(cornerObj.transform, "CornerRightBorder", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1.5f, 0f), Vector2.zero, GoldAccent);

        edgeRulerCornerUnitLabel = CreateText(cornerObj.transform, "UnitGlyph", "×", 16, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(EdgeRulerThickness - 4f, EdgeRulerThickness - 4f));
        edgeRulerCornerUnitLabel.enableWordWrapping = false;
        edgeRulerCornerUnitLabel.raycastTarget = false;

        // 2. Top Horizontal Edge Ruler Strip
        GameObject topObj = new GameObject("TopEdgeRuler");
        topObj.transform.SetParent(edgeRulersRootObj.transform, false);
        topEdgeRulerRect = topObj.AddComponent<RectTransform>();
        topEdgeRulerRect.anchorMin = new Vector2(0f, 1f);
        topEdgeRulerRect.anchorMax = new Vector2(1f, 1f);
        topEdgeRulerRect.pivot = new Vector2(0.5f, 1f);

        Image topBg = topObj.AddComponent<Image>();
        topBg.color = stripBg;
        topBg.raycastTarget = false;
        topObj.AddComponent<RectMask2D>();

        GameObject topGraphicObj = new GameObject("TopTicksGraphic");
        topGraphicObj.transform.SetParent(topObj.transform, false);
        RectTransform topGrt = topGraphicObj.AddComponent<RectTransform>();
        topGrt.anchorMin = Vector2.zero;
        topGrt.anchorMax = Vector2.one;
        topGrt.offsetMin = Vector2.zero;
        topGrt.offsetMax = Vector2.zero;
        topEdgeRulerGraphic = topGraphicObj.AddComponent<SandboxEdgeRulerGraphic>();
        topEdgeRulerGraphic.raycastTarget = false;

        GameObject topLabelsObj = new GameObject("TopLabels");
        topLabelsObj.transform.SetParent(topObj.transform, false);
        topEdgeRulerLabelsRoot = topLabelsObj.AddComponent<RectTransform>();
        topEdgeRulerLabelsRoot.anchorMin = Vector2.zero;
        topEdgeRulerLabelsRoot.anchorMax = Vector2.one;
        topEdgeRulerLabelsRoot.offsetMin = Vector2.zero;
        topEdgeRulerLabelsRoot.offsetMax = Vector2.zero;

        // 3. Left Vertical Edge Ruler Strip
        GameObject leftObj = new GameObject("LeftEdgeRuler");
        leftObj.transform.SetParent(edgeRulersRootObj.transform, false);
        leftEdgeRulerRect = leftObj.AddComponent<RectTransform>();
        leftEdgeRulerRect.anchorMin = new Vector2(0f, 0f);
        leftEdgeRulerRect.anchorMax = new Vector2(0f, 1f);
        leftEdgeRulerRect.pivot = new Vector2(0f, 0.5f);

        Image leftBg = leftObj.AddComponent<Image>();
        leftBg.color = stripBg;
        leftBg.raycastTarget = false;
        leftObj.AddComponent<RectMask2D>();

        GameObject leftGraphicObj = new GameObject("LeftTicksGraphic");
        leftGraphicObj.transform.SetParent(leftObj.transform, false);
        RectTransform leftGrt = leftGraphicObj.AddComponent<RectTransform>();
        leftGrt.anchorMin = Vector2.zero;
        leftGrt.anchorMax = Vector2.one;
        leftGrt.offsetMin = Vector2.zero;
        leftGrt.offsetMax = Vector2.zero;
        leftEdgeRulerGraphic = leftGraphicObj.AddComponent<SandboxEdgeRulerGraphic>();
        leftEdgeRulerGraphic.raycastTarget = false;

        GameObject leftLabelsObj = new GameObject("LeftLabels");
        leftLabelsObj.transform.SetParent(leftObj.transform, false);
        leftEdgeRulerLabelsRoot = leftLabelsObj.AddComponent<RectTransform>();
        leftEdgeRulerLabelsRoot.anchorMin = Vector2.zero;
        leftEdgeRulerLabelsRoot.anchorMax = Vector2.one;
        leftEdgeRulerLabelsRoot.offsetMin = Vector2.zero;
        leftEdgeRulerLabelsRoot.offsetMax = Vector2.zero;

        edgeRulersRootObj.SetActive(config.ShowEdgeRulers);
    }

    private float GetEdgeRulerTopInset()
    {
        float barH = config.ShowIconLabels ? 110f : 84f;
        bool hasSubRow = config.ShowMetricsHud || config.MagnetSnapEnabled;
        return hasSubRow ? (barH + 60f) : (barH + 12f);
    }

    private float GetEdgeRulerBottomInset()
    {
        float trayH = trayExpanded ? (TrayHeaderHeight + TrayBodyExpandedHeight) : TrayHeaderHeight;
        return trayH + 10f;
    }

    private void UpdateEdgeRulersLayout()
    {
        if (edgeRulersRootObj == null) return;
        edgeRulersRootObj.SetActive(config.ShowEdgeRulers);
        if (!config.ShowEdgeRulers) return;

        float topInset = GetEdgeRulerTopInset();
        float bottomInset = GetEdgeRulerBottomInset();

        if (edgeRulerCornerRect != null)
        {
            edgeRulerCornerRect.anchoredPosition = new Vector2(0f, -topInset);
            edgeRulerCornerRect.sizeDelta = new Vector2(EdgeRulerThickness, EdgeRulerThickness);
        }

        if (topEdgeRulerRect != null)
        {
            topEdgeRulerRect.anchorMin = new Vector2(0f, 1f);
            topEdgeRulerRect.anchorMax = new Vector2(1f, 1f);
            topEdgeRulerRect.pivot = new Vector2(0.5f, 1f);
            topEdgeRulerRect.offsetMin = new Vector2(EdgeRulerThickness, -(topInset + EdgeRulerThickness));
            topEdgeRulerRect.offsetMax = new Vector2(0f, -topInset);
        }

        if (leftEdgeRulerRect != null)
        {
            leftEdgeRulerRect.anchorMin = new Vector2(0f, 0f);
            leftEdgeRulerRect.anchorMax = new Vector2(0f, 1f);
            leftEdgeRulerRect.pivot = new Vector2(0f, 0.5f);
            leftEdgeRulerRect.offsetMin = new Vector2(0f, bottomInset);
            leftEdgeRulerRect.offsetMax = new Vector2(EdgeRulerThickness, -(topInset + EdgeRulerThickness));
        }

        edgeRulersDirty = true;
    }

    private void UpdateEdgeRulers(bool force)
    {
        if (edgeRulersRootObj == null || tableViewport == null) return;
        if (!config.ShowEdgeRulers)
        {
            if (edgeRulersRootObj.activeSelf) edgeRulersRootObj.SetActive(false);
            return;
        }
        if (!edgeRulersRootObj.activeSelf)
        {
            edgeRulersRootObj.SetActive(true);
            UpdateEdgeRulersLayout();
        }

        Rect vpRect = tableViewport.rect;
        if (vpRect.width < 20f || vpRect.height < 20f) return;

        float topInset = GetEdgeRulerTopInset();
        float bottomInset = GetEdgeRulerBottomInset();

        bool hasGuide = TryComputeActiveEdgeRulerGuide(out Vector4 guideX, out Vector4 guideY, out bool emphasis);

        bool changed = force || edgeRulersDirty ||
                       Mathf.Abs(currentZoom - lastRulerZoom) > 0.0004f ||
                       (currentPan - lastRulerPan).sqrMagnitude > 0.01f ||
                       (vpRect.size - lastRulerVpSize).sqrMagnitude > 0.25f ||
                       Mathf.Abs(topInset - lastRulerTopInset) > 0.25f ||
                       Mathf.Abs(bottomInset - lastRulerBottomInset) > 0.25f ||
                       config.RulerUnitMode != lastRulerUnitMode ||
                       hasGuide != lastRulerHasGuide ||
                       emphasis != lastRulerGuideEmphasis ||
                       (hasGuide && ((guideX - lastRulerGuideX).sqrMagnitude > 0.04f || (guideY - lastRulerGuideY).sqrMagnitude > 0.04f));

        if (!changed) return;

        edgeRulersDirty = false;
        lastRulerZoom = currentZoom;
        lastRulerPan = currentPan;
        lastRulerVpSize = vpRect.size;
        lastRulerTopInset = topInset;
        lastRulerBottomInset = bottomInset;
        lastRulerUnitMode = config.RulerUnitMode;
        lastRulerHasGuide = hasGuide;
        lastRulerGuideEmphasis = emphasis;
        lastRulerGuideX = guideX;
        lastRulerGuideY = guideY;

        float zoom = Mathf.Max(0.05f, currentZoom);

        // Top Horizontal Strip mapping: localX = (currentPan.x + bx * zoom) - (vpRect.xMin + EdgeRulerThickness)
        float topStartVpX = vpRect.xMin + EdgeRulerThickness;
        float topStripW = Mathf.Max(1f, vpRect.xMax - topStartVpX);
        float topOriginLocalX = currentPan.x - topStartVpX;

        if (topEdgeRulerGraphic != null)
        {
            Vector4 topGuideLocal = hasGuide
                ? new Vector4(
                    topOriginLocalX + guideX.x * zoom,
                    topOriginLocalX + guideX.y * zoom,
                    topOriginLocalX + guideX.z * zoom,
                    guideX.w)
                : Vector4.zero;
            topEdgeRulerGraphic.Configure(
                vertical: false,
                originLocalOffset: topOriginLocalX,
                pixelsPerTileUnit: TileUnitSize * zoom,
                hasGuide: hasGuide,
                guidePrimaryLocal: topGuideLocal.x,
                guideSecondaryLocal: topGuideLocal.y,
                guideSpanMinLocal: Mathf.Min(topGuideLocal.x, topGuideLocal.y),
                guideSpanMaxLocal: Mathf.Max(topGuideLocal.x, topGuideLocal.y),
                guideHasSpan: topGuideLocal.w > 0.5f,
                guideEmphasis: emphasis,
                goldColor: GoldAccent,
                guideColor: GhostCyan);
        }

        UpdateEdgeRulerLabels(
            isVertical: false,
            stripLength: topStripW,
            originLocalOffset: topOriginLocalX,
            pixelsPerTileUnit: TileUnitSize * zoom,
            labelsRoot: topEdgeRulerLabelsRoot,
            pool: topEdgeRulerLabels);

        // Left Vertical Strip mapping: localY = (currentPan.y + by * zoom) - (vpRect.yMin + bottomInset)
        float leftStartVpY = vpRect.yMin + bottomInset;
        float leftEndVpY = vpRect.yMax - topInset - EdgeRulerThickness;
        float leftStripH = Mathf.Max(1f, leftEndVpY - leftStartVpY);
        float leftOriginLocalY = currentPan.y - leftStartVpY;

        if (leftEdgeRulerGraphic != null)
        {
            Vector4 leftGuideLocal = hasGuide
                ? new Vector4(
                    leftOriginLocalY + guideY.x * zoom,
                    leftOriginLocalY + guideY.y * zoom,
                    leftOriginLocalY + guideY.z * zoom,
                    guideY.w)
                : Vector4.zero;
            leftEdgeRulerGraphic.Configure(
                vertical: true,
                originLocalOffset: leftOriginLocalY,
                pixelsPerTileUnit: TileUnitSize * zoom,
                hasGuide: hasGuide,
                guidePrimaryLocal: leftGuideLocal.x,
                guideSecondaryLocal: leftGuideLocal.y,
                guideSpanMinLocal: Mathf.Min(leftGuideLocal.x, leftGuideLocal.y),
                guideSpanMaxLocal: Mathf.Max(leftGuideLocal.x, leftGuideLocal.y),
                guideHasSpan: leftGuideLocal.w > 0.5f,
                guideEmphasis: emphasis,
                goldColor: GoldAccent,
                guideColor: GhostCyan);
        }

        UpdateEdgeRulerLabels(
            isVertical: true,
            stripLength: leftStripH,
            originLocalOffset: leftOriginLocalY,
            pixelsPerTileUnit: TileUnitSize * zoom,
            labelsRoot: leftEdgeRulerLabelsRoot,
            pool: leftEdgeRulerLabels);
    }

    private void UpdateEdgeRulerLabels(
        bool isVertical,
        float stripLength,
        float originLocalOffset,
        float pixelsPerTileUnit,
        RectTransform labelsRoot,
        List<TMP_Text> pool)
    {
        if (labelsRoot == null || pixelsPerTileUnit < 1f) return;

        bool gridUnits = config.RulerUnitMode == SandboxRulerUnitMode.GridUnits;

        // Pick a clean label step (0.5, 1, 2, or 5 tiles) so numeric labels never collide
        float labelStepTiles;
        float minSpacingPx = gridUnits ? 58f : 44f;
        if (pixelsPerTileUnit * 0.5f >= minSpacingPx + 24f) labelStepTiles = 0.5f;
        else if (pixelsPerTileUnit >= minSpacingPx) labelStepTiles = 1f;
        else if (pixelsPerTileUnit * 2f >= minSpacingPx) labelStepTiles = 2f;
        else labelStepTiles = 5f;

        float minTile = -originLocalOffset / pixelsPerTileUnit;
        float maxTile = (stripLength - originLocalOffset) / pixelsPerTileUnit;

        int firstIdx = Mathf.FloorToInt(minTile / labelStepTiles) - 1;
        int lastIdx = Mathf.CeilToInt(maxTile / labelStepTiles) + 1;

        int usedCount = 0;
        const int maxLabelsPerAxis = 64;

        for (int idx = firstIdx; idx <= lastIdx && usedCount < maxLabelsPerAxis; idx++)
        {
            float tileVal = idx * labelStepTiles;
            float localPos = originLocalOffset + tileVal * pixelsPerTileUnit;
            if (localPos < -24f || localPos > stripLength + 24f) continue;

            TMP_Text lbl = AcquireEdgeRulerLabel(labelsRoot, pool, usedCount, isVertical);
            usedCount++;

            bool isOrigin = idx == 0;
            bool isHalf = Mathf.Abs(tileVal - Mathf.Round(tileVal)) > 0.01f;

            if (gridUnits)
            {
                int rawUnits = Mathf.RoundToInt(tileVal * TileUnitSize);
                lbl.text = rawUnits.ToString();
            }
            else
            {
                lbl.text = isHalf ? $"{tileVal:0.0}" : $"{Mathf.RoundToInt(tileVal)}";
            }

            lbl.color = isOrigin ? Color.white : (isHalf ? MutedTextCol : GoldAccent);
            lbl.fontStyle = isOrigin ? FontStyles.Bold : (isHalf ? FontStyles.Normal : FontStyles.Bold);

            RectTransform rt = lbl.rectTransform;
            if (isVertical)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(10.5f, localPos);
                rt.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(localPos, -10.5f);
                rt.localRotation = Quaternion.identity;
            }
        }

        for (int i = usedCount; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].gameObject.activeSelf)
            {
                pool[i].gameObject.SetActive(false);
            }
        }
    }

    private TMP_Text AcquireEdgeRulerLabel(RectTransform parent, List<TMP_Text> pool, int index, bool isVertical)
    {
        while (pool.Count <= index)
        {
            TMP_Text lbl = CreateText(
                parent,
                isVertical ? $"VLbl_{pool.Count}" : $"HLbl_{pool.Count}",
                "",
                12,
                FontStyles.Bold,
                GoldAccent,
                Vector2.zero,
                new Vector2(56f, 18f));
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableWordWrapping = false;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 9f;
            lbl.fontSizeMax = 12f;
            lbl.raycastTarget = false;
            pool.Add(lbl);
        }

        TMP_Text item = pool[index];
        if (!item.gameObject.activeSelf) item.gameObject.SetActive(true);
        return item;
    }

    private bool TryComputeActiveEdgeRulerGuide(out Vector4 guideX, out Vector4 guideY, out bool emphasis)
    {
        // Format: (primaryBoardCoord, secondaryBoardCoord, centerBoardCoord, hasSpanFlag)
        if (hasActiveTileDragGuide)
        {
            float x0 = activeTileDragGuideCenter.x - activeTileDragGuideHalfExtents.x;
            float x1 = activeTileDragGuideCenter.x + activeTileDragGuideHalfExtents.x;
            float y0 = activeTileDragGuideCenter.y - activeTileDragGuideHalfExtents.y;
            float y1 = activeTileDragGuideCenter.y + activeTileDragGuideHalfExtents.y;
            guideX = new Vector4(x0, x1, activeTileDragGuideCenter.x, 1f);
            guideY = new Vector4(y0, y1, activeTileDragGuideCenter.y, 1f);
            emphasis = true;
            return true;
        }

        if (pocketRulerState != null && pocketRulerState.IsVisible)
        {
            Vector2 p0 = pocketRulerState.Position;
            Vector2 dir = GetPocketRulerDirection(pocketRulerState.AngleDegrees);
            Vector2 p1 = p0 + dir * (pocketRulerState.LengthTiles * TileUnitSize);
            bool spanX = Mathf.Abs(p1.x - p0.x) > 2f;
            bool spanY = Mathf.Abs(p1.y - p0.y) > 2f;
            guideX = new Vector4(p0.x, p1.x, (p0.x + p1.x) * 0.5f, spanX ? 1f : 0f);
            guideY = new Vector4(p0.y, p1.y, (p0.y + p1.y) * 0.5f, spanY ? 1f : 0f);
            emphasis = isDraggingPocketRuler || isResizingPocketRuler || isRotatingPocketRuler;
            return true;
        }

        guideX = Vector4.zero;
        guideY = Vector4.zero;
        emphasis = false;
        return false;
    }

    private Vector2 ComputeTileHalfExtents(float angleDegrees, float tileScale)
    {
        float effectiveScale = Mathf.Max(0.2f, tileScale * config.GlobalTileScale);
        float w = BaseTileW * effectiveScale;
        float h = BaseTileH * effectiveScale;
        float rad = angleDegrees * Mathf.Deg2Rad;
        float absCos = Mathf.Abs(Mathf.Cos(rad));
        float absSin = Mathf.Abs(Mathf.Sin(rad));
        return new Vector2(0.5f * (w * absCos + h * absSin), 0.5f * (w * absSin + h * absCos));
    }

    private void SetActiveTileDragGuide(Vector2 boardCenter, float angleDegrees, float tileScale)
    {
        hasActiveTileDragGuide = true;
        activeTileDragGuideCenter = boardCenter;
        activeTileDragGuideHalfExtents = ComputeTileHalfExtents(angleDegrees, tileScale);
        edgeRulersDirty = true;
    }

    private void SetActiveBoundsDragGuide(Vector2 boardCenter, Vector2 halfExtents)
    {
        hasActiveTileDragGuide = true;
        activeTileDragGuideCenter = boardCenter;
        activeTileDragGuideHalfExtents = halfExtents;
        edgeRulersDirty = true;
    }

    private void ClearActiveTileDragGuide()
    {
        if (!hasActiveTileDragGuide) return;
        hasActiveTileDragGuide = false;
        edgeRulersDirty = true;
    }

    // ==================== DRAGGABLE & ROTATABLE BOARD-SPACE POCKET RULER ====================

    private void BuildPocketRulerVisual()
    {
        pocketRulerRootObj = new GameObject("SandboxPocketRuler");
        pocketRulerRootObj.transform.SetParent(pocketRulerLayer, false);
        pocketRulerRect = pocketRulerRootObj.AddComponent<RectTransform>();
        pocketRulerRect.anchorMin = new Vector2(0.5f, 0.5f);
        pocketRulerRect.anchorMax = new Vector2(0.5f, 0.5f);
        pocketRulerRect.pivot = new Vector2(0f, 0.5f);
        pocketRulerRect.anchoredPosition = Vector2.zero;
        pocketRulerRect.sizeDelta = new Vector2(SandboxPocketRulerData.DefaultLengthTiles * TileUnitSize, PocketRulerBodyHeight);

        // 1. Translucent Dark-Navy Straightedge Body (Draggable to move)
        GameObject bodyObj = new GameObject("PocketRulerBody");
        bodyObj.transform.SetParent(pocketRulerRootObj.transform, false);
        pocketRulerBodyRect = bodyObj.AddComponent<RectTransform>();
        pocketRulerBodyRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerBodyRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerBodyRect.pivot = new Vector2(0f, 0.5f);
        pocketRulerBodyRect.anchoredPosition = Vector2.zero;
        pocketRulerBodyRect.sizeDelta = new Vector2(SandboxPocketRulerData.DefaultLengthTiles * TileUnitSize, PocketRulerBodyHeight);

        pocketRulerBodyBg = bodyObj.AddComponent<Image>();
        pocketRulerBodyBg.sprite = RoatanVisualAssets.RoundedCardSprite;
        pocketRulerBodyBg.type = Image.Type.Sliced;
        pocketRulerBodyBg.color = new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.80f);
        pocketRulerBodyBg.raycastTarget = true;

        pocketRulerBodyOutline = CreateOutline(bodyObj.transform, GoldAccent);
        pocketRulerBodyOutline.raycastTarget = false;

        SandboxPocketRulerBodyHandler bodyHandler = bodyObj.AddComponent<SandboxPocketRulerBodyHandler>();
        bodyHandler.Bind(this);

        // Procedural Vector Graduation Marks Graphic
        GameObject gradObj = new GameObject("PocketRulerGraduations");
        gradObj.transform.SetParent(bodyObj.transform, false);
        RectTransform gradRt = gradObj.AddComponent<RectTransform>();
        gradRt.anchorMin = Vector2.zero;
        gradRt.anchorMax = Vector2.one;
        gradRt.offsetMin = Vector2.zero;
        gradRt.offsetMax = Vector2.zero;
        pocketRulerGraphic = gradObj.AddComponent<SandboxPocketRulerGraphic>();
        pocketRulerGraphic.raycastTarget = false;

        // Tick Labels Layer
        GameObject labelsObj = new GameObject("PocketRulerTickLabels");
        labelsObj.transform.SetParent(bodyObj.transform, false);
        pocketRulerLabelsRoot = labelsObj.AddComponent<RectTransform>();
        pocketRulerLabelsRoot.anchorMin = Vector2.zero;
        pocketRulerLabelsRoot.anchorMax = Vector2.one;
        pocketRulerLabelsRoot.offsetMin = Vector2.zero;
        pocketRulerLabelsRoot.offsetMax = Vector2.zero;

        // 2. Quick-Flip 0° / 90° Button at the 0-origin end
        Button flipBtn = CreatePillButton(pocketRulerRootObj.transform, "BtnPocketQuickFlip", "", NavyPanelDark, new Vector2(-46f, 0f), new Vector2(68f, 54f), 16, OnPocketRulerQuickFlipClicked);
        pocketRulerFlipBtnRect = flipBtn.GetComponent<RectTransform>();
        pocketRulerFlipBtnRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerFlipBtnRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerFlipBtnRect.pivot = new Vector2(0.5f, 0.5f);
        pocketRulerFlipBtnRect.anchoredPosition = new Vector2(-44f, 0f);
        CreateOutline(flipBtn.transform, GoldAccent);

        pocketRulerFlipBtnLabel = CreateText(flipBtn.transform, "FlipLbl", "0°/90°", 16, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(62f, 44f));
        pocketRulerFlipBtnLabel.enableWordWrapping = false;
        pocketRulerFlipBtnLabel.enableAutoSizing = true;
        pocketRulerFlipBtnLabel.fontSizeMin = 11f;
        pocketRulerFlipBtnLabel.fontSizeMax = 16f;
        pocketRulerFlipBtnLabel.raycastTarget = false;

        // 3. Resize / Extend End-Cap Grip at the far end (2..16 tiles)
        GameObject gripObj = CreateRoundedCard(pocketRulerRootObj.transform, "PocketRulerResizeGrip", NavyButtonFill, Vector2.zero, new Vector2(46f, PocketRulerBodyHeight + 6f));
        pocketRulerResizeGripRect = gripObj.GetComponent<RectTransform>();
        pocketRulerResizeGripRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerResizeGripRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerResizeGripRect.pivot = new Vector2(0.5f, 0.5f);
        pocketRulerResizeGripBg = gripObj.GetComponent<Image>();
        pocketRulerResizeGripBg.raycastTarget = true;
        pocketRulerResizeGripOutline = CreateOutline(gripObj.transform, GoldAccent);

        // Tactile triple vertical grip bars on the extend handle
        for (int i = -1; i <= 1; i++)
        {
            GameObject bar = new GameObject($"GripBar_{i + 1}");
            bar.transform.SetParent(gripObj.transform, false);
            RectTransform brt = bar.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(i * 7f, 0f);
            brt.sizeDelta = new Vector2(2.6f, 34f);
            Image bImg = bar.AddComponent<Image>();
            bImg.color = GoldAccent;
            bImg.raycastTarget = false;
        }

        SandboxPocketRulerResizeHandler resizeHandler = gripObj.AddComponent<SandboxPocketRulerResizeHandler>();
        resizeHandler.Bind(this);

        // 4. Free Angle Rotate Handle extending beyond the end cap
        GameObject stemObj = new GameObject("PocketRulerRotateStem");
        stemObj.transform.SetParent(pocketRulerRootObj.transform, false);
        pocketRulerRotateStemRect = stemObj.AddComponent<RectTransform>();
        pocketRulerRotateStemRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerRotateStemRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerRotateStemRect.pivot = new Vector2(0f, 0.5f);
        pocketRulerRotateStemRect.sizeDelta = new Vector2(42f, 4f);
        Image stemImg = stemObj.AddComponent<Image>();
        stemImg.color = GoldAccent;
        stemImg.raycastTarget = false;

        GameObject rotObj = new GameObject("PocketRulerRotateHandle");
        rotObj.transform.SetParent(pocketRulerRootObj.transform, false);
        pocketRulerRotateHandleRect = rotObj.AddComponent<RectTransform>();
        pocketRulerRotateHandleRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerRotateHandleRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerRotateHandleRect.pivot = new Vector2(0.5f, 0.5f);
        pocketRulerRotateHandleRect.sizeDelta = new Vector2(54f, 54f);

        pocketRulerRotateHandleBg = rotObj.AddComponent<Image>();
        pocketRulerRotateHandleBg.sprite = RoatanVisualAssets.CircleSprite;
        pocketRulerRotateHandleBg.color = NavyPanelDark;
        pocketRulerRotateHandleBg.raycastTarget = true;

        GameObject rotOutlineObj = new GameObject("RotateRing");
        rotOutlineObj.transform.SetParent(rotObj.transform, false);
        RectTransform rotOutRt = rotOutlineObj.AddComponent<RectTransform>();
        rotOutRt.anchorMin = Vector2.zero;
        rotOutRt.anchorMax = Vector2.one;
        rotOutRt.offsetMin = Vector2.zero;
        rotOutRt.offsetMax = Vector2.zero;
        pocketRulerRotateHandleOutline = rotOutlineObj.AddComponent<Image>();
        pocketRulerRotateHandleOutline.sprite = RoatanVisualAssets.CircleOutlineSprite;
        pocketRulerRotateHandleOutline.color = GoldAccent;
        pocketRulerRotateHandleOutline.raycastTarget = false;

        CreateIcon(rotObj.transform, "RotateIcon", RoatanVisualAssets.IconRotateCwSprite, GoldAccent, Vector2.zero, new Vector2(28f, 28f));

        SandboxPocketRulerRotateHandler rotateHandler = rotObj.AddComponent<SandboxPocketRulerRotateHandler>();
        rotateHandler.Bind(this);

        // 5. Floating Live Span Readout Badge (always upright above ruler midpoint)
        GameObject badgeObj = CreateRoundedCard(pocketRulerRootObj.transform, "PocketRulerSpanBadge", new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.95f), Vector2.zero, new Vector2(268f, 40f));
        pocketRulerReadoutBadgeRect = badgeObj.GetComponent<RectTransform>();
        pocketRulerReadoutBadgeRect.anchorMin = new Vector2(0f, 0.5f);
        pocketRulerReadoutBadgeRect.anchorMax = new Vector2(0f, 0.5f);
        pocketRulerReadoutBadgeRect.pivot = new Vector2(0.5f, 0.5f);
        badgeObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(badgeObj.transform, GoldAccent);

        pocketRulerReadoutLabel = CreateText(badgeObj.transform, "SpanText", "Span: 4.00× tiles  •  0°", 18, FontStyles.Bold, GoldAccent, Vector2.zero, new Vector2(252f, 34f));
        pocketRulerReadoutLabel.enableWordWrapping = false;
        pocketRulerReadoutLabel.enableAutoSizing = true;
        pocketRulerReadoutLabel.fontSizeMin = 12f;
        pocketRulerReadoutLabel.fontSizeMax = 18f;
        pocketRulerReadoutLabel.raycastTarget = false;

        pocketRulerRootObj.SetActive(false);
    }

    private void SyncPocketRulerVisual(bool force)
    {
        if (pocketRulerRootObj == null || pocketRulerState == null) return;
        pocketRulerState.Sanitize();

        bool visible = pocketRulerState.IsVisible;
        if (pocketRulerRootObj.activeSelf != visible)
        {
            pocketRulerRootObj.SetActive(visible);
        }
        if (pocketRulerCanvasGroup != null)
        {
            pocketRulerCanvasGroup.blocksRaycasts = visible && !drawMode;
            pocketRulerCanvasGroup.interactable = visible && !drawMode;
        }
        if (!visible) return;

        float lengthPx = pocketRulerState.LengthTiles * TileUnitSize;
        float angle = pocketRulerState.AngleDegrees;

        pocketRulerRect.anchoredPosition = pocketRulerState.Position;
        pocketRulerRect.localRotation = Quaternion.Euler(0f, 0f, angle);
        pocketRulerRect.sizeDelta = new Vector2(lengthPx, PocketRulerBodyHeight);

        if (pocketRulerBodyRect != null)
        {
            pocketRulerBodyRect.sizeDelta = new Vector2(lengthPx, PocketRulerBodyHeight);
        }

        if (pocketRulerBodyBg != null)
        {
            pocketRulerBodyBg.color = isDraggingPocketRuler
                ? new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.88f)
                : new Color(NavyBg.r, NavyBg.g, NavyBg.b, 0.78f);
        }
        if (pocketRulerBodyOutline != null)
        {
            pocketRulerBodyOutline.color = (isDraggingPocketRuler || isResizingPocketRuler || isRotatingPocketRuler)
                ? Color.white
                : GoldAccent;
        }

        if (pocketRulerGraphic != null)
        {
            pocketRulerGraphic.Configure(pocketRulerState.LengthTiles, TileUnitSize, GoldAccent);
        }

        UpdatePocketRulerTickLabels(lengthPx, angle);

        if (pocketRulerReadoutLabel != null)
        {
            pocketRulerReadoutLabel.text = FormatPocketRulerSpanText(pocketRulerState.LengthTiles, angle, config.RulerUnitMode);
        }

        if (pocketRulerResizeGripBg != null && pocketRulerResizeGripOutline != null)
        {
            pocketRulerResizeGripBg.color = isResizingPocketRuler ? ActiveGoldFill : NavyButtonFill;
            pocketRulerResizeGripOutline.color = isResizingPocketRuler ? Color.white : GoldAccent;
        }
        if (pocketRulerRotateHandleBg != null && pocketRulerRotateHandleOutline != null)
        {
            pocketRulerRotateHandleBg.color = isRotatingPocketRuler ? ActiveGoldFill : NavyPanelDark;
            pocketRulerRotateHandleOutline.color = isRotatingPocketRuler ? Color.white : GoldAccent;
        }

        if (force) lastPocketRulerHandleZoom = -1f;
        UpdatePocketRulerZoomAdaptiveHandles();
    }

    private void UpdatePocketRulerZoomAdaptiveHandles()
    {
        if (pocketRulerRootObj == null || !pocketRulerRootObj.activeSelf || pocketRulerState == null) return;

        float zoom = Mathf.Max(0.25f, currentZoom);
        if (Mathf.Abs(zoom - lastPocketRulerHandleZoom) < 0.002f && !isResizingPocketRuler && !isRotatingPocketRuler) return;
        lastPocketRulerHandleZoom = zoom;

        float lengthPx = pocketRulerState.LengthTiles * TileUnitSize;
        float angle = pocketRulerState.AngleDegrees;
        float uiScale = Mathf.Clamp(1f / zoom, 0.72f, 1.90f);

        if (pocketRulerFlipBtnRect != null)
        {
            pocketRulerFlipBtnRect.localScale = Vector3.one * uiScale;
            pocketRulerFlipBtnRect.anchoredPosition = new Vector2(-(36f * uiScale + 8f), 0f);
            if (pocketRulerFlipBtnLabel != null)
            {
                pocketRulerFlipBtnLabel.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
            }
        }

        if (pocketRulerResizeGripRect != null)
        {
            float gripScale = Mathf.Clamp(1f / zoom, 0.85f, 1.65f);
            pocketRulerResizeGripRect.localScale = new Vector3(gripScale, Mathf.Max(1f, gripScale * 0.9f), 1f);
            pocketRulerResizeGripRect.anchoredPosition = new Vector2(lengthPx + 18f * gripScale, 0f);
        }

        float gripRightEdge = lengthPx + 41f * Mathf.Clamp(1f / zoom, 0.85f, 1.65f);
        float stemLen = 28f * uiScale;

        if (pocketRulerRotateStemRect != null)
        {
            pocketRulerRotateStemRect.anchoredPosition = new Vector2(gripRightEdge, 0f);
            pocketRulerRotateStemRect.sizeDelta = new Vector2(stemLen, Mathf.Max(3.5f, 3.5f * uiScale));
        }

        if (pocketRulerRotateHandleRect != null)
        {
            pocketRulerRotateHandleRect.localScale = Vector3.one * uiScale;
            pocketRulerRotateHandleRect.anchoredPosition = new Vector2(gripRightEdge + stemLen + 24f * uiScale, 0f);
        }

        if (pocketRulerReadoutBadgeRect != null)
        {
            pocketRulerReadoutBadgeRect.localScale = Vector3.one * uiScale;
            pocketRulerReadoutBadgeRect.localRotation = Quaternion.Euler(0f, 0f, -angle);
            float badgeOffsetY = PocketRulerBodyHeight * 0.5f + 34f * uiScale;
            pocketRulerReadoutBadgeRect.anchoredPosition = new Vector2(lengthPx * 0.5f, badgeOffsetY);
        }
    }

    private void UpdatePocketRulerTickLabels(float lengthPx, float angleDegrees)
    {
        if (pocketRulerLabelsRoot == null || pocketRulerState == null) return;

        bool gridUnits = config.RulerUnitMode == SandboxRulerUnitMode.GridUnits;
        int maxWholeTiles = Mathf.FloorToInt(pocketRulerState.LengthTiles + 0.001f);
        bool flipTextUpright = angleDegrees > 90f && angleDegrees <= 270f;
        Quaternion textRot = flipTextUpright ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity;

        int usedCount = 0;
        for (int i = 0; i <= maxWholeTiles; i++)
        {
            float x = i * TileUnitSize;
            if (x > lengthPx + 0.5f) break;

            // Keep 0 and end labels comfortably inside the straightedge border
            float drawX = x;
            if (i == 0) drawX += 14f;
            else if (Mathf.Abs(lengthPx - x) < 18f) drawX -= 14f;

            while (pocketRulerLabels.Count <= usedCount)
            {
                TMP_Text created = CreateText(
                    pocketRulerLabelsRoot,
                    $"PRLbl_{pocketRulerLabels.Count}",
                    "",
                    16,
                    FontStyles.Bold,
                    GoldAccent,
                    Vector2.zero,
                    new Vector2(64f, 24f));
                created.alignment = TextAlignmentOptions.Center;
                created.enableWordWrapping = false;
                created.enableAutoSizing = true;
                created.fontSizeMin = 11f;
                created.fontSizeMax = 16f;
                created.raycastTarget = false;
                pocketRulerLabels.Add(created);
            }

            TMP_Text lbl = pocketRulerLabels[usedCount];
            usedCount++;
            if (!lbl.gameObject.activeSelf) lbl.gameObject.SetActive(true);

            lbl.text = gridUnits ? $"{Mathf.RoundToInt(i * TileUnitSize)}" : $"{i}";
            lbl.color = i == 0 ? Color.white : GoldAccent;

            RectTransform rt = lbl.rectTransform;
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(drawX, -2f);
            rt.localRotation = textRot;
        }

        for (int i = usedCount; i < pocketRulerLabels.Count; i++)
        {
            if (pocketRulerLabels[i] != null && pocketRulerLabels[i].gameObject.activeSelf)
            {
                pocketRulerLabels[i].gameObject.SetActive(false);
            }
        }
    }

    private static Vector2 GetPocketRulerDirection(float angleDegrees)
    {
        float rad = angleDegrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }

    private static string FormatPocketRulerSpanText(float lengthTiles, float angleDegrees, SandboxRulerUnitMode unitMode)
    {
        int roundedAngle = Mathf.RoundToInt(SandboxTileData.NormalizeAngle(angleDegrees)) % 360;
        if (unitMode == SandboxRulerUnitMode.GridUnits)
        {
            int rawUnits = Mathf.RoundToInt(lengthTiles * TileUnitSize);
            return $"Span: {rawUnits} u  •  {roundedAngle}°";
        }

        bool cleanTenth = lengthTiles >= 10f && Mathf.Abs(lengthTiles * 10f - Mathf.Round(lengthTiles * 10f)) < 0.01f;
        string tilesStr = cleanTenth ? $"{lengthTiles:0.0}×" : $"{lengthTiles:0.00}×";
        return $"Span: {tilesStr} tiles  •  {roundedAngle}°";
    }

    private void BringPocketRulerIntoViewportIfOffscreen()
    {
        if (pocketRulerState == null || tableViewport == null) return;
        Vector2 dir = GetPocketRulerDirection(pocketRulerState.AngleDegrees);
        float lenPx = pocketRulerState.LengthTiles * TileUnitSize;
        Vector2 midpointBoard = pocketRulerState.Position + dir * (lenPx * 0.5f);

        Vector2 midpointVp = currentPan + midpointBoard * currentZoom;
        Rect vpRect = tableViewport.rect;
        float marginX = Mathf.Min(120f, vpRect.width * 0.15f);
        float marginY = Mathf.Min(180f, vpRect.height * 0.18f);
        bool onScreen = midpointVp.x >= vpRect.xMin + marginX &&
                        midpointVp.x <= vpRect.xMax - marginX &&
                        midpointVp.y >= vpRect.yMin + marginY &&
                        midpointVp.y <= vpRect.yMax - marginY;

        if (!onScreen)
        {
            Vector2 centerBoard = GetViewportCenterInBoardSpace();
            Vector2 newOrigin = centerBoard - dir * (lenPx * 0.5f);
            if (config.MagnetSnapEnabled)
            {
                newOrigin = SnapBoardPositionToQuarterTile(newOrigin);
            }
            pocketRulerState.Position = newOrigin;
        }
    }

    private static Vector2 SnapBoardPositionToQuarterTile(Vector2 boardPos)
    {
        float step = SandboxPocketRulerData.SnapIncrementTiles * TileUnitSize;
        return new Vector2(
            Mathf.Round(boardPos.x / step) * step,
            Mathf.Round(boardPos.y / step) * step);
    }

    private void OnPocketRulerQuickFlipClicked()
    {
        if (pocketRulerState == null) return;
        RoatanSoundFX.Instance?.PlayTap();

        float oldAngle = SandboxTileData.NormalizeAngle(pocketRulerState.AngleDegrees);
        bool currentlyVertical = (oldAngle >= 45f && oldAngle < 135f) || (oldAngle >= 225f && oldAngle < 315f);
        float newAngle = currentlyVertical ? 0f : 90f;

        float lengthPx = pocketRulerState.LengthTiles * TileUnitSize;
        Vector2 oldDir = GetPocketRulerDirection(oldAngle);
        Vector2 midpoint = pocketRulerState.Position + oldDir * (lengthPx * 0.5f);
        Vector2 newDir = GetPocketRulerDirection(newAngle);
        Vector2 newOrigin = midpoint - newDir * (lengthPx * 0.5f);
        if (config.MagnetSnapEnabled)
        {
            newOrigin = SnapBoardPositionToQuarterTile(newOrigin);
        }

        pocketRulerState.Position = newOrigin;
        pocketRulerState.AngleDegrees = newAngle;
        pocketRulerState.SaveToPrefs();
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
        UpdateEdgeRulers(force: false);
    }

    internal bool BeginPocketRulerBodyDrag(PointerEventData eventData, out Vector2 startRulerPos, out Vector2 pointerStartBoardPos)
    {
        startRulerPos = Vector2.zero;
        pointerStartBoardPos = Vector2.zero;
        if (pocketRulerState == null || !pocketRulerState.IsVisible || drawMode) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out pointerStartBoardPos))
        {
            return false;
        }
        CloseSettingsPopover();
        isDraggingPocketRuler = true;
        startRulerPos = pocketRulerState.Position;
        SyncPocketRulerVisual(force: false);
        edgeRulersDirty = true;
        return true;
    }

    internal void UpdatePocketRulerBodyDrag(Vector2 startRulerPos, Vector2 pointerStartBoardPos, PointerEventData eventData)
    {
        if (!isDraggingPocketRuler || pocketRulerState == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 currentBoardPt))
        {
            return;
        }
        Vector2 rawPos = startRulerPos + (currentBoardPt - pointerStartBoardPos);
        pocketRulerState.Position = config.MagnetSnapEnabled ? SnapBoardPositionToQuarterTile(rawPos) : rawPos;
        SyncPocketRulerVisual(force: false);
        edgeRulersDirty = true;
    }

    internal void EndPocketRulerBodyDrag()
    {
        if (!isDraggingPocketRuler) return;
        isDraggingPocketRuler = false;
        pocketRulerState?.SaveToPrefs();
        SyncPocketRulerVisual(force: false);
        edgeRulersDirty = true;
    }

    internal bool BeginPocketRulerResize(PointerEventData eventData)
    {
        if (pocketRulerState == null || !pocketRulerState.IsVisible || drawMode) return false;
        CloseSettingsPopover();
        isResizingPocketRuler = true;
        SyncPocketRulerVisual(force: false);
        edgeRulersDirty = true;
        return true;
    }

    internal void UpdatePocketRulerResize(PointerEventData eventData)
    {
        if (!isResizingPocketRuler || pocketRulerState == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 currentBoardPt))
        {
            return;
        }
        Vector2 dir = GetPocketRulerDirection(pocketRulerState.AngleDegrees);
        float projectedPx = Vector2.Dot(currentBoardPt - pocketRulerState.Position, dir);
        float rawTiles = projectedPx / TileUnitSize;
        if (config.MagnetSnapEnabled)
        {
            rawTiles = Mathf.Round(rawTiles / SandboxPocketRulerData.SnapIncrementTiles) * SandboxPocketRulerData.SnapIncrementTiles;
        }
        else
        {
            rawTiles = Mathf.Round(rawTiles * 20f) / 20f;
        }
        pocketRulerState.LengthTiles = Mathf.Clamp(rawTiles, SandboxPocketRulerData.MinLengthTiles, SandboxPocketRulerData.MaxLengthTiles);
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
    }

    internal void EndPocketRulerResize()
    {
        if (!isResizingPocketRuler) return;
        isResizingPocketRuler = false;
        pocketRulerState?.SaveToPrefs();
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
    }

    internal bool BeginPocketRulerRotate(PointerEventData eventData)
    {
        if (pocketRulerState == null || !pocketRulerState.IsVisible || drawMode) return false;
        CloseSettingsPopover();
        isRotatingPocketRuler = true;
        SyncPocketRulerVisual(force: false);
        edgeRulersDirty = true;
        return true;
    }

    internal void UpdatePocketRulerRotate(PointerEventData eventData)
    {
        if (!isRotatingPocketRuler || pocketRulerState == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardContent, eventData.position, eventData.pressEventCamera, out Vector2 currentBoardPt))
        {
            return;
        }
        Vector2 delta = currentBoardPt - pocketRulerState.Position;
        if (delta.sqrMagnitude < 16f) return;

        float angle = SandboxTileData.NormalizeAngle(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        if (config.MagnetSnapEnabled)
        {
            float snapDeg = Mathf.Clamp(config.RotationSnapDegrees, 1f, 90f);
            angle = SandboxTileData.NormalizeAngle(Mathf.Round(angle / snapDeg) * snapDeg);
            // Magnetic detent onto exact cardinals (0°, 90°, 180°, 270°)
            float nearestCardinal = Mathf.Round(angle / 90f) * 90f;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, nearestCardinal)) <= 3f)
            {
                angle = SandboxTileData.NormalizeAngle(nearestCardinal);
            }
        }

        pocketRulerState.AngleDegrees = angle;
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
    }

    internal void EndPocketRulerRotate()
    {
        if (!isRotatingPocketRuler) return;
        isRotatingPocketRuler = false;
        pocketRulerState?.SaveToPrefs();
        SyncPocketRulerVisual(force: true);
        edgeRulersDirty = true;
    }

    // ==================== RULER GRAPHIC & INPUT HELPER COMPONENTS ====================

    /// <summary>
    /// Procedural vector graduation renderer for the pinned top (X) and left (Y) Table Edge Rulers.
    /// Draws major 1.0-tile ticks, 0.5/0.25 subdivisions, origin accent, and live crosshair guide ticks in a single mesh.
    /// </summary>
    private sealed class SandboxEdgeRulerGraphic : MaskableGraphic
    {
        private bool isVertical;
        private float originLocalOffset;
        private float pixelsPerTileUnit = TileUnitSize;
        private bool hasGuide;
        private float guidePrimaryLocal;
        private float guideSecondaryLocal;
        private float guideSpanMinLocal;
        private float guideSpanMaxLocal;
        private bool guideHasSpan;
        private bool guideEmphasis;
        private Color goldCol = GoldAccent;
        private Color guideCol = GhostCyan;

        public void Configure(
            bool vertical,
            float originLocalOffset,
            float pixelsPerTileUnit,
            bool hasGuide,
            float guidePrimaryLocal,
            float guideSecondaryLocal,
            float guideSpanMinLocal,
            float guideSpanMaxLocal,
            bool guideHasSpan,
            bool guideEmphasis,
            Color goldColor,
            Color guideColor)
        {
            isVertical = vertical;
            this.originLocalOffset = originLocalOffset;
            this.pixelsPerTileUnit = Mathf.Max(1f, pixelsPerTileUnit);
            this.hasGuide = hasGuide;
            this.guidePrimaryLocal = guidePrimaryLocal;
            this.guideSecondaryLocal = guideSecondaryLocal;
            this.guideSpanMinLocal = guideSpanMinLocal;
            this.guideSpanMaxLocal = guideSpanMaxLocal;
            this.guideHasSpan = guideHasSpan;
            this.guideEmphasis = guideEmphasis;
            goldCol = goldColor;
            guideCol = guideColor;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width <= 1f || r.height <= 1f || pixelsPerTileUnit < 1f) return;

            float stripLen = isVertical ? r.height : r.width;
            float thickness = isVertical ? r.width : r.height;

            // 1. Subtle crosshair guide span highlight band (behind ticks)
            if (hasGuide && guideHasSpan)
            {
                float s0 = Mathf.Clamp(guideSpanMinLocal, 0f, stripLen);
                float s1 = Mathf.Clamp(guideSpanMaxLocal, 0f, stripLen);
                if (s1 - s0 > 1f)
                {
                    Color32 spanCol = guideEmphasis
                        ? new Color(guideCol.r, guideCol.g, guideCol.b, 0.24f)
                        : new Color(goldCol.r, goldCol.g, goldCol.b, 0.16f);
                    if (isVertical)
                    {
                        AddRect(vh, r.xMax - 15f, r.yMin + s0, r.xMax, r.yMin + s1, spanCol);
                    }
                    else
                    {
                        AddRect(vh, r.xMin + s0, r.yMin, r.xMin + s1, r.yMin + 15f, spanCol);
                    }
                }
            }

            // 2. Crisp gold border line along the felt edge
            Color32 borderCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.85f);
            if (isVertical)
            {
                AddRect(vh, r.xMax - 1.5f, r.yMin, r.xMax, r.yMax, borderCol);
            }
            else
            {
                AddRect(vh, r.xMin, r.yMin, r.xMax, r.yMin + 1.5f, borderCol);
            }

            // 3. Graduations anchored to board (0, 0): major 1.0, half 0.5, quarter 0.25
            bool showQuarters = pixelsPerTileUnit * 0.25f >= 6f;
            bool showHalves = pixelsPerTileUnit * 0.5f >= 8f;
            int stepDivisions = showQuarters ? 4 : (showHalves ? 2 : 1);
            float stepPx = pixelsPerTileUnit / stepDivisions;

            int firstTick = Mathf.FloorToInt(-originLocalOffset / stepPx) - 1;
            int lastTick = Mathf.CeilToInt((stripLen - originLocalOffset) / stepPx) + 1;
            int maxTicks = 600;
            if (lastTick - firstTick > maxTicks)
            {
                stepDivisions = 1;
                stepPx = pixelsPerTileUnit;
                firstTick = Mathf.FloorToInt(-originLocalOffset / stepPx) - 1;
                lastTick = Mathf.CeilToInt((stripLen - originLocalOffset) / stepPx) + 1;
            }

            Color32 majorCol = goldCol;
            Color32 halfCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.72f);
            Color32 quarterCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.42f);
            Color32 originCol = Color.white;

            for (int t = firstTick; t <= lastTick; t++)
            {
                float pos = originLocalOffset + t * stepPx;
                if (pos < -2f || pos > stripLen + 2f) continue;

                int mod = ((t % stepDivisions) + stepDivisions) % stepDivisions;
                bool isOrigin = t == 0;
                bool isMajor = mod == 0;
                bool isHalf = !isMajor && stepDivisions == 4 && mod == 2;

                float tickLen;
                float halfW;
                Color32 col;
                if (isOrigin)
                {
                    tickLen = thickness - 2f;
                    halfW = 1.3f;
                    col = originCol;
                }
                else if (isMajor)
                {
                    tickLen = 15f;
                    halfW = 1.0f;
                    col = majorCol;
                }
                else if (isHalf)
                {
                    tickLen = 10.5f;
                    halfW = 0.8f;
                    col = halfCol;
                }
                else
                {
                    tickLen = 6.5f;
                    halfW = 0.6f;
                    col = quarterCol;
                }

                if (isVertical)
                {
                    float y = r.yMin + pos;
                    AddRect(vh, r.xMax - tickLen, y - halfW, r.xMax, y + halfW, col);
                }
                else
                {
                    float x = r.xMin + pos;
                    AddRect(vh, x - halfW, r.yMin, x + halfW, r.yMin + tickLen, col);
                }
            }

            // 4. Live Crosshair Guide Ticks (active dragged tile or pocket ruler position)
            if (hasGuide)
            {
                Color32 markerCol = guideEmphasis
                    ? (Color32)guideCol
                    : (Color32)new Color(guideCol.r, guideCol.g, guideCol.b, 0.82f);

                DrawGuideMarker(vh, r, stripLen, thickness, guidePrimaryLocal, markerCol, primary: true);
                if (guideHasSpan && Mathf.Abs(guideSecondaryLocal - guidePrimaryLocal) > 2f)
                {
                    DrawGuideMarker(vh, r, stripLen, thickness, guideSecondaryLocal, markerCol, primary: false);
                }
            }
        }

        private void DrawGuideMarker(VertexHelper vh, Rect r, float stripLen, float thickness, float localPos, Color32 col, bool primary)
        {
            if (localPos < -8f || localPos > stripLen + 8f) return;

            float lineHalfW = primary ? 1.3f : 1.0f;
            float caretHalf = primary ? 5.5f : 4.2f;
            float caretDepth = primary ? 7.5f : 6.0f;

            if (isVertical)
            {
                float y = r.yMin + localPos;
                AddRect(vh, r.xMin, y - lineHalfW, r.xMax, y + lineHalfW, col);
                AddTriangle(
                    vh,
                    new Vector2(r.xMax, y),
                    new Vector2(r.xMax - caretDepth, y + caretHalf),
                    new Vector2(r.xMax - caretDepth, y - caretHalf),
                    col);
            }
            else
            {
                float x = r.xMin + localPos;
                AddRect(vh, x - lineHalfW, r.yMin, x + lineHalfW, r.yMin + thickness, col);
                AddTriangle(
                    vh,
                    new Vector2(x, r.yMin),
                    new Vector2(x - caretHalf, r.yMin + caretDepth),
                    new Vector2(x + caretHalf, r.yMin + caretDepth),
                    col);
            }
        }

        private static void AddRect(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 col)
        {
            int idx = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = new Vector2(x0, y0); vh.AddVert(v);
            v.position = new Vector2(x0, y1); vh.AddVert(v);
            v.position = new Vector2(x1, y1); vh.AddVert(v);
            v.position = new Vector2(x1, y0); vh.AddVert(v);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color32 col)
        {
            int idx = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = a; vh.AddVert(v);
            v.position = b; vh.AddVert(v);
            v.position = c; vh.AddVert(v);
            vh.AddTriangle(idx, idx + 1, idx + 2);
        }
    }

    /// <summary>
    /// Procedural world-space graduation renderer for the translucent Pocket Ruler straightedge.
    /// Renders crisp 1.0, 0.5, and 0.25 tile ticks along both edges plus zero/span end hairlines.
    /// </summary>
    private sealed class SandboxPocketRulerGraphic : MaskableGraphic
    {
        private float lengthTiles = SandboxPocketRulerData.DefaultLengthTiles;
        private float tileUnitPx = TileUnitSize;
        private Color goldCol = GoldAccent;

        public void Configure(float lengthInTiles, float tileUnitPixels, Color goldColor)
        {
            lengthTiles = Mathf.Clamp(lengthInTiles, SandboxPocketRulerData.MinLengthTiles, SandboxPocketRulerData.MaxLengthTiles);
            tileUnitPx = Mathf.Max(10f, tileUnitPixels);
            goldCol = goldColor;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width <= 2f || r.height <= 2f) return;

            Color32 majorCol = goldCol;
            Color32 halfCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.78f);
            Color32 quarterCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.48f);
            Color32 hairlineCol = new Color(1f, 1f, 1f, 0.90f);
            Color32 railCol = new Color(goldCol.r, goldCol.g, goldCol.b, 0.22f);

            // Subtle longitudinal drafting centerline
            float midY = (r.yMin + r.yMax) * 0.5f;
            AddRect(vh, r.xMin + 2f, midY - 0.8f, r.xMax - 2f, midY + 0.8f, railCol);

            // Crisp top measuring edge highlight
            AddRect(vh, r.xMin, r.yMax - 2.5f, r.xMax, r.yMax, majorCol);

            int maxQuarterSteps = Mathf.FloorToInt(lengthTiles * 4f + 0.001f);
            float quarterPx = tileUnitPx * 0.25f;

            for (int q = 0; q <= maxQuarterSteps; q++)
            {
                float x = r.xMin + q * quarterPx;
                if (x > r.xMax + 0.5f) break;

                bool isMajor = (q % 4) == 0;
                bool isHalf = !isMajor && (q % 2) == 0;

                float topLen = isMajor ? 20f : (isHalf ? 13f : 8f);
                float botLen = isMajor ? 12f : (isHalf ? 8f : 5f);
                float halfW = isMajor ? 1.4f : (isHalf ? 1.05f : 0.8f);
                Color32 col = isMajor ? majorCol : (isHalf ? halfCol : quarterCol);

                float x0 = Mathf.Max(r.xMin, x - halfW);
                float x1 = Mathf.Min(r.xMax, x + halfW);

                AddRect(vh, x0, r.yMax - topLen, x1, r.yMax, col);
                AddRect(vh, x0, r.yMin, x1, r.yMin + botLen, col);
            }

            // Full-height 0-origin and end-span precision hairlines
            AddRect(vh, r.xMin, r.yMin, r.xMin + 3f, r.yMax, hairlineCol);
            AddRect(vh, r.xMax - 3f, r.yMin, r.xMax, r.yMax, hairlineCol);
        }

        private static void AddRect(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 col)
        {
            int idx = vh.currentVertCount;
            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = new Vector2(x0, y0); vh.AddVert(v);
            v.position = new Vector2(x0, y1); vh.AddVert(v);
            v.position = new Vector2(x1, y1); vh.AddVert(v);
            v.position = new Vector2(x1, y0); vh.AddVert(v);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }

    private sealed class SandboxPocketRulerBodyHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private bool isDragging;
        private Vector2 startRulerPos;
        private Vector2 pointerStartBoardPos;

        public void Bind(RoatanSandboxController controller)
        {
            owner = controller;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            isDragging = owner.BeginPocketRulerBodyDrag(eventData, out startRulerPos, out pointerStartBoardPos);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            owner.UpdatePocketRulerBodyDrag(startRulerPos, pointerStartBoardPos, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            isDragging = false;
            owner.EndPocketRulerBodyDrag();
        }
    }

    private sealed class SandboxPocketRulerResizeHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private bool isDragging;

        public void Bind(RoatanSandboxController controller)
        {
            owner = controller;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            isDragging = owner.BeginPocketRulerResize(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            owner.UpdatePocketRulerResize(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            isDragging = false;
            owner.EndPocketRulerResize();
        }
    }

    private sealed class SandboxPocketRulerRotateHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RoatanSandboxController owner;
        private bool isDragging;

        public void Bind(RoatanSandboxController controller)
        {
            owner = controller;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (owner == null || Input.touchCount >= 2) return;
            isDragging = owner.BeginPocketRulerRotate(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            owner.UpdatePocketRulerRotate(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging || owner == null) return;
            isDragging = false;
            owner.EndPocketRulerRotate();
        }
    }
}
