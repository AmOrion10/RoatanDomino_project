using System;
using System.Collections;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Enums;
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
    public const int HorizontalRowCapTiles = 4;
    public const float HorizontalRowMaxSpan = HorizontalRowCapTiles * TileH + (HorizontalRowCapTiles - 1) * TileGap;
    public const float HorizontalCenterRowSingleArmMaxSpan = 2 * TileH + TileW + 2 * TileGap;
    public const float HorizontalBridgeMinClearGap = 1.25f * TileW;
    public const int VerticalColumnCapTiles = 8;
    public const float VerticalColumnMaxSpan = VerticalColumnCapTiles * TileH + (VerticalColumnCapTiles - 1) * TileGap;
    public const int VerticalCenterSpineSingleArmCapTiles = 5;
    public const float VerticalCenterSpineSingleArmMaxSpan = VerticalCenterSpineSingleArmCapTiles * TileH + (VerticalCenterSpineSingleArmCapTiles - 1) * TileGap;
    public const float VerticalBridgeMinClearGap = 1.25f * TileW;
    public const float VerticalBridgeMaxClearGap = 1.85f * TileW;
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
    public event Action EmptyFeltTapped;
    public event Action BoardRecentered;
    public Vector2 LastPlacedTilePos { get; private set; }
    public BoardSafeMargins SafeMargins => boardSafeMargins;
    public RectTransform BoardContent => boardContent;
    public RectTransform TilesLayer => tilesLayer;
    public RectTransform SlotsLayer => slotsLayer;
    public bool IsUserDragging => isDragging || isPinching;
    public bool HasUserPannedOrZoomed => userHasPannedOrZoomed;
    public RoatanTableStyle ActiveTableStyle => activeTableStyle;
    public float AutoFitScale => autoFitScale;
    public float ZoomScale => targetZoom;
    public Vector2 PanOffset => panOffset;

    private struct ArmLayoutState
    {
        public Vector2 TipPos;
        public Vector2 TipDir;
        public float TipHalfExtent;
        public bool TipIsDouble;
        public int TurnStepsRemaining;
        public Vector2 PendingReverseDir;
        public float ColumnSpanY;
        public float ColumnOuterBoundX;
        public float BridgePrevColumnOuterX;
        public bool BridgeNeedsTileBeforeTurn;
        public float NextVerticalAttachOffsetX;
        public bool IsOnCenterSpine;
        public float RowSpanX;
        public float RowOuterBoundY;
        public float BridgePrevRowOuterY;
        public float NextHorizontalAttachOffsetY;
    }

    private struct VerticalCenterSpineState
    {
        public float MinY;
        public float MaxY;
        public float LeftOuterX;
        public float RightOuterX;

        public float CombinedSpanY => MaxY - MinY;
    }

    private struct HorizontalCenterRowState
    {
        public float MinX;
        public float MaxX;
        public float TopOuterY;
        public float BottomOuterY;

        public float CombinedSpanX => MaxX - MinX;
    }

    private const float OpenEndBeaconSize = 58f;

    [SerializeField] private BoardSafeMargins boardSafeMargins = new BoardSafeMargins(48f, 48f, 230f, 136f);

    private RectTransform viewportRect;
    private RectTransform boardContent;
    private RectTransform effectsLayer;
    private RectTransform tilesLayer;
    private RectTransform slotsLayer;

    private struct SpawnedBoardTileRef
    {
        public int TopPip;
        public int BottomPip;
        public Image ShadowImg;
        public Image FaceImg;
    }

    private readonly List<GameObject> spawnedTiles = new List<GameObject>();
    private readonly List<SpawnedBoardTileRef> spawnedTileRefs = new List<SpawnedBoardTileRef>();
    private readonly List<GameObject> spawnedSlots = new List<GameObject>();
    private readonly List<GameObject> shuffleTiles = new List<GameObject>();
    public bool IsShuffling { get; private set; }

    private RoatanTableStyle activeTableStyle = RoatanTableStyle.Horizontal;
    private ArmLayoutState leftArm;
    private ArmLayoutState rightArm;
    private VerticalCenterSpineState verticalCenterSpine;
    private HorizontalCenterRowState horizontalCenterRow;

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
        _ = font;
        RoatanVisualAssets.EnsureInitialized();
        RoatanVisualAssets.ThemeApplied -= OnThemeApplied;
        RoatanVisualAssets.ThemeApplied += OnThemeApplied;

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
        spawnedTileRefs.Clear();
        ClearSlotsInternal(recomputeCamera: false);

        hasTileBounds = false;
        hasTargetBounds = false;
        hasSlotBounds = false;
        hasCombinedBounds = false;
        verticalCenterSpine = default;
        horizontalCenterRow = default;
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
        spawnedTileRefs.Clear();
        ClearSlotsInternal(recomputeCamera: false);
        hasTileBounds = false;
        hasTargetBounds = false;
        hasSlotBounds = false;
        hasCombinedBounds = false;
        verticalCenterSpine = default;
        horizontalCenterRow = default;
        tileMinX = tileMaxX = tileMinY = tileMaxY = 0f;
        minX = maxX = minY = maxY = 0f;

        if (engine == null || engine.CenterTile == null) return;

        activeTableStyle = engine.LockedMatchTableStyle;
        bool isVerticalStyle = activeTableStyle == RoatanTableStyle.Vertical;

        // Place Center Tile (Option A: opening doubles sit perpendicular to the active spine)
        RoatanMatchEngine.PlacedTile center = engine.CenterTile;
        bool centerIsDouble = center.IsDouble;
        float centerRot = isVerticalStyle
            ? (centerIsDouble ? 90f : 0f)
            : (centerIsDouble ? 0f : -90f);
        Sprite centerSprite = RoatanVisualAssets.GetDominoSprite(center.Domino.Side2, center.Domino.Side1);

        bool animateCenter = animateLastTile && engine.LeftChain.Count == 0 && engine.RightChain.Count == 0;
        if (animateCenter) LastPlacedTilePos = Vector2.zero;
        SpawnBoardTile(centerSprite, center.Domino.Side2, center.Domino.Side1, Vector2.zero, centerRot, animateCenter, slammedLastTile && animateCenter);

        bool centerVisualHorizontal = Mathf.Abs(Mathf.DeltaAngle(centerRot, 90f)) < 5f || Mathf.Abs(Mathf.DeltaAngle(centerRot, -90f)) < 5f;
        float centerHalfX = centerVisualHorizontal ? TileH * 0.5f : TileW * 0.5f;
        float centerHalfY = centerVisualHorizontal ? TileW * 0.5f : TileH * 0.5f;
        ExpandBounds(Vector2.zero, centerHalfX, centerHalfY);

        // Initialize arms according to locked Table Style
        if (isVerticalStyle)
        {
            float centerSpanY = centerIsDouble ? TileW : TileH;
            verticalCenterSpine = new VerticalCenterSpineState
            {
                MinY = -centerHalfY,
                MaxY = centerHalfY,
                LeftOuterX = -centerHalfX,
                RightOuterX = centerHalfX
            };
            leftArm = new ArmLayoutState
            {
                TipPos = Vector2.zero,
                TipDir = Vector2.down,
                TipHalfExtent = centerHalfY,
                TipIsDouble = centerIsDouble,
                TurnStepsRemaining = 0,
                PendingReverseDir = Vector2.up,
                ColumnSpanY = centerSpanY,
                ColumnOuterBoundX = -centerHalfX,
                IsOnCenterSpine = true
            };
            rightArm = new ArmLayoutState
            {
                TipPos = Vector2.zero,
                TipDir = Vector2.up,
                TipHalfExtent = centerHalfY,
                TipIsDouble = centerIsDouble,
                TurnStepsRemaining = 0,
                PendingReverseDir = Vector2.down,
                ColumnSpanY = centerSpanY,
                ColumnOuterBoundX = centerHalfX,
                IsOnCenterSpine = true
            };
        }
        else
        {
            verticalCenterSpine = default;
            float centerSpanX = centerIsDouble ? TileW : TileH;
            horizontalCenterRow = new HorizontalCenterRowState
            {
                MinX = -centerHalfX,
                MaxX = centerHalfX,
                TopOuterY = centerHalfY,
                BottomOuterY = -centerHalfY
            };
            leftArm = new ArmLayoutState
            {
                TipPos = Vector2.zero,
                TipDir = Vector2.left,
                TipHalfExtent = centerHalfX,
                TipIsDouble = centerIsDouble,
                TurnStepsRemaining = 0,
                PendingReverseDir = Vector2.right,
                RowSpanX = centerSpanX,
                RowOuterBoundY = centerHalfY,
                IsOnCenterSpine = true
            };
            rightArm = new ArmLayoutState
            {
                TipPos = Vector2.zero,
                TipDir = Vector2.right,
                TipHalfExtent = centerHalfX,
                TipIsDouble = centerIsDouble,
                TurnStepsRemaining = 0,
                PendingReverseDir = Vector2.left,
                RowSpanX = centerSpanX,
                RowOuterBoundY = -centerHalfY,
                IsOnCenterSpine = true
            };
        }

        // Replay Left and Right chains in exact chronological play order so shared center-spine folding
        // in Vertical Table Style is deterministic and never refolds previously placed tiles.
        int totalChainTiles = engine.LeftChain.Count + engine.RightChain.Count;
        if (totalChainTiles > 0)
        {
            List<BoardEnd> playOrder = BuildChronologicalPlayOrder(engine);
            int leftCursor = 0;
            int rightCursor = 0;
            for (int step = 0; step < playOrder.Count; step++)
            {
                bool isLast = animateLastTile && step == playOrder.Count - 1;
                if (playOrder[step] == BoardEnd.Left)
                {
                    RoatanMatchEngine.PlacedTile tile = engine.LeftChain[leftCursor++];
                    PlaceTileAlongArm(tile, isUpperArm: false, ref leftArm, isLast, slammedLastTile && isLast);
                }
                else
                {
                    RoatanMatchEngine.PlacedTile tile = engine.RightChain[rightCursor++];
                    PlaceTileAlongArm(tile, isUpperArm: true, ref rightArm, isLast, slammedLastTile && isLast);
                }
            }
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
        SpawnBoardTile(sprite, outerPip, innerPip, pos, rotZ, animate, slammed: slammed);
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

    public void ShowOnlineMoveSlots(
        IReadOnlyList<MoveDto> moves,
        Action<MoveDto> onSlotClicked)
    {
        ClearSlotsInternal(recomputeCamera: false);
        if (moves == null || moves.Count == 0 || slotsLayer == null)
        {
            SyncCombinedBounds();
            if (!userHasPannedOrZoomed && !IsUserDragging)
            {
                AutoFitCamera();
            }
            return;
        }

        // Deduplicate by open chain end (Row, Col): tapping a glowing end immediately places using the match's locked TableStyle.
        HashSet<long> seenEnds = new HashSet<long>();
        for (int i = 0; i < moves.Count; i++)
        {
            MoveDto move = moves[i];
            if (move == null) continue;
            long key = ((long)move.Row << 16) | (uint)(move.Col & 0xFFFF);
            if (!seenEnds.Add(key)) continue;

            MoveDto capturedMove = move;
            Vector2 anchorPos = new Vector2((move.Col - 30) * OnlineGridCellSize, (30 - move.Row) * OnlineGridCellSize);
            SpawnOpenEndBeacon($"OnlineEnd_{move.Row}_{move.Col}", anchorPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                onSlotClicked?.Invoke(capturedMove);
            });

            ExpandSlotBounds(anchorPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);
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

    public void ShowEndSlots(bool showLeft, bool showRight, bool selectedIsDouble = false)
    {
        ClearSlotsInternal(recomputeCamera: false);

        if ((!showLeft && !showRight) || slotsLayer == null)
        {
            SyncCombinedBounds();
            if (!userHasPannedOrZoomed && !IsUserDragging)
            {
                AutoFitCamera();
            }
            return;
        }

        if (showLeft)
        {
            Vector2 leftBeaconPos = ComputeOfflineBeaconAnchor(isUpperArm: false, selectedIsDouble: selectedIsDouble);
            SpawnOpenEndBeacon("OfflineEnd_Left", leftBeaconPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                EndSlotClicked?.Invoke(BoardEnd.Left);
            });
            ExpandSlotBounds(leftBeaconPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);
        }

        if (showRight)
        {
            Vector2 rightBeaconPos = ComputeOfflineBeaconAnchor(isUpperArm: true, selectedIsDouble: selectedIsDouble);
            SpawnOpenEndBeacon("OfflineEnd_Right", rightBeaconPos, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                EndSlotClicked?.Invoke(BoardEnd.Right);
            });
            ExpandSlotBounds(rightBeaconPos, OpenEndBeaconSize * 0.65f, OpenEndBeaconSize * 0.65f);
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

    private static List<BoardEnd> BuildChronologicalPlayOrder(RoatanMatchEngine engine)
    {
        int leftCount = engine.LeftChain.Count;
        int rightCount = engine.RightChain.Count;
        List<BoardEnd> order = new List<BoardEnd>(leftCount + rightCount);
        int leftIdx = 0;
        int rightIdx = 0;

        if (engine.PlayedDominoes != null && engine.PlayedDominoes.Count > 1)
        {
            for (int i = 1; i < engine.PlayedDominoes.Count && (leftIdx < leftCount || rightIdx < rightCount); i++)
            {
                DominoDto played = engine.PlayedDominoes[i];
                if (leftIdx < leftCount && IsSameDomino(engine.LeftChain[leftIdx].Domino, played))
                {
                    order.Add(BoardEnd.Left);
                    leftIdx++;
                }
                else if (rightIdx < rightCount && IsSameDomino(engine.RightChain[rightIdx].Domino, played))
                {
                    order.Add(BoardEnd.Right);
                    rightIdx++;
                }
            }
        }

        while (leftIdx < leftCount || rightIdx < rightCount)
        {
            if (leftIdx < leftCount)
            {
                order.Add(BoardEnd.Left);
                leftIdx++;
            }
            if (rightIdx < rightCount)
            {
                order.Add(BoardEnd.Right);
                rightIdx++;
            }
        }

        return order;
    }

    private static bool IsSameDomino(DominoDto a, DominoDto b)
    {
        if (a == null || b == null) return false;
        return (a.Side1 == b.Side1 && a.Side2 == b.Side2) ||
               (a.Side1 == b.Side2 && a.Side2 == b.Side1);
    }

    private Vector2 ComputeOfflineBeaconAnchor(bool isUpperArm, bool selectedIsDouble = false)
    {
        ArmLayoutState arm = isUpperArm ? rightArm : leftArm;
        ComputeNextSerpentinePlacement(
            activeTableStyle,
            isDouble: selectedIsDouble,
            isUpperArm: isUpperArm,
            state: arm,
            verticalCenterSpine: verticalCenterSpine,
            horizontalCenterRow: horizontalCenterRow,
            out Vector2 nextPos,
            out _,
            out ArmLayoutState nextState,
            out _,
            out _);

        if (selectedIsDouble)
        {
            // Straight-run doubles and staggered corner-turn doubles both preview at their exact placement center
            return nextPos;
        }

        // Anchor squarely on the attaching inner half of the next tile (including centered exits from corner-turn doubles)
        return nextPos - nextState.TipDir * (TileH * 0.25f);
    }

    public void ClearSlots()
    {
        ClearSlotsInternal(recomputeCamera: true);
    }

    private void ClearSlotsInternal(bool recomputeCamera)
    {
        foreach (GameObject go in spawnedSlots)
        {
            if (go != null) Destroy(go);
        }
        spawnedSlots.Clear();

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

    private void PlaceTileAlongArm(
        RoatanMatchEngine.PlacedTile tile,
        bool isUpperArm,
        ref ArmLayoutState armState,
        bool animate,
        bool slammed)
    {
        ComputeNextSerpentinePlacement(
            activeTableStyle,
            tile.IsDouble,
            isUpperArm,
            armState,
            verticalCenterSpine,
            horizontalCenterRow,
            out Vector2 nextPos,
            out float rot,
            out ArmLayoutState nextState,
            out VerticalCenterSpineState nextVerticalCenterSpine,
            out HorizontalCenterRowState nextHorizontalCenterRow);

        if (animate) LastPlacedTilePos = nextPos;

        // Top half of sprite is OuterPip (faces +dir), bottom half is InnerPip (faces -dir)
        Sprite sprite = RoatanVisualAssets.GetDominoSprite(tile.OuterPip, tile.InnerPip);
        SpawnBoardTile(sprite, tile.OuterPip, tile.InnerPip, nextPos, rot, animate, slammed);

        bool horizontalVisual = Mathf.Abs(Mathf.DeltaAngle(rot, 90f)) < 5f || Mathf.Abs(Mathf.DeltaAngle(rot, -90f)) < 5f;
        ExpandBounds(nextPos, horizontalVisual ? TileH * 0.5f : TileW * 0.5f, horizontalVisual ? TileW * 0.5f : TileH * 0.5f);

        armState = nextState;
        verticalCenterSpine = nextVerticalCenterSpine;
        horizontalCenterRow = nextHorizontalCenterRow;
    }

    /// <summary>
    /// Deterministic serpentine layout step driven strictly by RoatanTableStyle:
    /// - Horizontal: both initial arms share a ~8.75x tile-width (4 standard horizontal tiles / 4 tiles + 1 vertical double)
    ///   total center-row cap (with a ~5-6 grid-cell / 2.5-3 tile single-arm cap for lopsided rounds, accounting for
    ///   perpendicular vertical doubles), then turn 90 deg vertically (Left end Up -> Right; Right end Down -> Left) into a
    ///   vertical bridge where the 3rd tile breaks horizontally (or 4th if a mid-bridge horizontal double is placed) with
    ///   ~2.75x-3.50x vertical row clearance so adjacent perpendicular doubles never collide, reversing into independent
    ///   folded horizontal rows each capped at ~8.75x.
    /// - Vertical: both initial arms share a 16.0x tile-width (~8 standard vertical tiles) total center-spine cap
    ///   (with a 10.0x / ~5-tile single-arm cap for lopsided rounds, accounting for perpendicular horizontal doubles),
    ///   then turn 90 deg into a horizontal bridge where the 3rd tile breaks vertically (or 4th if a mid-bridge vertical
    ///   double is placed) with a 1.25x-1.85x tile-width clear column gap, reversing into independent folded vertical
    ///   columns each capped at 16.0x (~8 standard vertical tiles).
    /// - Straight-run doubles sit perpendicular to their local travel axis and never consume fold steps.
    /// - Corner-turn doubles form a staggered half-tile 90 deg L-corner hinge: oriented parallel to the exiting segment,
    ///   stepped laterally by 1 tile short-side toward the turn and shifted forward by half a tile (0.5 * TileH) so ONLY
    ///   the double's trailing half touches the previous tile's matching outer half, with the next tile exiting centered
    ///   on the double's outer long face along the new perpendicular axis.
    /// </summary>
    private static void ComputeNextSerpentinePlacement(
        RoatanTableStyle style,
        bool isDouble,
        bool isUpperArm,
        ArmLayoutState state,
        VerticalCenterSpineState verticalCenterSpine,
        HorizontalCenterRowState horizontalCenterRow,
        out Vector2 nextPos,
        out float rotZ,
        out ArmLayoutState nextState,
        out VerticalCenterSpineState nextVerticalCenterSpine,
        out HorizontalCenterRowState nextHorizontalCenterRow)
    {
        nextVerticalCenterSpine = verticalCenterSpine;
        nextHorizontalCenterRow = horizontalCenterRow;
        if (style == RoatanTableStyle.Vertical)
        {
            ComputeNextVerticalSerpentinePlacement(isDouble, isUpperArm, state, verticalCenterSpine, out nextPos, out rotZ, out nextState, out nextVerticalCenterSpine);
            return;
        }

        ComputeNextHorizontalSerpentinePlacement(isDouble, isUpperArm, state, horizontalCenterRow, out nextPos, out rotZ, out nextState, out nextHorizontalCenterRow);
    }

    private static void ComputeNextHorizontalSerpentinePlacement(
        bool isDouble,
        bool isUpperArm,
        ArmLayoutState state,
        HorizontalCenterRowState centerRow,
        out Vector2 nextPos,
        out float rotZ,
        out ArmLayoutState nextState,
        out HorizontalCenterRowState nextCenterRow)
    {
        nextCenterRow = centerRow;
        // Left end (isUpperArm == false) turns Up (+Y); Right end (isUpperArm == true) turns Down (-Y).
        Vector2 bendDir = isUpperArm ? Vector2.down : Vector2.up;
        float bendSign = isUpperArm ? -1f : 1f;
        bool movingAlongHorizontal = Mathf.Abs(state.TipDir.x) > 0.5f;

        if (movingAlongHorizontal)
        {
            bool atRowCap = state.IsOnCenterSpine
                ? (centerRow.CombinedSpanX >= HorizontalRowMaxSpan - 0.5f ||
                   state.RowSpanX >= HorizontalCenterRowSingleArmMaxSpan - 0.5f)
                : (state.RowSpanX >= HorizontalRowMaxSpan - 0.5f);
            if (atRowCap)
            {
                float exitingRowOuterY = state.IsOnCenterSpine
                    ? (isUpperArm ? centerRow.BottomOuterY : centerRow.TopOuterY)
                    : state.RowOuterBoundY;

                if (isDouble)
                {
                    ComputeCornerTurnDoublePlacement(
                        state,
                        newDir: bendDir,
                        nextTurnSteps: 1,
                        nextPendingReverseDir: -state.TipDir,
                        out nextPos,
                        out rotZ,
                        out nextState);
                    nextState.RowSpanX = 0f;
                    nextState.RowOuterBoundY = exitingRowOuterY;
                    nextState.BridgePrevRowOuterY = exitingRowOuterY;
                    nextState.BridgeNeedsTileBeforeTurn = true;
                    nextState.NextHorizontalAttachOffsetY = 0f;
                    nextState.IsOnCenterSpine = false;
                    return;
                }

                // Begin 90-degree turn into a vertical bridge using flush cap-attach at the exiting row tip.
                // Inner half aligns on the horizontal row center; outer half extends in bendDir.
                float myHalf = TileH * 0.5f;
                float capLateralOffset = TileH * 0.5f - TileW * 0.5f;
                nextPos = state.TipPos
                        + state.TipDir * (state.TipHalfExtent + TileGap + TileW * 0.5f)
                        + bendDir * capLateralOffset;

                rotZ = DirectionToRotation(bendDir, isDouble: false);
                nextState = new ArmLayoutState
                {
                    TipPos = nextPos,
                    TipDir = bendDir,
                    TipHalfExtent = myHalf,
                    TipIsDouble = false,
                    TurnStepsRemaining = 1,
                    PendingReverseDir = -state.TipDir,
                    RowSpanX = 0f,
                    RowOuterBoundY = exitingRowOuterY,
                    BridgePrevRowOuterY = exitingRowOuterY,
                    BridgeNeedsTileBeforeTurn = false,
                    NextHorizontalAttachOffsetY = 0f,
                    IsOnCenterSpine = false
                };
                return;
            }

            // Continue straight along active horizontal row
            float lateralAttachY = state.NextHorizontalAttachOffsetY;
            if (isDouble)
            {
                // Straight-run perpendicular vertical double across the horizontal row.
                float myExtent = TileW * 0.5f;
                nextPos = new Vector2(state.TipPos.x, state.TipPos.y + lateralAttachY)
                        + state.TipDir * (state.TipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(state.TipDir, isDouble: true);
                float outerEdge = nextPos.y + bendSign * (TileH * 0.5f);
                float updatedOuterBound = isUpperArm
                    ? Mathf.Min(state.RowOuterBoundY, outerEdge)
                    : Mathf.Max(state.RowOuterBoundY, outerEdge);
                nextState = state;
                nextState.TipPos = nextPos;
                nextState.TipHalfExtent = myExtent;
                nextState.TipIsDouble = true;
                nextState.RowSpanX = state.RowSpanX + TileGap + TileW;
                nextState.RowOuterBoundY = updatedOuterBound;
                nextState.NextHorizontalAttachOffsetY = 0f;
                nextState.IsOnCenterSpine = state.IsOnCenterSpine;
                if (state.IsOnCenterSpine)
                {
                    nextCenterRow.MinX = Mathf.Min(centerRow.MinX, nextPos.x - TileW * 0.5f);
                    nextCenterRow.MaxX = Mathf.Max(centerRow.MaxX, nextPos.x + TileW * 0.5f);
                    nextCenterRow.TopOuterY = Mathf.Max(centerRow.TopOuterY, nextPos.y + TileH * 0.5f);
                    nextCenterRow.BottomOuterY = Mathf.Min(centerRow.BottomOuterY, nextPos.y - TileH * 0.5f);
                }
                return;
            }

            float straightHalf = TileH * 0.5f;
            nextPos = new Vector2(state.TipPos.x, state.TipPos.y + lateralAttachY)
                    + state.TipDir * (state.TipHalfExtent + TileGap + straightHalf);
            rotZ = DirectionToRotation(state.TipDir, isDouble: false);
            float horizOuterEdge = nextPos.y + bendSign * (TileW * 0.5f);
            float nextOuterBound = isUpperArm
                ? Mathf.Min(state.RowOuterBoundY, horizOuterEdge)
                : Mathf.Max(state.RowOuterBoundY, horizOuterEdge);
            nextState = new ArmLayoutState
            {
                TipPos = nextPos,
                TipDir = state.TipDir,
                TipHalfExtent = straightHalf,
                TipIsDouble = false,
                TurnStepsRemaining = 0,
                PendingReverseDir = -state.TipDir,
                RowSpanX = state.RowSpanX + TileGap + TileH,
                RowOuterBoundY = nextOuterBound,
                BridgePrevRowOuterY = 0f,
                BridgeNeedsTileBeforeTurn = false,
                NextHorizontalAttachOffsetY = 0f,
                IsOnCenterSpine = state.IsOnCenterSpine
            };
            if (state.IsOnCenterSpine)
            {
                nextCenterRow.MinX = Mathf.Min(centerRow.MinX, nextPos.x - TileH * 0.5f);
                nextCenterRow.MaxX = Mathf.Max(centerRow.MaxX, nextPos.x + TileH * 0.5f);
                nextCenterRow.TopOuterY = Mathf.Max(centerRow.TopOuterY, nextPos.y + TileW * 0.5f);
                nextCenterRow.BottomOuterY = Mathf.Min(centerRow.BottomOuterY, nextPos.y - TileW * 0.5f);
            }
            return;
        }

        // Currently traveling along a vertical bridge between horizontal rows.
        // Measure clear vertical gap between the adjacent horizontal row's outer bounding edge
        // (including protruding perpendicular doubles) and the inner edge of the next horizontal row.
        bool canTurnBackHorizontal = false;
        if (!state.BridgeNeedsTileBeforeTurn && !state.TipIsDouble)
        {
            // Turning flush beside this vertical bridge tile's outer half places the next row's
            // inner edge directly at state.TipPos.y.
            float projectedNextRowInnerY = state.TipPos.y;
            float clearGap = bendSign * (projectedNextRowInnerY - state.BridgePrevRowOuterY);
            canTurnBackHorizontal = clearGap >= HorizontalBridgeMinClearGap - 0.5f;
        }

        if (!canTurnBackHorizontal)
        {
            if (isDouble)
            {
                // Straight-run perpendicular horizontal double inside a vertical bridge:
                // adds 1.0 height only, so an additional vertical bridge tile is required before turning horizontally.
                float myExtent = TileW * 0.5f;
                nextPos = state.TipPos + state.TipDir * (state.TipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(state.TipDir, isDouble: true);
                nextState = state;
                nextState.TipPos = nextPos;
                nextState.TipHalfExtent = myExtent;
                nextState.TipIsDouble = true;
                nextState.BridgeNeedsTileBeforeTurn = true;
                nextState.IsOnCenterSpine = false;
                return;
            }

            float turnHalf = TileH * 0.5f;
            nextPos = state.TipPos + state.TipDir * (state.TipHalfExtent + TileGap + turnHalf);
            rotZ = DirectionToRotation(state.TipDir, isDouble: false);
            nextState = new ArmLayoutState
            {
                TipPos = nextPos,
                TipDir = state.TipDir,
                TipHalfExtent = turnHalf,
                TipIsDouble = false,
                TurnStepsRemaining = state.TurnStepsRemaining,
                PendingReverseDir = state.PendingReverseDir,
                RowSpanX = 0f,
                RowOuterBoundY = state.RowOuterBoundY,
                BridgePrevRowOuterY = state.BridgePrevRowOuterY,
                BridgeNeedsTileBeforeTurn = false,
                NextHorizontalAttachOffsetY = 0f,
                IsOnCenterSpine = false
            };
            return;
        }

        // Vertical bridge achieved full clearance (~2.75x-3.50x row spacing) -> break 90 deg horizontally into reversed row.
        Vector2 revDir = state.PendingReverseDir;
        if (revDir.sqrMagnitude < 0.25f)
        {
            revDir = state.TipPos.x >= 0f ? Vector2.left : Vector2.right;
        }

        if (isDouble)
        {
            ComputeCornerTurnDoublePlacement(
                state,
                newDir: revDir,
                nextTurnSteps: 0,
                nextPendingReverseDir: -revDir,
                out nextPos,
                out rotZ,
                out nextState);

            // Subsequent horizontal tile attaches centered on the staggered corner double's outer long face
            // (aligned with the double's center divider line, matching DominoPlacer.cs).
            nextState.RowSpanX = TileW;
            nextState.RowOuterBoundY = nextPos.y + bendSign * (TileH * 0.5f);
            nextState.BridgePrevRowOuterY = 0f;
            nextState.BridgeNeedsTileBeforeTurn = false;
            nextState.NextHorizontalAttachOffsetY = 0f;
            nextState.IsOnCenterSpine = false;
            return;
        }

        float reverseHalf = TileH * 0.5f;
        float offsetAlongPrev = Mathf.Max(0f, state.TipHalfExtent - TileW * 0.5f);
        nextPos = state.TipPos + state.TipDir * offsetAlongPrev + revDir * (TileW * 0.5f + TileGap + reverseHalf);
        rotZ = DirectionToRotation(revDir, isDouble: false);
        nextState = new ArmLayoutState
        {
            TipPos = nextPos,
            TipDir = revDir,
            TipHalfExtent = reverseHalf,
            TipIsDouble = false,
            TurnStepsRemaining = 0,
            PendingReverseDir = -revDir,
            RowSpanX = TileH,
            RowOuterBoundY = nextPos.y + bendSign * (TileW * 0.5f),
            BridgePrevRowOuterY = 0f,
            BridgeNeedsTileBeforeTurn = false,
            NextHorizontalAttachOffsetY = 0f,
            IsOnCenterSpine = false
        };
    }

    private static void ComputeNextVerticalSerpentinePlacement(
        bool isDouble,
        bool isUpperArm,
        ArmLayoutState state,
        VerticalCenterSpineState centerSpine,
        out Vector2 nextPos,
        out float rotZ,
        out ArmLayoutState nextState,
        out VerticalCenterSpineState nextCenterSpine)
    {
        nextCenterSpine = centerSpine;
        Vector2 bendDir = isUpperArm ? Vector2.right : Vector2.left;
        float bendSign = isUpperArm ? 1f : -1f;
        bool movingAlongVertical = Mathf.Abs(state.TipDir.y) > 0.5f;

        if (movingAlongVertical)
        {
            bool atColumnCap = state.IsOnCenterSpine
                ? (centerSpine.CombinedSpanY >= VerticalColumnMaxSpan - 0.5f ||
                   state.ColumnSpanY >= VerticalCenterSpineSingleArmMaxSpan - 0.5f)
                : (state.ColumnSpanY >= VerticalColumnMaxSpan - 0.5f);
            if (atColumnCap)
            {
                float exitingColumnOuterX = state.IsOnCenterSpine
                    ? (isUpperArm ? centerSpine.RightOuterX : centerSpine.LeftOuterX)
                    : state.ColumnOuterBoundX;

                if (isDouble)
                {
                    ComputeCornerTurnDoublePlacement(
                        state,
                        newDir: bendDir,
                        nextTurnSteps: 1,
                        nextPendingReverseDir: -state.TipDir,
                        out nextPos,
                        out rotZ,
                        out nextState);
                    nextState.ColumnSpanY = 0f;
                    nextState.ColumnOuterBoundX = exitingColumnOuterX;
                    nextState.BridgePrevColumnOuterX = exitingColumnOuterX;
                    nextState.BridgeNeedsTileBeforeTurn = true;
                    nextState.NextVerticalAttachOffsetX = 0f;
                    nextState.IsOnCenterSpine = false;
                    return;
                }

                // Begin 90-degree turn into a horizontal bridge using flush cap-attach above/below the exiting column tip.
                // Inner half aligns over the vertical column center; outer half extends in bendDir.
                float myHalf = TileH * 0.5f;
                float capLateralOffset = TileH * 0.5f - TileW * 0.5f;
                nextPos = state.TipPos
                        + state.TipDir * (state.TipHalfExtent + TileGap + TileW * 0.5f)
                        + bendDir * capLateralOffset;

                rotZ = DirectionToRotation(bendDir, isDouble: false);
                nextState = new ArmLayoutState
                {
                    TipPos = nextPos,
                    TipDir = bendDir,
                    TipHalfExtent = myHalf,
                    TipIsDouble = false,
                    TurnStepsRemaining = 1,
                    PendingReverseDir = -state.TipDir,
                    ColumnSpanY = 0f,
                    ColumnOuterBoundX = exitingColumnOuterX,
                    BridgePrevColumnOuterX = exitingColumnOuterX,
                    BridgeNeedsTileBeforeTurn = false,
                    NextVerticalAttachOffsetX = 0f,
                    IsOnCenterSpine = false
                };
                return;
            }

            // Continue straight along active vertical column
            float lateralAttach = state.NextVerticalAttachOffsetX;
            if (isDouble)
            {
                // Straight-run perpendicular horizontal double across the vertical column.
                float myExtent = TileW * 0.5f;
                nextPos = new Vector2(state.TipPos.x + lateralAttach, state.TipPos.y)
                        + state.TipDir * (state.TipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(state.TipDir, isDouble: true);
                float outerEdge = nextPos.x + bendSign * (TileH * 0.5f);
                float updatedOuterBound = isUpperArm
                    ? Mathf.Max(state.ColumnOuterBoundX, outerEdge)
                    : Mathf.Min(state.ColumnOuterBoundX, outerEdge);
                nextState = state;
                nextState.TipPos = nextPos;
                nextState.TipHalfExtent = myExtent;
                nextState.TipIsDouble = true;
                nextState.ColumnSpanY = state.ColumnSpanY + TileGap + TileW;
                nextState.ColumnOuterBoundX = updatedOuterBound;
                nextState.NextVerticalAttachOffsetX = 0f;
                nextState.IsOnCenterSpine = state.IsOnCenterSpine;
                if (state.IsOnCenterSpine)
                {
                    nextCenterSpine.MinY = Mathf.Min(centerSpine.MinY, nextPos.y - TileW * 0.5f);
                    nextCenterSpine.MaxY = Mathf.Max(centerSpine.MaxY, nextPos.y + TileW * 0.5f);
                    nextCenterSpine.LeftOuterX = Mathf.Min(centerSpine.LeftOuterX, nextPos.x - TileH * 0.5f);
                    nextCenterSpine.RightOuterX = Mathf.Max(centerSpine.RightOuterX, nextPos.x + TileH * 0.5f);
                }
                return;
            }

            float straightHalf = TileH * 0.5f;
            nextPos = new Vector2(state.TipPos.x + lateralAttach, state.TipPos.y)
                    + state.TipDir * (state.TipHalfExtent + TileGap + straightHalf);
            rotZ = DirectionToRotation(state.TipDir, isDouble: false);
            float vertOuterEdge = nextPos.x + bendSign * (TileW * 0.5f);
            float nextOuterBound = isUpperArm
                ? Mathf.Max(state.ColumnOuterBoundX, vertOuterEdge)
                : Mathf.Min(state.ColumnOuterBoundX, vertOuterEdge);
            nextState = new ArmLayoutState
            {
                TipPos = nextPos,
                TipDir = state.TipDir,
                TipHalfExtent = straightHalf,
                TipIsDouble = false,
                TurnStepsRemaining = 0,
                PendingReverseDir = -state.TipDir,
                ColumnSpanY = state.ColumnSpanY + TileGap + TileH,
                ColumnOuterBoundX = nextOuterBound,
                BridgePrevColumnOuterX = 0f,
                BridgeNeedsTileBeforeTurn = false,
                NextVerticalAttachOffsetX = 0f,
                IsOnCenterSpine = state.IsOnCenterSpine
            };
            if (state.IsOnCenterSpine)
            {
                nextCenterSpine.MinY = Mathf.Min(centerSpine.MinY, nextPos.y - TileH * 0.5f);
                nextCenterSpine.MaxY = Mathf.Max(centerSpine.MaxY, nextPos.y + TileH * 0.5f);
                nextCenterSpine.LeftOuterX = Mathf.Min(centerSpine.LeftOuterX, nextPos.x - TileW * 0.5f);
                nextCenterSpine.RightOuterX = Mathf.Max(centerSpine.RightOuterX, nextPos.x + TileW * 0.5f);
            }
            return;
        }

        // Currently traveling along a horizontal bridge between vertical columns.
        // Measure clear horizontal gap between the adjacent vertical column's outer bounding edge
        // (including protruding perpendicular doubles) and the inner edge of the next vertical column.
        bool canTurnBackVertical = false;
        if (!state.BridgeNeedsTileBeforeTurn && !state.TipIsDouble)
        {
            // Turning flush under/above this horizontal bridge tile's outer half places the next column's
            // inner edge directly at state.TipPos.x.
            float projectedNextColInnerX = state.TipPos.x;
            float clearGap = bendSign * (projectedNextColInnerX - state.BridgePrevColumnOuterX);
            canTurnBackVertical = clearGap >= VerticalBridgeMinClearGap - 0.5f;
        }

        if (!canTurnBackVertical)
        {
            if (isDouble)
            {
                // Straight-run perpendicular vertical double inside a horizontal bridge.
                float myExtent = TileW * 0.5f;
                nextPos = state.TipPos + state.TipDir * (state.TipHalfExtent + TileGap + myExtent);
                rotZ = DirectionToRotation(state.TipDir, isDouble: true);
                nextState = state;
                nextState.TipPos = nextPos;
                nextState.TipHalfExtent = myExtent;
                nextState.TipIsDouble = true;
                nextState.BridgeNeedsTileBeforeTurn = true;
                nextState.IsOnCenterSpine = false;
                return;
            }

            float turnHalf = TileH * 0.5f;
            nextPos = state.TipPos + state.TipDir * (state.TipHalfExtent + TileGap + turnHalf);
            rotZ = DirectionToRotation(state.TipDir, isDouble: false);
            nextState = new ArmLayoutState
            {
                TipPos = nextPos,
                TipDir = state.TipDir,
                TipHalfExtent = turnHalf,
                TipIsDouble = false,
                TurnStepsRemaining = state.TurnStepsRemaining,
                PendingReverseDir = state.PendingReverseDir,
                ColumnSpanY = 0f,
                ColumnOuterBoundX = state.ColumnOuterBoundX,
                BridgePrevColumnOuterX = state.BridgePrevColumnOuterX,
                BridgeNeedsTileBeforeTurn = false,
                NextVerticalAttachOffsetX = 0f,
                IsOnCenterSpine = false
            };
            return;
        }

        // Horizontal bridge reached the 1.25x-1.85x clear column gap -> turn 90 deg back into a vertical column.
        Vector2 revDir = state.PendingReverseDir;
        if (revDir.sqrMagnitude < 0.25f)
        {
            revDir = state.TipPos.y >= 0f ? Vector2.down : Vector2.up;
        }

        if (isDouble)
        {
            ComputeCornerTurnDoublePlacement(
                state,
                newDir: revDir,
                nextTurnSteps: 0,
                nextPendingReverseDir: -revDir,
                out nextPos,
                out rotZ,
                out nextState);

            // Subsequent vertical tile attaches centered on the staggered corner double's outer long face
            // (aligned with the double's center divider line, matching DominoPlacer.cs).
            nextState.ColumnSpanY = TileW;
            nextState.ColumnOuterBoundX = nextPos.x + bendSign * (TileH * 0.5f);
            nextState.BridgePrevColumnOuterX = 0f;
            nextState.BridgeNeedsTileBeforeTurn = false;
            nextState.NextVerticalAttachOffsetX = 0f;
            nextState.IsOnCenterSpine = false;
            return;
        }

        float reverseHalf = TileH * 0.5f;
        float offsetAlongPrev = Mathf.Max(0f, state.TipHalfExtent - TileW * 0.5f);
        nextPos = state.TipPos + state.TipDir * offsetAlongPrev + revDir * (TileW * 0.5f + TileGap + reverseHalf);
        rotZ = DirectionToRotation(revDir, isDouble: false);
        nextState = new ArmLayoutState
        {
            TipPos = nextPos,
            TipDir = revDir,
            TipHalfExtent = reverseHalf,
            TipIsDouble = false,
            TurnStepsRemaining = 0,
            PendingReverseDir = -revDir,
            ColumnSpanY = TileH,
            ColumnOuterBoundX = nextPos.x + bendSign * (TileW * 0.5f),
            BridgePrevColumnOuterX = 0f,
            BridgeNeedsTileBeforeTurn = false,
            NextVerticalAttachOffsetX = 0f,
            IsOnCenterSpine = false
        };
    }

    private static void ComputeCornerTurnDoublePlacement(
        ArmLayoutState state,
        Vector2 newDir,
        int nextTurnSteps,
        Vector2 nextPendingReverseDir,
        out Vector2 nextPos,
        out float rotZ,
        out ArmLayoutState nextState)
    {
        Vector2 prevDir = state.TipDir;
        float prevHalfAlongPrev = state.TipHalfExtent;
        float prevHalfAlongNew = state.TipIsDouble ? TileH * 0.5f : TileW * 0.5f;
        float doubleHalfAlongNew = TileW * 0.5f;

        // Staggered half-tile 90-degree L-corner hinge geometry:
        // Step laterally by 1 tile short-side toward newDir and shift forward by half a tile (0.5 * TileH)
        // along prevDir so ONLY the double's trailing half touches the previous tile's matching outer half,
        // and the next tile exits centered on the double's outer long face (aligned with its center divider).
        float offsetAlongPrev = prevHalfAlongPrev;
        nextPos = state.TipPos
                + prevDir * offsetAlongPrev
                + newDir * (prevHalfAlongNew + TileGap + doubleHalfAlongNew);

        // Parallel to prevDir == perpendicular to newDir (Horizontal for H->V, Vertical for V->H).
        rotZ = DirectionToRotation(newDir, isDouble: true);
        nextState = new ArmLayoutState
        {
            TipPos = nextPos,
            TipDir = newDir,
            TipHalfExtent = doubleHalfAlongNew,
            TipIsDouble = true,
            TurnStepsRemaining = nextTurnSteps,
            PendingReverseDir = nextPendingReverseDir
        };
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

    private void OnDestroy()
    {
        RoatanVisualAssets.ThemeApplied -= OnThemeApplied;
    }

    private void OnThemeApplied(RoatanThemeDefinition theme)
    {
        RefreshThemeVisuals();
    }

    public void RefreshThemeVisuals()
    {
        for (int i = 0; i < spawnedTileRefs.Count; i++)
        {
            SpawnedBoardTileRef tileRef = spawnedTileRefs[i];
            if (tileRef.FaceImg == null && tileRef.ShadowImg == null) continue;
            Sprite updated = RoatanVisualAssets.GetDominoSprite(tileRef.TopPip, tileRef.BottomPip);
            if (tileRef.FaceImg != null) tileRef.FaceImg.sprite = updated;
            if (tileRef.ShadowImg != null) tileRef.ShadowImg.sprite = updated;
        }
    }

    private void SpawnBoardTile(Sprite sprite, int topPip, int bottomPip, Vector2 pos, float rotZ, bool animate, bool slammed)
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
        spawnedTileRefs.Add(new SpawnedBoardTileRef
        {
            TopPip = topPip,
            BottomPip = bottomPip,
            ShadowImg = shadowImg,
            FaceImg = faceImg
        });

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
            if (spawnedSlots.Count > 0)
            {
                EmptyFeltTapped?.Invoke();
            }
        }
    }
}
