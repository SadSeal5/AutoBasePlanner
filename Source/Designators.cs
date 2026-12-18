using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace AutoBasePlanner
{
    public class Designator_RoomPlanner : Designator
    {
        private const int CostRefreshIntervalTicks = 60;
        private const int WindowId = 984514;
        private const int MinAutoFillCells = 9;
        private const int MaxAutoFillCells = 600;

        private static readonly RoomCategory[] Categories = (RoomCategory[])Enum.GetValues(typeof(RoomCategory));

        private readonly Dictionary<RoomType, RoomProfile> fallbackProfiles = new Dictionary<RoomType, RoomProfile>();
        private readonly HashSet<IntVec3> afInteriorSet = new HashSet<IntVec3>();
        private readonly List<IntVec3> afInteriorList = new List<IntVec3>();
        private readonly HashSet<IntVec3> afBoundaryVisited = new HashSet<IntVec3>();
        private readonly List<IntVec3> afWallList = new List<IntVec3>();
        private readonly List<IntVec3> afDoorList = new List<IntVec3>();
        private readonly List<IntVec3> afBlockedList = new List<IntVec3>();
        private readonly List<IntVec3> afImpassableList = new List<IntVec3>();
        private readonly HashSet<IntVec3> afReservedInteractSet = new HashSet<IntVec3>();
        private readonly List<IntVec3> afReservedInteractList = new List<IntVec3>();
        private readonly List<IntVec3> singleCellBuffer = new List<IntVec3>(1);

        private static CachedDef<TerrainDef> sterileTileDefCache;

        private RoomCategory selectedCategory = RoomCategory.Production;
        private RoomType selectedRoomType = RoomType.Kitchen;
        private int selectedSavedIndex;
        private BaseTier selectedTier = BaseTier.Auto;
        private PlacementMode placementMode = PlacementMode.InsaatTaslagi;
        private Rot4 currentRotation = Rot4.North;
        private bool autoClearObstacles = true;
        private bool isMirrored;
        private bool fillExistingRoom;
        private Vector2 savedGridScroll;
        private Vector2 hudScrollPos;

        private (RoomCategory cat, RoomType roomType, int savedIdx, BaseTier tier, Rot4 rot, bool mirrored, int customCount, int profileRev, int mapId, bool sterileResearched, int stoneTickBucket) cachedStampKey;
        private List<BlueprintCell> cachedStampLayout;
        private bool hasStampCache;

        private (int w, int h, int minRelX, int minRelZ, RoomType roomType, BaseTier tier, Rot4 rot, bool mirrored, int profileRev, int mapId, bool sterileResearched, int stoneTickBucket) cachedDragKey;
        private List<BlueprintCell> cachedDragLayout;
        private bool hasDragCache;

        private (int roomId, int cellCount, RoomType roomType, BaseTier tier, int profileRev, int mapId, bool sterileResearched, int stoneTickBucket, int blockedHash, int impassableHash, int doorHash, int interactHash, int terrainHash, IntVec3 originCenter) cachedAutoFillKey;
        private List<BlueprintCell> cachedAutoFillLayout;
        private bool hasAutoFillCache;

        private (int mapId, IntVec3 cell, int frameBucket, RoomType roomType, BaseTier tier, int profileRev) cachedAfScanKey;
        private bool hasAfScanCache;
        private bool cachedAfScanValid;
        private IntVec3 cachedAfScanOrigin;

        private List<ResourceCostEntry> cachedCosts;
        private List<BlueprintCell> lastCostLayout;
        private Map lastCostMap;
        private int lastCostRefreshTick = -1;
        private bool costsDirty = true;

        public override DrawStyleCategoryDef DrawStyleCategory =>
            (IsAutoFillActive || IsSavedCategory) ? null : DrawStyleCategoryDefOf.FilledRectangle;

        public override bool DragDrawMeasurements => !IsAutoFillActive && !IsSavedCategory;

        private BaseTier ActiveTier => selectedTier == BaseTier.Auto ? TechAnalyzer.GetAutoTier() : selectedTier;
        private int CustomVariationCount => AutoBasePlannerMod.Settings?.CustomVariations?.Count ?? 0;
        private int ProfileRevision => AutoBasePlannerMod.Settings?.ProfileRevision ?? 0;
        private bool IsSavedCategory => selectedCategory == RoomCategory.Saved;
        private bool IsAutoFillActive => fillExistingRoom && !IsSavedCategory;

        private bool IsActivelyDraggingMultiCell
        {
            get
            {
                if (IsAutoFillActive || IsSavedCategory)
                    return false;

                var dragger = Find.DesignatorManager?.Dragger;
                return dragger != null &&
                       dragger.Dragging &&
                       dragger.DragCells != null &&
                       dragger.DragCells.Count > 1;
            }
        }

        public Designator_RoomPlanner()
        {
            defaultLabel = "ABP_Designator_RoomLabel".Translate();
            defaultDesc = "ABP_Designator_RoomDesc".Translate();
            icon = ContentFinder<Texture2D>.Get("UI/AutoBasePlanner/RoomPlanner", false)
                ?? ContentFinder<Texture2D>.Get("UI/Designators/PlanOn", true);
            soundSucceeded = SoundDefOf.Designate_PlanAdd;
            soundDragSustain = SoundDefOf.Designate_DragStandard;
            soundDragChanged = SoundDefOf.Designate_DragStandard_Changed;
            useMouseIcon = true;
        }

        public override AcceptanceReport CanDesignateCell(IntVec3 c)
        {
            return c.InBounds(Map) && !c.Fogged(Map);
        }

        public override void Selected()
        {
            base.Selected();
            hasAfScanCache = false;
            hasAutoFillCache = false;
        }

        public override void SelectedUpdate()
        {
            base.SelectedUpdate();
            if (Map == null)
                return;

            IntVec3 mouseCell = UI.MouseCell();
            if (IsAutoFillActive)
            {
                if (TryGetAutoFillLayout(mouseCell, out IntVec3 originCenter, out List<BlueprintCell> afLayout))
                {
                    if (afLayout.Count > 0)
                        PlacementEngine.DrawGhostLayout(Map, originCenter, afLayout, placementMode, autoClearObstacles, skipExistingEdifices: true);
                }
                else if (mouseCell.InBounds(Map))
                {
                    singleCellBuffer.Clear();
                    singleCellBuffer.Add(mouseCell);
                    GenDraw.DrawFieldEdges(singleCellBuffer, Color.red);
                }
                return;
            }

            if (IsActivelyDraggingMultiCell)
                return;

            List<BlueprintCell> layout = GetCachedStampLayout();
            if (layout.Count > 0)
                PlacementEngine.DrawGhostLayout(Map, mouseCell, layout, placementMode, autoClearObstacles);
        }

        public override void RenderHighlight(List<IntVec3> dragCells)
        {
            if (Map == null || dragCells == null || dragCells.Count <= 1)
                return;

            if (IsAutoFillActive || IsSavedCategory)
                return;

            CellRect dragRect = ComputeCellRect(dragCells);

            if (TryGetDragLayout(dragRect, out List<BlueprintCell> dragLayout, out _, out _, out _, out _))
            {
                if (dragLayout.Count > 0)
                    PlacementEngine.DrawGhostLayout(Map, dragRect.CenterCell, dragLayout, placementMode, autoClearObstacles);
            }
            else
            {
                GenDraw.DrawFieldEdges(dragCells, Color.red);
            }
        }

        public override void DesignateSingleCell(IntVec3 c)
        {
            singleCellBuffer.Clear();
            singleCellBuffer.Add(c);
            DesignateMultiCell(singleCellBuffer);
        }

        public override void DesignateMultiCell(IEnumerable<IntVec3> cells)
        {
            if (Map == null || cells == null)
                return;

            List<IntVec3> cellList = cells as List<IntVec3> ?? cells.ToList();
            if (cellList.Count == 0)
                return;

            CellRect rect = ComputeCellRect(cellList);
            IntVec3 center = rect.CenterCell;

            if (IsAutoFillActive)
            {
                ExecuteAutoFillAt(center);
                return;
            }

            if (IsSavedCategory)
            {
                List<BlueprintCell> savedLayout = GetCachedStampLayout();
                if (savedLayout.Count == 0)
                    return;

                PlacementEngine.PlaceLayout(Map, center, savedLayout, placementMode, autoClearObstacles);
                costsDirty = true;
                Finalize(true);
                return;
            }

            if (rect.Width == 1 && rect.Height == 1)
            {
                List<BlueprintCell> stampLayout = GetCachedStampLayout();
                if (stampLayout.Count == 0)
                    return;

                PlacementEngine.PlaceLayout(Map, center, stampLayout, placementMode, autoClearObstacles);
                costsDirty = true;
                Finalize(true);
                return;
            }

            if (!TryGetDragLayout(rect, out List<BlueprintCell> dragLayout, out RoomDefinition def, out _, out _, out bool tooLarge))
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                if (tooLarge)
                {
                    Messages.Message(
                        "ABP_Msg_DragTooLarge".Translate(RoomCatalog.MaxDragCells),
                        MessageTypeDefOf.RejectInput,
                        false);
                }
                else
                {
                    Messages.Message(
                        "ABP_Msg_DragTooSmall".Translate(
                            EnumLabels.GetRoomTypeLabel(selectedRoomType),
                            def.MinInteriorSize.x,
                            def.MinInteriorSize.z),
                        MessageTypeDefOf.RejectInput,
                        false);
                }
                return;
            }

            if (dragLayout.Count == 0)
                return;

            PlacementEngine.PlaceLayout(Map, center, dragLayout, placementMode, autoClearObstacles);
            costsDirty = true;
            Finalize(true);
        }

        public override void SelectedProcessInput(Event ev)
        {
            base.SelectedProcessInput(ev);
            if (ev == null)
                return;

            if (ev.type == EventType.KeyDown && ev.control && ev.keyCode == KeyCode.Z)
            {
                TryUndoLastPlacement();
                ev.Use();
                return;
            }

            if (!IsAutoFillActive)
            {
                if (KeyBindingDefOf.Designator_RotateLeft.KeyDownEvent)
                {
                    currentRotation.Rotate(RotationDirection.Counterclockwise);
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    ev.Use();
                    return;
                }

                if (KeyBindingDefOf.Designator_RotateRight.KeyDownEvent)
                {
                    currentRotation.Rotate(RotationDirection.Clockwise);
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    ev.Use();
                    return;
                }
            }

            if (ev.type == EventType.KeyDown)
            {
                if (ev.keyCode == KeyCode.F && !IsAutoFillActive)
                {
                    isMirrored = !isMirrored;
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.LeftBracket)
                {
                    StepSelection(-1);
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.RightBracket)
                {
                    StepSelection(1);
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    ev.Use();
                }
            }
        }

        public override void DoExtraGuiControls(float leftX, float bottomY)
        {
            List<BlueprintCell> activeLayout = ResolveHudPreviewLayout();
            MaterialPalette palette = StuffResolver.GetPalette(Map);
            List<ResourceCostEntry> costs = GetCachedCosts(activeLayout, palette);
            AutoBasePlannerMapComponent mapComp = Map?.GetComponent<AutoBasePlannerMapComponent>();

            bool hasUndo = mapComp != null && mapComp.UndoCount > 0;
            int readyCount = mapComp != null ? mapComp.CountReadyPendingPlans() : 0;

            string wallLabel = palette.WallMaterial != null ? palette.WallMaterial.LabelCap.ToString() : "-";
            string doorLabel = palette.DoorMaterial != null ? palette.DoorMaterial.LabelCap.ToString() : "-";
            string headerText = "ABP_HUD_Header".Translate("ABP_HUD_TitleRoom".Translate(), wallLabel, doorLabel);
            string hintText = GetControlsHintText();

            const float winWidth = 344f;
            const float pad = 10f;
            const float innerW = winWidth - pad * 2f;
            const float colGap = 4f;
            const float tabRowH = 24f;
            const float rowBtnH = 24f;
            const float rowStride = 27f;

            IReadOnlyList<RoomDefinition> categoryRooms = IsSavedCategory ? null : RoomCatalog.GetByCategory(selectedCategory);
            List<SavedVariation> savedVars = AutoBasePlannerMod.Settings?.CustomVariations;
            int itemCount = IsSavedCategory ? (savedVars?.Count ?? 0) : categoryRooms.Count;

            float gridH;
            float rawGridH = 0f;
            if (IsSavedCategory && itemCount == 0)
            {
                gridH = 28f;
            }
            else
            {
                int rows = (itemCount + 1) / 2;
                rawGridH = rows * rowStride - 3f;
                gridH = IsSavedCategory ? Mathf.Min(rawGridH, 132f) : rawGridH;
            }

            int controlRows;
            if (IsSavedCategory)
                controlRows = 2;
            else if (fillExistingRoom)
                controlRows = 4;
            else
                controlRows = 5;

            float controlsH = controlRows * rowStride;
            int shownCosts = Math.Min(4, costs.Count);
            float costH = shownCosts > 0 ? (18f + shownCosts * 19f + 4f) : 0f;
            float actionH = (hasUndo ? 30f : 0f) + (readyCount > 0 ? 30f : 0f);

            float maxWinHeight = Mathf.Max(220f, bottomY - 20f);

            MeasureHudHeights(innerW, headerText, hintText, out float headerH, out float hintH);
            float contentH = headerH + (tabRowH + 4f) + (gridH + 6f) + 5f + controlsH + 2f + hintH + costH + actionH;
            float desiredHeight = pad * 2f + contentH;
            bool needsScroll = desiredHeight > maxWinHeight + 0.5f;
            float bodyW = needsScroll ? innerW - 16f : innerW;

            if (needsScroll)
            {
                MeasureHudHeights(bodyW, headerText, hintText, out headerH, out hintH);
                contentH = headerH + (tabRowH + 4f) + (gridH + 6f) + 5f + controlsH + 2f + hintH + costH + actionH;
                desiredHeight = pad * 2f + contentH;
            }

            float colW = (bodyW - colGap) / 2f;
            float actualWinHeight = Mathf.Min(desiredHeight, maxWinHeight);
            float winY = Mathf.Max(10f, bottomY - actualWinHeight - 10f);
            Rect winRect = new Rect(leftX, winY, winWidth, actualWinHeight);

            Find.WindowStack.ImmediateWindow(WindowId, winRect, WindowLayer.GameUI, () =>
            {
                if (needsScroll)
                {
                    Rect outRect = new Rect(pad, pad, innerW, actualWinHeight - pad * 2f);
                    Rect viewRect = new Rect(0f, 0f, bodyW, contentH);
                    Widgets.BeginScrollView(outRect, ref hudScrollPos, viewRect);
                }

                float bodyX = needsScroll ? 0f : pad;
                float y = needsScroll ? 0f : pad;

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.Label(new Rect(bodyX, y, bodyW, headerH), headerText);
                y += headerH;

                DrawCategoryTabs(new Rect(bodyX, y, bodyW, tabRowH));
                y += tabRowH + 4f;

                DrawRoomGrid(new Rect(bodyX, y, bodyW, gridH), rawGridH, colW, colGap, rowBtnH, rowStride, categoryRooms, savedVars);
                y += gridH + 6f;

                Widgets.DrawLineHorizontal(bodyX, y, bodyW);
                y += 5f;

                y = DrawControlsGrid(bodyX, y, bodyW, colW, colGap, rowBtnH, rowStride);
                y += 2f;

                Text.Font = GameFont.Tiny;
                Color prevColor = GUI.color;
                GUI.color = new Color(0.82f, 0.85f, 0.9f);
                Widgets.Label(new Rect(bodyX, y, bodyW, hintH), hintText);
                GUI.color = prevColor;
                y += hintH;

                if (shownCosts > 0)
                {
                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(bodyX, y, bodyW, 18f), "ABP_HUD_CostHeader".Translate());
                    y += 18f;
                    for (int i = 0; i < shownCosts; i++)
                    {
                        ResourceCostEntry entry = costs[i];
                        GUI.color = entry.Owned < entry.Required ? Color.red : Color.white;
                        Widgets.Label(new Rect(bodyX, y, bodyW, 18f), $"{entry.Def.LabelCap}: {entry.Required} / {entry.Owned}");
                        y += 19f;
                    }
                    GUI.color = Color.white;
                    y += 4f;
                }

                Text.Font = GameFont.Small;
                if (hasUndo)
                {
                    if (Widgets.ButtonText(new Rect(bodyX, y, bodyW, 26f), "ABP_HUD_Undo".Translate()))
                        TryUndoLastPlacement();
                    y += 30f;
                }

                if (readyCount > 0)
                {
                    if (Widgets.ButtonText(new Rect(bodyX, y, bodyW, 26f), "ABP_HUD_UpgradeReady".Translate(readyCount)))
                    {
                        int upgraded = mapComp.UpgradeReadyPlans();
                        hasAutoFillCache = false;
                        hasAfScanCache = false;
                        costsDirty = true;
                        Messages.Message("ABP_Msg_UpgradedReady".Translate(upgraded), MessageTypeDefOf.PositiveEvent, false);
                    }
                }

                if (needsScroll)
                    Widgets.EndScrollView();

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            });
        }

        private static void MeasureHudHeights(float width, string headerText, string hintText, out float headerH, out float hintH)
        {
            GameFont prevFont = Text.Font;
            Text.Font = GameFont.Small;
            headerH = Mathf.Max(20f, Text.CalcHeight(headerText, width)) + 4f;
            Text.Font = GameFont.Tiny;
            hintH = Mathf.Max(18f, Text.CalcHeight(hintText, width)) + 4f;
            Text.Font = prevFont;
        }

        private void DrawCategoryTabs(Rect rowRect)
        {
            const float tabGap = 3f;
            float tabW = (rowRect.width - tabGap * (Categories.Length - 1)) / Categories.Length;

            Text.Font = GameFont.Tiny;
            for (int i = 0; i < Categories.Length; i++)
            {
                RoomCategory cat = Categories[i];
                Rect tabRect = new Rect(rowRect.x + i * (tabW + tabGap), rowRect.y, tabW, rowRect.height);
                bool active = selectedCategory == cat;

                Color prevCol = GUI.color;
                if (active)
                    GUI.color = new Color(0.65f, 0.88f, 1f);

                if (Widgets.ButtonText(tabRect, EnumLabels.GetRoomCategoryLabel(cat)))
                    SelectCategory(cat);

                if (active)
                {
                    GUI.color = new Color(0.45f, 0.85f, 1f);
                    Widgets.DrawBox(tabRect, 1);
                }

                GUI.color = prevCol;
            }
        }

        private void DrawRoomGrid(
            Rect gridRect,
            float rawGridH,
            float colW,
            float colGap,
            float btnH,
            float rowStride,
            IReadOnlyList<RoomDefinition> categoryRooms,
            List<SavedVariation> savedVars)
        {
            Text.Font = GameFont.Tiny;
            if (IsSavedCategory)
            {
                int savedCount = savedVars?.Count ?? 0;
                if (savedCount == 0)
                {
                    Color prev = GUI.color;
                    GUI.color = Color.gray;
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label(gridRect, "ABP_HUD_NoSavedRooms".Translate());
                    Text.Anchor = TextAnchor.UpperLeft;
                    GUI.color = prev;
                    return;
                }

                selectedSavedIndex = Mathf.Clamp(selectedSavedIndex, 0, savedCount - 1);
                bool needsScroll = rawGridH > gridRect.height + 1f;
                float viewW = needsScroll ? gridRect.width - 16f : gridRect.width;
                float itemColW = (viewW - colGap) / 2f;
                Rect viewRect = new Rect(0f, 0f, viewW, rawGridH);

                if (needsScroll)
                    Widgets.BeginScrollView(gridRect, ref savedGridScroll, viewRect);

                float originX = needsScroll ? 0f : gridRect.x;
                float originY = needsScroll ? 0f : gridRect.y;

                for (int i = 0; i < savedCount; i++)
                {
                    SavedVariation v = savedVars[i];
                    int row = i / 2;
                    int col = i % 2;
                    Rect btnRect = new Rect(originX + col * (itemColW + colGap), originY + row * rowStride, itemColW, btnH);
                    string label = string.IsNullOrEmpty(v?.Name) ? $"#{i + 1}" : v.Name;
                    if (DrawSelectableGridButton(btnRect, label, i == selectedSavedIndex))
                    {
                        selectedSavedIndex = i;
                        InvalidateLayoutCache();
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    }
                }

                if (needsScroll)
                    Widgets.EndScrollView();
                return;
            }

            for (int i = 0; i < categoryRooms.Count; i++)
            {
                RoomDefinition def = categoryRooms[i];
                int row = i / 2;
                int col = i % 2;
                Rect btnRect = new Rect(gridRect.x + col * (colW + colGap), gridRect.y + row * rowStride, colW, btnH);
                if (DrawSelectableGridButton(btnRect, EnumLabels.GetRoomTypeLabel(def.Type), def.Type == selectedRoomType))
                {
                    selectedRoomType = def.Type;
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }
            }
        }

        private static bool DrawSelectableGridButton(Rect rect, string label, bool selected)
        {
            Color prev = GUI.color;
            if (selected)
                GUI.color = new Color(0.65f, 0.88f, 1f);

            bool clicked = Widgets.ButtonText(rect, label);

            if (selected)
            {
                GUI.color = new Color(0.45f, 0.85f, 1f);
                Widgets.DrawBox(rect, 1);
            }

            GUI.color = prev;
            return clicked;
        }

        private float DrawControlsGrid(float x, float y, float innerW, float colW, float colGap, float btnH, float rowStride)
        {
            Text.Font = GameFont.Tiny;
            float rightX = x + colW + colGap;

            if (IsSavedCategory)
            {
                if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_Mode".Translate(EnumLabels.GetModeLabel(placementMode))))
                    placementMode = placementMode == PlacementMode.SadecePlan ? PlacementMode.InsaatTaslagi : PlacementMode.SadecePlan;

                if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_AutoClear".Translate(autoClearObstacles ? "ABP_HUD_On".Translate() : "ABP_HUD_Off".Translate())))
                    autoClearObstacles = !autoClearObstacles;
                y += rowStride;

                if (Widgets.ButtonText(new Rect(x, y, innerW, btnH), "ABP_HUD_Mirror".Translate(isMirrored ? "ABP_HUD_On".Translate() : "ABP_HUD_Off".Translate())))
                {
                    isMirrored = !isMirrored;
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }
                return y + rowStride;
            }

            string modeLabel = fillExistingRoom
                ? "ABP_HUD_InteractionMode_AutoFill".Translate().Resolve()
                : "ABP_HUD_InteractionMode_Stamp".Translate().Resolve();
            if (Widgets.ButtonText(new Rect(x, y, innerW, btnH), "ABP_HUD_InteractionMode".Translate(modeLabel)))
            {
                fillExistingRoom = !fillExistingRoom;
                InvalidateLayoutCache();
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
            y += rowStride;

            if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_Tier".Translate(EnumLabels.GetTierLabel(selectedTier), EnumLabels.GetTierLabel(ActiveTier))))
            {
                selectedTier = (BaseTier)(((int)selectedTier + 1) % 4);
                InvalidateLayoutCache();
            }

            if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_Mode".Translate(EnumLabels.GetModeLabel(placementMode))))
                placementMode = placementMode == PlacementMode.SadecePlan ? PlacementMode.InsaatTaslagi : PlacementMode.SadecePlan;
            y += rowStride;

            RoomProfile profile = GetActiveProfile(selectedRoomType);

            if (!fillExistingRoom)
            {
                if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_RoomSize".Translate(EnumLabels.GetSizePresetLabel(profile.SizePreset))))
                {
                    profile.SizePreset = (RoomSizePreset)(((int)profile.SizePreset + 1) % 3);
                    CommitProfileChange();
                }

                if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_RoomFloor".Translate(EnumLabels.GetFloorPolicyLabel(profile.FloorPolicy))))
                {
                    profile.FloorPolicy = (RoomFloorPolicy)(((int)profile.FloorPolicy + 1) % 7);
                    CommitProfileChange();
                }
                y += rowStride;

                if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_RoomWalls".Translate(profile.IncludeWalls ? "ABP_HUD_WallsOn".Translate() : "ABP_HUD_WallsOff".Translate())))
                {
                    profile.IncludeWalls = !profile.IncludeWalls;
                    CommitProfileChange();
                }

                if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_AutoClear".Translate(autoClearObstacles ? "ABP_HUD_On".Translate() : "ABP_HUD_Off".Translate())))
                    autoClearObstacles = !autoClearObstacles;
                y += rowStride;

                if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_Mirror".Translate(isMirrored ? "ABP_HUD_On".Translate() : "ABP_HUD_Off".Translate())))
                {
                    isMirrored = !isMirrored;
                    InvalidateLayoutCache();
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }

                if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_CustomizeRoom".Translate()))
                    Find.WindowStack.Add(new Dialog_CustomizeRoom(selectedRoomType, InvalidateLayoutCache));
                y += rowStride;
            }
            else
            {
                if (Widgets.ButtonText(new Rect(x, y, colW, btnH), "ABP_HUD_RoomFloor".Translate(EnumLabels.GetFloorPolicyLabel(profile.FloorPolicy))))
                {
                    profile.FloorPolicy = (RoomFloorPolicy)(((int)profile.FloorPolicy + 1) % 7);
                    CommitProfileChange();
                }

                if (Widgets.ButtonText(new Rect(rightX, y, colW, btnH), "ABP_HUD_AutoClear".Translate(autoClearObstacles ? "ABP_HUD_On".Translate() : "ABP_HUD_Off".Translate())))
                    autoClearObstacles = !autoClearObstacles;
                y += rowStride;

                if (Widgets.ButtonText(new Rect(x, y, innerW, btnH), "ABP_HUD_CustomizeRoom".Translate()))
                    Find.WindowStack.Add(new Dialog_CustomizeRoom(selectedRoomType, InvalidateLayoutCache));
                y += rowStride;
            }

            return y;
        }

        private string GetControlsHintText()
        {
            if (IsAutoFillActive)
                return "ABP_HUD_ControlsHintAutoFill".Translate();
            if (IsSavedCategory)
                return "ABP_HUD_ControlsHintSaved".Translate(currentRotation.ToStringHuman());
            return "ABP_HUD_ControlsHint".Translate(currentRotation.ToStringHuman());
        }

        private void SelectCategory(RoomCategory cat)
        {
            if (selectedCategory == cat)
                return;

            selectedCategory = cat;
            if (cat != RoomCategory.Saved)
            {
                IReadOnlyList<RoomDefinition> rooms = RoomCatalog.GetByCategory(cat);
                if (rooms.Count > 0)
                    selectedRoomType = rooms[0].Type;
            }
            else
            {
                selectedSavedIndex = 0;
            }

            InvalidateLayoutCache();
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
        }

        private void StepSelection(int delta)
        {
            if (IsSavedCategory)
            {
                List<SavedVariation> vars = AutoBasePlannerMod.Settings?.CustomVariations;
                if (vars == null || vars.Count == 0)
                    return;

                selectedSavedIndex = ((selectedSavedIndex + delta) % vars.Count + vars.Count) % vars.Count;
                InvalidateLayoutCache();
                return;
            }

            IReadOnlyList<RoomDefinition> rooms = RoomCatalog.GetByCategory(selectedCategory);
            if (rooms.Count == 0)
                return;

            int idx = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i].Type == selectedRoomType)
                {
                    idx = i;
                    break;
                }
            }

            int nextIdx = ((idx + delta) % rooms.Count + rooms.Count) % rooms.Count;
            selectedRoomType = rooms[nextIdx].Type;
            InvalidateLayoutCache();
        }

        private RoomProfile GetActiveProfile(RoomType type)
        {
            if (AutoBasePlannerMod.Settings != null)
                return AutoBasePlannerMod.Settings.GetOrCreateRoomProfile(type);

            if (!fallbackProfiles.TryGetValue(type, out RoomProfile profile) || profile == null)
            {
                profile = RoomProfileDefaults.CreateDefault(type);
                fallbackProfiles[type] = profile;
            }
            return profile;
        }

        private void CommitProfileChange()
        {
            if (AutoBasePlannerMod.Settings != null)
            {
                AutoBasePlannerMod.Settings.MarkProfilesChanged();
                AutoBasePlannerMod.Settings.Write();
            }
            InvalidateLayoutCache();
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
        }

        private void InvalidateLayoutCache()
        {
            hasStampCache = false;
            hasDragCache = false;
            hasAutoFillCache = false;
            hasAfScanCache = false;
            costsDirty = true;
        }

        private static bool IsSterileTileResearched()
        {
            TerrainDef sterile = sterileTileDefCache.Resolve("SterileTile");
            return sterile != null && sterile.IsResearchFinished;
        }

        private List<BlueprintCell> ResolveHudPreviewLayout()
        {
            if (IsAutoFillActive)
            {
                return TryGetAutoFillLayout(UI.MouseCell(), out _, out List<BlueprintCell> afLayout)
                    ? afLayout
                    : null;
            }

            if (IsActivelyDraggingMultiCell)
            {
                var dragCells = Find.DesignatorManager?.Dragger?.DragCells;
                if (dragCells != null && dragCells.Count > 1 &&
                    TryGetDragLayout(ComputeCellRect(dragCells), out List<BlueprintCell> dragLayout, out _, out _, out _, out _))
                {
                    return dragLayout;
                }

                if (hasDragCache && cachedDragLayout != null)
                    return cachedDragLayout;
            }

            return GetCachedStampLayout();
        }

        private List<BlueprintCell> GetCachedStampLayout()
        {
            int mapId = Map?.uniqueID ?? -1;
            bool sterileResearched = IsSterileTileResearched();
            int stoneTickBucket = (Find.TickManager?.TicksGame ?? 0) / 120;
            var nextKey = (selectedCategory, selectedRoomType, selectedSavedIndex, ActiveTier, currentRotation, isMirrored, CustomVariationCount, ProfileRevision, mapId, sterileResearched, stoneTickBucket);
            if (!hasStampCache || cachedStampLayout == null || !cachedStampKey.Equals(nextKey))
            {
                cachedStampLayout = BuildStampOrSavedLayout(nextKey.selectedCategory, nextKey.selectedRoomType, nextKey.selectedSavedIndex, nextKey.ActiveTier, nextKey.currentRotation, nextKey.isMirrored)
                    ?? new List<BlueprintCell>();
                cachedStampKey = nextKey;
                hasStampCache = true;
                costsDirty = true;
            }
            return cachedStampLayout;
        }

        private List<BlueprintCell> BuildStampOrSavedLayout(
            RoomCategory category,
            RoomType roomType,
            int savedIdx,
            BaseTier tier,
            Rot4 rot,
            bool mirrored)
        {
            if (category == RoomCategory.Saved)
            {
                List<SavedVariation> vars = AutoBasePlannerMod.Settings?.CustomVariations;
                if (vars == null || vars.Count == 0)
                    return new List<BlueprintCell>();

                int idx = Mathf.Clamp(savedIdx, 0, vars.Count - 1);
                List<BlueprintCell> source = vars[idx]?.Cells;
                if (source == null || source.Count == 0)
                    return new List<BlueprintCell>();

                List<BlueprintCell> result = new List<BlueprintCell>(source.Count);
                for (int i = 0; i < source.Count; i++)
                {
                    BlueprintCell cell = source[i];
                    if (cell != null)
                        result.Add(cell.Transform(rot, mirrored));
                }
                return result;
            }

            RoomProfile profile = GetActiveProfile(roomType);
            return RoomBlueprintGenerator.GenerateSingleRoom(roomType, tier, profile, rot, mirrored, Map);
        }

        private bool TryGetDragLayout(
            CellRect dragRect,
            out List<BlueprintCell> layout,
            out RoomDefinition def,
            out int localW,
            out int localH,
            out bool tooLarge)
        {
            def = RoomCatalog.Get(selectedRoomType);
            RoomProfile profile = GetActiveProfile(selectedRoomType);
            int wallMargin = profile.IncludeWalls ? 2 : 0;
            bool swapAxes = currentRotation == Rot4.East || currentRotation == Rot4.West;
            localW = swapAxes ? dragRect.Height : dragRect.Width;
            localH = swapAxes ? dragRect.Width : dragRect.Height;

            if (dragRect.Area > RoomCatalog.MaxDragCells)
            {
                tooLarge = true;
                layout = null;
                hasDragCache = false;
                cachedDragLayout = null;
                return false;
            }

            tooLarge = false;
            if (localW < def.MinInteriorSize.x + wallMargin || localH < def.MinInteriorSize.z + wallMargin)
            {
                layout = null;
                hasDragCache = false;
                cachedDragLayout = null;
                return false;
            }

            IntVec3 center = dragRect.CenterCell;
            int desiredMinRelX = dragRect.minX - center.x;
            int desiredMinRelZ = dragRect.minZ - center.z;
            int mapId = Map?.uniqueID ?? -1;
            bool sterileResearched = IsSterileTileResearched();
            int stoneTickBucket = (Find.TickManager?.TicksGame ?? 0) / 120;
            var nextKey = (dragRect.Width, dragRect.Height, desiredMinRelX, desiredMinRelZ, selectedRoomType, ActiveTier, currentRotation, isMirrored, ProfileRevision, mapId, sterileResearched, stoneTickBucket);

            if (!hasDragCache || cachedDragLayout == null || !cachedDragKey.Equals(nextKey))
            {
                cachedDragLayout = BuildDraggedRectLayout(localW, localH, desiredMinRelX, desiredMinRelZ, profile);
                cachedDragKey = nextKey;
                hasDragCache = true;
                costsDirty = true;
            }

            layout = cachedDragLayout;
            return true;
        }

        private List<BlueprintCell> BuildDraggedRectLayout(
            int localW,
            int localH,
            int desiredMinRelX,
            int desiredMinRelZ,
            RoomProfile profile)
        {
            CellRect localRect = new CellRect(0, 0, localW, localH);
            List<BlueprintCell> rawCells = RoomBlueprintGenerator.GenerateRoomRect(
                selectedRoomType,
                ActiveTier,
                profile,
                localRect,
                currentRotation,
                isMirrored,
                Map);

            int minX = 0;
            int maxX = localW - 1;
            int minZ = 0;
            int maxZ = localH - 1;
            if (isMirrored)
            {
                minX = -(localW - 1);
                maxX = 0;
            }

            IntVec3 c0 = new IntVec3(minX, 0, minZ).RotatedBy(currentRotation);
            IntVec3 c1 = new IntVec3(maxX, 0, maxZ).RotatedBy(currentRotation);
            int outMinX = Math.Min(c0.x, c1.x);
            int outMinZ = Math.Min(c0.z, c1.z);
            IntVec3 shift = new IntVec3(desiredMinRelX - outMinX, 0, desiredMinRelZ - outMinZ);

            if (shift == IntVec3.Zero)
                return rawCells;

            List<BlueprintCell> shifted = new List<BlueprintCell>(rawCells.Count);
            for (int i = 0; i < rawCells.Count; i++)
            {
                BlueprintCell cell = rawCells[i];
                if (cell == null)
                    continue;

                shifted.Add(new BlueprintCell(
                    cell.Offset + shift,
                    cell.BuildingDefName,
                    cell.Rotation,
                    cell.IsMineDesignation,
                    cell.StuffDefName,
                    cell.TerrainDefName));
            }
            return shifted;
        }

        private void ExecuteAutoFillAt(IntVec3 cell)
        {
            if (!TryGetAutoFillLayout(cell, out IntVec3 originCenter, out List<BlueprintCell> afLayout))
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                Messages.Message("ABP_Msg_AutoFillInvalidRoom".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (afLayout.Count == 0)
            {
                Messages.Message("ABP_Msg_AutoFillNothingToPlace".Translate(), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            PlacementEngine.PlaceLayout(Map, originCenter, afLayout, placementMode, autoClearObstacles, skipExistingEdifices: true);
            hasAutoFillCache = false;
            hasAfScanCache = false;
            costsDirty = true;
            Finalize(true);
        }

        private bool TryGetAutoFillLayout(IntVec3 cell, out IntVec3 originCenter, out List<BlueprintCell> layout)
        {
            originCenter = IntVec3.Invalid;
            layout = null;

            if (Map == null || !cell.InBounds(Map) || cell.Fogged(Map))
                return false;

            int mapId = Map.uniqueID;
            int currentTick = Find.TickManager?.TicksGame ?? 0;
            int frameBucket = RealTime.frameCount / 10;
            var scanKey = (mapId, cell, frameBucket, selectedRoomType, ActiveTier, ProfileRevision);
            if (hasAfScanCache && cachedAfScanKey.Equals(scanKey))
            {
                if (!cachedAfScanValid)
                    return false;

                if (hasAutoFillCache && cachedAutoFillLayout != null)
                {
                    originCenter = cachedAfScanOrigin;
                    layout = cachedAutoFillLayout;
                    return true;
                }
            }

            Room room = cell.GetRoom(Map);
            if (room == null ||
                room.TouchesMapEdge ||
                !room.ProperRoom ||
                room.CellCount < MinAutoFillCells ||
                room.CellCount > MaxAutoFillCells)
            {
                cachedAfScanKey = scanKey;
                cachedAfScanValid = false;
                hasAfScanCache = true;
                return false;
            }

            afInteriorSet.Clear();
            afInteriorList.Clear();
            afBoundaryVisited.Clear();
            afWallList.Clear();
            afDoorList.Clear();
            afBlockedList.Clear();
            afImpassableList.Clear();
            afReservedInteractSet.Clear();
            afReservedInteractList.Clear();

            int minX = int.MaxValue;
            int minZ = int.MaxValue;
            int maxX = int.MinValue;
            int maxZ = int.MinValue;

            foreach (IntVec3 c in room.Cells)
            {
                if (!c.InBounds(Map))
                    continue;

                if (afInteriorSet.Add(c))
                {
                    afInteriorList.Add(c);
                    if (c.x < minX) minX = c.x;
                    if (c.z < minZ) minZ = c.z;
                    if (c.x > maxX) maxX = c.x;
                    if (c.z > maxZ) maxZ = c.z;
                }
            }

            if (afInteriorList.Count < MinAutoFillCells)
            {
                cachedAfScanKey = scanKey;
                cachedAfScanValid = false;
                hasAfScanCache = true;
                return false;
            }

            CellRect boundingRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
            originCenter = boundingRect.CenterCell;

            int terrainHashXor = 0;
            int terrainHashSum = 0;

            for (int i = 0; i < afInteriorList.Count; i++)
            {
                IntVec3 c = afInteriorList[i];
                TerrainDef cellTerrain = c.GetTerrain(Map);
                int th = cellTerrain != null ? cellTerrain.shortHash : 0;
                unchecked
                {
                    int ch = (c.x * 73856093) ^ (c.z * 19349663) ^ (th * 83492791);
                    ch ^= (ch >> 16);
                    terrainHashXor ^= ch;
                    terrainHashSum += ch;
                }

                bool cellBlocked = false;
                bool cellImpassable = false;
                List<Thing> things = c.GetThingList(Map);
                for (int tIdx = 0; tIdx < things.Count; tIdx++)
                {
                    Thing t = things[tIdx];
                    if (!TryGetStructureThingDef(t, out ThingDef td, out _))
                        continue;

                    if ((td.building != null && td.building.isEdifice) || td.passability == Traversability.Impassable)
                    {
                        if (!cellBlocked)
                        {
                            afBlockedList.Add(c);
                            cellBlocked = true;
                        }

                        if (!cellImpassable && td.passability == Traversability.Impassable)
                        {
                            afImpassableList.Add(c);
                            cellImpassable = true;
                        }
                    }

                    if (t.Position == c && td.hasInteractionCell)
                    {
                        IntVec3 interactCell = t.Position + td.interactionCellOffset.RotatedBy(t.Rotation);
                        if (afInteriorSet.Contains(interactCell) && afReservedInteractSet.Add(interactCell))
                            afReservedInteractList.Add(interactCell);
                    }
                }

                for (int d = 0; d < GenAdj.CardinalDirections.Length; d++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[d];
                    if (!n.InBounds(Map) || afInteriorSet.Contains(n) || !afBoundaryVisited.Add(n))
                        continue;

                    ClassifyBoundaryCell(n, out bool isDoor, out bool isWall);
                    if (isDoor)
                        afDoorList.Add(n);
                    else if (isWall)
                        afWallList.Add(n);
                }
            }

            bool sterileResearched = IsSterileTileResearched();
            int stoneTickBucket = currentTick / 120;
            int blockedHash = HashCellList(afBlockedList);
            int impassableHash = HashCellList(afImpassableList);
            int doorHash = HashCellList(afDoorList);
            int interactHash = HashCellList(afReservedInteractList);
            int terrainHash = unchecked((afInteriorList.Count * 397) ^ terrainHashXor ^ (terrainHashSum * 17));

            var nextKey = (
                room.ID,
                room.CellCount,
                selectedRoomType,
                ActiveTier,
                ProfileRevision,
                mapId,
                sterileResearched,
                stoneTickBucket,
                blockedHash,
                impassableHash,
                doorHash,
                interactHash,
                terrainHash,
                originCenter);

            if (!hasAutoFillCache || cachedAutoFillLayout == null || !cachedAutoFillKey.Equals(nextKey))
            {
                RoomProfile profile = GetActiveProfile(selectedRoomType);
                cachedAutoFillLayout = RoomBlueprintGenerator.GenerateAutoFillRoom(
                    selectedRoomType,
                    ActiveTier,
                    profile,
                    afInteriorList,
                    afWallList,
                    afDoorList,
                    afBlockedList,
                    afImpassableList,
                    afReservedInteractList,
                    originCenter,
                    Map) ?? new List<BlueprintCell>();
                cachedAutoFillKey = nextKey;
                hasAutoFillCache = true;
                costsDirty = true;
            }

            cachedAfScanKey = scanKey;
            cachedAfScanOrigin = originCenter;
            cachedAfScanValid = true;
            hasAfScanCache = true;

            layout = cachedAutoFillLayout;
            return true;
        }

        private static bool TryGetStructureThingDef(Thing t, out ThingDef td, out bool isDoor)
        {
            if (t is Building_Door)
            {
                td = t.def;
                isDoor = true;
                return td != null;
            }

            if (t is Building b)
            {
                td = b.def;
                isDoor = LayoutGeometry.IsDoorDef(td);
                return td != null;
            }

            if (t is Blueprint_Install bi)
            {
                td = bi.ThingToInstall?.def;
                isDoor = LayoutGeometry.IsDoorDef(td);
                return td != null;
            }

            if (t is Blueprint bp)
            {
                td = bp.def.entityDefToBuild as ThingDef;
                isDoor = LayoutGeometry.IsDoorDef(td);
                return td != null;
            }

            if (t is Frame fr)
            {
                td = fr.def.entityDefToBuild as ThingDef;
                isDoor = LayoutGeometry.IsDoorDef(td);
                return td != null;
            }

            td = null;
            isDoor = false;
            return false;
        }

        private static int HashCellList(List<IntVec3> cells)
        {
            if (cells == null || cells.Count == 0)
                return 0;

            unchecked
            {
                int xor = 0;
                int sum = 0;
                for (int i = 0; i < cells.Count; i++)
                {
                    IntVec3 c = cells[i];
                    int h = c.x * 73856093 ^ c.z * 19349663;
                    h ^= (h >> 16);
                    xor ^= h;
                    sum += h;
                }
                return (cells.Count * 397) ^ xor ^ (sum * 17);
            }
        }

        private void ClassifyBoundaryCell(IntVec3 n, out bool isDoor, out bool isWall)
        {
            isDoor = false;
            isWall = false;
            List<Thing> things = n.GetThingList(Map);
            for (int i = 0; i < things.Count; i++)
            {
                if (!TryGetStructureThingDef(things[i], out ThingDef td, out bool tIsDoor))
                    continue;

                if (tIsDoor)
                {
                    isDoor = true;
                    return;
                }

                if (td.mineable ||
                    LayoutGeometry.IsWallDef(td) ||
                    td.passability == Traversability.Impassable)
                {
                    isWall = true;
                }
            }
        }

        private List<ResourceCostEntry> GetCachedCosts(List<BlueprintCell> layout, MaterialPalette palette)
        {
            int currentTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            if (costsDirty ||
                cachedCosts == null ||
                lastCostMap != Map ||
                !ReferenceEquals(lastCostLayout, layout) ||
                currentTick < lastCostRefreshTick ||
                currentTick - lastCostRefreshTick >= CostRefreshIntervalTicks)
            {
                cachedCosts = PlacementEngine.ComputeCostSummary(Map, layout, palette);
                lastCostLayout = layout;
                lastCostMap = Map;
                lastCostRefreshTick = currentTick;
                costsDirty = false;
            }
            return cachedCosts;
        }

        private void TryUndoLastPlacement()
        {
            AutoBasePlannerMapComponent mapComp = Map?.GetComponent<AutoBasePlannerMapComponent>();
            if (mapComp != null && mapComp.UndoLastPlacement(out int removedBp, out int removedDes))
            {
                hasAutoFillCache = false;
                hasAfScanCache = false;
                costsDirty = true;
                SoundDefOf.Designate_PlanRemove.PlayOneShotOnCamera();
                Messages.Message(
                    "ABP_Msg_UndoSuccess".Translate(removedBp, removedDes),
                    MessageTypeDefOf.NeutralEvent,
                    false);
            }
            else
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
            }
        }

        internal static CellRect ComputeCellRect(List<IntVec3> cells)
        {
            int minX = int.MaxValue;
            int minZ = int.MaxValue;
            int maxX = int.MinValue;
            int maxZ = int.MinValue;
            for (int i = 0; i < cells.Count; i++)
            {
                IntVec3 c = cells[i];
                if (c.x < minX) minX = c.x;
                if (c.z < minZ) minZ = c.z;
                if (c.x > maxX) maxX = c.x;
                if (c.z > maxZ) maxZ = c.z;
            }
            return CellRect.FromLimits(minX, minZ, maxX, maxZ);
        }
    }

    public class Designator_SaveVariation : Designator
    {
        public override DrawStyleCategoryDef DrawStyleCategory => DrawStyleCategoryDefOf.FilledRectangle;
        public override bool DragDrawMeasurements => true;

        public Designator_SaveVariation()
        {
            defaultLabel = "ABP_Designator_SaveLabel".Translate();
            defaultDesc = "ABP_Designator_SaveDesc".Translate();
            icon = ContentFinder<Texture2D>.Get("UI/AutoBasePlanner/SaveVariation", false)
                ?? ContentFinder<Texture2D>.Get("UI/Designators/PlanCopySelection", true);
            soundDragSustain = SoundDefOf.Designate_DragStandard;
            soundDragChanged = SoundDefOf.Designate_DragStandard_Changed;
            useMouseIcon = true;
        }

        public override AcceptanceReport CanDesignateCell(IntVec3 c) => c.InBounds(Map) && !c.Fogged(Map);

        public override void DesignateSingleCell(IntVec3 c)
        {
            DesignateMultiCell(new[] { c });
        }

        public override void DesignateMultiCell(IEnumerable<IntVec3> cells)
        {
            if (Map == null || cells == null) return;

            List<IntVec3> cellList = cells as List<IntVec3> ?? cells.ToList();
            if (cellList.Count == 0) return;

            CellRect rect = Designator_RoomPlanner.ComputeCellRect(cellList);
            IntVec3 center = rect.CenterCell;

            List<BlueprintCell> scannedCells = new List<BlueprintCell>();

            foreach (IntVec3 cell in rect)
            {
                if (!cell.InBounds(Map) || cell.Fogged(Map)) continue;
                IntVec3 offset = cell - center;

                bool capturedTerrainBlueprint = false;
                List<Thing> things = cell.GetThingList(Map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t.Position != cell) continue;

                    if (t is Building b && b.def.BuildableByPlayer)
                    {
                        scannedCells.Add(new BlueprintCell(offset, b.def.defName, t.Rotation, false, b.Stuff?.defName));
                    }
                    else if (t is Blueprint_Install bi)
                    {
                        Thing toInstall = bi.ThingToInstall;
                        if (toInstall != null && toInstall.def != null && toInstall.def.BuildableByPlayer)
                        {
                            scannedCells.Add(new BlueprintCell(offset, toInstall.def.defName, t.Rotation, false, toInstall.Stuff?.defName));
                        }
                    }
                    else if (t is Blueprint_Build || t is Frame)
                    {
                        BuildableDef buildDef = t.def.entityDefToBuild;
                        if (buildDef is ThingDef thingBuildDef && thingBuildDef.BuildableByPlayer)
                        {
                            string stuffDefName = t is Blueprint bp
                                ? bp.EntityToBuildStuff()?.defName
                                : ((Frame)t).EntityToBuildStuff()?.defName;
                            scannedCells.Add(new BlueprintCell(offset, thingBuildDef.defName, t.Rotation, false, stuffDefName));
                        }
                        else if (buildDef is TerrainDef terrainBuildDef && terrainBuildDef.BuildableByPlayer)
                        {
                            scannedCells.Add(new BlueprintCell(offset, null, Rot4.North, false, null, terrainBuildDef.defName));
                            capturedTerrainBlueprint = true;
                        }
                    }
                }

                if (!capturedTerrainBlueprint)
                {
                    TerrainDef terrain = cell.GetTerrain(Map);
                    if (terrain != null && terrain.BuildableByPlayer)
                        scannedCells.Add(new BlueprintCell(offset, null, Rot4.North, false, null, terrain.defName));
                }

                if (Map.designationManager != null && Map.designationManager.DesignationAt(cell, DesignationDefOf.Mine) != null)
                {
                    scannedCells.Add(new BlueprintCell(offset, null, Rot4.North, true));
                }

                if (scannedCells.Count > VariationCodec.MaxCellCount)
                {
                    SoundDefOf.ClickReject.PlayOneShotOnCamera();
                    Messages.Message(
                        "ABP_Msg_SaveTooLarge".Translate(VariationCodec.MaxCellCount),
                        MessageTypeDefOf.RejectInput,
                        false);
                    return;
                }
            }

            if (scannedCells.Count == 0)
            {
                Messages.Message("ABP_Msg_SaveEmpty".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_SaveVariation(scannedCells));
        }
    }

    public class Dialog_SaveVariation : Window
    {
        private readonly List<BlueprintCell> scannedCells;
        private string variationName;
        private BaseTier targetTier = BaseTier.Orta;
        private RoomType roomTag = RoomType.DiningRoom;
        private bool hasRoomTag;

        public override Vector2 InitialSize => new Vector2(400f, 300f);

        public Dialog_SaveVariation(List<BlueprintCell> cells)
        {
            scannedCells = cells;
            variationName = "ABP_SaveDialog_DefaultName".Translate();
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            Text.Font = GameFont.Medium;
            listing.Label("ABP_SaveDialog_Title".Translate());
            Text.Font = GameFont.Small;
            listing.Gap(6f);

            listing.Label("ABP_SaveDialog_ScannedCount".Translate(scannedCells.Count));
            variationName = listing.TextEntryLabeled("ABP_SaveDialog_NameLabel".Translate(), variationName);
            listing.Gap(6f);

            if (listing.ButtonText("ABP_SaveDialog_TargetTier".Translate(EnumLabels.GetTierLabel(targetTier))))
            {
                int next = ((int)targetTier % 3) + 1;
                targetTier = (BaseTier)next;
            }

            string tagLabel = hasRoomTag
                ? EnumLabels.GetRoomTypeLabel(roomTag)
                : "ABP_SaveDialog_RoomTagNone".Translate().Resolve();
            if (listing.ButtonText("ABP_SaveDialog_RoomTag".Translate(tagLabel)))
            {
                roomTag = RoomCatalog.CycleRoomTag(ref hasRoomTag, roomTag);
            }

            listing.Gap(16f);

            if (listing.ButtonText("ABP_SaveDialog_SaveButton".Translate()))
            {
                string finalName = string.IsNullOrWhiteSpace(variationName)
                    ? "ABP_SaveDialog_DefaultName".Translate().Resolve()
                    : variationName.Trim();
                if (finalName.Length > VariationCodec.MaxNameLength)
                    finalName = finalName.Substring(0, VariationCodec.MaxNameLength);

                SavedVariation newVar = new SavedVariation
                {
                    Name = finalName,
                    Tier = targetTier,
                    RoomTag = roomTag,
                    HasRoomTag = hasRoomTag,
                    Cells = scannedCells
                };

                if (AutoBasePlannerMod.Settings != null)
                {
                    if (AutoBasePlannerMod.Settings.CustomVariations == null)
                        AutoBasePlannerMod.Settings.CustomVariations = new List<SavedVariation>();
                    AutoBasePlannerMod.Settings.CustomVariations.Add(newVar);
                    AutoBasePlannerMod.Settings.MarkProfilesChanged();
                    AutoBasePlannerMod.Settings.Write();
                }

                Messages.Message(
                    "ABP_Msg_SaveSuccess".Translate(finalName),
                    MessageTypeDefOf.PositiveEvent,
                    false);
                Close();
            }

            listing.End();
        }
    }
}
