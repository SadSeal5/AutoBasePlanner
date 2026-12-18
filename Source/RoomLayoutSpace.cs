using System;
using System.Collections.Generic;
using Verse;

namespace AutoBasePlanner
{
    public sealed class PlacedStation
    {
        public string DefName { get; }
        public IntVec3 Position { get; }
        public Rot4 Rotation { get; }
        public CellRect OccupiedRect { get; }
        public bool HasInteractionCell { get; }
        public IntVec3 InteractionCell { get; }
        public IntVec3 CenterCell { get; }
        public bool IsWorkbench { get; }
        public bool IsBed { get; }
        public bool IsTable { get; }
        public bool BlocksCorridor { get; }
        public IReadOnlyList<IntVec3> HeadCells { get; }

        public PlacedStation(
            string defName,
            IntVec3 position,
            Rot4 rotation,
            CellRect occupiedRect,
            bool hasInteractionCell,
            IntVec3 interactionCell,
            bool isWorkbench,
            bool isBed,
            bool isTable,
            bool blocksCorridor,
            IReadOnlyList<IntVec3> headCells)
        {
            DefName = defName;
            Position = position;
            Rotation = rotation;
            OccupiedRect = occupiedRect;
            HasInteractionCell = hasInteractionCell;
            InteractionCell = interactionCell;
            CenterCell = occupiedRect.CenterCell;
            IsWorkbench = isWorkbench;
            IsBed = isBed;
            IsTable = isTable;
            BlocksCorridor = blocksCorridor;
            HeadCells = headCells ?? Array.Empty<IntVec3>();
        }
    }

    public sealed class RoomLayoutSpace
    {
        private readonly struct Checkpoint
        {
            public readonly int CellCount;
            public readonly int StationCount;
            public readonly HashSet<IntVec3> Occupied;
            public readonly HashSet<IntVec3> WalkBlocked;
            public readonly HashSet<IntVec3> ReservedInteract;
            public readonly HashSet<IntVec3> Walls;
            public readonly HashSet<IntVec3> Doors;
            public readonly HashSet<IntVec3> DoorClearance;
            public readonly HashSet<IntVec3> DoorEntrances;
            public readonly HashSet<IntVec3> AirlockDoors;

            public Checkpoint(RoomLayoutSpace space)
            {
                CellCount = space.Canvas.Cells.Count;
                StationCount = space.PlacedStations.Count;
                Occupied = new HashSet<IntVec3>(space.Canvas.OccupiedSolidCells);
                WalkBlocked = new HashSet<IntVec3>(space.WalkBlockingCells);
                ReservedInteract = new HashSet<IntVec3>(space.Canvas.ReservedInteractionCells);
                Walls = new HashSet<IntVec3>(space.Canvas.WallCells);
                Doors = new HashSet<IntVec3>(space.Canvas.DoorCells);
                DoorClearance = new HashSet<IntVec3>(space.Canvas.DoorClearanceCells);
                DoorEntrances = new HashSet<IntVec3>(space.DoorEntranceCells);
                AirlockDoors = new HashSet<IntVec3>(space.airlockDoorCells);
            }
        }

        private static readonly IntVec3[] CardinalDirs =
        {
            new IntVec3(0, 0, 1),
            new IntVec3(1, 0, 0),
            new IntVec3(0, 0, -1),
            new IntVec3(-1, 0, 0)
        };

        private readonly HashSet<IntVec3> airlockDoorCells = new HashSet<IntVec3>();

        public LayoutCanvas Canvas { get; } = new LayoutCanvas();
        public HashSet<IntVec3> InteriorCells { get; } = new HashSet<IntVec3>();
        public CellRect BoundingInterior { get; private set; }
        public CellRect? ExteriorBounds { get; private set; }
        public bool IncludeWalls { get; private set; }
        public HashSet<IntVec3> DoorEntranceCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> ExistingSolidCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> WalkBlockingCells { get; } = new HashSet<IntVec3>();
        public List<PlacedStation> PlacedStations { get; } = new List<PlacedStation>();

        private RoomLayoutSpace()
        {
        }

        public static RoomLayoutSpace FromRect(CellRect rect, bool includeWalls, string wallDefName = "Wall")
        {
            RoomLayoutSpace space = new RoomLayoutSpace
            {
                IncludeWalls = includeWalls
            };

            if (includeWalls)
            {
                space.ExteriorBounds = rect;
                if (rect.Width < 3 || rect.Height < 3)
                {
                    space.BoundingInterior = CellRect.Empty;
                    return space;
                }

                foreach (IntVec3 edge in rect.EdgeCells)
                    space.Canvas.AddWall(edge, wallDefName);

                CellRect interior = rect.ContractedBy(1);
                space.BoundingInterior = interior;
                foreach (IntVec3 c in interior)
                    space.InteriorCells.Add(c);
            }
            else
            {
                space.ExteriorBounds = null;
                space.BoundingInterior = rect;
                foreach (IntVec3 c in rect)
                    space.InteriorCells.Add(c);
            }

            return space;
        }

        public static RoomLayoutSpace FromExistingCells(
            IEnumerable<IntVec3> interiorCells,
            IEnumerable<IntVec3> existingWallCells,
            IEnumerable<IntVec3> existingDoorCells,
            IEnumerable<IntVec3> existingBlockedCells,
            IEnumerable<IntVec3> existingImpassableCells,
            IEnumerable<IntVec3> existingReservedInteractionCells,
            CellRect boundingRect)
        {
            RoomLayoutSpace space = new RoomLayoutSpace
            {
                IncludeWalls = false,
                ExteriorBounds = null
            };

            if (existingWallCells != null)
            {
                foreach (IntVec3 w in existingWallCells)
                {
                    space.Canvas.WallCells.Add(w);
                    space.Canvas.OccupiedSolidCells.Add(w);
                }
            }

            if (existingDoorCells != null)
            {
                foreach (IntVec3 d in existingDoorCells)
                {
                    space.Canvas.DoorCells.Add(d);
                    space.Canvas.OccupiedSolidCells.Add(d);
                }
            }

            int minX = int.MaxValue;
            int minZ = int.MaxValue;
            int maxX = int.MinValue;
            int maxZ = int.MinValue;

            if (interiorCells != null)
            {
                foreach (IntVec3 c in interiorCells)
                {
                    if (space.Canvas.WallCells.Contains(c) || space.Canvas.DoorCells.Contains(c))
                        continue;

                    if (space.InteriorCells.Add(c))
                    {
                        if (c.x < minX) minX = c.x;
                        if (c.z < minZ) minZ = c.z;
                        if (c.x > maxX) maxX = c.x;
                        if (c.z > maxZ) maxZ = c.z;
                    }
                }
            }

            if (boundingRect.Width > 0 && boundingRect.Height > 0)
                space.BoundingInterior = boundingRect;
            else if (space.InteriorCells.Count > 0)
                space.BoundingInterior = CellRect.FromLimits(minX, minZ, maxX, maxZ);
            else
                space.BoundingInterior = CellRect.Empty;

            if (existingBlockedCells != null)
            {
                foreach (IntVec3 b in existingBlockedCells)
                {
                    space.ExistingSolidCells.Add(b);
                    space.Canvas.OccupiedSolidCells.Add(b);
                }
            }

            if (existingImpassableCells != null)
            {
                foreach (IntVec3 b in existingImpassableCells)
                {
                    space.ExistingSolidCells.Add(b);
                    space.Canvas.OccupiedSolidCells.Add(b);
                    if (space.InteriorCells.Contains(b))
                        space.WalkBlockingCells.Add(b);
                }
            }

            if (existingReservedInteractionCells != null)
            {
                foreach (IntVec3 ic in existingReservedInteractionCells)
                {
                    if (space.InteriorCells.Contains(ic))
                        space.Canvas.ReservedInteractionCells.Add(ic);
                }
            }

            foreach (IntVec3 d in space.Canvas.DoorCells)
            {
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    IntVec3 n = d + CardinalDirs[i];
                    if (!space.InteriorCells.Contains(n))
                        continue;

                    space.Canvas.DoorClearanceCells.Add(n);
                    if (!space.WalkBlockingCells.Contains(n))
                        space.DoorEntranceCells.Add(n);
                }
            }

