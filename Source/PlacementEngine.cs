using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace AutoBasePlanner
{
    public struct ResourceCostEntry
    {
        public ThingDef Def;
        public int Required;
        public int Owned;

        public ResourceCostEntry(ThingDef def, int required, int owned)
        {
            Def = def;
            Required = required;
            Owned = owned;
        }
    }

    public static class PlacementEngine
    {
        private static readonly List<IntVec3> MineCellsBuffer = new List<IntVec3>();
        private static readonly List<IntVec3> TerrainCellsBuffer = new List<IntVec3>();
        private static readonly List<IntVec3> UnresearchedTerrainCellsBuffer = new List<IntVec3>();
        private static readonly List<IntVec3> BlockedTerrainCellsBuffer = new List<IntVec3>();
        private static readonly HashSet<IntVec3> WallCellsBuffer = new HashSet<IntVec3>();

        private static readonly Color PlanBlue = new Color(0.45f, 0.72f, 1f, 0.55f);
        private static readonly Color ValidGreen = new Color(0.2f, 0.9f, 0.4f, 0.6f);
        private static readonly Color ClearableAmber = new Color(1f, 0.75f, 0.15f, 0.6f);
        private static readonly Color BlockedRed = new Color(0.95f, 0.25f, 0.25f, 0.6f);
        private static readonly Color TerrainEdgeCyan = new Color(0.35f, 0.85f, 0.75f, 0.65f);

        public static bool CanPlaceBlueprint(BuildableDef def, IntVec3 cell, Rot4 rot, Map map, ThingDef stuff = null)
        {
            if (def == null || !def.BuildableByPlayer || def.blueprintDef == null || map == null || !cell.InBounds(map) || cell.Fogged(map))
                return false;

            return GenConstruct.CanPlaceBlueprintAt(def, cell, rot, map, false, null, null, stuff).Accepted;
        }

        public static List<ResourceCostEntry> ComputeCostSummary(Map map, List<BlueprintCell> layout, MaterialPalette palette)
        {
            List<ResourceCostEntry> summary = new List<ResourceCostEntry>();
            if (layout == null || layout.Count == 0)
                return summary;

            MaterialPalette activePalette = palette ?? StuffResolver.GetPalette(map);
            Dictionary<ThingDef, int> totals = new Dictionary<ThingDef, int>();
            HashSet<IntVec3> wallOffsets = new HashSet<IntVec3>();

            for (int i = 0; i < layout.Count; i++)
            {
                BlueprintCell item = layout[i];
                if (item != null && LayoutGeometry.IsWallDef(item.BuildingDef))
                    wallOffsets.Add(item.Offset);
            }

            for (int i = 0; i < layout.Count; i++)
            {
                BlueprintCell item = layout[i];
                if (item == null) continue;

                ThingDef bDef = item.BuildingDef;
                if (bDef != null)
                {
                    ThingDef stuff = StuffResolver.ResolveBuildingStuff(bDef, item.StuffDef, activePalette);
                    AccumulateCosts(CostListCalculator.CostListAdjusted(bDef, stuff, false), totals);
                }

                TerrainDef tDef = item.TerrainDef;
                if (tDef != null && !wallOffsets.Contains(item.Offset))
                {
                    AccumulateCosts(CostListCalculator.CostListAdjusted(tDef, null, false), totals);
                }
            }

            ResourceCounter counter = map?.resourceCounter;
            foreach (KeyValuePair<ThingDef, int> kvp in totals)
            {
                int owned = counter != null ? counter.GetCount(kvp.Key) : 0;
                summary.Add(new ResourceCostEntry(kvp.Key, kvp.Value, owned));
            }

            summary.Sort((a, b) =>
            {
                int cmp = b.Required.CompareTo(a.Required);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Def.defName, b.Def.defName);
            });

            return summary;
        }

        public static void DrawGhostLayout(
            Map map,
            IntVec3 center,
            List<BlueprintCell> layout,
            PlacementMode mode,
            bool autoClearObstacles = true,
            bool skipExistingEdifices = false)
        {
            if (map == null || layout == null || !center.InBounds(map)) return;

            MaterialPalette palette = StuffResolver.GetPalette(map);
            MineCellsBuffer.Clear();
            TerrainCellsBuffer.Clear();
            UnresearchedTerrainCellsBuffer.Clear();
            BlockedTerrainCellsBuffer.Clear();
            PopulateWallCellsBuffer(center, layout);

            for (int i = 0; i < layout.Count; i++)
            {
                BlueprintCell item = layout[i];
                if (item == null) continue;

                IntVec3 targetCell = center + item.Offset;
                if (!targetCell.InBounds(map) || targetCell.Fogged(map)) continue;

                ThingDef bDef = item.BuildingDef;
                bool isWallCell = LayoutGeometry.IsWallDef(bDef);
                if (bDef != null && bDef.BuildableByPlayer && bDef.blueprintDef != null)
                {
                    bool skipConduitUnderRockWall =
                        mode == PlacementMode.InsaatTaslagi &&
                        LayoutGeometry.IsConduitDef(bDef) &&
                        WallCellsBuffer.Contains(targetCell) &&
                        HasMineableRockAt(map, targetCell);

                    if (!skipConduitUnderRockWall)
                    {
                        ThingDef stuffToUse = StuffResolver.ResolveBuildingStuff(bDef, item.StuffDef, palette);
                        Color ghostCol = ResolveGhostColor(map, targetCell, item.Rotation, bDef, stuffToUse, mode, autoClearObstacles, skipExistingEdifices);
                        GhostDrawer.DrawGhostThing(
                            targetCell,
                            item.Rotation,
                            bDef,
                            bDef.graphic,
                            ghostCol,
                            AltitudeLayer.Blueprint,
                            null,
                            true,
                            stuffToUse);
                    }
                }

                if (item.IsMineDesignation && HasMineableRockAt(map, targetCell))
                {
                    if (mode == PlacementMode.SadecePlan)
                        UnresearchedTerrainCellsBuffer.Add(targetCell);
                    else if (autoClearObstacles)
                        MineCellsBuffer.Add(targetCell);
                    else
                        BlockedTerrainCellsBuffer.Add(targetCell);
                }

                TerrainDef tDef = item.TerrainDef;
                if (tDef != null && tDef.BuildableByPlayer && tDef.blueprintDef != null && !isWallCell && !WallCellsBuffer.Contains(targetCell))
                {
                    if (mode == PlacementMode.InsaatTaslagi)
                    {
                        if (HasMineableRockAt(map, targetCell))
                        {
                            if (autoClearObstacles)
                            {
                                MineCellsBuffer.Add(targetCell);
                                if (!tDef.IsResearchFinished)
                                    UnresearchedTerrainCellsBuffer.Add(targetCell);
                                else
                                    TerrainCellsBuffer.Add(targetCell);
                            }
                            else
                            {
                                BlockedTerrainCellsBuffer.Add(targetCell);
                            }
                        }
                        else if (!tDef.IsResearchFinished)
                        {
                            UnresearchedTerrainCellsBuffer.Add(targetCell);
                        }
                        else
                        {
                            TerrainCellsBuffer.Add(targetCell);
                        }
                    }
                    else
                    {
                        TerrainCellsBuffer.Add(targetCell);
                    }
                }
            }

            WallCellsBuffer.Clear();

            if (MineCellsBuffer.Count > 0)
                GenDraw.DrawFieldEdges(MineCellsBuffer, Color.yellow);

            if (TerrainCellsBuffer.Count > 0)
                GenDraw.DrawFieldEdges(TerrainCellsBuffer, TerrainEdgeCyan);

            if (UnresearchedTerrainCellsBuffer.Count > 0)
                GenDraw.DrawFieldEdges(UnresearchedTerrainCellsBuffer, PlanBlue);

            if (BlockedTerrainCellsBuffer.Count > 0)
                GenDraw.DrawFieldEdges(BlockedTerrainCellsBuffer, BlockedRed);
        }

        public static void PlaceLayout(
            Map map,
            IntVec3 center,
            List<BlueprintCell> layout,
            PlacementMode mode,
            bool autoClearObstacles = true,
            bool skipExistingEdifices = false)
        {
            if (map == null || layout == null) return;

            MaterialPalette palette = StuffResolver.GetPalette(map);
            AutoBasePlannerMapComponent mapComp = map.GetComponent<AutoBasePlannerMapComponent>();
            PlacementTransaction tx = new PlacementTransaction();

            PopulateWallCellsBuffer(center, layout);

            for (int i = 0; i < layout.Count; i++)
            {
                BlueprintCell item = layout[i];
                if (item == null) continue;

                IntVec3 targetCell = center + item.Offset;
                if (!targetCell.InBounds(map) || targetCell.Fogged(map)) continue;

                if (item.IsMineDesignation && HasMineableRockAt(map, targetCell))
                {
                    if (mode == PlacementMode.SadecePlan)
                    {
                        AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Plan, tx);
                    }
                    else if (autoClearObstacles)
                    {
                        AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Mine, tx);
                    }
                }

                ThingDef bDef = item.BuildingDef;
                bool isWallCell = false;
                if (bDef != null)
                {
                    isWallCell = LayoutGeometry.IsWallDef(bDef);
                    PlaceBuildingCell(map, mapComp, targetCell, item.Rotation, bDef, item.StuffDef, palette, mode, autoClearObstacles, skipExistingEdifices, tx);
                }

                TerrainDef tDef = item.TerrainDef;
                if (tDef != null && !isWallCell)
                {
                    PlaceTerrainCell(map, mapComp, targetCell, tDef, mode, autoClearObstacles, skipExistingEdifices, tx);
                }
            }

            WallCellsBuffer.Clear();
            mapComp?.RecordTransaction(tx);
        }

        private static void PopulateWallCellsBuffer(IntVec3 center, List<BlueprintCell> layout)
        {
            WallCellsBuffer.Clear();
            for (int i = 0; i < layout.Count; i++)
            {
                BlueprintCell item = layout[i];
                if (item != null && LayoutGeometry.IsWallDef(item.BuildingDef))
                    WallCellsBuffer.Add(center + item.Offset);
            }
        }

        private static void PlaceBuildingCell(
            Map map,
            AutoBasePlannerMapComponent mapComp,
            IntVec3 targetCell,
            Rot4 rotation,
            ThingDef bDef,
            ThingDef savedStuff,
            MaterialPalette palette,
            PlacementMode mode,
            bool autoClearObstacles,
            bool skipExistingEdifices,
            PlacementTransaction tx)
        {
            if (bDef == null || !bDef.BuildableByPlayer || bDef.blueprintDef == null)
                return;

            CellRect occupied = GenAdj.OccupiedRect(targetCell, rotation, bDef.Size);
            if (!IsRectInBoundsAndUnfogged(map, occupied))
                return;

            if (skipExistingEdifices && HasBlockingPlayerStructure(map, occupied, bDef))
                return;

            if (mode == PlacementMode.SadecePlan)
            {
                AddPlanDesignationsInRect(map, occupied, tx);
                return;
            }

            ThingDef stuffToUse = StuffResolver.ResolveBuildingStuff(bDef, savedStuff, palette);

            if (LayoutGeometry.IsWallDef(bDef))
            {
                if (HasMineableRockAt(map, targetCell))
                    return;

                if (HasNonClearableBlocker(map, occupied, bDef, targetCell, rotation))
                    return;

                if (autoClearObstacles)
                    ClearBlockingObstacles(map, occupied, bDef, tx);

                if (!bDef.IsResearchFinished)
                {
                    AddPlanDesignationsInRect(map, occupied, tx);
                    AddPendingBuildingPlan(mapComp, targetCell, bDef.defName, rotation, stuffToUse?.defName, tx);
                }
                else if (CanPlaceBlueprint(bDef, targetCell, rotation, map, stuffToUse))
                {
                    Blueprint_Build bp = GenConstruct.PlaceBlueprintForBuild(bDef, targetCell, map, rotation, Faction.OfPlayer, stuffToUse);
                    if (bp != null)
                        tx.PlacedBlueprints.Add(bp);
                }
                return;
            }

            if (LayoutGeometry.IsConduitDef(bDef))
            {
                if (HasMineableRockAt(map, targetCell))
                {
                    if (WallCellsBuffer.Contains(targetCell) || !autoClearObstacles)
                        return;

                    if (HasNonClearableBlocker(map, occupied, bDef, targetCell, rotation))
                        return;

                    AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Mine, tx);
                    AddPlanDesignationsInRect(map, occupied, tx);
                    AddPendingBuildingPlan(mapComp, targetCell, bDef.defName, rotation, stuffToUse?.defName, tx);
                    return;
                }

                if (!bDef.IsResearchFinished)
                {
                    if (HasNonClearableBlocker(map, occupied, bDef, targetCell, rotation))
                        return;

                    AddPlanDesignationsInRect(map, occupied, tx);
                    AddPendingBuildingPlan(mapComp, targetCell, bDef.defName, rotation, stuffToUse?.defName, tx);
                }
                else if (CanPlaceBlueprint(bDef, targetCell, rotation, map, stuffToUse))
                {
                    Blueprint_Build bp = GenConstruct.PlaceBlueprintForBuild(bDef, targetCell, map, rotation, Faction.OfPlayer, stuffToUse);
                    if (bp != null)
                        tx.PlacedBlueprints.Add(bp);
                }
                return;
            }

            if (HasNonClearableBlocker(map, occupied, bDef, targetCell, rotation))
                return;

            bool hasCoolerPortRock = HasCoolerBlockedPortRock(map, bDef, targetCell, rotation);
            bool hasMineableRock = HasMineableRockInRect(map, occupied) || hasCoolerPortRock;
            if (hasMineableRock && !autoClearObstacles)
                return;

            if (autoClearObstacles)
            {
                DesignateMineableRockInRect(map, occupied, tx);
                if (hasCoolerPortRock)
                    DesignateCoolerPortRockIfNeeded(map, bDef, targetCell, rotation, tx);
                ClearBlockingObstacles(map, occupied, bDef, tx);
            }

            if (hasMineableRock || !bDef.IsResearchFinished)
            {
                AddPlanDesignationsInRect(map, occupied, tx);
                AddPendingBuildingPlan(mapComp, targetCell, bDef.defName, rotation, stuffToUse?.defName, tx);
            }
            else if (CanPlaceBlueprint(bDef, targetCell, rotation, map, stuffToUse))
            {
                Blueprint_Build bp = GenConstruct.PlaceBlueprintForBuild(bDef, targetCell, map, rotation, Faction.OfPlayer, stuffToUse);
                if (bp != null)
                    tx.PlacedBlueprints.Add(bp);
            }
        }

        private static void PlaceTerrainCell(
            Map map,
            AutoBasePlannerMapComponent mapComp,
            IntVec3 targetCell,
            TerrainDef tDef,
            PlacementMode mode,
            bool autoClearObstacles,
            bool skipExistingEdifices,
            PlacementTransaction tx)
        {
            if (tDef == null || !tDef.BuildableByPlayer || tDef.blueprintDef == null)
                return;

            if (WallCellsBuffer.Contains(targetCell))
                return;

            if (mode == PlacementMode.SadecePlan)
            {
                AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Plan, tx);
                return;
            }

            Building existingEdifice = targetCell.GetEdifice(map);
            bool isRock = existingEdifice != null && existingEdifice.def.mineable;

            if (isRock)
            {
                if (!autoClearObstacles)
                    return;

                AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Mine, tx);
                AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Plan, tx);
                AddPendingTerrainPlan(mapComp, targetCell, tDef.defName, tx);
                return;
            }

            if (skipExistingEdifices && existingEdifice != null && existingEdifice.def.passability == Traversability.Impassable)
                return;

            if (!tDef.IsResearchFinished)
            {
                AddCellDesignationIfMissing(map, targetCell, DesignationDefOf.Plan, tx);
                AddPendingTerrainPlan(mapComp, targetCell, tDef.defName, tx);
            }
            else if (CanPlaceBlueprint(tDef, targetCell, Rot4.North, map))
            {
                Blueprint_Build tbp = GenConstruct.PlaceBlueprintForBuild(tDef, targetCell, map, Rot4.North, Faction.OfPlayer, null);
                if (tbp != null)
                    tx.PlacedBlueprints.Add(tbp);
            }
        }

        private static void AddPendingBuildingPlan(
            AutoBasePlannerMapComponent mapComp,
            IntVec3 cell,
            string defName,
            Rot4 rotation,
            string stuffDefName,
            PlacementTransaction tx)
        {
            if (mapComp == null)
                return;

            var pending = new PendingPlannedBuilding(cell, defName, rotation, stuffDefName);
            int before = mapComp.PendingPlans.Count;
            mapComp.AddPendingPlan(pending);
            if (mapComp.PendingPlans.Count > before)
                tx.AddedPendingPlans.Add(pending);
        }

        private static void AddPendingTerrainPlan(
            AutoBasePlannerMapComponent mapComp,
            IntVec3 cell,
            string terrainDefName,
            PlacementTransaction tx)
        {
            if (mapComp == null)
                return;

            int before = mapComp.PendingTerrainPlans.Count;
            mapComp.AddPendingTerrainPlan(cell, terrainDefName);
            if (mapComp.PendingTerrainPlans.Count > before)
                tx.AddedPendingTerrainPlans.Add(mapComp.PendingTerrainPlans[mapComp.PendingTerrainPlans.Count - 1]);
        }

        private static void AccumulateCosts(List<ThingDefCountClass> costs, Dictionary<ThingDef, int> totals)
        {
            if (costs == null) return;
            for (int i = 0; i < costs.Count; i++)
            {
                ThingDefCountClass cost = costs[i];
                if (cost?.thingDef == null || cost.count <= 0) continue;

                totals.TryGetValue(cost.thingDef, out int current);
                totals[cost.thingDef] = current + cost.count;
            }
        }

        private static Color ResolveGhostColor(
            Map map,
            IntVec3 targetCell,
            Rot4 rotation,
            ThingDef bDef,
            ThingDef stuffToUse,
            PlacementMode mode,
            bool autoClearObstacles,
            bool skipExistingEdifices)
        {
            if (mode == PlacementMode.SadecePlan)
                return PlanBlue;

            CellRect occupied = GenAdj.OccupiedRect(targetCell, rotation, bDef.Size);
            if (skipExistingEdifices && HasBlockingPlayerStructure(map, occupied, bDef))
                return BlockedRed;

            if (LayoutGeometry.IsWallDef(bDef))
            {
                if (HasMineableRockAt(map, targetCell))
                    return ValidGreen;
            }

            if (!bDef.IsResearchFinished)
                return PlanBlue;

            if (CanPlaceBlueprint(bDef, targetCell, rotation, map, stuffToUse))
                return ValidGreen;

            if (autoClearObstacles && IsBlockedOnlyByClearableObstacles(map, targetCell, rotation, occupied, bDef))
                return ClearableAmber;

            return BlockedRed;
        }

        private static bool IsBlockedOnlyByClearableObstacles(
            Map map,
            IntVec3 targetCell,
            Rot4 rotation,
            CellRect occupied,
            ThingDef bDef)
        {
            bool hasClearable = false;
            bool isConduit = LayoutGeometry.IsConduitDef(bDef);
            bool allowWater = string.Equals(bDef.defName, "WaterproofConduit", StringComparison.Ordinal);

            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    return false;

                TerrainDef terr = cell.GetTerrain(map);
                if (terr == null || (terr.IsWater && !allowWater) || terr.passability == Traversability.Impassable)
                    return false;

                if (bDef.terrainAffordanceNeeded != null && !cell.GetAffordances(map).Contains(bDef.terrainAffordanceNeeded))
                    return false;

                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t is Plant || t.def.IsWithinCategory(ThingCategoryDefOf.Chunks))
                    {
                        hasClearable = true;
                        continue;
                    }

                    if (t is Building eb && eb.def.mineable)
                    {
                        hasClearable = true;
                        continue;
                    }

                    if (DoesThingBlockBuilding(t, bDef, isConduit))
                        return false;
                }
            }

            if (HasCoolerBlockedPortNonClearable(map, bDef, targetCell, rotation))
                return false;

            if (HasCoolerBlockedPortRock(map, bDef, targetCell, rotation))
                hasClearable = true;

            return hasClearable;
        }

        private static bool HasNonClearableBlocker(
            Map map,
            CellRect occupied,
            ThingDef bDef,
            IntVec3 targetCell,
            Rot4 rotation)
        {
            bool isConduit = LayoutGeometry.IsConduitDef(bDef);
            bool allowWater = string.Equals(bDef.defName, "WaterproofConduit", StringComparison.Ordinal);

            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    return true;

                TerrainDef terr = cell.GetTerrain(map);
                if (terr == null || (terr.IsWater && !allowWater) || terr.passability == Traversability.Impassable)
                    return true;

                if (bDef.terrainAffordanceNeeded != null && !cell.GetAffordances(map).Contains(bDef.terrainAffordanceNeeded))
                    return true;

                if (!HasMineableRockAt(map, cell))
                {
                    List<Thing> things = cell.GetThingList(map);
                    for (int i = 0; i < things.Count; i++)
                    {
                        if (DoesThingBlockBuilding(things[i], bDef, isConduit))
                            return true;
                    }
                }
            }

            return HasCoolerBlockedPortNonClearable(map, bDef, targetCell, rotation);
        }

        private static bool DoesThingBlockBuilding(Thing t, ThingDef bDef, bool isConduit)
        {
            if (t is Blueprint bp)
            {
                ThingDef td = bp is Blueprint_Install bi
                    ? bi.ThingToInstall?.def
                    : bp.def.entityDefToBuild as ThingDef;
                if (td == null)
                    return false;

                if (td == bDef)
                    return true;

                if (isConduit)
                    return td.building != null && td.building.isPowerConduit;

                return (td.building != null && td.building.isEdifice) || td.passability == Traversability.Impassable;
            }

            if (t is Frame fr)
            {
                if (fr.def.entityDefToBuild is not ThingDef td)
                    return false;

                if (td == bDef)
                    return true;

                if (isConduit)
                    return td.building != null && td.building.isPowerConduit;

                return (td.building != null && td.building.isEdifice) || td.passability == Traversability.Impassable;
            }

            if (t is Building b && !b.def.mineable)
            {
                if (b.def == bDef)
                    return true;

                if (isConduit)
                    return b.def.building != null && b.def.building.isPowerConduit;

                return (b.def.building != null && b.def.building.isEdifice) || b.def.passability == Traversability.Impassable;
            }

            return false;
        }

        private static bool HasBlockingPlayerStructure(Map map, CellRect occupied, ThingDef bDef)
        {
            bool isConduit = LayoutGeometry.IsConduitDef(bDef);
            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    return true;

                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (DoesThingBlockBuilding(things[i], bDef, isConduit))
                        return true;
                }
            }

            return false;
        }

        private static bool IsCoolerDef(ThingDef bDef)
        {
            return bDef != null && string.Equals(bDef.defName, "Cooler", StringComparison.Ordinal);
        }

        private static bool HasCoolerBlockedPortRock(Map map, ThingDef bDef, IntVec3 pos, Rot4 rot)
        {
            if (!IsCoolerDef(bDef))
                return false;

            IntVec3 hot = pos + rot.FacingCell;
            IntVec3 cold = pos + rot.Opposite.FacingCell;
            return (hot.InBounds(map) && !hot.Fogged(map) && HasMineableRockAt(map, hot)) ||
                   (cold.InBounds(map) && !cold.Fogged(map) && HasMineableRockAt(map, cold));
        }

        private static bool HasCoolerBlockedPortNonClearable(Map map, ThingDef bDef, IntVec3 pos, Rot4 rot)
        {
            if (!IsCoolerDef(bDef))
                return false;

            return IsCoolerPortBlockedNonClearable(map, pos + rot.FacingCell) ||
                   IsCoolerPortBlockedNonClearable(map, pos + rot.Opposite.FacingCell);
        }

        private static bool IsCoolerPortBlockedNonClearable(Map map, IntVec3 cell)
        {
            if (!cell.InBounds(map))
                return true;

            if (cell.Fogged(map) || HasMineableRockAt(map, cell))
                return false;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t is Building b && !b.def.mineable && b.def.passability == Traversability.Impassable)
                    return true;

                if (t is Frame fr && fr.def.entityDefToBuild is ThingDef ftd && ftd.passability == Traversability.Impassable)
                    return true;

                if (t is Blueprint bp)
                {
                    ThingDef btd = bp is Blueprint_Install bi
                        ? bi.ThingToInstall?.def
                        : bp.def.entityDefToBuild as ThingDef;
                    if (btd != null && btd.passability == Traversability.Impassable)
                        return true;
                }
            }
            return false;
        }

        private static void DesignateCoolerPortRockIfNeeded(Map map, ThingDef bDef, IntVec3 pos, Rot4 rot, PlacementTransaction tx)
        {
            if (!IsCoolerDef(bDef))
                return;

            DesignateMineableRockAtIfVisible(map, pos + rot.FacingCell, tx);
            DesignateMineableRockAtIfVisible(map, pos + rot.Opposite.FacingCell, tx);
        }

        private static void DesignateMineableRockAtIfVisible(Map map, IntVec3 cell, PlacementTransaction tx)
        {
            if (cell.InBounds(map) && !cell.Fogged(map) && HasMineableRockAt(map, cell))
                AddCellDesignationIfMissing(map, cell, DesignationDefOf.Mine, tx);
        }

        private static bool HasMineableRockAt(Map map, IntVec3 cell)
        {
            Building edifice = cell.GetEdifice(map);
            return edifice != null && edifice.def.mineable;
        }

        private static bool HasMineableRockInRect(Map map, CellRect occupied)
        {
            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    continue;

                if (HasMineableRockAt(map, cell))
                    return true;
            }
            return false;
        }

        public static bool IsRectInBoundsAndUnfogged(Map map, CellRect rect)
        {
            if (map == null)
                return false;

            foreach (IntVec3 cell in rect)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    return false;
            }
            return true;
        }

        private static void AddPlanDesignationsInRect(Map map, CellRect occupied, PlacementTransaction tx)
        {
            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    continue;

                AddCellDesignationIfMissing(map, cell, DesignationDefOf.Plan, tx);
            }
        }

        private static void DesignateMineableRockInRect(Map map, CellRect occupied, PlacementTransaction tx)
        {
            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map))
                    continue;

                if (HasMineableRockAt(map, cell))
                    AddCellDesignationIfMissing(map, cell, DesignationDefOf.Mine, tx);
            }
        }

        private static void ClearBlockingObstacles(
            Map map,
            CellRect occupied,
            ThingDef bDef,
            PlacementTransaction tx)
        {
            foreach (IntVec3 cell in occupied)
            {
                if (!cell.InBounds(map) || cell.Fogged(map)) continue;

                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t is Plant plant)
                    {
                        bool isTree = plant.def.plant != null && plant.def.plant.IsTree;
                        bool blocksConstruction = plant.def.passability == Traversability.Impassable || plant.def.blockWind;
                        if (!isTree && !blocksConstruction)
                            continue;

                        if (isTree && plant.HarvestableNow)
                            AddPlantDesignationIfMissing(map, plant, DesignationDefOf.HarvestPlant, tx);
                        else
                            AddPlantDesignationIfMissing(map, plant, DesignationDefOf.CutPlant, tx);
                    }
                    else if (t.def.IsWithinCategory(ThingCategoryDefOf.Chunks))
                    {
                        AddThingDesignationIfMissing(map, t, DesignationDefOf.Haul, tx);
                    }
                    else if (t is Building eb && eb.def.mineable)
                    {
                        if (LayoutGeometry.IsWallDef(bDef) || LayoutGeometry.IsConduitDef(bDef))
                            continue;

                        AddCellDesignationIfMissing(map, cell, DesignationDefOf.Mine, tx);
                    }
                }
            }
        }

        private static void AddPlantDesignationIfMissing(Map map, Plant plant, DesignationDef def, PlacementTransaction tx)
        {
            DesignationManager dm = map.designationManager;
            if (dm.DesignationOn(plant, DesignationDefOf.CutPlant) != null ||
                dm.DesignationOn(plant, DesignationDefOf.HarvestPlant) != null)
                return;

            Designation des = new Designation(plant, def);
            dm.AddDesignation(des);
            tx.PlacedDesignations.Add(des);
        }

        private static void AddThingDesignationIfMissing(Map map, Thing thing, DesignationDef def, PlacementTransaction tx)
        {
            DesignationManager dm = map.designationManager;
            if (dm.DesignationOn(thing, def) != null)
                return;

            Designation des = new Designation(thing, def);
            dm.AddDesignation(des);
            tx.PlacedDesignations.Add(des);
        }

        private static void AddCellDesignationIfMissing(Map map, IntVec3 cell, DesignationDef def, PlacementTransaction tx)
        {
            DesignationManager dm = map.designationManager;
            if (dm.DesignationAt(cell, def) != null)
                return;

            Designation des = new Designation(cell, def);
            dm.AddDesignation(des);
            tx.PlacedDesignations.Add(des);
        }
    }
}
