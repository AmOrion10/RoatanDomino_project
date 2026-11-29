using System;
using System.Collections;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class RoatanBoardView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private const float TileW = 62f;
    private const float TileH = 124f;
    private const float TileGap = 5f;
    private const float MaxArmX = 315f;
    public const float OnlineGridCellSize = 65f;
    private const float DoubleTapMaxInterval = 0.34f;
    private const float DoubleTapMaxDistancePx = 80f;
    private const float TapCancelDragDistancePx = 24f;

    [Serializable]
    public struct BoardSafeMargins
    {
        public float Left;
        public float Right;
        public float Top;
        public float Bottom;

        public BoardSafeMargins(float left, float right, float top, float bottom)
        {
            Left = left;
            Right = right;
            Top = top;
            Bottom = bottom;
        }
    }

    public struct HandTileLayoutMetrics
    {
        public float TileWidth;
        public float TileHeight;
        public float Spacing;
        public float SideMargin;
        public float SelectedOffsetY;
        public float PlayableOffsetY;
        public float IdleOffsetY;
        public float GlowPadding;
        public float SlotHeight;
        public float ScaleRatio;
    }

    /// <summary>
    /// Computes player hand domino dimensions inside the wooden hand rack.
    /// Keeps exact large default dimensions for <= 7 tiles, and scales proportionally
    /// for 8+ tiles (9-tile Cut-Throat hands or multi-draw boneyard hands) so every
    /// tile stays 100% inside the visible inner rack width with comfortable side margins.
    /// </summary>
    public static HandTileLayoutMetrics ComputeHandTileMetrics(
        int handCount,
        float viewportWidth,
        float defaultTileWidth = 112f,
        float defaultTileHeight = 224f,
        float defaultSpacing = 14f,
        float defaultSideMargin = 20f)
    {
        float aspectRatio = defaultTileWidth > 0.001f ? (defaultTileHeight / defaultTileWidth) : 2f;

        if (handCount <= 7)
        {
            return new HandTileLayoutMetrics
            {
                TileWidth = defaultTileWidth,
                TileHeight = defaultTileHeight,
                Spacing = defaultSpacing,
                SideMargin = defaultSideMargin,
                SelectedOffsetY = 22f,
                PlayableOffsetY = 10f,
                IdleOffsetY = -6f,
                GlowPadding = 6f,
                SlotHeight = defaultTileHeight + 26f,
                ScaleRatio = 1f
            };
        }

        float effectiveViewportW = viewportWidth > 120f ? viewportWidth : 890f;
        float sideMargin = handCount >= 12 ? 12f : 16f;
        float spacing = handCount >= 12 ? 8f : 10f;
        float innerRackWidth = Mathf.Max(220f, effectiveViewportW - sideMargin * 2f);
        float maxTileWidth = (innerRackWidth - spacing * (handCount - 1)) / handCount;
        float effectiveTileWidth = Mathf.Max(36f, Mathf.Min(defaultTileWidth, maxTileWidth));
        float effectiveTileHeight = effectiveTileWidth * aspectRatio;
        float scaleRatio = defaultTileWidth > 0.001f ? (effectiveTileWidth / defaultTileWidth) : 1f;

        return new HandTileLayoutMetrics
        {
            TileWidth = effectiveTileWidth,
            TileHeight = effectiveTileHeight,
            Spacing = spacing,
            SideMargin = sideMargin,
            SelectedOffsetY = 22f * scaleRatio,
            PlayableOffsetY = 10f * scaleRatio,
            IdleOffsetY = -6f * scaleRatio,
            GlowPadding = Mathf.Max(3.5f, 6f * scaleRatio),
            SlotHeight = effectiveTileHeight + 26f * scaleRatio,
            ScaleRatio = scaleRatio
        };
    }

    public event Action<BoardEnd> EndSlotClicked;
    public event Action<BoardEnd, DominoPlacementOrientation> EndOrientationSelected;
    public event Action OrientationPickerOpened;
    public event Action EmptyFeltTapped;
    public event Action BoardRecentered;
    public Vector2 LastPlacedTilePos { get; private set; }
    public BoardSafeMargins SafeMargins => boardSafeMargins;
    public RectTransform BoardContent => boardContent;
    public RectTransform TilesLayer => tilesLayer;
    public RectTransform SlotsLayer => slotsLayer;
    public bool IsUserDragging => isDragging || isPinching;
    public bool HasUserPannedOrZoomed => userHasPannedOrZoomed;
    public bool IsOrientationPickerOpen => orientationPickerRoot != null && orientationPickerRoot.activeSelf;
    public bool IsHorizontalPickerCardVisible => IsOrientationPickerOpen && horizontalColumnObj != null && horizontalColumnObj.activeSelf;
    public bool IsVerticalPickerCardVisible => IsOrientationPickerOpen && verticalColumnObj != null && verticalColumnObj.activeSelf;
    public float AutoFitScale => autoFitScale;
    public float ZoomScale => targetZoom;
    public Vector2 PanOffset => panOffset;

    public string FormatOrientationPickerPrompt(bool slamArmed, string dualCardSuffix = "")
    {
        bool hasH = IsHorizontalPickerCardVisible;
        bool hasV = IsVerticalPickerCardVisible;

        if (hasH && !hasV)
        {
            return slamArmed
                ? "SLAM ARMED! Tap HORIZONTAL to SLAM!"
                : "Tap HORIZONTAL to place.";
        }

        if (hasV && !hasH)
        {
            return slamArmed
                ? "SLAM ARMED! Tap VERTICAL to SLAM!"
                : "Tap VERTICAL to place.";
        }

        if (slamArmed)
        {
            return "SLAM ARMED! Tap HORIZONTAL or VERTICAL to SLAM!";
        }

        return string.IsNullOrEmpty(dualCardSuffix)
            ? "Tap HORIZONTAL or VERTICAL to place."
            : $"Tap HORIZONTAL or VERTICAL to place{dualCardSuffix}";
    }

    private struct OrientationCardChoice
    {
        public int InnerPip;
        public int OuterPip;
        public float PreviewRotZ;
        public Action OnSelect;
    }

    private const float PickerCardWidth = 148f;
    private const float PickerCardHeight = 168f;
    private const float PickerCardGap = 24f;
    private const float PickerHeaderWidth = 344f;
    private const float PickerHeaderHeight = 50f;
    private const float PickerLabelHeight = 32f;
    private const float PickerTotalHeight = 274f;
    private const float OpenEndBeaconSize = 58f;
    private const float OfflineMaxVerticalArmY = 520f;

    [SerializeField] private BoardSafeMargins boardSafeMargins = new BoardSafeMargins(48f, 48f, 230f, 136f);

    private TMP_FontAsset uiFont;
    private RectTransform viewportRect;
    private RectTransform boardContent;
    private RectTransform effectsLayer;
    private RectTransform tilesLayer;
    private RectTransform slotsLayer;
    private RectTransform orientationOverlayLayer;

    // Dual Large Preview Card ("Tap orientation to place") UI refs
    private GameObject orientationPickerRoot;
    private RectTransform orientationPickerRect;
    private CanvasGroup orientationPickerCanvasGroup;
    private GameObject horizontalColumnObj;
    private RectTransform horizontalColumnRect;
    private Button horizontalCardBtn;
    private Image horizontalGlowImg;
    private Image horizontalDominoShadowImg;
    private Image horizontalDominoImg;
    private RectTransform horizontalDominoRect;
    private GameObject verticalColumnObj;
    private RectTransform verticalColumnRect;
    private Button verticalCardBtn;
    private Image verticalGlowImg;
    private Image verticalDominoShadowImg;
    private Image verticalDominoImg;
    private RectTransform verticalDominoRect;
    private Vector2 activePickerAnchorBoardPos;
    private int activePickerPreferredSide;
    private float pickerOpenAnimTime;
    private float pickerGlowPhase;
    private Action onHorizontalCardClicked;
    private Action onVerticalCardClicked;
    private bool hasActiveOnlineEndKey;
    private int activeOnlineEndRow;
    private int activeOnlineEndCol;
    private BoardEnd? activeOfflineEnd;

    private readonly List<GameObject> spawnedTiles = new List<GameObject>();
    private readonly List<GameObject> spawnedSlots = new List<GameObject>();
    private readonly List<GameObject> shuffleTiles = new List<GameObject>();
    public bool IsShuffling { get; private set; }

    private Vector2 leftTipPos;
    private Vector2 leftTipDir;
    private float leftTipHalfExtent;
    private bool leftTipIsDouble;

    private Vector2 rightTipPos;
    private Vector2 rightTipDir;
    private float rightTipHalfExtent;
    private bool rightTipIsDouble;

    private bool hasTileBounds;
    private float tileMinX, tileMaxX, tileMinY, tileMaxY;

    private bool hasTargetBounds;
    private float targetMinX, targetMaxX, targetMinY, targetMaxY;

    private bool hasSlotBounds;
    private float slotMinX, slotMaxX, slotMinY, slotMaxY;

    private bool hasCombinedBounds;
    private float minX, maxX, minY, maxY;

    private bool userHasPannedOrZoomed;
    private bool isDragging;
    private float autoFitScale = 1f;
    private float currentZoom = 1f;
    private float targetZoom = 1f;
    private Vector2 safeCenterOffset = Vector2.zero;
    private Vector2 contentCenter = Vector2.zero;
    private Vector2 panOffset = Vector2.zero;
    private Vector2 targetPan = Vector2.zero;
    private Vector2 lastViewportSize = Vector2.zero;

    private float lastPinchDistance;
    private bool isPinching;

    // Empty-felt double-tap detection
    private Vector2 pointerDownPos;
    private bool pointerMovedTooFarForTap;
    private float lastTapUnscaledTime = -10f;
    private Vector2 lastTapPos;

    private Vector2 shakeOffset = Vector2.zero;
    private Coroutine shakeRoutine;

    public void Initialize(RectTransform parentViewport, TMP_FontAsset font = null)
    {
        viewportRect = parentViewport;
        uiFont = font != null ? font : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        RoatanVisualAssets.EnsureInitialized();

        // Add transparent raycast surface on viewport so 1-finger pan / pinch / double-tap / felt-dismiss works anywhere on the felt
        Image hitArea = viewportRect.GetComponent<Image>();
        if (hitArea == null)
        {
            hitArea = viewportRect.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f);
        }
        hitArea.raycastTarget = true;

        GameObject contentObj = new GameObject("BoardContent");
        contentObj.transform.SetParent(viewportRect, false);
        boardContent = contentObj.AddComponent<RectTransform>();
        boardContent.anchorMin = new Vector2(0.5f, 0.5f);
        boardContent.anchorMax = new Vector2(0.5f, 0.5f);
        boardContent.pivot = new Vector2(0.5f, 0.5f);
        boardContent.sizeDelta = new Vector2(100f, 100f);
        boardContent.anchoredPosition = ComputeSafeCenterOffset(boardSafeMargins);

        // Effects layer sits underneath tiles so shockwaves and dust ripples radiate beneath slammed tiles
        GameObject effectsObj = new GameObject("EffectsLayer");
        effectsObj.transform.SetParent(boardContent, false);
        effectsLayer = effectsObj.AddComponent<RectTransform>();
        effectsLayer.anchoredPosition = Vector2.zero;

        GameObject tilesObj = new GameObject("TilesLayer");
        tilesObj.transform.SetParent(boardContent, false);
        tilesLayer = tilesObj.AddComponent<RectTransform>();
        tilesLayer.anchoredPosition = Vector2.zero;

        GameObject slotsObj = new GameObject("SlotsLayer");
        slotsObj.transform.SetParent(boardContent, false);
        slotsLayer = slotsObj.AddComponent<RectTransform>();
        slotsLayer.anchoredPosition = Vector2.zero;

        // Viewport-space overlay layer so dual orientation preview cards stay full-size and never clip off-screen
        GameObject overlayObj = new GameObject("OrientationOverlayLayer");
        overlayObj.transform.SetParent(viewportRect, false);
        orientationOverlayLayer = overlayObj.AddComponent<RectTransform>();
        orientationOverlayLayer.anchorMin = Vector2.zero;
        orientationOverlayLayer.anchorMax = Vector2.one;
        orientationOverlayLayer.pivot = new Vector2(0.5f, 0.5f);
        orientationOverlayLayer.offsetMin = Vector2.zero;
        orientationOverlayLayer.offsetMax = Vector2.zero;
        BuildOrientationPickerUI();

        safeCenterOffset = ComputeSafeCenterOffset(boardSafeMargins);
        targetPan = safeCenterOffset;
        if (viewportRect != null)
        {
            lastViewportSize = viewportRect.rect.size;
        }
    }

    public void ClearBoard()
    {
        CancelShuffle();
        foreach (GameObject go in spawnedTiles) Destroy(go);
        spawnedTiles.Clear();
        ClearSlotsInternal(recomputeCamera: false);

        hasTileBounds = false;
        hasTargetBounds = false;
        hasSlotBounds = false;
        hasCombinedBounds = false;
        tileMinX = tileMaxX = tileMinY = tileMaxY = 0f;
        targetMinX = targetMaxX = targetMinY = targetMaxY = 0f;
        slotMinX = slotMaxX = slotMinY = slotMaxY = 0f;
        minX = maxX = minY = maxY = 0f;

        autoFitScale = 1f;
        currentZoom = 1f;
        targetZoom = 1f;
        contentCenter = Vector2.zero;
        safeCenterOffset = ComputeSafeCenterOffset(boardSafeMargins);
        panOffset = Vector2.zero;
        targetPan = safeCenterOffset;
        shakeOffset = Vector2.zero;
        LastPlacedTilePos = Vector2.zero;
        userHasPannedOrZoomed = false;
        isDragging = false;
        isPinching = false;

        if (boardContent != null)
        {
            boardContent.anchoredPosition = safeCenterOffset;
            boardContent.localScale = Vector3.one;
        }
    }

    public void CenterForShuffle()
    {
        Vector2 safeCenter = ComputeSafeCenterOffset(boardSafeMargins);
        safeCenterOffset = safeCenter;
        contentCenter = Vector2.zero;
        autoFitScale = 1f;
        targetZoom = 1f;
        currentZoom = 1f;
        panOffset = Vector2.zero;
        targetPan = safeCenter;
        userHasPannedOrZoomed = false;
        isDragging = false;
        isPinching = false;
        if (boardContent != null)
        {
            boardContent.localScale = Vector3.one;
            boardContent.anchoredPosition = safeCenter;
        }
    }

    public void CancelShuffle()
    {
        IsShuffling = false;
        foreach (GameObject go in shuffleTiles)
        {
            if (go != null) Destroy(go);
        }
        shuffleTiles.Clear();
    }

    /// <summary>
    /// Runs a 28-tile face-down "washing the dominoes" table shuffle & mix animation
    /// synced to the shuffle audio clip duration, then gathers and deals tiles to each player seat.
    /// </summary>
    public IEnumerator PlayTableShuffleAndDealCoroutine(float audioDurationSeconds, int playerCount, Action<string> onStatusUpdate = null)
    {
        ClearBoard();
        IsShuffling = true;
        CenterForShuffle();

        yield return PlayShuffleAndDealOnLayerCoroutine(tilesLayer, audioDurationSeconds, playerCount, shuffleTiles, onStatusUpdate);
        IsShuffling = false;
    }

    /// <summary>
    /// Runs a smooth, frame-rate-independent two-stage shuffle & deal presentation on this board view:
    /// Stage 1: Shuffle & Mix (~1.8s), Stage 2: Deal Tiles (~1.2s), with zero per-frame layout or Canvas hierarchy rebuilds.
    /// </summary>
    public IEnumerator PlayTwoStageShuffleAndDealCoroutine(
        float shuffleStageDurationSeconds,
        float dealStageDurationSeconds,
        int playerCount,
        Action<string> onStatusUpdate = null,
        Action onStage2DealStarted = null,
        Action onDealTileTick = null)
    {
        ClearBoard();
        IsShuffling = true;
        CenterForShuffle();

        yield return PlayTwoStageShuffleAndDealOnLayerCoroutine(
            tilesLayer,
            shuffleStageDurationSeconds,
            dealStageDurationSeconds,
            playerCount,
            shuffleTiles,
            onStatusUpdate,
            onStage2DealStarted,
            onDealTileTick);

        IsShuffling = false;
    }

    /// <summary>
    /// Shared 28-tile table wash & deal animation usable on both the offline RoatanBoardView
    /// and the online match board layer.
    /// </summary>
    public static IEnumerator PlayShuffleAndDealOnLayerCoroutine(
        RectTransform targetLayer,
        float audioDurationSeconds,
        int playerCount,
        List<GameObject> spawnedTracker,
        Action<string> onStatusUpdate = null,
        float minDurationSeconds = 4.0f)
    {
        float clampedMin = Mathf.Clamp(minDurationSeconds, 1.0f, 4.0f);
        float clampedTotal = Mathf.Clamp(audioDurationSeconds > 0.1f ? audioDurationSeconds : 5.0f, clampedMin, 6.5f);
        float dealDur = clampedTotal < 2.5f ? 0.72f : 1.15f;
        float shuffleDur = Mathf.Max(0.95f, clampedTotal - dealDur);

        yield return PlayTwoStageShuffleAndDealOnLayerCoroutine(
            targetLayer,
            shuffleDur,
            dealDur,
            playerCount,
            spawnedTracker,
            onStatusUpdate);
    }

    /// <summary>
    /// Smooth, frame-rate-independent two-stage 28-tile wash and deal animation.
    /// Avoids per-frame sibling reordering and layout rebuilds so mobile frame pacing stays silky smooth.
    /// </summary>
    public static IEnumerator PlayTwoStageShuffleAndDealOnLayerCoroutine(
        RectTransform targetLayer,
        float shuffleStageDurationSeconds,
        float dealStageDurationSeconds,
        int playerCount,
        List<GameObject> spawnedTracker,
        Action<string> onStatusUpdate = null,
        Action onStage2DealStarted = null,
        Action onDealTileTick = null)
    {
        if (targetLayer == null) yield break;

        if (spawnedTracker != null)
        {
            foreach (GameObject old in spawnedTracker)
            {
                if (old != null) Destroy(old);
            }
            spawnedTracker.Clear();
        }

        const int totalTiles = 28;
        float stage1Dur = Mathf.Clamp(shuffleStageDurationSeconds > 0.05f ? shuffleStageDurationSeconds : 1.8f, 0.50f, 5.5f);
        float stage2Dur = Mathf.Clamp(dealStageDurationSeconds > 0.05f ? dealStageDurationSeconds : 1.2f, 0.35f, 2.5f);
        float scatterDur = Mathf.Clamp(stage1Dur * 0.16f, 0.14f, 0.30f);
        float mixDur = Mathf.Max(0.32f, stage1Dur - scatterDur);

        RectTransform[] rects = new RectTransform[totalTiles];
        CanvasGroup[] groups = new CanvasGroup[totalTiles];
        Vector2[] startOffsets = new Vector2[totalTiles];
        float[] radiusX = new float[totalTiles];
        float[] radiusY = new float[totalTiles];
        float[] freqX = new float[totalTiles];
        float[] freqY = new float[totalTiles];
        float[] phase = new float[totalTiles];
        float[] baseAngles = new float[totalTiles];
        float[] spinSpeed = new float[totalTiles];

        System.Random rng = new System.Random(System.Environment.TickCount ^ 9731);
        Sprite backSprite = RoatanVisualAssets.DominoBackSprite;
        Color shadowColor = new Color(0f, 0f, 0f, 0.32f);

        for (int i = 0; i < totalTiles; i++)
        {
            GameObject tileObj = new GameObject($"ShuffleTile_{i}");
            tileObj.transform.SetParent(targetLayer, false);
            RectTransform rt = tileObj.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(54f, 108f);

            CanvasGroup cg = tileObj.AddComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.interactable = false;
            cg.blocksRaycasts = false;

            GameObject shObj = new GameObject("Shadow");
            shObj.transform.SetParent(tileObj.transform, false);
            RectTransform shRt = shObj.AddComponent<RectTransform>();
            shRt.anchorMin = Vector2.zero;
            shRt.anchorMax = Vector2.one;
            shRt.offsetMin = new Vector2(4f, -6f);
            shRt.offsetMax = new Vector2(4f, -6f);
            Image shImg = shObj.AddComponent<Image>();
            shImg.sprite = backSprite;
            shImg.color = shadowColor;
            shImg.raycastTarget = false;

            GameObject faceObj = new GameObject("Back");
            faceObj.transform.SetParent(tileObj.transform, false);
            RectTransform fRt = faceObj.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            Image fImg = faceObj.AddComponent<Image>();
            fImg.sprite = backSprite;
            fImg.color = Color.white;
            fImg.raycastTarget = false;

            float angle = (i / (float)totalTiles) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.45f;
            float ringDist = 48f + (float)rng.NextDouble() * 140f;
            startOffsets[i] = new Vector2(Mathf.Cos(angle) * ringDist * 1.12f, Mathf.Sin(angle) * ringDist * 0.85f);

            radiusX[i] = 86f + (float)rng.NextDouble() * 142f;
            radiusY[i] = 66f + (float)rng.NextDouble() * 118f;
            freqX[i] = 1.65f + (float)rng.NextDouble() * 1.30f;
            freqY[i] = 2.15f + (float)rng.NextDouble() * 1.40f;
            phase[i] = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            baseAngles[i] = (float)(rng.NextDouble() * 360.0);
            spinSpeed[i] = (rng.Next(2) == 0 ? 1f : -1f) * (55f + (float)rng.NextDouble() * 120f);

            rt.anchoredPosition = startOffsets[i] * 0.24f;
            rt.localRotation = Quaternion.Euler(0f, 0f, baseAngles[i]);
            rt.localScale = new Vector3(0.66f, 0.66f, 1f);

            rects[i] = rt;
            groups[i] = cg;
            spawnedTracker?.Add(tileObj);
        }

        // ==================== STAGE 1: SHUFFLE & MIX ====================
        onStatusUpdate?.Invoke("Shuffling tiles...");

        // 1a. Scatter 28 face-down tiles into a loose center cluster
        float t = 0f;
        while (t < scatterDur)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float p = Mathf.Clamp01(t / scatterDur);
            float inv = 1f - p;
            float ease = 1f - inv * inv * inv;
            float sc = Mathf.Lerp(0.66f, 1.0f, ease);
            Vector3 scaleVec = new Vector3(sc, sc, 1f);

            for (int i = 0; i < totalTiles; i++)
            {
                if (rects[i] == null) yield break;
                rects[i].anchoredPosition = Vector2.LerpUnclamped(startOffsets[i] * 0.24f, startOffsets[i], ease);
                rects[i].localScale = scaleVec;
            }
            yield return null;
        }

        // 1b. "Washing the dominoes" — circular figure-eight & jostling mixing motion (no SetAsLastSibling churn)
        t = 0f;
        Vector2[] lastMixPos = new Vector2[totalTiles];
        float[] lastMixRot = new float[totalTiles];

        while (t < mixDur)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            t += dt;

            float rampIn = Mathf.Clamp01(t / 0.28f);
            rampIn = rampIn * rampIn * (3f - 2f * rampIn);
            float rampOut = Mathf.Clamp01((mixDur - t) / 0.34f);
            rampOut = rampOut * rampOut * (3f - 2f * rampOut);
            float swirlAmp = rampIn * (0.30f + 0.70f * rampOut);

            float globalSwirlX = Mathf.Sin(t * 2.6f) * 38f * swirlAmp;
            float globalSwirlY = Mathf.Sin(t * 5.2f) * 24f * swirlAmp;

            for (int i = 0; i < totalTiles; i++)
            {
                if (rects[i] == null) yield break;

                float lx = Mathf.Sin(t * freqX[i] + phase[i]) * radiusX[i];
                float ly = Mathf.Sin(t * freqY[i] + phase[i] * 1.37f) * radiusY[i];
                float orbitAngle = t * ((i & 1) == 0 ? 1.85f : -1.65f) + phase[i];
                float ox = Mathf.Cos(orbitAngle) * 42f;
                float oy = Mathf.Sin(orbitAngle) * 34f;

                Vector2 targetPos = new Vector2(
                    (lx * 0.72f + ox) * swirlAmp + globalSwirlX,
                    (ly * 0.72f + oy) * swirlAmp + globalSwirlY);

                Vector2 blended = Vector2.LerpUnclamped(startOffsets[i], targetPos, rampIn);
                rects[i].anchoredPosition = blended;
                lastMixPos[i] = blended;

                float rot = baseAngles[i] + t * spinSpeed[i] * (0.45f + 0.55f * rampOut)
                          + Mathf.Sin(t * 10.5f + phase[i]) * 7f * swirlAmp;
                rects[i].localRotation = Quaternion.Euler(0f, 0f, rot);
                lastMixRot[i] = rot;
            }

            yield return null;
        }

        // ==================== STAGE 2: DEAL TILES ====================
        onStatusUpdate?.Invoke("Dealing hands...");
        onStage2DealStarted?.Invoke();

        Vector2[] seatTargets;
        if (playerCount == 2)
        {
            seatTargets = new[] { new Vector2(0f, -520f), new Vector2(0f, 440f) };
        }
        else if (playerCount == 3)
        {
            seatTargets = new[] { new Vector2(0f, -520f), new Vector2(-400f, 240f), new Vector2(400f, 240f) };
        }
        else
        {
            seatTargets = new[] { new Vector2(0f, -520f), new Vector2(-410f, 140f), new Vector2(0f, 440f), new Vector2(410f, 140f) };
        }

        Vector2[] gatherPos = new Vector2[totalTiles];
        float[] gatherRot = new float[totalTiles];
        for (int i = 0; i < totalTiles; i++)
        {
            gatherPos[i] = lastMixPos[i] * 0.36f;
            gatherRot[i] = Mathf.LerpAngle(lastMixRot[i], 0f, 0.45f);
        }

        // 2a. Brief smooth gather into a center stack
        float gatherDur = Mathf.Clamp(stage2Dur * 0.20f, 0.14f, 0.24f);
        t = 0f;
        while (t < gatherDur)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float p = Mathf.Clamp01(t / gatherDur);
            float ease = p * p * (3f - 2f * p);
            for (int i = 0; i < totalTiles; i++)
            {
                if (rects[i] == null) yield break;
                rects[i].anchoredPosition = Vector2.LerpUnclamped(lastMixPos[i], gatherPos[i], ease);
                rects[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(lastMixRot[i], gatherRot[i], ease));
            }
            yield return null;
        }

        // 2b. Smooth curved staggered deal out to every seat
        float flyDur = Mathf.Max(0.24f, stage2Dur - gatherDur);
        float staggerSpan = flyDur * 0.48f;
        float tileFlightDur = Mathf.Max(0.16f, flyDur - staggerSpan);
        float tickInterval = Mathf.Max(0.14f, staggerSpan / 4.5f);
        float nextDealTickTime = 0.06f;
        int dealTicksFired = 0;

        t = 0f;
        while (t < flyDur)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (onDealTileTick != null && dealTicksFired < 5 && t >= nextDealTickTime)
            {
                dealTicksFired++;
                nextDealTickTime += tickInterval;
                onDealTileTick.Invoke();
            }

            for (int i = 0; i < totalTiles; i++)
            {
                if (rects[i] == null) yield break;
                float delay = (i / (float)totalTiles) * staggerSpan;
                float localP = Mathf.Clamp01((t - delay) / tileFlightDur);
                if (localP <= 0f) continue;

                float inv = 1f - localP;
                float ease = 1f - inv * inv * inv;

                Vector2 start = gatherPos[i];
                Vector2 dest = seatTargets[i % seatTargets.Length];
                Vector2 delta = dest - start;
                Vector2 perp = new Vector2(-delta.y, delta.x).normalized;
                float arcHeight = ((i & 1) == 0 ? 1f : -1f) * 34f * Mathf.Sin(localP * Mathf.PI);

                rects[i].anchoredPosition = Vector2.LerpUnclamped(start, dest, ease) + perp * arcHeight;
                float sc = Mathf.Lerp(1.0f, 0.48f, ease);
                rects[i].localScale = new Vector3(sc, sc, 1f);
                rects[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(gatherRot[i], 0f, ease));

                if (groups[i] != null)
                {
                    groups[i].alpha = 1f - Mathf.Clamp01((localP - 0.62f) / 0.38f);
                }
            }
            yield return null;
        }

        for (int i = 0; i < totalTiles; i++)
        {
            if (rects[i] != null) Destroy(rects[i].gameObject);
        }
        spawnedTracker?.Clear();
    }

    public void RebuildFromEngine(RoatanMatchEngine engine, bool animateLastTile, bool slammedLastTile = false)
    {
        foreach (GameObject go in spawnedTiles) Destroy(go);
        spawnedTiles.Clear();
        ClearSlotsInternal(recomputeCamera: false);
        hasTileBounds = false;
        hasTargetBounds = false;
        hasSlotBounds = false;
        hasCombinedBounds = false;
        tileMinX = tileMaxX = tileMinY = tileMaxY = 0f;
        minX = maxX = minY = maxY = 0f;

        if (engine == null || engine.CenterTile == null) return;

        // Place Center Tile
        RoatanMatchEngine.PlacedTile center = engine.CenterTile;
        bool centerIsDouble = center.IsDouble;
        float centerRot = centerIsDouble ? 0f : -90f; // Side1 (LeftEnd) faces -X, Side2 (RightEnd) faces +X
        Sprite centerSprite = RoatanVisualAssets.GetDominoSprite(center.Domino.Side2, center.Domino.Side1);

        bool animateCenter = animateLastTile && engine.LeftChain.Count == 0 && engine.RightChain.Count == 0;
        if (animateCenter) LastPlacedTilePos = Vector2.zero;
        SpawnBoardTile(centerSprite, Vector2.zero, centerRot, animateCenter, slammedLastTile && animateCenter);

        float centerHalfX = centerIsDouble ? TileW * 0.5f : TileH * 0.5f;
        float centerHalfY = centerIsDouble ? TileH * 0.5f : TileW * 0.5f;
        ExpandBounds(Vector2.zero, centerHalfX, centerHalfY);

        // Initialize arms
        leftTipPos = Vector2.zero;
        leftTipDir = Vector2.left;
        leftTipHalfExtent = centerHalfX;
        leftTipIsDouble = centerIsDouble;

        rightTipPos = Vector2.zero;
        rightTipDir = Vector2.right;
        rightTipHalfExtent = centerHalfX;
        rightTipIsDouble = centerIsDouble;

        // Determine which arm received the very last tile
        BoardEnd lastPlayedEnd = BoardEnd.Center;
        if (engine.LeftChain.Count > 0 || engine.RightChain.Count > 0)
        {
            if (engine.PlayedDominoes.Count > 1)
            {
                var lastDom = engine.PlayedDominoes[engine.PlayedDominoes.Count - 1];
                if (engine.LeftChain.Count > 0)
                {
                    var lt = engine.LeftChain[engine.LeftChain.Count - 1].Domino;
                    if ((lt.Side1 == lastDom.Side1 && lt.Side2 == lastDom.Side2) || (lt.Side1 == lastDom.Side2 && lt.Side2 == lastDom.Side1))
                    {
                        lastPlayedEnd = BoardEnd.Left;
                    }
                }
                if (lastPlayedEnd == BoardEnd.Center && engine.RightChain.Count > 0)
                {
                    lastPlayedEnd = BoardEnd.Right;
                }
            }
        }

        // Lay out Left Arm (snakes DOWNWARD when wrapping near edges -> never collides with Right arm)
        for (int i = 0; i < engine.LeftChain.Count; i++)
        {
            RoatanMatchEngine.PlacedTile tile = engine.LeftChain[i];
            bool isLast = animateLastTile && lastPlayedEnd == BoardEnd.Left && i == engine.LeftChain.Count - 1;
            PlaceTileAlongArm(tile, isUpperArm: false, ref leftTipPos, ref leftTipDir, ref leftTipHalfExtent, ref leftTipIsDouble, isLast, slammedLastTile && isLast);
        }

        // Lay out Right Arm (snakes UPWARD when wrapping near edges -> never collides with Left arm)
        for (int i = 0; i < engine.RightChain.Count; i++)
        {
            RoatanMatchEngine.PlacedTile tile = engine.RightChain[i];
            bool isLast = animateLastTile && lastPlayedEnd == BoardEnd.Right && i == engine.RightChain.Count - 1;
            PlaceTileAlongArm(tile, isUpperArm: true, ref rightTipPos, ref rightTipDir, ref rightTipHalfExtent, ref rightTipIsDouble, isLast, slammedLastTile && isLast);
        }

        if (!userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    // ==================== SHARED ONLINE BOARD RENDERING & BOUNDS ====================

    /// <summary>
    /// Converts a server-authoritative MoveDto (60x60 grid cell + Orientation) into local board
    /// coordinates, Z rotation, and half-extents matching offline TileW x TileH visual fidelity.
    /// </summary>
    public static void ComputeOnlineMoveTransform(
        MoveDto move,
        out Vector2 pos,
        out float rotZ,
        out float halfW,
        out float halfH)
    {
        pos = new Vector2((move.Col - 30) * OnlineGridCellSize, (30 - move.Row) * OnlineGridCellSize);
        rotZ = 0f;
        bool isHorizontal = false;

        switch (move.Orientation)
        {
            case Orientation.HorizontalRight:
                pos.x += OnlineGridCellSize * 0.5f;
                rotZ = -90f;
                isHorizontal = true;
                break;
            case Orientation.HorizontalLeft:
                pos.x -= OnlineGridCellSize * 0.5f;
                rotZ = 90f;
                isHorizontal = true;
                break;
            case Orientation.VerticalUp:
                pos.y += OnlineGridCellSize * 0.5f;
                rotZ = 0f;
                isHorizontal = false;
                break;
            case Orientation.VerticalDown:
                pos.y -= OnlineGridCellSize * 0.5f;
                rotZ = 180f;
                isHorizontal = false;
                break;
            case Orientation.PerpendicularHorizontalFromBottom:
            case Orientation.PerpendicularHorizontalFromTop:
                rotZ = 90f;
                isHorizontal = true;
                break;
            case Orientation.PerpendicularVerticalFromLeft:
            case Orientation.PerpendicularVerticalFromRight:
                rotZ = 0f;
                isHorizontal = false;
                break;
        }

        halfW = isHorizontal ? TileH * 0.5f : TileW * 0.5f;
        halfH = isHorizontal ? TileW * 0.5f : TileH * 0.5f;
    }

    public void AddOnlineTile(MoveDto move, int innerPip, int outerPip, bool animate = true, bool recenterOnPlace = true, bool slammed = false)
    {
        if (move == null || tilesLayer == null) return;

        ComputeOnlineMoveTransform(move, out Vector2 pos, out float rotZ, out float halfW, out float halfH);
        if (animate) LastPlacedTilePos = pos;

        Sprite sprite = RoatanVisualAssets.GetDominoSprite(outerPip, innerPip);
        SpawnBoardTile(sprite, pos, rotZ, animate, slammed: slammed);
        ExpandBounds(pos, halfW, halfH);

        if (recenterOnPlace)
        {
            OnNewTilesPlaced(snapImmediately: false);
        }
        else if (!userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    public void OnNewTilesPlaced(bool snapImmediately = false)
    {
        SyncCombinedBounds();
        if (IsUserDragging && !snapImmediately)
        {
            RefreshAutoFitMetricsOnly();
            return;
        }

        userHasPannedOrZoomed = false;
        panOffset = Vector2.zero;
        AutoFitCamera();

        if (snapImmediately && boardContent != null)
        {
            currentZoom = targetZoom;
            boardContent.localScale = Vector3.one * currentZoom;
            boardContent.anchoredPosition = targetPan + shakeOffset;
        }
    }

    public void SetOpenEndTargetMoves(IEnumerable<MoveDto> candidateMoves, bool allowAutoFit = true)
    {
        hasTargetBounds = false;
        targetMinX = targetMaxX = targetMinY = targetMaxY = 0f;

        if (candidateMoves != null)
        {
            foreach (MoveDto move in candidateMoves)
            {
                if (move == null) continue;
                ComputeOnlineMoveTransform(move, out Vector2 pos, out _, out float halfW, out float halfH);
                ExpandTargetBounds(pos, halfW + 7f, halfH + 7f);
            }
        }

        SyncCombinedBounds();

        if (allowAutoFit && !userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    private sealed class OnlineEndGroup
    {
        public int Row;
        public int Col;
        public Vector2 AnchorPos;
        public MoveDto HorizontalMove;
        public MoveDto VerticalMove;
    }

    public static bool IsHorizontalOrientation(Orientation orientation)
    {
        return orientation == Orientation.HorizontalLeft ||
               orientation == Orientation.HorizontalRight ||
               orientation == Orientation.PerpendicularHorizontalFromBottom ||
               orientation == Orientation.PerpendicularHorizontalFromTop;
    }

    private static MoveDto PickPreferredHorizontalMove(List<MoveDto> candidates, int col)
    {
        MoveDto best = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            MoveDto m = candidates[i];
            if (!IsHorizontalOrientation(m.Orientation)) continue;

            int score = 0;
            if (m.Orientation == Orientation.PerpendicularHorizontalFromBottom ||
                m.Orientation == Orientation.PerpendicularHorizontalFromTop)
            {
                score = 100;
            }
            else if (col >= 30 && m.Orientation == Orientation.HorizontalLeft)
            {
                score = 20;
            }
            else if (col < 30 && m.Orientation == Orientation.HorizontalRight)
            {
                score = 20;
            }
            else
            {
                score = 10;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = m;
            }
        }
        return best;
    }

    private static MoveDto PickPreferredVerticalMove(List<MoveDto> candidates, int row, int col)
    {
        MoveDto best = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            MoveDto m = candidates[i];
            if (IsHorizontalOrientation(m.Orientation)) continue;

            int score = 0;
            if (m.Orientation == Orientation.PerpendicularVerticalFromLeft ||
                m.Orientation == Orientation.PerpendicularVerticalFromRight)
            {
                score = 100;
            }
            else if (m.BranchSide.HasValue)
            {
                bool preferUp = m.BranchSide.Value != 0;
                score = (preferUp && m.Orientation == Orientation.VerticalUp) ||
                        (!preferUp && m.Orientation == Orientation.VerticalDown)
                    ? 30 : 10;
            }
            else if (row > 30 && m.Orientation == Orientation.VerticalUp)
            {
                score = 25;
            }
            else if (row < 30 && m.Orientation == Orientation.VerticalDown)
            {
                score = 25;
            }
            else if (col >= 30 && m.Orientation == Orientation.VerticalUp)
            {
                score = 20;
            }
            else if (col < 30 && m.Orientation == Orientation.VerticalDown)
            {
                score = 20;
            }
            else
            {
                score = 10;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = m;
            }
        }
        return best;
    }

    private static void ResolveOnlineMovePips(
        MoveDto move,
        Func<MoveDto, (int innerPip, int outerPip)> pipResolver,
        out int innerPip,
        out int outerPip)
    {
        if (pipResolver != null)
        {
            var resolved = pipResolver(move);
            innerPip = resolved.innerPip;
            outerPip = resolved.outerPip;
            return;
        }

        if (move.InnerPip.HasValue && move.OuterPip.HasValue)
        {
            innerPip = move.InnerPip.Value;
            outerPip = move.OuterPip.Value;
            return;
        }

        if (move.Domino != null)
        {
            innerPip = move.Domino.Side1;
            outerPip = move.Domino.Side2;
            return;
        }

        innerPip = 0;
        outerPip = 0;
    }

    public void ShowOnlineMoveSlots(
        IReadOnlyList<MoveDto> moves,
        Action<MoveDto> onSlotClicked,
        Func<MoveDto, (int innerPip, int outerPip)> pipResolver = null)
    {
        bool hadActiveEnd = hasActiveOnlineEndKey && IsOrientationPickerOpen;
        int prevRow = activeOnlineEndRow;
        int prevCol = activeOnlineEndCol;

        ClearSlotsInternal(recomputeCamera: false, resetActiveEndTracking: false);
        if (moves == null || moves.Count == 0 || slotsLayer == null)
        {
            hasActiveOnlineEndKey = false;
            HideOrientationPicker();
            SyncCombinedBounds();
            if (!userHasPannedOrZoomed && !IsUserDragging)
            {
                AutoFitCamera();
            }
            return;
        }

        // Group candidate moves by open chain end (Row, Col) so we NEVER render overlapping + crosshairs
        Dictionary<long, List<MoveDto>> groupedByEnd = new Dictionary<long, List<MoveDto>>();
        List<long> endOrder = new List<long>();
        for (int i = 0; i < moves.Count; i++)
        {
            MoveDto move = moves[i];
            if (move == null) continue;
            long key = ((long)move.Row << 16) | (uint)(move.Col & 0xFFFF);
            if (!groupedByEnd.TryGetValue(key, out List<MoveDto> bucket))
            {
                bucket = new List<MoveDto>();
                groupedByEnd[key] = bucket;
                endOrder.Add(key);
            }
            bucket.Add(move);
        }

        List<OnlineEndGroup> endGroups = new List<OnlineEndGroup>(endOrder.Count);
        for (int i = 0; i < endOrder.Count; i++)
        {
            List<MoveDto> bucket = groupedByEnd[endOrder[i]];
            MoveDto first = bucket[0];
            OnlineEndGroup group = new OnlineEndGroup
            {
                Row = first.Row,
                Col = first.Col,
                AnchorPos = new Vector2((first.Col - 30) * OnlineGridCellSize, (30 - first.Row) * OnlineGridCellSize),
                HorizontalMove = PickPreferredHorizontalMove(bucket, first.Col),
                VerticalMove = PickPreferredVerticalMove(bucket, first.Row, first.Col)
            };
            endGroups.Add(group);
        }

        OnlineEndGroup autoOpenGroup = null;
        for (int i = 0; i < endGroups.Count; i++)
        {
            OnlineEndGroup group = endGroups[i];
            OnlineEndGroup capturedGroup = group;

            SpawnOpenEndBeacon($"OnlineEnd_{group.Row}_{group.Col}", group.AnchorPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (capturedGroup.HorizontalMove != null && capturedGroup.VerticalMove != null)
                {
                    OpenOnlineOrientationPicker(capturedGroup, onSlotClicked, pipResolver);
                }
                else
                {
                    MoveDto onlyMove = capturedGroup.HorizontalMove ?? capturedGroup.VerticalMove;
                    if (onlyMove != null)
                    {
                        HideOrientationPicker();
                        onSlotClicked?.Invoke(onlyMove);
                    }
                }
            });

            ExpandSlotBounds(group.AnchorPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);

            if (hadActiveEnd && group.Row == prevRow && group.Col == prevCol)
            {
                autoOpenGroup = group;
            }
        }

        if (endGroups.Count == 1)
        {
            autoOpenGroup = endGroups[0];
        }

        if (autoOpenGroup != null)
        {
            OpenOnlineOrientationPicker(autoOpenGroup, onSlotClicked, pipResolver);
        }
        else
        {
            hasActiveOnlineEndKey = false;
            HideOrientationPicker();
        }

        SyncCombinedBounds();
        if (!userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    private void OpenOnlineOrientationPicker(
        OnlineEndGroup group,
        Action<MoveDto> onSlotClicked,
        Func<MoveDto, (int innerPip, int outerPip)> pipResolver)
    {
        if (group == null) return;

        OrientationCardChoice? horizChoice = null;
        if (group.HorizontalMove != null)
        {
            MoveDto hMove = group.HorizontalMove;
            ComputeOnlineMoveTransform(hMove, out _, out float hRotZ, out _, out _);
            ResolveOnlineMovePips(hMove, pipResolver, out int hInner, out int hOuter);
            horizChoice = new OrientationCardChoice
            {
                InnerPip = hInner,
                OuterPip = hOuter,
                PreviewRotZ = hRotZ,
                OnSelect = () =>
                {
                    HideOrientationPicker();
                    onSlotClicked?.Invoke(hMove);
                }
            };
        }

        OrientationCardChoice? vertChoice = null;
        if (group.VerticalMove != null)
        {
            MoveDto vMove = group.VerticalMove;
            ComputeOnlineMoveTransform(vMove, out _, out float vRotZ, out _, out _);
            ResolveOnlineMovePips(vMove, pipResolver, out int vInner, out int vOuter);
            vertChoice = new OrientationCardChoice
            {
                InnerPip = vInner,
                OuterPip = vOuter,
                PreviewRotZ = vRotZ,
                OnSelect = () =>
                {
                    HideOrientationPicker();
                    onSlotClicked?.Invoke(vMove);
                }
            };
        }

        hasActiveOnlineEndKey = true;
        activeOnlineEndRow = group.Row;
        activeOnlineEndCol = group.Col;
        activeOfflineEnd = null;
        ShowOrientationPicker(group.AnchorPos, horizChoice, vertChoice);
    }

    public void PlaySlamImpact(Vector2 boardLocalPos, bool highImpact)
    {
        RoatanGameSettings.TriggerHapticFeedback(heavy: true);
        if (effectsLayer != null)
        {
            StartCoroutine(SpawnShockwaveAndDustCoroutine(boardLocalPos, highImpact));
        }

        TriggerBoardShake(highImpact ? 22f : 11f, highImpact ? 0.38f : 0.24f);
    }

    public void TriggerBoardShake(float amplitude, float duration)
    {
        if (shakeRoutine != null)
        {
            StopCoroutine(shakeRoutine);
        }
        shakeRoutine = StartCoroutine(ShakeBoardCoroutine(amplitude, duration));
    }

    private IEnumerator ShakeBoardCoroutine(float amplitude, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);
            float damp = (1f - p) * (1f - p);
            float angle = t * 62f;
            shakeOffset = new Vector2(
                Mathf.Sin(angle) * amplitude * damp,
                Mathf.Cos(angle * 1.35f) * amplitude * 0.72f * damp
            );
            yield return null;
        }
        shakeOffset = Vector2.zero;
        shakeRoutine = null;
    }

    private IEnumerator SpawnShockwaveAndDustCoroutine(Vector2 pos, bool highImpact)
    {
        // Primary shockwave ring
        GameObject ringObj = new GameObject("SlamShockwave");
        ringObj.transform.SetParent(effectsLayer, false);
        RectTransform ringRect = ringObj.AddComponent<RectTransform>();
        ringRect.anchoredPosition = pos;
        ringRect.sizeDelta = new Vector2(highImpact ? 190f : 145f, highImpact ? 190f : 145f);
        Image ringImg = ringObj.AddComponent<Image>();
        ringImg.sprite = RoatanVisualAssets.ShockwaveRingSprite;
        ringImg.color = highImpact ? new Color(1f, 0.86f, 0.34f, 0.95f) : new Color(1f, 0.96f, 0.85f, 0.85f);
        ringImg.raycastTarget = false;

        // Spawn 6 radial dust puffs under the slammed tile
        int puffCount = highImpact ? 8 : 6;
        RectTransform[] puffRects = new RectTransform[puffCount];
        Image[] puffImgs = new Image[puffCount];
        Vector2[] puffDirs = new Vector2[puffCount];

        for (int i = 0; i < puffCount; i++)
        {
            float rad = (i / (float)puffCount) * Mathf.PI * 2f + 0.25f;
            puffDirs[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

            GameObject puff = new GameObject("SlamDust");
            puff.transform.SetParent(effectsLayer, false);
            RectTransform pr = puff.AddComponent<RectTransform>();
            pr.anchoredPosition = pos + puffDirs[i] * 18f;
            float sz = highImpact ? 22f : 16f;
            pr.sizeDelta = new Vector2(sz, sz);
            Image pi = puff.AddComponent<Image>();
            pi.sprite = RoatanVisualAssets.CircleSprite;
            pi.color = new Color(0.95f, 0.90f, 0.76f, 0.65f);
            pi.raycastTarget = false;

            puffRects[i] = pr;
            puffImgs[i] = pi;
        }

        float t = 0f;
        float dur = highImpact ? 0.46f : 0.36f;
        float maxScale = highImpact ? 2.45f : 1.85f;
        float puffTravel = highImpact ? 95f : 68f;

        while (t < dur && ringRect != null)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / dur);
            float easeOut = 1f - (1f - p) * (1f - p);

            ringRect.localScale = Vector3.one * Mathf.Lerp(0.35f, maxScale, easeOut);
            Color rc = ringImg.color;
            rc.a = (1f - p) * (highImpact ? 0.95f : 0.82f);
            ringImg.color = rc;

            for (int i = 0; i < puffCount; i++)
            {
                if (puffRects[i] == null) continue;
                puffRects[i].anchoredPosition = pos + puffDirs[i] * Mathf.Lerp(18f, puffTravel, easeOut);
                puffRects[i].localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, p);
                Color pc = puffImgs[i].color;
                pc.a = (1f - p) * 0.65f;
                puffImgs[i].color = pc;
            }

            yield return null;
        }

        if (ringObj != null) Destroy(ringObj);
        for (int i = 0; i < puffCount; i++)
        {
            if (puffRects[i] != null) Destroy(puffRects[i].gameObject);
        }
    }

    public void ShowEndSlots(bool showLeft, bool showRight)
    {
        ShowOfflinePlacementChoices(domino: null, leftOpenPip: -1, rightOpenPip: -1, showLeft: showLeft, showRight: showRight);
    }

    public bool TryGetOfflineOrientationAvailability(
        BoardEnd end,
        DominoDto domino,
        out bool canHorizontal,
        out bool canVertical)
    {
        canHorizontal = false;
        canVertical = false;
        if (domino == null || (end != BoardEnd.Left && end != BoardEnd.Right)) return false;

        bool isDouble = domino.Side1 == domino.Side2;
        bool isUpperArm = end == BoardEnd.Right;
        Vector2 tipPos = isUpperArm ? rightTipPos : leftTipPos;
        Vector2 tipDir = isUpperArm ? rightTipDir : leftTipDir;
        float tipHalfExtent = isUpperArm ? rightTipHalfExtent : leftTipHalfExtent;
        bool tipIsDouble = isUpperArm ? rightTipIsDouble : leftTipIsDouble;
        float maxArmX = GetEffectiveMaxArmX();

        canHorizontal = TryComputeOfflinePlacement(
            isDouble, isUpperArm, DominoPlacementOrientation.Horizontal,
            tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
            out _, out _, out _, out _);

        canVertical = TryComputeOfflinePlacement(
            isDouble, isUpperArm, DominoPlacementOrientation.Vertical,
            tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
            out _, out _, out _, out _);

        return canHorizontal || canVertical;
    }

    public void ShowOfflinePlacementChoices(
        DominoDto domino,
        int leftOpenPip,
        int rightOpenPip,
        bool showLeft,
        bool showRight)
    {
        BoardEnd? prevOfflineEnd = IsOrientationPickerOpen ? activeOfflineEnd : null;
        ClearSlotsInternal(recomputeCamera: false, resetActiveEndTracking: false);

        if ((!showLeft && !showRight) || slotsLayer == null)
        {
            activeOfflineEnd = null;
            HideOrientationPicker();
            SyncCombinedBounds();
            if (!userHasPannedOrZoomed && !IsUserDragging)
            {
                AutoFitCamera();
            }
            return;
        }

        Vector2 leftBeaconPos = Vector2.zero;
        Vector2 rightBeaconPos = Vector2.zero;

        if (showLeft)
        {
            leftBeaconPos = ComputeOfflineBeaconAnchor(isUpperArm: false);
            SpawnOpenEndBeacon("OfflineEnd_Left", leftBeaconPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (domino == null)
                {
                    EndSlotClicked?.Invoke(BoardEnd.Left);
                    return;
                }
                OnOfflineBeaconTapped(BoardEnd.Left, domino, leftOpenPip, leftBeaconPos);
            });
            ExpandSlotBounds(leftBeaconPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);
        }

        if (showRight)
        {
            rightBeaconPos = ComputeOfflineBeaconAnchor(isUpperArm: true);
            SpawnOpenEndBeacon("OfflineEnd_Right", rightBeaconPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (domino == null)
                {
                    EndSlotClicked?.Invoke(BoardEnd.Right);
                    return;
                }
                OnOfflineBeaconTapped(BoardEnd.Right, domino, rightOpenPip, rightBeaconPos);
            });
            ExpandSlotBounds(rightBeaconPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);
        }

        if (domino != null)
        {
            if (showLeft && !showRight)
            {
                OpenOfflineOrientationPicker(BoardEnd.Left, domino, leftOpenPip, leftBeaconPos);
            }
            else if (showRight && !showLeft)
            {
                OpenOfflineOrientationPicker(BoardEnd.Right, domino, rightOpenPip, rightBeaconPos);
            }
            else if (prevOfflineEnd == BoardEnd.Left && showLeft)
            {
                OpenOfflineOrientationPicker(BoardEnd.Left, domino, leftOpenPip, leftBeaconPos);
            }
            else if (prevOfflineEnd == BoardEnd.Right && showRight)
            {
                OpenOfflineOrientationPicker(BoardEnd.Right, domino, rightOpenPip, rightBeaconPos);
            }
            else
            {
                activeOfflineEnd = null;
                HideOrientationPicker();
            }
        }
        else
        {
            activeOfflineEnd = null;
            HideOrientationPicker();
        }

        SyncCombinedBounds();
        if (!userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    private Vector2 ComputeOfflineBeaconAnchor(bool isUpperArm)
    {
        Vector2 tipPos = isUpperArm ? rightTipPos : leftTipPos;
        Vector2 tipDir = isUpperArm ? rightTipDir : leftTipDir;
        float tipHalfExtent = isUpperArm ? rightTipHalfExtent : leftTipHalfExtent;
        bool tipIsDouble = isUpperArm ? rightTipIsDouble : leftTipIsDouble;
        float maxArmX = GetEffectiveMaxArmX();

        ComputeNextPlacement(
            isDouble: false,
            isUpperArm: isUpperArm,
            chosenOrientation: DominoPlacementOrientation.Auto,
            tipPos: tipPos,
            tipDir: tipDir,
            tipHalfExtent: tipHalfExtent,
            tipIsDouble: tipIsDouble,
            maxArmX: maxArmX,
            out Vector2 nextPos,
            out _,
            out Vector2 outDir,
            out _);

        // Anchor right near the open connection side of the next cell so the beacon sits cleanly beside the chain tip
        return nextPos - outDir * (TileH * 0.24f);
    }

    private void OnOfflineBeaconTapped(BoardEnd end, DominoDto domino, int openPip, Vector2 anchorPos)
    {
        TryGetOfflineOrientationAvailability(end, domino, out bool canHoriz, out bool canVert);
        if (canHoriz && canVert)
        {
            OpenOfflineOrientationPicker(end, domino, openPip, anchorPos);
        }
        else if (canHoriz)
        {
            HideOrientationPicker();
            FireOfflineOrientationSelected(end, DominoPlacementOrientation.Horizontal);
        }
        else if (canVert)
        {
            HideOrientationPicker();
            FireOfflineOrientationSelected(end, DominoPlacementOrientation.Vertical);
        }
        else
        {
            HideOrientationPicker();
            FireOfflineOrientationSelected(end, DominoPlacementOrientation.Auto);
        }
    }

    private void OpenOfflineOrientationPicker(BoardEnd end, DominoDto domino, int openPip, Vector2 anchorPos)
    {
        if (domino == null) return;

        bool isDouble = domino.Side1 == domino.Side2;
        int innerPip = (domino.Side1 == openPip || domino.Side2 == openPip) ? openPip : domino.Side1;
        int outerPip = domino.Side1 == innerPip ? domino.Side2 : domino.Side1;

        bool isUpperArm = end == BoardEnd.Right;
        Vector2 tipPos = isUpperArm ? rightTipPos : leftTipPos;
        Vector2 tipDir = isUpperArm ? rightTipDir : leftTipDir;
        float tipHalfExtent = isUpperArm ? rightTipHalfExtent : leftTipHalfExtent;
        bool tipIsDouble = isUpperArm ? rightTipIsDouble : leftTipIsDouble;
        float maxArmX = GetEffectiveMaxArmX();

        OrientationCardChoice? horizChoice = null;
        if (TryComputeOfflinePlacement(
            isDouble, isUpperArm, DominoPlacementOrientation.Horizontal,
            tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
            out _, out float hRotZ, out _, out _))
        {
            BoardEnd capturedEnd = end;
            horizChoice = new OrientationCardChoice
            {
                InnerPip = innerPip,
                OuterPip = outerPip,
                PreviewRotZ = hRotZ,
                OnSelect = () =>
                {
                    HideOrientationPicker();
                    FireOfflineOrientationSelected(capturedEnd, DominoPlacementOrientation.Horizontal);
                }
            };
        }

        OrientationCardChoice? vertChoice = null;
        if (TryComputeOfflinePlacement(
            isDouble, isUpperArm, DominoPlacementOrientation.Vertical,
            tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
            out _, out float vRotZ, out _, out _))
        {
            BoardEnd capturedEnd = end;
            vertChoice = new OrientationCardChoice
            {
                InnerPip = innerPip,
                OuterPip = outerPip,
                PreviewRotZ = vRotZ,
                OnSelect = () =>
                {
                    HideOrientationPicker();
                    FireOfflineOrientationSelected(capturedEnd, DominoPlacementOrientation.Vertical);
                }
            };
        }

        hasActiveOnlineEndKey = false;
        activeOfflineEnd = end;
        ShowOrientationPicker(anchorPos, horizChoice, vertChoice);
    }

    private void FireOfflineOrientationSelected(BoardEnd end, DominoPlacementOrientation orientation)
    {
        if (EndOrientationSelected != null)
        {
            EndOrientationSelected.Invoke(end, orientation);
        }
        else
        {
            EndSlotClicked?.Invoke(end);
        }
    }

    public void DismissOrientationPicker()
    {
        hasActiveOnlineEndKey = false;
        activeOfflineEnd = null;
        HideOrientationPicker();
    }

    public void ClearSlots()
    {
        ClearSlotsInternal(recomputeCamera: true, resetActiveEndTracking: true);
    }

    private void ClearSlotsInternal(bool recomputeCamera, bool resetActiveEndTracking = true)
    {
        foreach (GameObject go in spawnedSlots)
        {
            if (go != null) Destroy(go);
        }
        spawnedSlots.Clear();

        if (resetActiveEndTracking)
        {
            hasActiveOnlineEndKey = false;
            activeOfflineEnd = null;
            HideOrientationPicker();
        }

        hasSlotBounds = false;
        slotMinX = slotMaxX = slotMinY = slotMaxY = 0f;
        SyncCombinedBounds();

        if (recomputeCamera)
        {
            if (!userHasPannedOrZoomed && !IsUserDragging)
            {
                AutoFitCamera();
            }
            else
            {
                RefreshAutoFitMetricsOnly();
            }
        }
    }

    public void SetSafeMargins(float left, float right, float top, float bottom)
    {
        boardSafeMargins = new BoardSafeMargins(
            Mathf.Max(0f, left),
            Mathf.Max(0f, right),
            Mathf.Max(0f, top),
            Mathf.Max(0f, bottom));

        safeCenterOffset = ComputeSafeCenterOffset(boardSafeMargins);

        if (!userHasPannedOrZoomed && !IsUserDragging)
        {
            AutoFitCamera();
        }
        else
        {
            RefreshAutoFitMetricsOnly();
        }
    }

    public void RecenterBoard()
    {
        RecenterBoard(playTapSound: false);
    }

    public void RecenterBoard(bool playTapSound)
    {
        isDragging = false;
        isPinching = false;
        userHasPannedOrZoomed = false;
        panOffset = Vector2.zero;
        AutoFitCamera();
        if (playTapSound)
        {
            RoatanSoundFX.Instance?.PlayTap();
        }
        BoardRecentered?.Invoke();
    }

    private float GetEffectiveMaxArmX()
    {
        if (viewportRect == null) return MaxArmX;
        float safeHalfW = (viewportRect.rect.width - boardSafeMargins.Left - boardSafeMargins.Right) * 0.5f;
        if (safeHalfW <= 160f) return MaxArmX;
        return Mathf.Clamp(safeHalfW - 44f, 230f, MaxArmX);
    }

    private void PlaceTileAlongArm(
        RoatanMatchEngine.PlacedTile tile,
        bool isUpperArm,
        ref Vector2 tipPos,
        ref Vector2 tipDir,
        ref float tipHalfExtent,
        ref bool tipIsDouble,
        bool animate,
        bool slammed)
    {
        Vector2 nextPos;
        float rot;
        Vector2 newDir;
        float newHalfExtent;

        ComputeNextPlacement(
            tile.IsDouble,
            isUpperArm,
            tile.ChosenOrientation,
            tipPos,
            tipDir,
            tipHalfExtent,
            tipIsDouble,
            GetEffectiveMaxArmX(),
            out nextPos,
            out rot,
            out newDir,
            out newHalfExtent);

        if (animate) LastPlacedTilePos = nextPos;

        // Top half of sprite is OuterPip (faces +dir), bottom half is InnerPip (faces -dir)
        Sprite sprite = RoatanVisualAssets.GetDominoSprite(tile.OuterPip, tile.InnerPip);
        SpawnBoardTile(sprite, nextPos, rot, animate, slammed);

        bool horizontalVisual = Mathf.Abs(Mathf.DeltaAngle(rot, 90f)) < 5f || Mathf.Abs(Mathf.DeltaAngle(rot, -90f)) < 5f;
        ExpandBounds(nextPos, horizontalVisual ? TileH * 0.5f : TileW * 0.5f, horizontalVisual ? TileW * 0.5f : TileH * 0.5f);

        tipPos = nextPos;
        tipDir = newDir;
        tipHalfExtent = newHalfExtent;
        tipIsDouble = tile.IsDouble;
    }

    private static bool TryComputeOfflinePlacement(
        bool isDouble,
        bool isUpperArm,
        DominoPlacementOrientation requestedOrientation,
        Vector2 tipPos,
        Vector2 tipDir,
        float tipHalfExtent,
        bool tipIsDouble,
        float maxArmX,
        out Vector2 nextPos,
        out float rotZ,
        out Vector2 outDir,
        out float outHalfExtent)
    {
        nextPos = Vector2.zero;
        rotZ = 0f;
        outDir = tipDir;
        outHalfExtent = TileH * 0.5f;

        Vector2 bendDir = isUpperArm ? Vector2.up : Vector2.down;
        bool movingHoriz = Mathf.Abs(tipDir.x) > 0.5f;
        bool atEdge = movingHoriz &&
                      ((tipDir.x > 0.5f && tipPos.x + tipHalfExtent + TileH > maxArmX) ||
                       (tipDir.x < -0.5f && tipPos.x - tipHalfExtent - TileH < -maxArmX));
        bool atVerticalLimit = !movingHoriz &&
                               Mathf.Abs(tipPos.y + bendDir.y * (tipHalfExtent + TileGap + TileH)) > OfflineMaxVerticalArmY;

        if (requestedOrientation == DominoPlacementOrientation.Horizontal)
        {
            if (isDouble)
            {
                // Doubles must lie perpendicular to the chain travel axis
                if (movingHoriz) return false;
                float myExtent = TileW * 0.5f;
                nextPos = tipPos + bendDir * (tipHalfExtent + TileGap + myExtent);
                rotZ = 90f;
                outDir = bendDir;
                outHalfExtent = myExtent;
                return true;
            }

            if (movingHoriz)
            {
                if (atEdge) return false;
                float myExtent = TileH * 0.5f;
                nextPos = tipPos + tipDir * (tipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(tipDir, isDouble: false);
                outDir = tipDir;
                outHalfExtent = myExtent;
                return true;
            }
            else
            {
                Vector2 inwardDir = tipPos.x >= 0f ? Vector2.left : Vector2.right;
                float myHorizHalf = TileH * 0.5f;
                if (tipIsDouble)
                {
                    nextPos = tipPos + inwardDir * (TileH * 0.5f + TileGap + myHorizHalf);
                }
                else
                {
                    float offsetY = Mathf.Max(0f, tipHalfExtent - TileW * 0.5f);
                    nextPos = tipPos + tipDir * offsetY + inwardDir * (TileW * 0.5f + TileGap + myHorizHalf);
                }
                rotZ = DirectionToRotation(inwardDir, isDouble: false);
                outDir = inwardDir;
                outHalfExtent = myHorizHalf;
                return true;
            }
        }

        if (requestedOrientation == DominoPlacementOrientation.Vertical)
        {
            if (isDouble)
            {
                // Doubles must lie perpendicular to the chain travel axis
                if (!movingHoriz) return false;
                float myExtent = TileW * 0.5f;
                nextPos = tipPos + tipDir * (tipHalfExtent + TileGap + myExtent);
                rotZ = 0f;
                outDir = tipDir;
                outHalfExtent = myExtent;
                return true;
            }

            if (movingHoriz)
            {
                float myVertHalf = TileH * 0.5f;
                if (tipIsDouble)
                {
                    nextPos = tipPos + bendDir * (TileH * 0.5f + TileGap + myVertHalf);
                }
                else
                {
                    float offsetAlongPrev = Mathf.Max(0f, tipHalfExtent - TileW * 0.5f);
                    nextPos = tipPos + tipDir * offsetAlongPrev + bendDir * (TileW * 0.5f + TileGap + myVertHalf);
                }
                rotZ = DirectionToRotation(bendDir, isDouble: false);
                outDir = bendDir;
                outHalfExtent = myVertHalf;
                return true;
            }
            else
            {
                if (atVerticalLimit) return false;
                float myExtent = TileH * 0.5f;
                nextPos = tipPos + bendDir * (tipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(bendDir, isDouble: false);
                outDir = bendDir;
                outHalfExtent = myExtent;
                return true;
            }
        }

        return false;
    }

    private static void ComputeNextPlacement(
        bool isDouble,
        bool isUpperArm,
        DominoPlacementOrientation chosenOrientation,
        Vector2 tipPos,
        Vector2 tipDir,
        float tipHalfExtent,
        bool tipIsDouble,
        float maxArmX,
        out Vector2 nextPos,
        out float rotZ,
        out Vector2 outDir,
        out float outHalfExtent)
    {
        if (chosenOrientation != DominoPlacementOrientation.Auto &&
            TryComputeOfflinePlacement(
                isDouble, isUpperArm, chosenOrientation,
                tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
                out nextPos, out rotZ, out outDir, out outHalfExtent))
        {
            return;
        }

        Vector2 bendDir = isUpperArm ? Vector2.up : Vector2.down;
        bool movingHoriz = Mathf.Abs(tipDir.x) > 0.5f;
        bool atEdge = movingHoriz &&
                      ((tipDir.x > 0.5f && tipPos.x + tipHalfExtent + TileH > maxArmX) ||
                       (tipDir.x < -0.5f && tipPos.x - tipHalfExtent - TileH < -maxArmX));

        if (isDouble)
        {
            DominoPlacementOrientation perp = movingHoriz
                ? DominoPlacementOrientation.Vertical
                : DominoPlacementOrientation.Horizontal;
            if (TryComputeOfflinePlacement(
                isDouble: true, isUpperArm, perp,
                tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
                out nextPos, out rotZ, out outDir, out outHalfExtent))
            {
                return;
            }
        }

        if (movingHoriz && atEdge)
        {
            TryComputeOfflinePlacement(
                isDouble: false, isUpperArm, DominoPlacementOrientation.Vertical,
                tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
                out nextPos, out rotZ, out outDir, out outHalfExtent);
            return;
        }

        if (!movingHoriz)
        {
            TryComputeOfflinePlacement(
                isDouble: false, isUpperArm, DominoPlacementOrientation.Horizontal,
                tipPos, tipDir, tipHalfExtent, tipIsDouble, maxArmX,
                out nextPos, out rotZ, out outDir, out outHalfExtent);
            return;
        }

        float myExtent = TileH * 0.5f;
        nextPos = tipPos + tipDir * (tipHalfExtent + TileGap + myExtent);
        rotZ = DirectionToRotation(tipDir, isDouble: false);
        outDir = tipDir;
        outHalfExtent = myExtent;
    }

    private static float DirectionToRotation(Vector2 dir, bool isDouble)
    {
        if (Mathf.Abs(dir.x) > 0.5f)
        {
            if (isDouble) return 0f;
            return dir.x > 0f ? -90f : 90f;
        }
        else
        {
            if (isDouble) return 90f;
            return dir.y > 0f ? 0f : 180f;
        }
    }

    private void SpawnBoardTile(Sprite sprite, Vector2 pos, float rotZ, bool animate, bool slammed)
    {
        GameObject tileObj = new GameObject("BoardTile");
        tileObj.transform.SetParent(tilesLayer, false);
        RectTransform rect = tileObj.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(TileW, TileH);
        rect.anchoredPosition = pos;
        rect.localRotation = Quaternion.Euler(0f, 0f, rotZ);

        GameObject shadowObj = new GameObject("Shadow");
        shadowObj.transform.SetParent(tileObj.transform, false);
        RectTransform shadowRect = shadowObj.AddComponent<RectTransform>();
        shadowRect.anchorMin = Vector2.zero;
        shadowRect.anchorMax = Vector2.one;
        shadowRect.offsetMin = new Vector2(4f, -6f);
        shadowRect.offsetMax = new Vector2(4f, -6f);
        Image shadowImg = shadowObj.AddComponent<Image>();
        shadowImg.sprite = sprite;
        shadowImg.color = new Color(0f, 0f, 0f, 0.34f);
        shadowImg.raycastTarget = false;

        GameObject faceObj = new GameObject("Face");
        faceObj.transform.SetParent(tileObj.transform, false);
        RectTransform faceRect = faceObj.AddComponent<RectTransform>();
        faceRect.anchorMin = Vector2.zero;
        faceRect.anchorMax = Vector2.one;
        faceRect.offsetMin = Vector2.zero;
        faceRect.offsetMax = Vector2.zero;
        Image faceImg = faceObj.AddComponent<Image>();
        faceImg.sprite = sprite;
        faceImg.raycastTarget = false;

        spawnedTiles.Add(tileObj);

        if (animate)
        {
            StartCoroutine(slammed ? AnimateTileSlam(rect) : AnimateTilePop(rect));
        }
    }

    private void SpawnOpenEndBeacon(string beaconName, Vector2 pos, Action onClick)
    {
        GameObject beaconObj = new GameObject(beaconName);
        beaconObj.transform.SetParent(slotsLayer, false);
        RectTransform rect = beaconObj.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(OpenEndBeaconSize, OpenEndBeaconSize);
        rect.anchoredPosition = pos;
        rect.localRotation = Quaternion.identity;

        Image img = beaconObj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.OpenEndBeaconSprite;
        img.color = Color.white;

        Button btn = beaconObj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());

        spawnedSlots.Add(beaconObj);
        StartCoroutine(PulseSlot(rect));
    }

    // ==================== DUAL LARGE PREVIEW CARD ORIENTATION PICKER ====================

    private void BuildOrientationPickerUI()
    {
        if (orientationOverlayLayer == null) return;

        orientationPickerRoot = new GameObject("DualOrientationPicker");
        orientationPickerRoot.transform.SetParent(orientationOverlayLayer, false);
        orientationPickerRect = orientationPickerRoot.AddComponent<RectTransform>();
        orientationPickerRect.anchorMin = new Vector2(0.5f, 0.5f);
        orientationPickerRect.anchorMax = new Vector2(0.5f, 0.5f);
        orientationPickerRect.pivot = new Vector2(0.5f, 0.5f);
        orientationPickerRect.sizeDelta = new Vector2(PickerHeaderWidth, PickerTotalHeight);
        orientationPickerCanvasGroup = orientationPickerRoot.AddComponent<CanvasGroup>();

        // 1. Header Pill ("Tap orientation to place")
        GameObject headerPill = new GameObject("HeaderPill");
        headerPill.transform.SetParent(orientationPickerRoot.transform, false);
        RectTransform headerRect = headerPill.AddComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0.5f, 1f);
        headerRect.anchorMax = new Vector2(0.5f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = Vector2.zero;
        headerRect.sizeDelta = new Vector2(PickerHeaderWidth, PickerHeaderHeight);

        Image headerBg = headerPill.AddComponent<Image>();
        headerBg.sprite = RoatanVisualAssets.OrientationPillSprite;
        headerBg.type = Image.Type.Sliced;
        headerBg.color = Color.white;
        headerBg.raycastTarget = false;

        GameObject headerTxtObj = new GameObject("HeaderText");
        headerTxtObj.transform.SetParent(headerPill.transform, false);
        RectTransform headerTxtRect = headerTxtObj.AddComponent<RectTransform>();
        headerTxtRect.anchorMin = Vector2.zero;
        headerTxtRect.anchorMax = Vector2.one;
        headerTxtRect.offsetMin = new Vector2(14f, 4f);
        headerTxtRect.offsetMax = new Vector2(-14f, -4f);

        TextMeshProUGUI headerLbl = headerTxtObj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) headerLbl.font = uiFont;
        headerLbl.text = "Tap orientation to place";
        headerLbl.fontSize = 23f;
        headerLbl.fontStyle = FontStyles.Bold;
        headerLbl.color = new Color(1f, 0.96f, 0.86f, 1f);
        headerLbl.alignment = TextAlignmentOptions.Center;
        headerLbl.enableWordWrapping = false;
        headerLbl.enableAutoSizing = true;
        headerLbl.fontSizeMin = 18f;
        headerLbl.fontSizeMax = 23f;
        headerLbl.raycastTarget = false;

        // 2. Left Preview Card ("HORIZONTAL")
        CreateOrientationPreviewColumn(
            "HorizontalCardColumn",
            "HORIZONTAL",
            out horizontalColumnObj,
            out horizontalColumnRect,
            out horizontalCardBtn,
            out horizontalGlowImg,
            out horizontalDominoShadowImg,
            out horizontalDominoImg,
            out horizontalDominoRect,
            () => onHorizontalCardClicked?.Invoke());

        // 3. Right Preview Card ("VERTICAL")
        CreateOrientationPreviewColumn(
            "VerticalCardColumn",
            "VERTICAL",
            out verticalColumnObj,
            out verticalColumnRect,
            out verticalCardBtn,
            out verticalGlowImg,
            out verticalDominoShadowImg,
            out verticalDominoImg,
            out verticalDominoRect,
            () => onVerticalCardClicked?.Invoke());

        orientationPickerRoot.SetActive(false);
    }

    private void CreateOrientationPreviewColumn(
        string columnName,
        string labelText,
        out GameObject columnObj,
        out RectTransform columnRect,
        out Button cardBtn,
        out Image glowImg,
        out Image dominoShadowImg,
        out Image dominoImg,
        out RectTransform dominoRect,
        Action onClick)
    {
        float columnHeight = PickerCardHeight + 10f + PickerLabelHeight;
        columnObj = new GameObject(columnName);
        columnObj.transform.SetParent(orientationPickerRoot.transform, false);
        columnRect = columnObj.AddComponent<RectTransform>();
        columnRect.anchorMin = new Vector2(0.5f, 0f);
        columnRect.anchorMax = new Vector2(0.5f, 0f);
        columnRect.pivot = new Vector2(0.5f, 0f);
        columnRect.sizeDelta = new Vector2(PickerCardWidth, columnHeight);
        columnRect.anchoredPosition = Vector2.zero;

        // Subtle gold outer glow halo behind the card
        GameObject glowObj = new GameObject("OuterGlow");
        glowObj.transform.SetParent(columnObj.transform, false);
        RectTransform glowRect = glowObj.AddComponent<RectTransform>();
        glowRect.anchorMin = new Vector2(0.5f, 1f);
        glowRect.anchorMax = new Vector2(0.5f, 1f);
        glowRect.pivot = new Vector2(0.5f, 1f);
        glowRect.anchoredPosition = new Vector2(0f, 14f);
        glowRect.sizeDelta = new Vector2(PickerCardWidth + 28f, PickerCardHeight + 28f);
        glowImg = glowObj.AddComponent<Image>();
        glowImg.sprite = RoatanVisualAssets.OrientationCardGlowSprite;
        glowImg.type = Image.Type.Sliced;
        glowImg.color = new Color(
            RoatanVisualAssets.OrientationGold.r,
            RoatanVisualAssets.OrientationGold.g,
            RoatanVisualAssets.OrientationGold.b,
            0.72f);
        glowImg.raycastTarget = false;

        // Touch-friendly dark-navy (#0D2238) rounded card with bright gold (#E8B931) border
        GameObject cardObj = new GameObject("PreviewCard");
        cardObj.transform.SetParent(columnObj.transform, false);
        RectTransform cardRect = cardObj.AddComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.5f, 1f);
        cardRect.anchorMax = new Vector2(0.5f, 1f);
        cardRect.pivot = new Vector2(0.5f, 1f);
        cardRect.anchoredPosition = Vector2.zero;
        cardRect.sizeDelta = new Vector2(PickerCardWidth, PickerCardHeight);

        Image cardBg = cardObj.AddComponent<Image>();
        cardBg.sprite = RoatanVisualAssets.OrientationCardFrameSprite;
        cardBg.type = Image.Type.Sliced;
        cardBg.color = Color.white;
        cardBg.raycastTarget = true;

        cardBtn = cardObj.AddComponent<Button>();
        cardBtn.targetGraphic = cardBg;
        ColorBlock colors = cardBtn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.06f, 1.04f, 0.98f, 1f);
        colors.pressedColor = new Color(0.88f, 0.84f, 0.72f, 1f);
        colors.selectedColor = Color.white;
        cardBtn.colors = colors;
        cardBtn.onClick.AddListener(() =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            onClick?.Invoke();
        });

        // Live preview sprite of the currently selected hand domino (rotated to match orientation)
        GameObject dominoHolder = new GameObject("DominoPreview");
        dominoHolder.transform.SetParent(cardObj.transform, false);
        dominoRect = dominoHolder.AddComponent<RectTransform>();
        dominoRect.anchorMin = new Vector2(0.5f, 0.5f);
        dominoRect.anchorMax = new Vector2(0.5f, 0.5f);
        dominoRect.pivot = new Vector2(0.5f, 0.5f);
        dominoRect.anchoredPosition = Vector2.zero;
        dominoRect.sizeDelta = new Vector2(58f, 116f);

        GameObject shadowObj = new GameObject("Shadow");
        shadowObj.transform.SetParent(dominoHolder.transform, false);
        RectTransform shadowRect = shadowObj.AddComponent<RectTransform>();
        shadowRect.anchorMin = Vector2.zero;
        shadowRect.anchorMax = Vector2.one;
        shadowRect.offsetMin = new Vector2(4f, -6f);
        shadowRect.offsetMax = new Vector2(4f, -6f);
        dominoShadowImg = shadowObj.AddComponent<Image>();
        dominoShadowImg.color = new Color(0f, 0f, 0f, 0.44f);
        dominoShadowImg.raycastTarget = false;

        GameObject faceObj = new GameObject("Face");
        faceObj.transform.SetParent(dominoHolder.transform, false);
        RectTransform faceRect = faceObj.AddComponent<RectTransform>();
        faceRect.anchorMin = Vector2.zero;
        faceRect.anchorMax = Vector2.one;
        faceRect.offsetMin = Vector2.zero;
        faceRect.offsetMax = Vector2.zero;
        dominoImg = faceObj.AddComponent<Image>();
        dominoImg.color = Color.white;
        dominoImg.raycastTarget = false;

        // Bold gold uppercase label directly underneath the card
        GameObject labelPillObj = new GameObject("LabelBacking");
        labelPillObj.transform.SetParent(columnObj.transform, false);
        RectTransform labelPillRect = labelPillObj.AddComponent<RectTransform>();
        labelPillRect.anchorMin = new Vector2(0.5f, 0f);
        labelPillRect.anchorMax = new Vector2(0.5f, 0f);
        labelPillRect.pivot = new Vector2(0.5f, 0f);
        labelPillRect.anchoredPosition = Vector2.zero;
        labelPillRect.sizeDelta = new Vector2(PickerCardWidth, PickerLabelHeight);

        Image labelPillBg = labelPillObj.AddComponent<Image>();
        labelPillBg.sprite = RoatanVisualAssets.RoundedCardSprite;
        labelPillBg.type = Image.Type.Sliced;
        labelPillBg.color = new Color(
            RoatanVisualAssets.OrientationCardNavy.r,
            RoatanVisualAssets.OrientationCardNavy.g,
            RoatanVisualAssets.OrientationCardNavy.b,
            0.88f);
        labelPillBg.raycastTarget = false;

        GameObject labelObj = new GameObject("LabelText");
        labelObj.transform.SetParent(labelPillObj.transform, false);
        RectTransform labelRect = labelObj.AddComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(4f, 0f);
        labelRect.offsetMax = new Vector2(-4f, 0f);

        TextMeshProUGUI lbl = labelObj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) lbl.font = uiFont;
        lbl.text = labelText;
        lbl.fontSize = 19f;
        lbl.fontStyle = FontStyles.Bold;
        lbl.color = RoatanVisualAssets.OrientationGold;
        lbl.alignment = TextAlignmentOptions.Center;
        lbl.enableWordWrapping = false;
        lbl.enableAutoSizing = true;
        lbl.fontSizeMin = 15f;
        lbl.fontSizeMax = 19f;
        lbl.raycastTarget = false;
    }

    private void ShowOrientationPicker(
        Vector2 anchorBoardPos,
        OrientationCardChoice? horizontalChoice,
        OrientationCardChoice? verticalChoice)
    {
        if (orientationPickerRoot == null) return;

        bool hasH = horizontalChoice.HasValue;
        bool hasV = verticalChoice.HasValue;
        if (!hasH && !hasV)
        {
            HideOrientationPicker();
            return;
        }

        bool wasAlreadyOpen = orientationPickerRoot.activeSelf;
        activePickerAnchorBoardPos = anchorBoardPos;
        if (!wasAlreadyOpen)
        {
            activePickerPreferredSide = 0;
            pickerOpenAnimTime = 0f;
            pickerGlowPhase = 0f;
        }

        onHorizontalCardClicked = hasH ? horizontalChoice.Value.OnSelect : null;
        onVerticalCardClicked = hasV ? verticalChoice.Value.OnSelect : null;

        horizontalColumnObj.SetActive(hasH);
        verticalColumnObj.SetActive(hasV);

        if (hasH)
        {
            OrientationCardChoice h = horizontalChoice.Value;
            Sprite hSprite = RoatanVisualAssets.GetDominoSprite(h.OuterPip, h.InnerPip);
            horizontalDominoImg.sprite = hSprite;
            horizontalDominoShadowImg.sprite = hSprite;
            horizontalDominoRect.localRotation = Quaternion.Euler(0f, 0f, h.PreviewRotZ);
            horizontalCardBtn.interactable = true;
        }

        if (hasV)
        {
            OrientationCardChoice v = verticalChoice.Value;
            Sprite vSprite = RoatanVisualAssets.GetDominoSprite(v.OuterPip, v.InnerPip);
            verticalDominoImg.sprite = vSprite;
            verticalDominoShadowImg.sprite = vSprite;
            verticalDominoRect.localRotation = Quaternion.Euler(0f, 0f, v.PreviewRotZ);
            verticalCardBtn.interactable = true;
        }

        if (hasH && hasV)
        {
            float halfOffset = (PickerCardWidth + PickerCardGap) * 0.5f;
            horizontalColumnRect.anchoredPosition = new Vector2(-halfOffset, 0f);
            verticalColumnRect.anchoredPosition = new Vector2(halfOffset, 0f);
        }
        else if (hasH)
        {
            horizontalColumnRect.anchoredPosition = Vector2.zero;
        }
        else if (hasV)
        {
            verticalColumnRect.anchoredPosition = Vector2.zero;
        }

        orientationPickerRoot.transform.SetAsLastSibling();
        orientationPickerRoot.SetActive(true);
        UpdateOrientationPickerPosition(immediateSideResolve: !wasAlreadyOpen);
        OrientationPickerOpened?.Invoke();
    }

    private void HideOrientationPicker()
    {
        onHorizontalCardClicked = null;
        onVerticalCardClicked = null;
        activePickerPreferredSide = 0;
        if (orientationPickerRoot != null && orientationPickerRoot.activeSelf)
        {
            orientationPickerRoot.SetActive(false);
        }
    }

    private void UpdateOrientationPickerPosition(bool immediateSideResolve)
    {
        if (orientationPickerRect == null || viewportRect == null || boardContent == null || !orientationPickerRoot.activeSelf)
        {
            return;
        }

        Rect vp = viewportRect.rect;
        if (vp.width <= 10f || vp.height <= 10f) return;

        Vector2 anchorVp = boardContent.anchoredPosition + activePickerAnchorBoardPos * currentZoom;
        float pickerHalfW = orientationPickerRect.sizeDelta.x * 0.5f;
        float pickerHalfH = orientationPickerRect.sizeDelta.y * 0.5f;

        float padLeft = Mathf.Max(16f, boardSafeMargins.Left * 0.45f);
        float padRight = Mathf.Max(16f, boardSafeMargins.Right * 0.45f);
        float padTop = Mathf.Max(16f, boardSafeMargins.Top * 0.72f);
        float padBottom = Mathf.Max(16f, boardSafeMargins.Bottom * 0.80f);

        float minX = vp.xMin + padLeft + pickerHalfW;
        float maxX = vp.xMax - padRight - pickerHalfW;
        float minY = vp.yMin + padBottom + pickerHalfH;
        float maxY = vp.yMax - padTop - pickerHalfH;

        float verticalClearance = 56f + pickerHalfH;
        if (immediateSideResolve || activePickerPreferredSide == 0)
        {
            if (anchorVp.y + verticalClearance <= maxY)
            {
                activePickerPreferredSide = 1;
            }
            else if (anchorVp.y - verticalClearance >= minY)
            {
                activePickerPreferredSide = -1;
            }
            else
            {
                activePickerPreferredSide = (maxY - anchorVp.y) >= (anchorVp.y - minY) ? 1 : -1;
            }
        }

        float targetX = minX <= maxX ? Mathf.Clamp(anchorVp.x, minX, maxX) : (vp.xMin + vp.xMax) * 0.5f;
        float rawY = anchorVp.y + activePickerPreferredSide * verticalClearance;
        float targetY = minY <= maxY ? Mathf.Clamp(rawY, minY, maxY) : (vp.yMin + vp.yMax) * 0.5f;

        orientationPickerRect.anchoredPosition = new Vector2(targetX, targetY);
    }

    private IEnumerator AnimateTilePop(RectTransform rect)
    {
        float t = 0f;
        const float dur = 0.22f;
        while (t < dur && rect != null)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / dur);
            float scale = Mathf.Lerp(1.32f, 1f, 1f - (1f - p) * (1f - p));
            rect.localScale = Vector3.one * scale;
            yield return null;
        }
        if (rect != null) rect.localScale = Vector3.one;
    }

    private IEnumerator AnimateTileSlam(RectTransform rect)
    {
        float t = 0f;
        const float dropDur = 0.11f;
        while (t < dropDur && rect != null)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / dropDur);
            float scale = Mathf.Lerp(1.70f, 0.92f, p * p);
            rect.localScale = Vector3.one * scale;
            yield return null;
        }

        t = 0f;
        const float settleDur = 0.12f;
        while (t < settleDur && rect != null)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / settleDur);
            float scale = Mathf.Lerp(0.92f, 1f, 1f - (1f - p) * (1f - p));
            rect.localScale = Vector3.one * scale;
            yield return null;
        }

        if (rect != null) rect.localScale = Vector3.one;
    }

    private IEnumerator PulseSlot(RectTransform rect)
    {
        float phase = 0f;
        while (rect != null)
        {
            phase += Time.deltaTime * 5f;
            float s = 1f + Mathf.Sin(phase) * 0.06f;
            rect.localScale = Vector3.one * s;
            yield return null;
        }
    }

    private void ExpandBounds(Vector2 pos, float halfW, float halfH)
    {
        float x0 = pos.x - halfW;
        float x1 = pos.x + halfW;
        float y0 = pos.y - halfH;
        float y1 = pos.y + halfH;

        if (!hasTileBounds)
        {
            hasTileBounds = true;
            tileMinX = x0;
            tileMaxX = x1;
            tileMinY = y0;
            tileMaxY = y1;
        }
        else
        {
            tileMinX = Mathf.Min(tileMinX, x0);
            tileMaxX = Mathf.Max(tileMaxX, x1);
            tileMinY = Mathf.Min(tileMinY, y0);
            tileMaxY = Mathf.Max(tileMaxY, y1);
        }

        SyncCombinedBounds();
    }

    private void ExpandTargetBounds(Vector2 pos, float halfW, float halfH)
    {
        float x0 = pos.x - halfW;
        float x1 = pos.x + halfW;
        float y0 = pos.y - halfH;
        float y1 = pos.y + halfH;

        if (!hasTargetBounds)
        {
            hasTargetBounds = true;
            targetMinX = x0;
            targetMaxX = x1;
            targetMinY = y0;
            targetMaxY = y1;
        }
        else
        {
            targetMinX = Mathf.Min(targetMinX, x0);
            targetMaxX = Mathf.Max(targetMaxX, x1);
            targetMinY = Mathf.Min(targetMinY, y0);
            targetMaxY = Mathf.Max(targetMaxY, y1);
        }
    }

    private void ExpandSlotBounds(Vector2 pos, float halfW, float halfH)
    {
        float x0 = pos.x - halfW;
        float x1 = pos.x + halfW;
        float y0 = pos.y - halfH;
        float y1 = pos.y + halfH;

        if (!hasSlotBounds)
        {
            hasSlotBounds = true;
            slotMinX = x0;
            slotMaxX = x1;
            slotMinY = y0;
            slotMaxY = y1;
        }
        else
        {
            slotMinX = Mathf.Min(slotMinX, x0);
            slotMaxX = Mathf.Max(slotMaxX, x1);
            slotMinY = Mathf.Min(slotMinY, y0);
            slotMaxY = Mathf.Max(slotMaxY, y1);
        }
    }

    private void SyncCombinedBounds()
    {
        hasCombinedBounds = false;
        minX = maxX = minY = maxY = 0f;

        if (hasTileBounds)
        {
            UnionBounds(tileMinX, tileMaxX, tileMinY, tileMaxY);
        }
        if (hasTargetBounds)
        {
            UnionBounds(targetMinX, targetMaxX, targetMinY, targetMaxY);
        }
        if (hasSlotBounds)
        {
            UnionBounds(slotMinX, slotMaxX, slotMinY, slotMaxY);
        }
    }

    private void UnionBounds(float x0, float x1, float y0, float y1)
    {
        if (!hasCombinedBounds)
        {
            hasCombinedBounds = true;
            minX = x0;
            maxX = x1;
            minY = y0;
            maxY = y1;
        }
        else
        {
            minX = Mathf.Min(minX, x0);
            maxX = Mathf.Max(maxX, x1);
            minY = Mathf.Min(minY, y0);
            maxY = Mathf.Max(maxY, y1);
        }
    }

    private static Vector2 ComputeSafeCenterOffset(BoardSafeMargins margins)
    {
        return new Vector2(
            (margins.Left - margins.Right) * 0.5f,
            (margins.Bottom - margins.Top) * 0.5f);
    }

    /// <summary>
    /// Shared geometric bounding-box centering and auto-fit scale computation for both offline and online boards.
    /// </summary>
    public static void ComputeAutoFitTransform(
        float viewportWidth,
        float viewportHeight,
        BoardSafeMargins safeMargins,
        float boundsMinX,
        float boundsMaxX,
        float boundsMinY,
        float boundsMaxY,
        bool hasBounds,
        out float fitScale,
        out Vector2 computedSafeCenter,
        out Vector2 computedContentCenter,
        out Vector2 centeredPan)
    {
        computedSafeCenter = ComputeSafeCenterOffset(safeMargins);

        if (!hasBounds)
        {
            fitScale = 1f;
            computedContentCenter = Vector2.zero;
            centeredPan = computedSafeCenter;
            return;
        }

        float effectiveW = viewportWidth > 10f ? viewportWidth : 1056f;
        float effectiveH = viewportHeight > 10f ? viewportHeight : 1324f;
        float safeW = Mathf.Max(260f, effectiveW - safeMargins.Left - safeMargins.Right);
        float safeH = Mathf.Max(260f, effectiveH - safeMargins.Top - safeMargins.Bottom);

        float contentW = Mathf.Max(240f, (boundsMaxX - boundsMinX) + 120f);
        float contentH = Mathf.Max(240f, (boundsMaxY - boundsMinY) + 120f);

        float rawFit = Mathf.Min(safeW / contentW, safeH / contentH);
        fitScale = Mathf.Clamp(rawFit, 0.36f, 1.12f);

        computedContentCenter = new Vector2((boundsMinX + boundsMaxX) * 0.5f, (boundsMinY + boundsMaxY) * 0.5f);
        centeredPan = computedSafeCenter - computedContentCenter * fitScale;
    }

    private void RefreshAutoFitMetricsOnly()
    {
        if (viewportRect == null) return;
        SyncCombinedBounds();

        ComputeAutoFitTransform(
            viewportRect.rect.width,
            viewportRect.rect.height,
            boardSafeMargins,
            minX, maxX, minY, maxY,
            hasCombinedBounds,
            out autoFitScale,
            out safeCenterOffset,
            out contentCenter,
            out _);
    }

    private void AutoFitCamera()
    {
        if (viewportRect == null) return;
        SyncCombinedBounds();

        ComputeAutoFitTransform(
            viewportRect.rect.width,
            viewportRect.rect.height,
            boardSafeMargins,
            minX, maxX, minY, maxY,
            hasCombinedBounds,
            out autoFitScale,
            out safeCenterOffset,
            out contentCenter,
            out Vector2 centeredPan);

        targetZoom = autoFitScale;
        panOffset = Vector2.zero;
        targetPan = centeredPan;
    }

    private void RecomputeTargetPanFromManualControls()
    {
        float halfSpanX = Mathf.Max(700f, (maxX - minX) * targetZoom * 0.75f + 420f);
        float halfSpanY = Mathf.Max(900f, (maxY - minY) * targetZoom * 0.75f + 460f);
        panOffset.x = Mathf.Clamp(panOffset.x, -halfSpanX, halfSpanX);
        panOffset.y = Mathf.Clamp(panOffset.y, -halfSpanY, halfSpanY);
        targetPan = safeCenterOffset - contentCenter * targetZoom + panOffset;
    }

    private void OnDisable()
    {
        isDragging = false;
        isPinching = false;
    }

    private void Update()
    {
        if (boardContent == null) return;

        // Re-center cleanly if the viewport resolved its actual layout rect after initial activation/resize
        if (viewportRect != null)
        {
            Vector2 currentVpSize = viewportRect.rect.size;
            if (currentVpSize.x > 10f && currentVpSize.y > 10f &&
                (Mathf.Abs(currentVpSize.x - lastViewportSize.x) > 1f || Mathf.Abs(currentVpSize.y - lastViewportSize.y) > 1f))
            {
                lastViewportSize = currentVpSize;
                if (!userHasPannedOrZoomed && !IsUserDragging)
                {
                    AutoFitCamera();
                }
                else
                {
                    RefreshAutoFitMetricsOnly();
                }
            }
        }

        if (Input.touchCount == 2)
        {
            Touch t0 = Input.GetTouch(0);
            Touch t1 = Input.GetTouch(1);
            float dist = Vector2.Distance(t0.position, t1.position);

            if (!isPinching)
            {
                isPinching = true;
                lastPinchDistance = dist;
            }
            else if (lastPinchDistance > 1f)
            {
                float ratio = dist / lastPinchDistance;
                targetZoom = Mathf.Clamp(targetZoom * ratio, 0.34f, 1.85f);
                lastPinchDistance = dist;
                userHasPannedOrZoomed = true;
                RecomputeTargetPanFromManualControls();
            }
        }
        else
        {
            isPinching = false;
        }

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f && viewportRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(viewportRect, Input.mousePosition, null))
        {
            targetZoom = Mathf.Clamp(targetZoom * (1f + scroll * 0.1f), 0.34f, 1.85f);
            userHasPannedOrZoomed = true;
            RecomputeTargetPanFromManualControls();
        }

        float lerpFactor = 1f - Mathf.Exp(-12f * Time.deltaTime);
        currentZoom = Mathf.Lerp(currentZoom, targetZoom, lerpFactor);
        boardContent.localScale = Vector3.one * currentZoom;
        Vector2 smoothPan = Vector2.Lerp(boardContent.anchoredPosition - shakeOffset, targetPan, lerpFactor);
        boardContent.anchoredPosition = smoothPan + shakeOffset;

        if (IsOrientationPickerOpen && orientationPickerRect != null)
        {
            UpdateOrientationPickerPosition(immediateSideResolve: false);

            pickerOpenAnimTime += Time.deltaTime;
            float openP = Mathf.Clamp01(pickerOpenAnimTime / 0.16f);
            float easeOut = 1f - (1f - openP) * (1f - openP);
            orientationPickerRect.localScale = Vector3.one * Mathf.Lerp(0.86f, 1f, easeOut);
            if (orientationPickerCanvasGroup != null)
            {
                orientationPickerCanvasGroup.alpha = easeOut;
            }

            pickerGlowPhase += Time.deltaTime * 3.4f;
            float glowAlpha = 0.56f + 0.24f * Mathf.Sin(pickerGlowPhase);
            Color gCol = new Color(
                RoatanVisualAssets.OrientationGold.r,
                RoatanVisualAssets.OrientationGold.g,
                RoatanVisualAssets.OrientationGold.b,
                glowAlpha);
            if (horizontalGlowImg != null) horizontalGlowImg.color = gCol;
            if (verticalGlowImg != null) verticalGlowImg.color = gCol;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (Input.touchCount >= 2)
        {
            pointerMovedTooFarForTap = true;
            return;
        }

        pointerDownPos = eventData.position;
        pointerMovedTooFarForTap = false;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (Input.touchCount >= 2) return;
        isDragging = true;
        pointerMovedTooFarForTap = true;
        userHasPannedOrZoomed = true;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (Input.touchCount >= 2 || boardContent == null || viewportRect == null) return;
        isDragging = true;
        if (Vector2.Distance(eventData.position, pointerDownPos) > TapCancelDragDistancePx)
        {
            pointerMovedTooFarForTap = true;
        }
        float canvasScale = viewportRect.lossyScale.x > 0.001f ? viewportRect.lossyScale.x : 1f;
        panOffset += eventData.delta / canvasScale;
        RecomputeTargetPanFromManualControls();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isDragging = false;

        if (pointerMovedTooFarForTap || isPinching || Input.touchCount > 1)
        {
            return;
        }

        if (Vector2.Distance(eventData.position, pointerDownPos) > TapCancelDragDistancePx)
        {
            return;
        }

        float now = Time.unscaledTime;
        bool isDoubleTap = eventData.clickCount >= 2 ||
                           ((now - lastTapUnscaledTime) <= DoubleTapMaxInterval &&
                            Vector2.Distance(eventData.position, lastTapPos) <= DoubleTapMaxDistancePx);

        if (isDoubleTap)
        {
            lastTapUnscaledTime = -10f;
            RecenterBoard(playTapSound: true);
        }
        else
        {
            lastTapUnscaledTime = now;
            lastTapPos = eventData.position;
            if (IsOrientationPickerOpen || spawnedSlots.Count > 0)
            {
                DismissOrientationPicker();
                EmptyFeltTapped?.Invoke();
            }
        }
    }
}