            return space;
        }

        public void AddDoor(IntVec3 pos, Rot4 outwardSide, string doorDefName = "Door")
        {
            CellRect bounds = ExteriorBounds ?? BoundingInterior;
            Canvas.AddDoor(pos, outwardSide, bounds, doorDefName);

            IntVec3 inward = pos + outwardSide.Opposite.FacingCell;
            if (!InteriorCells.Contains(inward))
            {
                IntVec3 alt = pos + outwardSide.FacingCell;
                if (InteriorCells.Contains(alt))
                    inward = alt;
            }

            if (InteriorCells.Contains(inward))
            {
                Canvas.DoorClearanceCells.Add(inward);
                DoorEntranceCells.Add(inward);
            }
        }

        public bool TryBuildAirlockEntry(IntVec3 outerDoorPos, Rot4 outwardSide, string wallDefName, string doorDefName)
        {
            if (!IncludeWalls || BoundingInterior.Width < 7 || BoundingInterior.Height < 7)
                return false;

            IntVec3 inDir = outwardSide.Opposite.FacingCell;
            IntVec3 rightDir = new IntVec3(inDir.z, 0, -inDir.x);

            IntVec3 vestibule = outerDoorPos + inDir;
            IntVec3 wallLeft = vestibule - rightDir;
            IntVec3 wallRight = vestibule + rightDir;
            IntVec3 innerDoorPos = vestibule + inDir;
            IntVec3 innerLeft = innerDoorPos - rightDir;
            IntVec3 innerRight = innerDoorPos + rightDir;
            IntVec3 innerEntrance = innerDoorPos + inDir;

            if (!InteriorCells.Contains(vestibule) ||
                !InteriorCells.Contains(wallLeft) ||
                !InteriorCells.Contains(wallRight) ||
                !InteriorCells.Contains(innerDoorPos) ||
                !InteriorCells.Contains(innerLeft) ||
                !InteriorCells.Contains(innerRight) ||
                !InteriorCells.Contains(innerEntrance))
            {
                return false;
            }

            if (Canvas.OccupiedSolidCells.Contains(vestibule) ||
                Canvas.OccupiedSolidCells.Contains(wallLeft) ||
                Canvas.OccupiedSolidCells.Contains(wallRight) ||
                Canvas.OccupiedSolidCells.Contains(innerDoorPos) ||
                Canvas.OccupiedSolidCells.Contains(innerLeft) ||
                Canvas.OccupiedSolidCells.Contains(innerRight) ||
                Canvas.OccupiedSolidCells.Contains(innerEntrance))
            {
                return false;
            }

            string resolvedWall = string.IsNullOrEmpty(wallDefName) ? "Wall" : wallDefName;
            string resolvedDoor = string.IsNullOrEmpty(doorDefName) ? "Door" : doorDefName;

            IntVec3[] airlockWalls = { wallLeft, wallRight, innerLeft, innerRight };
            for (int i = 0; i < airlockWalls.Length; i++)
            {
                IntVec3 w = airlockWalls[i];
                Canvas.AddWall(w, resolvedWall);
                WalkBlockingCells.Add(w);
                InteriorCells.Remove(w);
            }

            Canvas.DoorCells.Add(innerDoorPos);
            Canvas.OccupiedSolidCells.Add(innerDoorPos);
            Canvas.Cells.Add(new BlueprintCell(innerDoorPos, resolvedDoor, Rot4.North));
            airlockDoorCells.Add(innerDoorPos);

            Canvas.DoorClearanceCells.Add(vestibule);
            Canvas.DoorClearanceCells.Add(innerDoorPos);
            Canvas.DoorClearanceCells.Add(innerEntrance);

            DoorEntranceCells.Remove(vestibule);
            DoorEntranceCells.Add(innerEntrance);
            return true;
        }

        public static List<IntVec3> GetBedHeadCells(IntVec3 pos, Rot4 rot, IntVec2 size)
        {
            CellRect occ = LayoutGeometry.GetOccupiedRect(pos, rot, size);
            List<IntVec3> heads = new List<IntVec3>(Math.Max(occ.Width, occ.Height));

            if (rot == Rot4.South)
            {
                for (int x = occ.minX; x <= occ.maxX; x++)
                    heads.Add(new IntVec3(x, 0, occ.maxZ));
            }
            else if (rot == Rot4.North)
            {
                for (int x = occ.minX; x <= occ.maxX; x++)
                    heads.Add(new IntVec3(x, 0, occ.minZ));
            }
            else if (rot == Rot4.East)
            {
                for (int z = occ.minZ; z <= occ.maxZ; z++)
                    heads.Add(new IntVec3(occ.minX, 0, z));
            }
            else
            {
                for (int z = occ.minZ; z <= occ.maxZ; z++)
                    heads.Add(new IntVec3(occ.maxX, 0, z));
            }

            return heads;
        }

        public bool IsReachableFromDoors(IntVec3 targetCell, HashSet<IntVec3> hypotheticalExtraBlocked = null)
        {
            HashSet<IntVec3> visited = ComputeReachableCells(hypotheticalExtraBlocked);
            return visited.Contains(targetCell);
        }

