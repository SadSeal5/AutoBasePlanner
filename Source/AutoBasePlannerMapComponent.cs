using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace AutoBasePlanner
{
    public class PlacementTransaction
    {
        public List<Thing> PlacedBlueprints = new List<Thing>();
        public List<Designation> PlacedDesignations = new List<Designation>();
        public List<PendingPlannedBuilding> AddedPendingPlans = new List<PendingPlannedBuilding>();
        public List<PendingPlannedTerrain> AddedPendingTerrainPlans = new List<PendingPlannedTerrain>();
        public List<PendingPlannedBuilding> RemovedPendingPlans = new List<PendingPlannedBuilding>();
        public List<PendingPlannedTerrain> RemovedPendingTerrainPlans = new List<PendingPlannedTerrain>();
        public List<IntVec3> RemovedPlanCells = new List<IntVec3>();

        public bool IsEmpty =>
            (PlacedBlueprints == null || PlacedBlueprints.Count == 0) &&
            (PlacedDesignations == null || PlacedDesignations.Count == 0) &&
            (AddedPendingPlans == null || AddedPendingPlans.Count == 0) &&
            (AddedPendingTerrainPlans == null || AddedPendingTerrainPlans.Count == 0) &&
            (RemovedPendingPlans == null || RemovedPendingPlans.Count == 0) &&
            (RemovedPendingTerrainPlans == null || RemovedPendingTerrainPlans.Count == 0) &&
            (RemovedPlanCells == null || RemovedPlanCells.Count == 0);
    }

    public class AutoBasePlannerMapComponent : MapComponent
    {
        private const int MaxUndoHistory = 10;

        public List<PendingPlannedBuilding> PendingPlans = new List<PendingPlannedBuilding>();
        public List<PendingPlannedTerrain> PendingTerrainPlans = new List<PendingPlannedTerrain>();
        private readonly List<PlacementTransaction> undoStack = new List<PlacementTransaction>();

        private int pendingRevision = 0;
        private int cachedReadyCount = 0;
        private int cachedReadyTick = -999999;
        private int cachedReadyRevision = -1;

        public int UndoCount => undoStack.Count;

        public AutoBasePlannerMapComponent(Map map) : base(map)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref PendingPlans, "PendingPlans", LookMode.Deep);
            if (PendingPlans == null)
                PendingPlans = new List<PendingPlannedBuilding>();
            else
                PendingPlans.RemoveAll(p => p == null);

            Scribe_Collections.Look(ref PendingTerrainPlans, "PendingTerrainPlans", LookMode.Deep);
            if (PendingTerrainPlans == null)
                PendingTerrainPlans = new List<PendingPlannedTerrain>();
            else
                PendingTerrainPlans.RemoveAll(p => p == null);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                PendingPlans.RemoveAll(p => p.BuildingDef == null);
                PendingTerrainPlans.RemoveAll(p => p.TerrainDef == null);
                pendingRevision++;
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (map == null || Find.TickManager == null)
                return;

            if (Find.TickManager.TicksGame % 120 != 0)
                return;

            if (PendingPlans.Count == 0 && PendingTerrainPlans.Count == 0)
                return;

            PrunePendingPlans();
        }

        public void RecordTransaction(PlacementTransaction tx)
        {
            if (tx == null || tx.IsEmpty)
                return;

            undoStack.Add(tx);
            while (undoStack.Count > MaxUndoHistory)
                undoStack.RemoveAt(0);
            pendingRevision++;
        }

        public bool UndoLastPlacement(out int removedBlueprints, out int removedDesignations)
        {
            removedBlueprints = 0;
            removedDesignations = 0;

            if (undoStack.Count == 0)
                return false;

            int lastIdx = undoStack.Count - 1;
            PlacementTransaction tx = undoStack[lastIdx];
            undoStack.RemoveAt(lastIdx);

            if (tx == null)
                return true;

            if (tx.PlacedBlueprints != null)
            {
                for (int i = 0; i < tx.PlacedBlueprints.Count; i++)
                {
                    Thing bp = tx.PlacedBlueprints[i];
                    if (bp is Blueprint && bp.Spawned && !bp.Destroyed)
                    {
                        bp.Destroy(DestroyMode.Cancel);
                        removedBlueprints++;
                    }
                }
            }

            if (tx.AddedPendingPlans != null)
            {
                for (int i = 0; i < tx.AddedPendingPlans.Count; i++)
                {
                    PendingPlannedBuilding added = tx.AddedPendingPlans[i];
                    if (added == null) continue;
                    PendingPlans.RemoveAll(p =>
                        p == added ||
                        (p.Cell == added.Cell && string.Equals(p.BuildingDefName, added.BuildingDefName, StringComparison.Ordinal)));
                }
            }

            if (tx.AddedPendingTerrainPlans != null)
            {
                for (int i = 0; i < tx.AddedPendingTerrainPlans.Count; i++)
                {
                    PendingPlannedTerrain added = tx.AddedPendingTerrainPlans[i];
                    if (added == null) continue;
                    PendingTerrainPlans.RemoveAll(p =>
                        p == added ||
                        (p.Cell == added.Cell && string.Equals(p.TerrainDefName, added.TerrainDefName, StringComparison.Ordinal)));
                }
            }

            if (tx.RemovedPendingPlans != null)
            {
                for (int i = 0; i < tx.RemovedPendingPlans.Count; i++)
                {
                    AddPendingPlan(tx.RemovedPendingPlans[i]);
                }
            }

            if (tx.RemovedPendingTerrainPlans != null)
            {
                for (int i = 0; i < tx.RemovedPendingTerrainPlans.Count; i++)
                {
                    PendingPlannedTerrain removed = tx.RemovedPendingTerrainPlans[i];
                    if (removed != null)
                        AddPendingTerrainPlan(removed.Cell, removed.TerrainDefName);
                }
            }

            if (map?.designationManager != null && tx.PlacedDesignations != null && tx.PlacedDesignations.Count > 0)
            {
                List<Designation> allDes = map.designationManager.AllDesignations;
                HashSet<Designation> activeSet = allDes != null ? new HashSet<Designation>(allDes) : null;
                if (activeSet != null)
                {
                    for (int i = 0; i < tx.PlacedDesignations.Count; i++)
                    {
                        Designation des = tx.PlacedDesignations[i];
                        if (des == null)
                            continue;

                        if (activeSet.Remove(des))
                        {
                            map.designationManager.RemoveDesignation(des);
                            removedDesignations++;
                        }
                        else if (!des.target.HasThing && des.target.Cell.InBounds(map) && des.def != null)
                        {
                            // UpgradeReadyPlans + Undo creates a fresh Plan Designation instance on the same cell.
                            if (des.def == DesignationDefOf.Plan && IsCellCoveredByPendingPlan(des.target.Cell))
                                continue;

                            Designation fallback = map.designationManager.DesignationAt(des.target.Cell, des.def);
                            if (fallback != null && activeSet.Remove(fallback))
                            {
                                map.designationManager.RemoveDesignation(fallback);
                                removedDesignations++;
                            }
                        }
                    }
                }
            }

            if (map?.designationManager != null && tx.RemovedPlanCells != null)
            {
                for (int i = 0; i < tx.RemovedPlanCells.Count; i++)
                {
                    IntVec3 cell = tx.RemovedPlanCells[i];
                    if (cell.InBounds(map) && map.designationManager.DesignationAt(cell, DesignationDefOf.Plan) == null)
                        map.designationManager.AddDesignation(new Designation(cell, DesignationDefOf.Plan));
                }
            }

            pendingRevision++;
            return true;
        }

        public void AddPendingPlan(PendingPlannedBuilding plan)
        {
            if (plan == null || string.IsNullOrEmpty(plan.BuildingDefName))
                return;

            for (int i = 0; i < PendingPlans.Count; i++)
            {
                PendingPlannedBuilding existing = PendingPlans[i];
                if (existing != null &&
                    existing.Cell == plan.Cell &&
                    string.Equals(existing.BuildingDefName, plan.BuildingDefName, StringComparison.Ordinal))
                {
                    return;
                }
            }

            PendingPlans.Add(plan);
            pendingRevision++;
        }

        public void AddPendingTerrainPlan(IntVec3 cell, string terrainDefName)
        {
            if (string.IsNullOrEmpty(terrainDefName))
                return;

            for (int i = 0; i < PendingTerrainPlans.Count; i++)
            {
                PendingPlannedTerrain existing = PendingTerrainPlans[i];
                if (existing != null && existing.Cell == cell)
                {
                    if (!string.Equals(existing.TerrainDefName, terrainDefName, StringComparison.Ordinal))
                    {
                        existing.TerrainDefName = terrainDefName;
                        pendingRevision++;
                    }
                    return;
                }
            }

            PendingTerrainPlans.Add(new PendingPlannedTerrain(cell, terrainDefName));
            pendingRevision++;
        }

        public int CountReadyPendingPlans()
        {
            if (map == null || (PendingPlans.Count == 0 && PendingTerrainPlans.Count == 0))
                return 0;

            int currentTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            if (cachedReadyRevision == pendingRevision &&
                currentTick - cachedReadyTick >= 0 &&
                currentTick - cachedReadyTick < 30)
            {
                return cachedReadyCount;
            }

            MaterialPalette palette = StuffResolver.GetPalette(map);
            int count = 0;

            for (int i = 0; i < PendingPlans.Count; i++)
            {
                PendingPlannedBuilding plan = PendingPlans[i];
                if (plan == null || !plan.Cell.InBounds(map))
                    continue;

                ThingDef bDef = plan.BuildingDef;
                if (bDef == null || !bDef.BuildableByPlayer || bDef.blueprintDef == null || !bDef.IsResearchFinished)
                    continue;

                if (!PlacementEngine.IsRectInBoundsAndUnfogged(map, GenAdj.OccupiedRect(plan.Cell, plan.Rotation, bDef.Size)))
                    continue;

                if (IsBuildingOrBlueprintAlreadyPresent(plan.Cell, bDef))
                    continue;

                ThingDef stuffToUse = StuffResolver.ResolveBuildingStuff(bDef, plan.StuffDef, palette);
                if (GenConstruct.CanPlaceBlueprintAt(bDef, plan.Cell, plan.Rotation, map, false, null, null, stuffToUse).Accepted)
                    count++;
            }

            for (int i = 0; i < PendingTerrainPlans.Count; i++)
            {
                PendingPlannedTerrain plan = PendingTerrainPlans[i];
                if (plan == null || !plan.Cell.InBounds(map) || plan.Cell.Fogged(map))
                    continue;

                TerrainDef tDef = plan.TerrainDef;
                if (tDef == null || !tDef.BuildableByPlayer || tDef.blueprintDef == null || !tDef.IsResearchFinished)
                    continue;

                if (IsTerrainOrBlueprintAlreadyPresent(plan.Cell, tDef))
                    continue;

                if (GenConstruct.CanPlaceBlueprintAt(tDef, plan.Cell, Rot4.North, map, false).Accepted)
                    count++;
            }

            cachedReadyCount = count;
            cachedReadyTick = currentTick;
            cachedReadyRevision = pendingRevision;
            return count;
        }

        public int UpgradeReadyPlans()
        {
            if (map == null || (PendingPlans.Count == 0 && PendingTerrainPlans.Count == 0))
                return 0;

            MaterialPalette palette = StuffResolver.GetPalette(map);
            PlacementTransaction tx = new PlacementTransaction();
            List<PendingPlannedBuilding> remainingBuildings = new List<PendingPlannedBuilding>(PendingPlans.Count);
            List<PendingPlannedTerrain> remainingTerrains = new List<PendingPlannedTerrain>(PendingTerrainPlans.Count);
            HashSet<IntVec3> cellsToClearPlan = new HashSet<IntVec3>();
            HashSet<IntVec3> deadCellsToClearPlan = new HashSet<IntVec3>();
            int upgradedCount = 0;
            bool changed = false;

            for (int i = 0; i < PendingPlans.Count; i++)
            {
                PendingPlannedBuilding plan = PendingPlans[i];
                if (plan == null)
                {
                    changed = true;
                    continue;
                }

                ThingDef bDef = plan.BuildingDef;
                if (bDef == null || !bDef.BuildableByPlayer || bDef.blueprintDef == null || !plan.Cell.InBounds(map))
                {
                    if (plan.Cell.InBounds(map))
                        AddRectCellsInBounds(bDef != null ? GenAdj.OccupiedRect(plan.Cell, plan.Rotation, bDef.Size) : CellRect.SingleCell(plan.Cell), deadCellsToClearPlan);
                    changed = true;
                    continue;
                }

                CellRect occupied = GenAdj.OccupiedRect(plan.Cell, plan.Rotation, bDef.Size);
                if (!IsRectAllInBounds(map, occupied))
                {
                    AddRectCellsInBounds(occupied, deadCellsToClearPlan);
                    changed = true;
                    continue;
                }

                if (!PlacementEngine.IsRectInBoundsAndUnfogged(map, occupied))
                {
                    remainingBuildings.Add(plan);
                    continue;
                }

                if (IsBuildingOrBlueprintAlreadyPresent(plan.Cell, bDef))
                {
                    tx.RemovedPendingPlans.Add(plan);
                    AddRectCells(occupied, cellsToClearPlan);
                    changed = true;
                    continue;
                }

                if (!bDef.IsResearchFinished)
                {
                    remainingBuildings.Add(plan);
                    continue;
                }

                ThingDef stuffToUse = StuffResolver.ResolveBuildingStuff(bDef, plan.StuffDef, palette);
                if (GenConstruct.CanPlaceBlueprintAt(bDef, plan.Cell, plan.Rotation, map, false, null, null, stuffToUse).Accepted)
                {
                    Blueprint_Build bp = GenConstruct.PlaceBlueprintForBuild(bDef, plan.Cell, map, plan.Rotation, Faction.OfPlayer, stuffToUse);
                    if (bp != null)
                        tx.PlacedBlueprints.Add(bp);

                    tx.RemovedPendingPlans.Add(plan);
                    AddRectCells(occupied, cellsToClearPlan);
                    upgradedCount++;
                    changed = true;
                }
                else
                {
                    remainingBuildings.Add(plan);
                }
            }

            for (int i = 0; i < PendingTerrainPlans.Count; i++)
            {
                PendingPlannedTerrain plan = PendingTerrainPlans[i];
                if (plan == null)
                {
                    changed = true;
                    continue;
                }

                TerrainDef tDef = plan.TerrainDef;
                if (tDef == null || !tDef.BuildableByPlayer || tDef.blueprintDef == null || !plan.Cell.InBounds(map))
                {
                    if (plan.Cell.InBounds(map))
                        deadCellsToClearPlan.Add(plan.Cell);
                    changed = true;
                    continue;
                }

                if (plan.Cell.Fogged(map))
                {
                    remainingTerrains.Add(plan);
                    continue;
                }

                if (IsTerrainOrBlueprintAlreadyPresent(plan.Cell, tDef))
                {
                    tx.RemovedPendingTerrainPlans.Add(plan);
                    cellsToClearPlan.Add(plan.Cell);
                    changed = true;
                    continue;
                }

                if (!tDef.IsResearchFinished)
                {
                    remainingTerrains.Add(plan);
                    continue;
                }

                if (GenConstruct.CanPlaceBlueprintAt(tDef, plan.Cell, Rot4.North, map, false).Accepted)
                {
                    Blueprint_Build bp = GenConstruct.PlaceBlueprintForBuild(tDef, plan.Cell, map, Rot4.North, Faction.OfPlayer, null);
                    if (bp != null)
                        tx.PlacedBlueprints.Add(bp);

                    tx.RemovedPendingTerrainPlans.Add(plan);
                    cellsToClearPlan.Add(plan.Cell);
                    upgradedCount++;
                    changed = true;
                }
                else
                {
                    remainingTerrains.Add(plan);
                }
            }

            PendingPlans.Clear();
            PendingPlans.AddRange(remainingBuildings);
            PendingTerrainPlans.Clear();
            PendingTerrainPlans.AddRange(remainingTerrains);

            if ((cellsToClearPlan.Count > 0 || deadCellsToClearPlan.Count > 0) && map.designationManager != null)
            {
                HashSet<IntVec3> stillPendingCells = BuildStillPendingCellsSet();
                ClearOrphanedPlanCells(cellsToClearPlan, stillPendingCells, tx.RemovedPlanCells);
                ClearOrphanedPlanCells(deadCellsToClearPlan, stillPendingCells, null);
            }

            if (changed)
                pendingRevision++;

            RecordTransaction(tx);
            return upgradedCount;
        }

        private void PrunePendingPlans()
        {
            HashSet<IntVec3> cellsToClearPlan = null;
            bool changed = false;

            for (int i = PendingPlans.Count - 1; i >= 0; i--)
            {
                PendingPlannedBuilding plan = PendingPlans[i];
                if (plan == null)
                {
                    PendingPlans.RemoveAt(i);
                    changed = true;
                    continue;
                }

                ThingDef bDef = plan.BuildingDef;
                if (bDef == null || !bDef.BuildableByPlayer || bDef.blueprintDef == null || !plan.Cell.InBounds(map))
                {
                    PendingPlans.RemoveAt(i);
                    if (plan.Cell.InBounds(map))
                    {
                        cellsToClearPlan ??= new HashSet<IntVec3>();
                        AddRectCellsInBounds(bDef != null ? GenAdj.OccupiedRect(plan.Cell, plan.Rotation, bDef.Size) : CellRect.SingleCell(plan.Cell), cellsToClearPlan);
                    }
                    changed = true;
                    continue;
                }

                CellRect occupied = GenAdj.OccupiedRect(plan.Cell, plan.Rotation, bDef.Size);
                if (!IsRectAllInBounds(map, occupied))
                {
                    PendingPlans.RemoveAt(i);
                    cellsToClearPlan ??= new HashSet<IntVec3>();
                    AddRectCellsInBounds(occupied, cellsToClearPlan);
                    changed = true;
                    continue;
                }

                if (!PlacementEngine.IsRectInBoundsAndUnfogged(map, occupied))
                    continue;

                if (IsBuildingOrBlueprintAlreadyPresent(plan.Cell, bDef))
                {
                    PendingPlans.RemoveAt(i);
                    cellsToClearPlan ??= new HashSet<IntVec3>();
                    AddRectCells(occupied, cellsToClearPlan);
                    changed = true;
                }
            }

            for (int i = PendingTerrainPlans.Count - 1; i >= 0; i--)
            {
                PendingPlannedTerrain plan = PendingTerrainPlans[i];
                if (plan == null)
                {
                    PendingTerrainPlans.RemoveAt(i);
                    changed = true;
                    continue;
                }

                TerrainDef tDef = plan.TerrainDef;
                if (tDef == null || !tDef.BuildableByPlayer || tDef.blueprintDef == null || !plan.Cell.InBounds(map))
                {
                    PendingTerrainPlans.RemoveAt(i);
                    if (plan.Cell.InBounds(map))
                    {
                        cellsToClearPlan ??= new HashSet<IntVec3>();
                        cellsToClearPlan.Add(plan.Cell);
                    }
                    changed = true;
                    continue;
                }

                if (plan.Cell.Fogged(map))
                    continue;

                if (IsTerrainOrBlueprintAlreadyPresent(plan.Cell, tDef))
                {
                    PendingTerrainPlans.RemoveAt(i);
                    cellsToClearPlan ??= new HashSet<IntVec3>();
                    cellsToClearPlan.Add(plan.Cell);
                    changed = true;
                }
            }

            if (changed)
            {
                pendingRevision++;
                if (cellsToClearPlan != null && cellsToClearPlan.Count > 0 && map.designationManager != null)
                {
                    HashSet<IntVec3> stillPendingCells = BuildStillPendingCellsSet();
                    ClearOrphanedPlanCells(cellsToClearPlan, stillPendingCells, null);
                }
            }
        }

        private bool IsCellCoveredByPendingPlan(IntVec3 cell)
        {
            for (int i = 0; i < PendingPlans.Count; i++)
            {
                PendingPlannedBuilding p = PendingPlans[i];
                if (p == null) continue;
                ThingDef pDef = p.BuildingDef;
                if (pDef != null)
                {
                    if (GenAdj.OccupiedRect(p.Cell, p.Rotation, pDef.Size).Contains(cell))
                        return true;
                }
                else if (p.Cell == cell)
                {
                    return true;
                }
            }

            for (int i = 0; i < PendingTerrainPlans.Count; i++)
            {
                PendingPlannedTerrain p = PendingTerrainPlans[i];
                if (p != null && p.Cell == cell)
                    return true;
            }

            return false;
        }

        private HashSet<IntVec3> BuildStillPendingCellsSet()
        {
            HashSet<IntVec3> stillPendingCells = new HashSet<IntVec3>();
            for (int i = 0; i < PendingPlans.Count; i++)
            {
                PendingPlannedBuilding p = PendingPlans[i];
                if (p == null) continue;
                ThingDef pDef = p.BuildingDef;
                if (pDef != null)
                    AddRectCells(GenAdj.OccupiedRect(p.Cell, p.Rotation, pDef.Size), stillPendingCells);
                else
                    stillPendingCells.Add(p.Cell);
            }

            for (int i = 0; i < PendingTerrainPlans.Count; i++)
            {
                PendingPlannedTerrain p = PendingTerrainPlans[i];
                if (p != null)
                    stillPendingCells.Add(p.Cell);
            }

            return stillPendingCells;
        }

        private void ClearOrphanedPlanCells(HashSet<IntVec3> cells, HashSet<IntVec3> stillPendingCells, List<IntVec3> recordRemoved)
        {
            foreach (IntVec3 cell in cells)
            {
                if (!cell.InBounds(map) || stillPendingCells.Contains(cell))
                    continue;

                Designation planDes = map.designationManager.DesignationAt(cell, DesignationDefOf.Plan);
                if (planDes != null)
                {
                    map.designationManager.RemoveDesignation(planDes);
                    recordRemoved?.Add(cell);
                }
            }
        }

        private static bool IsRectAllInBounds(Map map, CellRect rect)
        {
            foreach (IntVec3 cell in rect)
            {
                if (!cell.InBounds(map))
                    return false;
            }
            return true;
        }

        private void AddRectCellsInBounds(CellRect rect, HashSet<IntVec3> target)
        {
            foreach (IntVec3 c in rect)
            {
                if (c.InBounds(map))
                    target.Add(c);
            }
        }

        private bool IsBuildingOrBlueprintAlreadyPresent(IntVec3 cell, ThingDef bDef)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t is Building b && b.def == bDef)
                    return true;

                if (t is Blueprint_Install bi && bi.Faction == Faction.OfPlayer && bi.ThingToInstall?.def == bDef)
                    return true;

                if (t is Blueprint_Build bp && bp.Faction == Faction.OfPlayer && bp.def.entityDefToBuild == bDef)
                    return true;

                if (t is Frame fr && fr.Faction == Faction.OfPlayer && fr.def.entityDefToBuild == bDef)
                    return true;
            }
            return false;
        }

        private bool IsTerrainOrBlueprintAlreadyPresent(IntVec3 cell, TerrainDef tDef)
        {
            if (cell.GetTerrain(map) == tDef)
                return true;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t is Blueprint_Build bp && bp.Faction == Faction.OfPlayer && bp.def.entityDefToBuild == tDef)
                    return true;

                if (t is Frame fr && fr.Faction == Faction.OfPlayer && fr.def.entityDefToBuild == tDef)
                    return true;
            }
            return false;
        }

        private static void AddRectCells(CellRect rect, HashSet<IntVec3> target)
        {
            foreach (IntVec3 c in rect)
                target.Add(c);
        }
    }
}
