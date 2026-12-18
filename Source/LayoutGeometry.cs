using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace AutoBasePlanner
{
    public struct BuildingFootprint
    {
        public IntVec2 Size;
        public bool HasInteractionCell;
        public IntVec3 InteractionOffset;
        public bool IsConduit;
        public bool IsRotatable;

        public BuildingFootprint(
            IntVec2 size,
            bool hasInteractionCell = false,
            IntVec3 interactionOffset = default,
            bool isConduit = false,
            bool isRotatable = true)
        {
            Size = size;
            HasInteractionCell = hasInteractionCell;
            InteractionOffset = interactionOffset;
            IsConduit = isConduit;
            IsRotatable = isRotatable;
        }
    }

    public static class LayoutGeometry
    {
        private static readonly BuildingFootprint DefaultFootprint = new BuildingFootprint(new IntVec2(1, 1));

        private static readonly Dictionary<string, BuildingFootprint> CoreFootprints = new Dictionary<string, BuildingFootprint>(StringComparer.Ordinal)
        {
            { "Wall", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "Door", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "Autodoor", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "TorchLamp", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "StandingLamp", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "SunLamp", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "EndTable", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "VitalsMonitor", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "PowerConduit", new BuildingFootprint(new IntVec2(1, 1), isConduit: true, isRotatable: false) },
            { "HiddenConduit", new BuildingFootprint(new IntVec2(1, 1), isConduit: true, isRotatable: false) },
            { "WaterproofConduit", new BuildingFootprint(new IntVec2(1, 1), isConduit: true, isRotatable: false) },
            { "Cooler", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Heater", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "Vent", new BuildingFootprint(new IntVec2(1, 1)) },
            { "FirefoamPopper", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "OrbitalTradeBeacon", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "PowerSwitch", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "Sandbags", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Barricade", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Turret_MiniTurret", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Armchair", new BuildingFootprint(new IntVec2(1, 1)) },
            { "DiningChair", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Stool", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Campfire", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "ShelfSmall", new BuildingFootprint(new IntVec2(1, 1)) },
            { "HorseshoesPin", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "HoopstoneRing", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "GameOfUrBoard", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "ChessTable", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "TubeTelevision", new BuildingFootprint(new IntVec2(1, 1)) },
            { "PlantPot", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "SculptureSmall", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },
            { "SculptureLarge", new BuildingFootprint(new IntVec2(1, 1), isRotatable: false) },

            { "Bed", new BuildingFootprint(new IntVec2(1, 2)) },
            { "HospitalBed", new BuildingFootprint(new IntVec2(1, 2)) },
            { "Battery", new BuildingFootprint(new IntVec2(1, 2)) },
            { "Table1x2c", new BuildingFootprint(new IntVec2(1, 2)) },
            { "Shelf", new BuildingFootprint(new IntVec2(2, 1)) },
            { "Dresser", new BuildingFootprint(new IntVec2(2, 1)) },
            { "ToolCabinet", new BuildingFootprint(new IntVec2(2, 1)) },
            { "FlatscreenTelevision", new BuildingFootprint(new IntVec2(2, 1)) },
            { "MegascreenTelevision", new BuildingFootprint(new IntVec2(3, 1)) },

            { "DoubleBed", new BuildingFootprint(new IntVec2(2, 2)) },
            { "RoyalBed", new BuildingFootprint(new IntVec2(2, 2)) },
            { "Table2x2c", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "Table2x4c", new BuildingFootprint(new IntVec2(2, 4)) },
            { "PokerTable", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "BilliardsTable", new BuildingFootprint(new IntVec2(2, 3)) },
            { "MultiAnalyzer", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "WoodFiredGenerator", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "ChemfuelPoweredGenerator", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "SolarGenerator", new BuildingFootprint(new IntVec2(4, 4), isRotatable: false) },
            { "GeothermalGenerator", new BuildingFootprint(new IntVec2(6, 6), isRotatable: false) },
            { "SculptureGrand", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },

            { "TableStonecutter", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "FueledSmithy", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "ElectricSmithy", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "ElectricTailoringBench", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "HandTailoringBench", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "TableMachining", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "TableSculpting", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "DrugLab", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "ElectricStove", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "FueledStove", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "TableButcher", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "SimpleResearchBench", new BuildingFootprint(new IntVec2(3, 2), true, new IntVec3(0, 0, -1)) },
            { "HiTechResearchBench", new BuildingFootprint(new IntVec2(5, 2), true, new IntVec3(0, 0, -1)) },
            { "FabricationBench", new BuildingFootprint(new IntVec2(5, 2), true, new IntVec3(0, 0, -1)) },
            { "HydroponicsBasin", new BuildingFootprint(new IntVec2(1, 4)) },

            { "Seat_ModernChair", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Table_LightEndTable", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Misc_FileCabinet", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Bin_Small", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Table_RoyalEndTable", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Table_RoyalDresser", new BuildingFootprint(new IntVec2(2, 1)) },
            { "VFE_RoyalLamp", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Seat_RoyalChair", new BuildingFootprint(new IntVec2(1, 1)) },

            { "VFEM_Wall_Sterile", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Facility_IVDrip", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Facility_VitalsCentre", new BuildingFootprint(new IntVec2(3, 2)) },
            { "Facility_ResearchCounter", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Bed_OperatingTable", new BuildingFootprint(new IntVec2(1, 2)) },

            { "VFE_KitchenSinkCabinet", new BuildingFootprint(new IntVec2(2, 1)) },
            { "VFE_TableButcherElectric", new BuildingFootprint(new IntVec2(3, 1), true, new IntVec3(0, 0, -1)) },
            { "VFE_TailorCabinet", new BuildingFootprint(new IntVec2(2, 1)) },
            { "VFE_FabricationCabinet", new BuildingFootprint(new IntVec2(2, 1)) },
            { "VFE_MachiningCabinet", new BuildingFootprint(new IntVec2(2, 1)) },
            { "VFE_DrugCabinet", new BuildingFootprint(new IntVec2(2, 1)) },

            { "Table_IlluminatedEndTable", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Table_IlluminatedDresser", new BuildingFootprint(new IntVec2(2, 1)) },
            { "Seat_AdvChair", new BuildingFootprint(new IntVec2(1, 1)) },
            { "Table_interactive_2x2c", new BuildingFootprint(new IntVec2(2, 2), isRotatable: false) },
            { "Light_SpacerLamp", new BuildingFootprint(new IntVec2(1, 1)) },
            { "VFES_AirPurifier", new BuildingFootprint(new IntVec2(1, 1)) },

            { "VFE_AdvancedBattery", new BuildingFootprint(new IntVec2(1, 2)) },
            { "VFES_Turret_MilitaryTurret", new BuildingFootprint(new IntVec2(1, 1)) },

            { "VFEArch_FineWall", new BuildingFootprint(new IntVec2(1, 1)) },
            { "VFEArch_CellWall", new BuildingFootprint(new IntVec2(1, 1)) },
            { "VFEArch_ArmoredWall", new BuildingFootprint(new IntVec2(1, 1)) },
            { "VFEArch_LogWall", new BuildingFootprint(new IntVec2(1, 1)) }
        };

        public static bool IsWallDef(ThingDef bDef)
        {
            return bDef != null &&
                   (bDef == ThingDefOf.Wall ||
                    bDef.IsWall ||
                    (bDef.building != null && bDef.building.isWall) ||
                    ModCompatVFE.IsWallDefName(bDef.defName));
        }

        public static bool IsDoorDef(ThingDef bDef)
        {
            return bDef != null &&
                   (bDef.IsDoor ||
                    bDef == ThingDefOf.Door ||
                    string.Equals(bDef.defName, "Autodoor", StringComparison.Ordinal));
        }

        public static bool IsConduitDef(ThingDef bDef)
        {
            if (bDef == null)
                return false;

            return (bDef.building != null && bDef.building.isPowerConduit) ||
                   IsConduitDef(bDef.defName);
        }

        public static bool IsConduitDef(string defName)
        {
            return string.Equals(defName, "PowerConduit", StringComparison.Ordinal) ||
                   string.Equals(defName, "HiddenConduit", StringComparison.Ordinal) ||
                   string.Equals(defName, "WaterproofConduit", StringComparison.Ordinal);
        }

        public static BuildingFootprint GetFootprint(string defName, ThingDef def = null)
        {
            if (def != null)
            {
                return new BuildingFootprint(def.size, def.hasInteractionCell, def.interactionCellOffset, IsConduitDef(def), isRotatable: def.rotatable);
            }

            if (!string.IsNullOrEmpty(defName) && CoreFootprints.TryGetValue(defName, out BuildingFootprint fp))
                return fp;

            return DefaultFootprint;
        }

        public static CellRect GetOccupiedRect(IntVec3 pos, Rot4 rot, IntVec2 size)
        {
            return GenAdj.OccupiedRect(pos, rot, size);
        }

        public static IntVec3 GetInteractionCell(IntVec3 pos, Rot4 rot, BuildingFootprint fp)
        {
            return pos + fp.InteractionOffset.RotatedBy(rot);
        }

        public static IntVec3 RotateOffset(
            IntVec3 offset,
            Rot4 localRot,
            Rot4 globalRot,
            IntVec2 size,
            bool isRotatable,
            out Rot4 resultRot)
        {
            resultRot = isRotatable
                ? new Rot4(((localRot.AsInt + globalRot.AsInt) % 4 + 4) % 4)
                : Rot4.North;

            if (size.x == 1 && size.z == 1)
                return offset.RotatedBy(globalRot);

            CellRect oldRect = GenAdj.OccupiedRect(offset, localRot, size);
            int minX = int.MaxValue;
            int minZ = int.MaxValue;
            int maxX = int.MinValue;
            int maxZ = int.MinValue;
            foreach (IntVec3 c in oldRect)
            {
                IntVec3 rotated = c.RotatedBy(globalRot);
                if (rotated.x < minX) minX = rotated.x;
                if (rotated.z < minZ) minZ = rotated.z;
                if (rotated.x > maxX) maxX = rotated.x;
                if (rotated.z > maxZ) maxZ = rotated.z;
            }

            CellRect targetRect = CellRect.FromLimits(minX, minZ, maxX, maxZ);
            CellRect zeroRect = GenAdj.OccupiedRect(IntVec3.Zero, resultRot, size);
            return new IntVec3(targetRect.minX - zeroRect.minX, 0, targetRect.minZ - zeroRect.minZ);
        }

        public static IntVec3 MirrorOffsetX(IntVec3 offset, Rot4 localRot, IntVec2 size, bool isRotatable, out Rot4 mirroredRot)
        {
            if (!isRotatable)
                mirroredRot = Rot4.North;
            else if (localRot == Rot4.East)
                mirroredRot = Rot4.West;
            else if (localRot == Rot4.West)
                mirroredRot = Rot4.East;
            else
                mirroredRot = localRot;

            CellRect oldRect = GenAdj.OccupiedRect(offset, localRot, size);
            int targetMinX = -oldRect.maxX;
            int targetMinZ = oldRect.minZ;
            CellRect zeroRect = GenAdj.OccupiedRect(IntVec3.Zero, mirroredRot, size);
            return new IntVec3(targetMinX - zeroRect.minX, 0, targetMinZ - zeroRect.minZ);
        }
    }

    public sealed class LayoutCanvas
    {
        public List<BlueprintCell> Cells { get; } = new List<BlueprintCell>();
        public HashSet<IntVec3> OccupiedSolidCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> WallCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> DoorCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> DoorClearanceCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> ReservedInteractionCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> ConduitCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> MineCells { get; } = new HashSet<IntVec3>();
        public HashSet<IntVec3> TerrainCells { get; } = new HashSet<IntVec3>();
        private readonly Dictionary<IntVec3, string> wallDefByCell = new Dictionary<IntVec3, string>();

        public void AddWall(IntVec3 pos, string wallDefName = "Wall")
        {
            if (DoorCells.Contains(pos) || WallCells.Contains(pos) || OccupiedSolidCells.Contains(pos))
                return;

            string resolvedWall = string.IsNullOrEmpty(wallDefName) ? "Wall" : wallDefName;
            WallCells.Add(pos);
            wallDefByCell[pos] = resolvedWall;
            OccupiedSolidCells.Add(pos);
            Cells.Add(new BlueprintCell(pos, resolvedWall, Rot4.North));
        }

        public void AddDoor(IntVec3 pos, Rot4 doorSide, CellRect roomRect, string doorDefName = "Door")
        {
            RemoveWallCellEntry(pos);
            string resolvedDoor = string.IsNullOrEmpty(doorDefName) ? "Door" : doorDefName;

            if (DoorCells.Add(pos))
            {
                OccupiedSolidCells.Add(pos);
                Cells.Add(new BlueprintCell(pos, resolvedDoor, Rot4.North));
            }

            IntVec3 inward = pos + doorSide.Opposite.FacingCell;
            if (!roomRect.Contains(inward) || roomRect.IsOnEdge(inward))
            {
                IntVec3 alt = pos + doorSide.FacingCell;
                if (roomRect.Contains(alt) && !roomRect.IsOnEdge(alt))
                    inward = alt;
            }
            DoorClearanceCells.Add(inward);
        }

        public void AddMine(IntVec3 pos)
        {
            if (!MineCells.Add(pos))
                return;

            Cells.Add(new BlueprintCell(pos, null, Rot4.North, true));
        }

        public void AddConduit(IntVec3 pos, string conduitDefName)
        {
            if (string.IsNullOrEmpty(conduitDefName) || !ConduitCells.Add(pos))
                return;

            Cells.Add(new BlueprintCell(pos, conduitDefName, Rot4.North));
        }

        public void AddTerrain(IntVec3 pos, string terrainDefName)
        {
            if (string.IsNullOrEmpty(terrainDefName) || !TerrainCells.Add(pos))
                return;

            Cells.Add(new BlueprintCell(pos, null, Rot4.North, false, null, terrainDefName));
        }

        public bool TryReplaceWallWithBuilding(string defName, IntVec3 pos, Rot4 rot)
        {
            if (string.IsNullOrEmpty(defName) || !WallCells.Contains(pos) || DoorCells.Contains(pos))
                return false;

            RemoveWallCellEntry(pos);

            OccupiedSolidCells.Add(pos);
            Cells.Add(new BlueprintCell(pos, defName, rot));
            return true;
        }

        private void RemoveWallCellEntry(IntVec3 pos)
        {
            if (!WallCells.Remove(pos))
                return;

            wallDefByCell.TryGetValue(pos, out string wallDef);
            wallDefByCell.Remove(pos);
            string targetDef = wallDef ?? "Wall";

            for (int i = Cells.Count - 1; i >= 0; i--)
            {
                if (Cells[i].Offset == pos && string.Equals(Cells[i].BuildingDefName, targetDef, StringComparison.Ordinal))
                {
                    Cells.RemoveAt(i);
                    break;
                }
            }
        }

        public static BuildingFootprint ResolveFootprint(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.DefCount > 0
                ? DefDatabase<ThingDef>.GetNamedSilentFail(defName)
                : null;
            return LayoutGeometry.GetFootprint(defName, def);
        }
    }
}