        public HashSet<IntVec3> ComputeReachableCells(HashSet<IntVec3> hypotheticalExtraBlocked = null)
        {
            HashSet<IntVec3> visited = new HashSet<IntVec3>();
            if (InteriorCells.Count == 0)
                return visited;

            if (Canvas.DoorCells.Count > 0 && DoorEntranceCells.Count == 0)
                return visited;

            Queue<IntVec3> queue = new Queue<IntVec3>();

            foreach (IntVec3 seed in DoorEntranceCells)
            {
                if (IsPassableForBfs(seed, hypotheticalExtraBlocked) && visited.Add(seed))
                    queue.Enqueue(seed);
            }

            if (queue.Count == 0)
            {
                if (Canvas.DoorCells.Count > 0)
                    return visited;

                IntVec3 fallback = FindFallbackBfsSeed(hypotheticalExtraBlocked);
                if (fallback.IsValid && IsPassableForBfs(fallback, hypotheticalExtraBlocked) && visited.Add(fallback))
                    queue.Enqueue(fallback);
            }

            while (queue.Count > 0)
            {
                IntVec3 cur = queue.Dequeue();
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    IntVec3 next = cur + CardinalDirs[i];
                    if (IsPassableForBfs(next, hypotheticalExtraBlocked) && visited.Add(next))
                        queue.Enqueue(next);
                }
            }

            return visited;
        }

        private bool IsPassableForBfs(IntVec3 cell, HashSet<IntVec3> hypotheticalExtraBlocked)
        {
            if (airlockDoorCells.Contains(cell))
                return hypotheticalExtraBlocked == null || !hypotheticalExtraBlocked.Contains(cell);

            if (!InteriorCells.Contains(cell))
                return false;
            if (WalkBlockingCells.Contains(cell))
                return false;
            if (hypotheticalExtraBlocked != null && hypotheticalExtraBlocked.Contains(cell))
                return false;
            return true;
        }

        private IntVec3 FindFallbackBfsSeed(HashSet<IntVec3> hypotheticalExtraBlocked)
        {
            if (BoundingInterior.Width > 0 && BoundingInterior.Height > 0)
            {
                IntVec3 southCenter = new IntVec3(BoundingInterior.CenterCell.x, 0, BoundingInterior.minZ);
                if (IsPassableForBfs(southCenter, hypotheticalExtraBlocked))
                    return southCenter;

                IntVec3 center = BoundingInterior.CenterCell;
                if (IsPassableForBfs(center, hypotheticalExtraBlocked))
                    return center;
            }

            IntVec3 best = IntVec3.Invalid;
            int bestScore = int.MaxValue;
            IntVec3 refCell = BoundingInterior.Width > 0 ? BoundingInterior.CenterCell : IntVec3.Zero;

            foreach (IntVec3 c in InteriorCells)
            {
                if (!IsPassableForBfs(c, hypotheticalExtraBlocked))
                    continue;
                int dist = Math.Abs(c.x - refCell.x) + Math.Abs(c.z - BoundingInterior.minZ);
                if (dist < bestScore)
                {
                    bestScore = dist;
                    best = c;
                }
            }

            return best;
        }

        public bool CanPlaceBuildingChecked(
            string defName,
            IntVec3 pos,
            Rot4 rot,
            bool requireWalkabilityPreserved = true,
            bool allowOnInteractionCell = false,
            bool? blocksCorridorOverride = null)
        {
            if (string.IsNullOrEmpty(defName) || InteriorCells.Count == 0)
                return false;

            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(defName);
            Rot4 effectiveRot = fp.IsRotatable ? rot : Rot4.North;
            CellRect rect = LayoutGeometry.GetOccupiedRect(pos, effectiveRot, fp.Size);

            foreach (IntVec3 c in rect)
            {
                if (!InteriorCells.Contains(c) ||
                    Canvas.OccupiedSolidCells.Contains(c) ||
                    Canvas.WallCells.Contains(c) ||
                    Canvas.DoorCells.Contains(c) ||
                    Canvas.DoorClearanceCells.Contains(c) ||
                    ExistingSolidCells.Contains(c))
                {
                    return false;
                }

                if (!allowOnInteractionCell && Canvas.ReservedInteractionCells.Contains(c))
                    return false;
            }

            IntVec3 interactCell = IntVec3.Invalid;
            if (fp.HasInteractionCell)
            {
                interactCell = LayoutGeometry.GetInteractionCell(pos, effectiveRot, fp);
                if (!InteriorCells.Contains(interactCell) ||
                    Canvas.OccupiedSolidCells.Contains(interactCell) ||
                    Canvas.WallCells.Contains(interactCell) ||
                    Canvas.DoorCells.Contains(interactCell) ||
                    Canvas.DoorClearanceCells.Contains(interactCell) ||
                    Canvas.ReservedInteractionCells.Contains(interactCell) ||
                    ExistingSolidCells.Contains(interactCell))
                {
                    return false;
                }
            }

            if (!requireWalkabilityPreserved)
                return true;

            bool blocksCorridor = blocksCorridorOverride ?? !IsChairDefName(defName);
            HashSet<IntVec3> extraBlocked = null;
            if (blocksCorridor)
            {
                extraBlocked = new HashSet<IntVec3>();
                foreach (IntVec3 c in rect)
                    extraBlocked.Add(c);
            }

            HashSet<IntVec3> visited = ComputeReachableCells(extraBlocked);
            if (visited.Count == 0)
                return false;

            if (fp.HasInteractionCell)
            {
                if (!visited.Contains(interactCell))
                    return false;
            }
            else if (!blocksCorridor)
            {
                bool anyReachable = false;
                foreach (IntVec3 c in rect)
                {
                    if (visited.Contains(c))
                    {
                        anyReachable = true;
                        break;
                    }
                }
                if (!anyReachable)
                    return false;
            }
            else
            {
                if (!HasAnyReachableCardinalNeighbor(rect, visited))
                    return false;
            }

            for (int i = 0; i < PlacedStations.Count; i++)
            {
                PlacedStation st = PlacedStations[i];
                if (st.HasInteractionCell)
                {
                    if (!visited.Contains(st.InteractionCell))
                        return false;
                }
                else if (!st.BlocksCorridor)
                {
                    bool anyReachable = false;
                    foreach (IntVec3 c in st.OccupiedRect)
                    {
                        if (visited.Contains(c))
                        {
                            anyReachable = true;
                            break;
                        }
                    }
                    if (!anyReachable)
                        return false;
                }
                else
                {
                    if (!HasAnyReachableCardinalNeighbor(st.OccupiedRect, visited))
                        return false;
                }
            }

            return true;
        }

        public bool TryPlaceBuildingChecked(
            string defName,
            IntVec3 pos,
            Rot4 rot,
            bool requireWalkabilityPreserved = true,
            bool allowOnInteractionCell = false,
            bool? blocksCorridorOverride = null)
        {
            return TryPlaceBuildingChecked(defName, pos, rot, out _, requireWalkabilityPreserved, allowOnInteractionCell, blocksCorridorOverride);
        }

        public bool TryPlaceBuildingChecked(
            string defName,
            IntVec3 pos,
            Rot4 rot,
            out PlacedStation placed,
            bool requireWalkabilityPreserved = true,
            bool allowOnInteractionCell = false,
            bool? blocksCorridorOverride = null)
        {
            placed = null;
            if (!CanPlaceBuildingChecked(defName, pos, rot, requireWalkabilityPreserved, allowOnInteractionCell, blocksCorridorOverride))
                return false;

            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(defName);
            Rot4 effectiveRot = fp.IsRotatable ? rot : Rot4.North;
            CellRect rect = LayoutGeometry.GetOccupiedRect(pos, effectiveRot, fp.Size);
            bool blocksCorridor = blocksCorridorOverride ?? !IsChairDefName(defName);

            Canvas.Cells.Add(new BlueprintCell(pos, defName, effectiveRot));
            foreach (IntVec3 c in rect)
            {
                Canvas.OccupiedSolidCells.Add(c);
                if (blocksCorridor)
                    WalkBlockingCells.Add(c);
            }

            IntVec3 interactCell = IntVec3.Invalid;
            if (fp.HasInteractionCell)
            {
                interactCell = LayoutGeometry.GetInteractionCell(pos, effectiveRot, fp);
                Canvas.ReservedInteractionCells.Add(interactCell);
            }

            bool isBed = IsBedDefName(defName);
            bool isTable = IsTableDefName(defName);
            IReadOnlyList<IntVec3> headCells = isBed ? GetBedHeadCells(pos, effectiveRot, fp.Size) : Array.Empty<IntVec3>();

            placed = new PlacedStation(
                defName,
                pos,
                effectiveRot,
                rect,
                fp.HasInteractionCell,
                interactCell,
                fp.HasInteractionCell,
                isBed,
                isTable,
                blocksCorridor,
                headCells);
            PlacedStations.Add(placed);
            return true;
        }

        public bool TryPlaceWorkstation(
            string benchDef,
            string chairDef,
            string shelfDef,
            int desiredAdjacentShelves,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            if (candidates == null || string.IsNullOrEmpty(benchDef))
                return false;

            foreach (var cand in candidates)
            {
                if (!TryPlaceBuildingChecked(benchDef, cand.pos, cand.rot, out PlacedStation station))
                    continue;

                if (!string.IsNullOrEmpty(chairDef) && station.HasInteractionCell)
                {
                    TryPlaceBuildingChecked(
                        chairDef,
                        station.InteractionCell,
                        cand.rot,
                        requireWalkabilityPreserved: true,
                        allowOnInteractionCell: true,
                        blocksCorridorOverride: false);
                }

                if (!string.IsNullOrEmpty(shelfDef) && desiredAdjacentShelves > 0 && station.HasInteractionCell)
                    PlaceShelvesNearInteractionCell(station.InteractionCell, station.OccupiedRect, shelfDef, desiredAdjacentShelves);

                return true;
            }

            return false;
        }

        public int PlaceShelvesNearInteractionCell(IntVec3 interactCell, CellRect benchRect, string shelfDef, int maxCount)
        {
            if (maxCount <= 0 || string.IsNullOrEmpty(shelfDef))
                return 0;

            List<(IntVec3 pos, Rot4 rot, int score)> shelfCandidates = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.North, Rot4.East };
            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(shelfDef);

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    IntVec3 pos = new IntVec3(interactCell.x + dx, 0, interactCell.z + dz);
                    for (int r = 0; r < rots.Length; r++)
                    {
                        Rot4 rot = rots[r];
                        CellRect rect = LayoutGeometry.GetOccupiedRect(pos, rot, fp.Size);
                        if (!IsAdjacentToCell(rect, interactCell))
                            continue;

                        int wallTouch = CountWallTouches(rect);
                        int benchTouch = CountRectTouches(rect, benchRect);
                        int distCenter = Math.Abs(pos.x - interactCell.x) + Math.Abs(pos.z - interactCell.z);
                        int score = wallTouch * 20 + benchTouch * 10 - distCenter;
                        shelfCandidates.Add((pos, rot, score));
                    }
                }
            }

            shelfCandidates.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.pos.z.CompareTo(a.pos.z);
                if (cmp != 0) return cmp;
                cmp = a.pos.x.CompareTo(b.pos.x);
                return cmp != 0 ? cmp : a.rot.AsInt.CompareTo(b.rot.AsInt);
            });

            int placed = 0;
            for (int i = 0; i < shelfCandidates.Count && placed < maxCount; i++)
            {
                if (TryPlaceBuildingChecked(shelfDef, shelfCandidates[i].pos, shelfCandidates[i].rot))
                    placed++;
            }

            if (placed < maxCount && !string.Equals(shelfDef, "ShelfSmall", StringComparison.Ordinal))
            {
                for (int d = 0; d < CardinalDirs.Length && placed < maxCount; d++)
                {
                    IntVec3 pos = interactCell + CardinalDirs[d];
                    if (TryPlaceBuildingChecked("ShelfSmall", pos, Rot4.North))
                        placed++;
                }
            }

            return placed;
        }

        public bool TryPlaceBedWithEndTable(
            string bedDef,
            string endTableDef,
            bool placeTwoEndTables,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            if (candidates == null || string.IsNullOrEmpty(bedDef))
                return false;

            foreach (var cand in candidates)
            {
                if (!TryPlaceBuildingChecked(bedDef, cand.pos, cand.rot, out PlacedStation bedStation))
                    continue;

                if (!string.IsNullOrEmpty(endTableDef) && bedStation.HeadCells.Count > 0)
                {
                    int targetTables = placeTwoEndTables ? 2 : 1;
                    PlaceEndTablesAtBedHeads(bedStation, endTableDef, targetTables);
                }

                return true;
            }

            return false;
        }

        public int PlaceEndTablesAtBedHeads(PlacedStation bedStation, string endTableDef, int maxTables)
        {
            if (bedStation == null || string.IsNullOrEmpty(endTableDef) || maxTables <= 0 || bedStation.HeadCells.Count == 0)
                return 0;

            List<(IntVec3 pos, int score)> slots = new List<(IntVec3, int)>();
            HashSet<IntVec3> seen = new HashSet<IntVec3>();

            for (int h = 0; h < bedStation.HeadCells.Count; h++)
            {
                IntVec3 head = bedStation.HeadCells[h];
                for (int d = 0; d < CardinalDirs.Length; d++)
                {
                    IntVec3 adj = head + CardinalDirs[d];
                    if (!InteriorCells.Contains(adj) || bedStation.OccupiedRect.Contains(adj) || !seen.Add(adj))
                        continue;

                    int wallScore = CountWallTouches(adj) * 10;
                    bool isSideOfHead = (bedStation.Rotation == Rot4.North || bedStation.Rotation == Rot4.South)
                        ? adj.z == head.z
                        : adj.x == head.x;
                    int score = wallScore + (isSideOfHead ? 20 : 0);
                    slots.Add((adj, score));
                }
            }

            slots.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.pos.z.CompareTo(a.pos.z);
                return cmp != 0 ? cmp : a.pos.x.CompareTo(b.pos.x);
            });

            int placed = 0;
            for (int i = 0; i < slots.Count && placed < maxTables; i++)
            {
                if (TryPlaceBuildingChecked(endTableDef, slots[i].pos, bedStation.Rotation))
                    placed++;
            }

            return placed;
        }

        public bool TryPlaceLinkedFacility(
            string facilityDef,
            IReadOnlyList<IntVec3> targetCenters,
            float maxLinkRadius,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            if (targetCenters == null || targetCenters.Count == 0)
                return false;

            List<CellRect> rects = new List<CellRect>(targetCenters.Count);
            for (int i = 0; i < targetCenters.Count; i++)
                rects.Add(new CellRect(targetCenters[i].x, targetCenters[i].z, 1, 1));

            return TryPlaceLinkedFacility(facilityDef, rects, maxLinkRadius, candidates, out _);
        }

        public bool TryPlaceLinkedFacility(
            string facilityDef,
            IReadOnlyList<CellRect> targetRects,
            float maxLinkRadius,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            return TryPlaceLinkedFacility(facilityDef, targetRects, maxLinkRadius, candidates, out _);
        }

        public bool TryPlaceLinkedFacility(
            string facilityDef,
            IReadOnlyList<CellRect> targetRects,
            float maxLinkRadius,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates,
            out PlacedStation placed)
        {
            placed = null;
            if (string.IsNullOrEmpty(facilityDef) || targetRects == null || targetRects.Count == 0 || candidates == null)
                return false;

            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(facilityDef);
            float maxRadiusSq = maxLinkRadius * maxLinkRadius;

            float[] targetXs = new float[targetRects.Count];
            float[] targetZs = new float[targetRects.Count];
            for (int i = 0; i < targetRects.Count; i++)
            {
                targetXs[i] = (targetRects[i].minX + targetRects[i].maxX) * 0.5f;
                targetZs[i] = (targetRects[i].minZ + targetRects[i].maxZ) * 0.5f;
            }

            bool found = false;
            IntVec3 bestPos = IntVec3.Zero;
            Rot4 bestRot = Rot4.North;
            int bestCoverage = 0;
            int bestWallTouch = -1;
            int bestBackWall = -1;
            float bestDistSum = float.MaxValue;

            foreach (var cand in candidates)
            {
                Rot4 effectiveRot = fp.IsRotatable ? cand.rot : Rot4.North;
                CellRect rect = LayoutGeometry.GetOccupiedRect(cand.pos, effectiveRot, fp.Size);
                float cx = (rect.minX + rect.maxX) * 0.5f;
                float cz = (rect.minZ + rect.maxZ) * 0.5f;

                int coverage = 0;
                float distSum = 0f;
                for (int i = 0; i < targetRects.Count; i++)
                {
                    float dx = cx - targetXs[i];
                    float dz = cz - targetZs[i];
                    float dSq = dx * dx + dz * dz;
                    if (dSq <= maxRadiusSq + 0.001f)
                    {
                        coverage++;
                        distSum += dSq;
                    }
                }

                if (coverage == 0 || coverage < bestCoverage)
                    continue;

                int wallTouch = CountWallTouches(rect);
                int backWall = 0;
                if (fp.IsRotatable)
                {
                    IntVec3 backDir = effectiveRot.Opposite.FacingCell;
                    foreach (IntVec3 c in rect)
                    {
                        if (IsWallOrBoundary(c + backDir))
                            backWall++;
                    }
                }

                if (found && coverage == bestCoverage)
                {
                    if (wallTouch < bestWallTouch)
                        continue;
                    if (wallTouch == bestWallTouch && backWall < bestBackWall)
                        continue;
                    if (wallTouch == bestWallTouch && backWall == bestBackWall && distSum >= bestDistSum)
                        continue;
                }

                if (!CanPlaceBuildingChecked(facilityDef, cand.pos, effectiveRot))
                    continue;

                found = true;
                bestPos = cand.pos;
                bestRot = effectiveRot;
                bestCoverage = coverage;
                bestWallTouch = wallTouch;
                bestBackWall = backWall;
                bestDistSum = distSum;
            }

            return found && TryPlaceBuildingChecked(facilityDef, bestPos, bestRot, out placed);
        }

        public int TryPlaceHospitalCluster(string bedDef, string monitorDef, int maxBedsInCluster)
        {
            if (string.IsNullOrEmpty(bedDef) || string.IsNullOrEmpty(monitorDef) || maxBedsInCluster <= 0)
                return 0;

            int desiredBeds = Math.Min(4, maxBedsInCluster);

            if (desiredBeds >= 4)
            {
                foreach (IntVec3 mx in GetCenterOutInteriorCells())
                {
                    var slots4 = new (IntVec3 pos, Rot4 rot)[]
                    {
                        (mx + new IntVec3(-1, 0, 0), Rot4.South),
                        (mx + new IntVec3(1, 0, 0), Rot4.South),
                        (mx + new IntVec3(-1, 0, 1), Rot4.North),
                        (mx + new IntVec3(1, 0, 1), Rot4.North)
                    };
                    int placed = TryPlaceAtomicCluster(monitorDef, mx, bedDef, slots4, 2);
                    if (placed > 0)
                        return placed;

                    var slots4EW = new (IntVec3 pos, Rot4 rot)[]
                    {
                        (mx + new IntVec3(0, 0, 1), Rot4.West),
                        (mx + new IntVec3(0, 0, -1), Rot4.West),
                        (mx + new IntVec3(1, 0, 1), Rot4.East),
                        (mx + new IntVec3(1, 0, -1), Rot4.East)
                    };
                    placed = TryPlaceAtomicCluster(monitorDef, mx, bedDef, slots4EW, 2);
                    if (placed > 0)
                        return placed;
                }
            }

            if (desiredBeds >= 2)
            {
                foreach (var wallCluster in GetWall2BedHospitalClusters())
                {
                    var slots2 = new (IntVec3 pos, Rot4 rot)[]
                    {
                        (wallCluster.bed1, wallCluster.rot),
                        (wallCluster.bed2, wallCluster.rot)
                    };
                    int placed = TryPlaceAtomicCluster(monitorDef, wallCluster.monitor, bedDef, slots2, 2);
                    if (placed > 0)
                        return placed;
                }
            }

            foreach (var single in GetWallBedCandidates(new IntVec2(1, 2)))
            {
                Checkpoint cp = CaptureCheckpoint();
                if (!TryPlaceBuildingChecked(bedDef, single.pos, single.rot, out PlacedStation bed))
                {
                    RestoreCheckpoint(cp);
                    continue;
                }

                if (TryPlaceMonitorAdjacentToHead(monitorDef, bed))
                    return 1;

                RestoreCheckpoint(cp);
            }

            return 0;
        }

        private int TryPlaceAtomicCluster(
            string monitorDef,
            IntVec3 monitorPos,
            string bedDef,
            (IntVec3 pos, Rot4 rot)[] bedSlots,
            int minRequiredBeds)
        {
            Checkpoint cp = CaptureCheckpoint();
            if (!TryPlaceBuildingChecked(monitorDef, monitorPos, Rot4.North))
            {
                RestoreCheckpoint(cp);
                return 0;
            }

            int linkedBeds = 0;
            for (int i = 0; i < bedSlots.Length; i++)
            {
                if (!TryPlaceBuildingChecked(bedDef, bedSlots[i].pos, bedSlots[i].rot, out PlacedStation bed))
                    continue;

                if (IsAnyHeadAdjacentToMonitor(bed, monitorPos))
                    linkedBeds++;
            }

            if (linkedBeds < minRequiredBeds)
            {
                RestoreCheckpoint(cp);
                return 0;
            }

            return linkedBeds;
        }

        private bool TryPlaceMonitorAdjacentToHead(string monitorDef, PlacedStation bed)
        {
            for (int h = 0; h < bed.HeadCells.Count; h++)
            {
                IntVec3 head = bed.HeadCells[h];
                for (int d = 0; d < CardinalDirs.Length; d++)
                {
                    IntVec3 cand = head + CardinalDirs[d];
                    if (TryPlaceBuildingChecked(monitorDef, cand, Rot4.North))
                        return true;
                }
            }
            return false;
        }

        private static bool IsAnyHeadAdjacentToMonitor(PlacedStation bed, IntVec3 monitorPos)
        {
            for (int i = 0; i < bed.HeadCells.Count; i++)
            {
                IntVec3 h = bed.HeadCells[i];
                if (Math.Max(Math.Abs(h.x - monitorPos.x), Math.Abs(h.z - monitorPos.z)) <= 1)
                    return true;
            }
            return false;
        }

        public void PlaceAreaScaledLamps(string lampDef, bool avoidCenterRows = false)
        {
            if (string.IsNullOrEmpty(lampDef) || InteriorCells.Count == 0)
                return;

            int area = InteriorCells.Count;
            int targetLamps = area <= 64 ? 1 : (area <= 144 ? 2 : Math.Min(4, (area + 63) / 64));

            if (targetLamps == 1)
            {
                List<IntVec3> cands = new List<IntVec3>();
                if (!avoidCenterRows)
                    cands.Add(BoundingInterior.CenterCell);

                cands.Add(new IntVec3(BoundingInterior.minX, 0, BoundingInterior.maxZ));
                cands.Add(new IntVec3(BoundingInterior.maxX, 0, BoundingInterior.maxZ));
                cands.Add(new IntVec3(BoundingInterior.minX, 0, BoundingInterior.minZ));
                cands.Add(new IntVec3(BoundingInterior.maxX, 0, BoundingInterior.minZ));
                cands.Add(new IntVec3(BoundingInterior.CenterCell.x, 0, BoundingInterior.maxZ));
                cands.Add(new IntVec3(BoundingInterior.minX, 0, BoundingInterior.CenterCell.z));
                cands.Add(new IntVec3(BoundingInterior.maxX, 0, BoundingInterior.CenterCell.z));
                cands.Add(new IntVec3(BoundingInterior.CenterCell.x, 0, BoundingInterior.minZ));

                for (int i = 0; i < cands.Count; i++)
                {
                    if (TryPlaceBuildingChecked(lampDef, cands[i], Rot4.North))
                        return;
                }

                foreach (IntVec3 c in GetCenterOutInteriorCells())
                {
                    if (TryPlaceBuildingChecked(lampDef, c, Rot4.North))
                        return;
                }
                return;
            }

            List<IntVec3> anchors = new List<IntVec3>();
            int qx1 = BoundingInterior.minX + BoundingInterior.Width / 4;
            int qx2 = BoundingInterior.maxX - BoundingInterior.Width / 4;
            int qz1 = BoundingInterior.minZ + BoundingInterior.Height / 4;
            int qz2 = BoundingInterior.maxZ - BoundingInterior.Height / 4;

            if (targetLamps == 2)
            {
                if (BoundingInterior.Width >= BoundingInterior.Height)
                {
                    anchors.Add(new IntVec3(qx1, 0, BoundingInterior.CenterCell.z));
                    anchors.Add(new IntVec3(qx2, 0, BoundingInterior.CenterCell.z));
                }
                else
                {
                    anchors.Add(new IntVec3(BoundingInterior.CenterCell.x, 0, qz2));
                    anchors.Add(new IntVec3(BoundingInterior.CenterCell.x, 0, qz1));
                }
            }
            else
            {
                anchors.Add(new IntVec3(qx1, 0, qz2));
                anchors.Add(new IntVec3(qx2, 0, qz2));
                anchors.Add(new IntVec3(qx1, 0, qz1));
                anchors.Add(new IntVec3(qx2, 0, qz1));
            }

            List<IntVec3> placed = new List<IntVec3>();
            for (int a = 0; a < anchors.Count && placed.Count < targetLamps; a++)
            {
                IntVec3 anchor = anchors[a];
                List<IntVec3> sorted = new List<IntVec3>(InteriorCells);
                sorted.Sort((p1, p2) =>
                {
                    int w1 = avoidCenterRows ? CountWallTouches(p1) * 4 : 0;
                    int w2 = avoidCenterRows ? CountWallTouches(p2) * 4 : 0;
                    int d1 = (p1.x - anchor.x) * (p1.x - anchor.x) + (p1.z - anchor.z) * (p1.z - anchor.z) - w1;
                    int d2 = (p2.x - anchor.x) * (p2.x - anchor.x) + (p2.z - anchor.z) * (p2.z - anchor.z) - w2;
                    int cmp = d1.CompareTo(d2);
                    return cmp != 0 ? cmp : p1.x.CompareTo(p2.x);
                });

                for (int i = 0; i < sorted.Count; i++)
                {
                    IntVec3 cand = sorted[i];
                    bool tooClose = false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        if (Math.Abs(cand.x - placed[p].x) + Math.Abs(cand.z - placed[p].z) < 4)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose)
                        continue;

                    if (TryPlaceBuildingChecked(lampDef, cand, Rot4.North))
                    {
                        placed.Add(cand);
                        break;
                    }
                }
            }
        }

        public void PlaceClimateControl(
            RoomDefinition def,
            BaseTier tier,
            bool allowCooler,
            bool allowHeater)
        {
            if (def == null)
                return;

            if (def.IsColdRoom && allowCooler && IncludeWalls && ExteriorBounds.HasValue)
            {
                int coolerTarget = Math.Max(1, InteriorCells.Count / 35);
                PlaceExteriorCoolers(ExteriorBounds.Value, coolerTarget);
            }
            else if (def.NeedsHeating && allowHeater && tier != BaseTier.Basit)
            {
                int heaterTarget = Math.Max(1, Math.Min(3, (InteriorCells.Count + 99) / 100));
                List<IntVec3> placedHeaters = new List<IntVec3>();
                for (int i = 0; i < PlacedStations.Count; i++)
                {
                    if (string.Equals(PlacedStations[i].DefName, "Heater", StringComparison.Ordinal))
                        placedHeaters.Add(PlacedStations[i].Position);
                }

                int placed = placedHeaters.Count;
                if (placed >= heaterTarget)
                    return;

                TryPlaceHeatersFromCandidates(GetWallCornerAndEdgeCells(), heaterTarget, placedHeaters, ref placed);
                if (placed == 0)
                    TryPlaceHeatersFromCandidates(GetCenterOutInteriorCells(), heaterTarget, placedHeaters, ref placed);
            }
        }

        private void TryPlaceHeatersFromCandidates(
            IEnumerable<IntVec3> candidates,
            int heaterTarget,
            List<IntVec3> placedHeaters,
            ref int placed)
        {
            foreach (IntVec3 c in candidates)
            {
                bool tooClose = false;
                for (int i = 0; i < placedHeaters.Count; i++)
                {
                    if (Math.Abs(c.x - placedHeaters[i].x) + Math.Abs(c.z - placedHeaters[i].z) < 5)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                    continue;

                if (TryPlaceBuildingChecked("Heater", c, Rot4.North))
                {
                    placedHeaters.Add(c);
                    placed++;
                    if (placed >= heaterTarget)
                        break;
                }
            }
        }

        public void PlaceExteriorCoolers(CellRect roomRect, int targetCount)
        {
            if (!IncludeWalls || targetCount <= 0)
                return;

            List<IntVec3> placed = new List<IntVec3>();
            Rot4[] sides = { Rot4.North, Rot4.East, Rot4.West, Rot4.South };

            for (int s = 0; s < sides.Length && placed.Count < targetCount; s++)
            {
                Rot4 side = sides[s];
                foreach (IntVec3 w in GetRectEdgeCandidates(roomRect, side))
                {
                    if (!Canvas.WallCells.Contains(w) || Canvas.DoorCells.Contains(w))
                        continue;

                    IntVec3 outside = w + side.FacingCell;
                    IntVec3 inside = w + side.Opposite.FacingCell;

                    if (!InteriorCells.Contains(inside) || Canvas.OccupiedSolidCells.Contains(inside) || Canvas.OccupiedSolidCells.Contains(outside))
                        continue;

                    bool nearExistingCooler = false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        if (Math.Abs(w.x - placed[p].x) + Math.Abs(w.z - placed[p].z) <= 1)
                        {
                            nearExistingCooler = true;
                            break;
                        }
                    }
                    if (nearExistingCooler)
                        continue;

                    if (Canvas.TryReplaceWallWithBuilding("Cooler", w, side))
                    {
                        WalkBlockingCells.Add(w);
                        Canvas.DoorClearanceCells.Add(inside);
                        Canvas.AddMine(outside);
                        placed.Add(w);
                        if (placed.Count >= targetCount)
                            return;
                    }
                }
            }
        }

        public bool PlaceFirefoamPopper(string popperDef = "FirefoamPopper")
        {
            if (string.IsNullOrEmpty(popperDef))
                return false;

            int target = InteriorCells.Count > 120 ? 2 : 1;
            int placed = 0;
            List<IntVec3> positions = new List<IntVec3>();

            foreach (IntVec3 c in GetCenterOutInteriorCells())
            {
                bool tooClose = false;
                for (int i = 0; i < positions.Count; i++)
                {
                    if (Math.Abs(c.x - positions[i].x) + Math.Abs(c.z - positions[i].z) < 6)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                    continue;

                if (TryPlaceBuildingChecked(popperDef, c, Rot4.North))
                {
                    positions.Add(c);
                    placed++;
                    if (placed >= target)
                        return true;
                }
            }

            return placed > 0;
        }

        public bool PlaceOrbitalTradeBeacon(string beaconDef = "OrbitalTradeBeacon")
        {
            if (string.IsNullOrEmpty(beaconDef))
                return false;

            foreach (IntVec3 c in GetCenterOutInteriorCells())
            {
                if (TryPlaceBuildingChecked(beaconDef, c, Rot4.North))
                    return true;
            }

            return false;
        }

        public List<IntVec3> GetWallCornerAndEdgeCells()
        {
            List<IntVec3> cells = new List<IntVec3>();
            foreach (IntVec3 c in InteriorCells)
            {
                if (CountWallTouches(c) > 0)
                    cells.Add(c);
            }

            IntVec3 center = BoundingInterior.CenterCell;
            cells.Sort((a, b) =>
            {
                int wa = CountWallTouches(a);
                int wb = CountWallTouches(b);
                int cmp = wb.CompareTo(wa);
                if (cmp != 0) return cmp;
                int da = Math.Abs(a.x - center.x) + Math.Abs(a.z - center.z);
                int db = Math.Abs(b.x - center.x) + Math.Abs(b.z - center.z);
                cmp = db.CompareTo(da);
                if (cmp != 0) return cmp;
                cmp = b.z.CompareTo(a.z);
                return cmp != 0 ? cmp : a.x.CompareTo(b.x);
            });

            return cells;
        }

        public List<IntVec3> GetCenterOutInteriorCells()
        {
            List<IntVec3> cells = new List<IntVec3>(InteriorCells);
            IntVec3 center = BoundingInterior.CenterCell;
            cells.Sort((a, b) =>
            {
                int da = (a.x - center.x) * (a.x - center.x) + (a.z - center.z) * (a.z - center.z);
                int db = (b.x - center.x) * (b.x - center.x) + (b.z - center.z) * (b.z - center.z);
                int cmp = da.CompareTo(db);
                if (cmp != 0) return cmp;
                cmp = b.z.CompareTo(a.z);
                return cmp != 0 ? cmp : a.x.CompareTo(b.x);
            });
            return cells;
        }

        public bool IsWallOrBoundary(IntVec3 neighborCell)
        {
            if (Canvas.WallCells.Count > 0)
                return Canvas.WallCells.Contains(neighborCell);

            return !InteriorCells.Contains(neighborCell);
        }

        public int CountWallTouches(IntVec3 c)
        {
            int count = 0;
            for (int i = 0; i < CardinalDirs.Length; i++)
            {
                if (IsWallOrBoundary(c + CardinalDirs[i]))
                    count++;
            }
            return count;
        }

        public int CountWallTouches(CellRect rect)
        {
            int count = 0;
            foreach (IntVec3 c in rect)
            {
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    IntVec3 n = c + CardinalDirs[i];
                    if (!rect.Contains(n) && IsWallOrBoundary(n))
                        count++;
                }
            }
            return count;
        }

        private IEnumerable<(IntVec3 bed1, IntVec3 monitor, IntVec3 bed2, Rot4 rot)> GetWall2BedHospitalClusters()
        {
            List<(IntVec3 bed1, IntVec3 monitor, IntVec3 bed2, Rot4 rot, int score)> list =
                new List<(IntVec3, IntVec3, IntVec3, Rot4, int)>();

            Rot4[] rots = { Rot4.South, Rot4.North, Rot4.East, Rot4.West };
            foreach (IntVec3 m in InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    IntVec3 perp = (rot == Rot4.South || rot == Rot4.North)
                        ? new IntVec3(1, 0, 0)
                        : new IntVec3(0, 0, 1);

                    IntVec3 b1 = m - perp;
                    IntVec3 b2 = m + perp;

                    IntVec3 backDir = rot.Opposite.FacingCell;
                    int wallScore = (IsWallOrBoundary(m + backDir) ? 1 : 0) +
                                    (IsWallOrBoundary(b1 + backDir) ? 1 : 0) +
                                    (IsWallOrBoundary(b2 + backDir) ? 1 : 0);
                    if (wallScore == 0)
                        continue;

                    int centerDist = Math.Abs(m.x - BoundingInterior.CenterCell.x) + Math.Abs(m.z - BoundingInterior.CenterCell.z);
                    int score = wallScore * 10 - centerDist;
                    list.Add((b1, m, b2, rot, score));
                }
            }

            list.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.monitor.z.CompareTo(a.monitor.z);
                return cmp != 0 ? cmp : a.monitor.x.CompareTo(b.monitor.x);
            });

            for (int i = 0; i < list.Count; i++)
                yield return (list[i].bed1, list[i].monitor, list[i].bed2, list[i].rot);
        }

        public IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallBedCandidates(IntVec2 size)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.South, Rot4.North, Rot4.East, Rot4.West };
            IntVec3 center = BoundingInterior.CenterCell;

            foreach (IntVec3 c in InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    if (!ContainsAll(occ))
                        continue;

                    List<IntVec3> heads = GetBedHeadCells(c, rot, size);
                    IntVec3 backDir = rot.Opposite.FacingCell;
                    int headWalls = 0;
                    for (int h = 0; h < heads.Count; h++)
                    {
                        if (IsWallOrBoundary(heads[h] + backDir))
                            headWalls++;
                    }
                    int sideWalls = CountWallTouches(occ);
                    int dist = Math.Abs(c.x - center.x) + Math.Abs(c.z - center.z);
                    int score = headWalls * 50 + sideWalls * 10 - dist;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.pos.z.CompareTo(a.pos.z);
                if (cmp != 0) return cmp;
                cmp = a.pos.x.CompareTo(b.pos.x);
                return cmp != 0 ? cmp : a.rot.AsInt.CompareTo(b.rot.AsInt);
            });

            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        public bool ContainsAll(CellRect rect)
        {
            foreach (IntVec3 c in rect)
            {
                if (!InteriorCells.Contains(c))
                    return false;
            }
            return true;
        }

        private bool HasAnyReachableCardinalNeighbor(CellRect rect, HashSet<IntVec3> visited)
        {
            foreach (IntVec3 c in rect)
            {
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    IntVec3 n = c + CardinalDirs[i];
                    if (!rect.Contains(n) && visited.Contains(n))
                        return true;
                }
            }
            return false;
        }

        private static bool IsAdjacentToCell(CellRect rect, IntVec3 target)
        {
            foreach (IntVec3 c in rect)
            {
                if (Math.Abs(c.x - target.x) + Math.Abs(c.z - target.z) == 1)
                    return true;
            }
            return false;
        }

        private static int CountRectTouches(CellRect rect, CellRect other)
        {
            int count = 0;
            foreach (IntVec3 c in rect)
            {
                for (int i = 0; i < CardinalDirs.Length; i++)
                {
                    if (other.Contains(c + CardinalDirs[i]))
                        count++;
                }
            }
            return count;
        }

        private static IEnumerable<IntVec3> GetRectEdgeCandidates(CellRect rect, Rot4 side)
        {
            if (side == Rot4.North || side == Rot4.South)
            {
                int z = side == Rot4.North ? rect.maxZ : rect.minZ;
                int mid = rect.CenterCell.x;
                int maxOff = Math.Max(0, Math.Max(mid - (rect.minX + 1), (rect.maxX - 1) - mid));
                yield return new IntVec3(mid, 0, z);
                for (int d = 1; d <= maxOff; d++)
                {
                    if (mid - d >= rect.minX + 1) yield return new IntVec3(mid - d, 0, z);
                    if (mid + d <= rect.maxX - 1) yield return new IntVec3(mid + d, 0, z);
                }
            }
            else
            {
                int x = side == Rot4.East ? rect.maxX : rect.minX;
                int mid = rect.CenterCell.z;
                int maxOff = Math.Max(0, Math.Max(mid - (rect.minZ + 1), (rect.maxZ - 1) - mid));
                yield return new IntVec3(x, 0, mid);
                for (int d = 1; d <= maxOff; d++)
                {
                    if (mid - d >= rect.minZ + 1) yield return new IntVec3(x, 0, mid - d);
                    if (mid + d <= rect.maxZ - 1) yield return new IntVec3(x, 0, mid + d);
                }
            }
        }

        private Checkpoint CaptureCheckpoint() => new Checkpoint(this);

        private void RestoreCheckpoint(Checkpoint cp)
        {
            while (Canvas.Cells.Count > cp.CellCount)
                Canvas.Cells.RemoveAt(Canvas.Cells.Count - 1);

            while (PlacedStations.Count > cp.StationCount)
                PlacedStations.RemoveAt(PlacedStations.Count - 1);

            CopySet(cp.Occupied, Canvas.OccupiedSolidCells);
            CopySet(cp.WalkBlocked, WalkBlockingCells);
            CopySet(cp.ReservedInteract, Canvas.ReservedInteractionCells);
            CopySet(cp.Walls, Canvas.WallCells);
            CopySet(cp.Doors, Canvas.DoorCells);
            CopySet(cp.DoorClearance, Canvas.DoorClearanceCells);
            CopySet(cp.DoorEntrances, DoorEntranceCells);
            CopySet(cp.AirlockDoors, airlockDoorCells);
        }

        private static void CopySet(HashSet<IntVec3> source, HashSet<IntVec3> target)
        {
            target.Clear();
            foreach (IntVec3 c in source)
                target.Add(c);
        }

        public static bool IsChairDefName(string defName)
        {
            return string.Equals(defName, "Stool", StringComparison.Ordinal) ||
                   string.Equals(defName, "DiningChair", StringComparison.Ordinal) ||
                   string.Equals(defName, "Armchair", StringComparison.Ordinal) ||
                   string.Equals(defName, "Seat_ModernChair", StringComparison.Ordinal) ||
                   string.Equals(defName, "Seat_RoyalChair", StringComparison.Ordinal) ||
                   string.Equals(defName, "Seat_AdvChair", StringComparison.Ordinal);
        }

        public static bool IsBedDefName(string defName)
        {
            return string.Equals(defName, "Bed", StringComparison.Ordinal) ||
                   string.Equals(defName, "DoubleBed", StringComparison.Ordinal) ||
                   string.Equals(defName, "RoyalBed", StringComparison.Ordinal) ||
                   string.Equals(defName, "HospitalBed", StringComparison.Ordinal) ||
                   string.Equals(defName, "Bed_OperatingTable", StringComparison.Ordinal);
        }

        public static bool IsTableDefName(string defName)
        {
            return string.Equals(defName, "Table1x2c", StringComparison.Ordinal) ||
                   string.Equals(defName, "Table2x2c", StringComparison.Ordinal) ||
                   string.Equals(defName, "Table2x4c", StringComparison.Ordinal) ||
                   string.Equals(defName, "Table_interactive_2x2c", StringComparison.Ordinal);
        }
    }
}
