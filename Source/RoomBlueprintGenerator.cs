using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace AutoBasePlanner
{
    public static class RoomBlueprintGenerator
    {
        private static readonly IntVec3[] CardinalDirs =
        {
            new IntVec3(0, 0, 1),
            new IntVec3(1, 0, 0),
            new IntVec3(0, 0, -1),
            new IntVec3(-1, 0, 0)
        };

        private static readonly (IntVec3 offset, Rot4 rot, bool isOuterCap)[] HydroponicsPinwheel =
        {
            (new IntVec3(2, 0, 1), Rot4.East, false),
            (new IntVec3(2, 0, 2), Rot4.East, false),
            (new IntVec3(2, 0, 3), Rot4.East, false),
            (new IntVec3(2, 0, 4), Rot4.East, false),

            (new IntVec3(-4, 0, 2), Rot4.North, false),
            (new IntVec3(-3, 0, 2), Rot4.North, false),
            (new IntVec3(-2, 0, 2), Rot4.North, false),
            (new IntVec3(-1, 0, 2), Rot4.North, false),

            (new IntVec3(-3, 0, -4), Rot4.East, false),
            (new IntVec3(-3, 0, -3), Rot4.East, false),
            (new IntVec3(-3, 0, -2), Rot4.East, false),
            (new IntVec3(-3, 0, -1), Rot4.East, false),

            (new IntVec3(1, 0, -3), Rot4.North, false),
            (new IntVec3(2, 0, -3), Rot4.North, false),
            (new IntVec3(3, 0, -3), Rot4.North, false),
            (new IntVec3(4, 0, -3), Rot4.North, false),

            (new IntVec3(0, 0, 2), Rot4.North, true),
            (new IntVec3(0, 0, -3), Rot4.North, true),
            (new IntVec3(2, 0, 0), Rot4.East, true),
            (new IntVec3(-3, 0, 0), Rot4.East, true),

            (new IntVec3(-1, 0, 5), Rot4.East, true),
            (new IntVec3(0, 0, -5), Rot4.East, true),
            (new IntVec3(5, 0, 0), Rot4.North, true),
            (new IntVec3(-5, 0, -1), Rot4.North, true)
        };

        public static List<BlueprintCell> GenerateSingleRoom(
            RoomType type,
            BaseTier tier,
            RoomProfile profile,
            Rot4 rotation,
            bool mirrored = false,
            Map map = null)
        {
            RoomProfile activeProfile = profile ?? RoomProfileDefaults.CreateDefault(type);
            IntVec2 size = RoomCatalog.GetPresetExteriorSize(type, activeProfile.SizePreset, activeProfile.IncludeWalls);
            int minX = -(size.x / 2);
            int minZ = -(size.z / 2);
            CellRect exteriorRect = new CellRect(minX, minZ, size.x, size.z);
            return GenerateRoomRect(type, tier, activeProfile, exteriorRect, rotation, mirrored, map);
        }

        public static List<BlueprintCell> GenerateRoomRect(
            RoomType type,
            BaseTier tier,
            RoomProfile profile,
            CellRect exteriorRect,
            Rot4 rotation,
            bool mirrored = false,
            Map map = null)
        {
            BaseTier effectiveTier = tier == BaseTier.Auto ? BaseTier.Orta : tier;
            RoomProfile activeProfile = profile ?? RoomProfileDefaults.CreateDefault(type);
            string wallDef = ModCompatVFE.ResolveWallDef(type, activeProfile.FloorPolicy, effectiveTier);

            RoomLayoutSpace space = RoomLayoutSpace.FromRect(exteriorRect, activeProfile.IncludeWalls, wallDef);

            if (activeProfile.IncludeWalls && exteriorRect.Width >= 3 && exteriorRect.Height >= 3)
            {
                string doorDef = ModCompatVFE.ResolveDoorDef(activeProfile, effectiveTier);
                IntVec3 doorPos = new IntVec3(exteriorRect.CenterCell.x, 0, exteriorRect.minZ);
                space.AddDoor(doorPos, Rot4.South, doorDef);

                if (activeProfile.HasModule(RoomModules.Airlock) &&
                    (type == RoomType.Freezer || type == RoomType.ButcherFreezer))
                {
                    space.TryBuildAirlockEntry(doorPos, Rot4.South, wallDef, doorDef);
                }

                if (effectiveTier != BaseTier.Basit && activeProfile.HasModule(RoomModules.PowerConduit))
                {
                    string conduitDef = effectiveTier == BaseTier.Zengin ? "HiddenConduit" : "PowerConduit";
                    foreach (IntVec3 edge in exteriorRect.EdgeCells)
                        space.Canvas.AddConduit(edge, conduitDef);
                }
            }

            if (space.InteriorCells.Count > 0)
                PopulateSpace(space, RoomCatalog.Get(type), effectiveTier, activeProfile, map);

            List<BlueprintCell> cells = space.Canvas.Cells;
            if (!mirrored && rotation == Rot4.North)
                return cells;

            List<BlueprintCell> transformed = new List<BlueprintCell>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                BlueprintCell cell = cells[i];
                if (cell != null)
                    transformed.Add(cell.Transform(rotation, mirrored));
            }
            return transformed;
        }

        public static List<BlueprintCell> GenerateAutoFillRoom(
            RoomType type,
            BaseTier tier,
            RoomProfile profile,
            IEnumerable<IntVec3> roomInteriorCells,
            IEnumerable<IntVec3> existingWallCells,
            IEnumerable<IntVec3> existingDoorCells,
            IEnumerable<IntVec3> existingBlockedCells,
            IEnumerable<IntVec3> existingImpassableCells,
            IEnumerable<IntVec3> existingReservedInteractionCells,
            IntVec3 originCenter,
            Map map = null)
        {
            List<IntVec3> relInterior = ShiftCells(roomInteriorCells, originCenter);
            if (relInterior.Count == 0)
                return new List<BlueprintCell>();

            List<IntVec3> relWalls = ShiftCells(existingWallCells, originCenter);
            List<IntVec3> relDoors = ShiftCells(existingDoorCells, originCenter);
            List<IntVec3> relBlocked = ShiftCells(existingBlockedCells, originCenter);
            List<IntVec3> relImpassable = ShiftCells(existingImpassableCells, originCenter);
            List<IntVec3> relReservedInteract = ShiftCells(existingReservedInteractionCells, originCenter);

            CellRect bounds = ComputeBoundingRect(relInterior);
            RoomLayoutSpace space = RoomLayoutSpace.FromExistingCells(
                relInterior,
                relWalls,
                relDoors,
                relBlocked,
                relImpassable,
                relReservedInteract,
                bounds);

            BaseTier effectiveTier = tier == BaseTier.Auto ? BaseTier.Orta : tier;
            RoomProfile activeProfile = profile ?? RoomProfileDefaults.CreateDefault(type);

            PopulateSpace(space, RoomCatalog.Get(type), effectiveTier, activeProfile, map, originCenter);
            return space.Canvas.Cells;
        }

        private static void PopulateSpace(
            RoomLayoutSpace space,
            RoomDefinition def,
            BaseTier effectiveTier,
            RoomProfile profile,
            Map map,
            IntVec3? autoFillOrigin = null)
        {
            bool allowCooler = profile.HasModule(RoomModules.Cooler);
            bool allowHeater = profile.HasModule(RoomModules.ClimateControl);

            if (def.IsColdRoom)
                space.PlaceClimateControl(def, effectiveTier, allowCooler, allowHeater: false);

            switch (def.Type)
            {
                case RoomType.Kitchen:
                    PopulateKitchen(space, effectiveTier, profile);
                    break;
                case RoomType.ButcherFreezer:
                    PopulateButcherFreezer(space, effectiveTier, profile);
                    break;
                case RoomType.Workshop:
                    PopulateWorkshop(space, effectiveTier, profile);
                    break;
                case RoomType.ResearchLab:
                    PopulateResearchLab(space, effectiveTier, profile);
                    break;
                case RoomType.DrugLab:
                    PopulateDrugLab(space, effectiveTier, profile);
                    break;
                case RoomType.Hydroponics:
                    PopulateHydroponics(space, effectiveTier, profile);
                    break;
                case RoomType.DiningRoom:
                    PopulateDiningRoom(space, effectiveTier, profile);
                    break;
                case RoomType.RecRoom:
                    PopulateRecRoom(space, effectiveTier, profile);
                    break;
                case RoomType.Bedroom:
                    PopulateBedroom(space, effectiveTier, profile);
                    break;
                case RoomType.LuxuryBedroom:
                    PopulateLuxuryBedroom(space, effectiveTier, profile);
                    break;
                case RoomType.Barracks:
                    PopulateBarracks(space, effectiveTier, profile);
                    break;
                case RoomType.Storage:
                    PopulateStorage(space, effectiveTier, profile);
                    break;
                case RoomType.Freezer:
                    PopulateFreezer(space, effectiveTier, profile);
                    break;
                case RoomType.Armory:
                    PopulateArmory(space, effectiveTier, profile);
                    break;
                case RoomType.Power:
                    PopulatePower(space, effectiveTier, profile);
                    break;
                case RoomType.BatteryRoom:
                    PopulateBatteryRoom(space, effectiveTier, profile);
                    break;
                case RoomType.Hospital:
                    PopulateHospital(space, effectiveTier, profile);
                    break;
                case RoomType.Prison:
                    PopulatePrison(space, effectiveTier, profile);
                    break;
                case RoomType.PrisonBarracks:
                    PopulatePrisonBarracks(space, effectiveTier, profile);
                    break;
            }

            if (!def.IsColdRoom)
                space.PlaceClimateControl(def, effectiveTier, allowCooler: false, allowHeater: allowHeater);

            if (def.Type != RoomType.Hydroponics &&
                def.Type != RoomType.Storage &&
                def.Type != RoomType.Freezer &&
                def.Type != RoomType.Armory)
            {
                bool isLuxury = def.Type == RoomType.LuxuryBedroom || def.Type == RoomType.DiningRoom || def.Type == RoomType.RecRoom;
                space.PlaceAreaScaledLamps(ModCompatVFE.ResolveLamp(effectiveTier, isLuxury));
            }

            string terrainDef = RoomProfileDefaults.ResolveFloorTerrainDefName(def.Type, profile.FloorPolicy, effectiveTier, map);
            if (!string.IsNullOrEmpty(terrainDef))
            {
                TerrainDef resolvedTerrain = (autoFillOrigin.HasValue && map != null && DefDatabase<TerrainDef>.DefCount > 0)
                    ? DefDatabase<TerrainDef>.GetNamedSilentFail(terrainDef)
                    : null;

                foreach (IntVec3 c in space.InteriorCells)
                {
                    if (space.Canvas.WallCells.Contains(c))
                        continue;

                    if (resolvedTerrain != null && autoFillOrigin.HasValue)
                    {
                        IntVec3 worldCell = autoFillOrigin.Value + c;
                        if (worldCell.InBounds(map) && worldCell.GetTerrain(map) == resolvedTerrain)
                            continue;
                    }

                    space.Canvas.AddTerrain(c, terrainDef);
                }
            }
        }

        private static void PopulateKitchen(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string stoveDef = tier == BaseTier.Basit ? "FueledStove" : "ElectricStove";
            string chairDef = ModCompatVFE.ResolveChair(tier);
            string shelfDef = profile.HasModule(RoomModules.MaterialShelves) ? "Shelf" : null;
            int shelvesPerStove = shelfDef != null ? 2 : 0;

            space.TryPlaceWorkstation(stoveDef, chairDef, shelfDef, shelvesPerStove, GetWallBenchCandidates(space, new IntVec2(3, 1)));

            if (profile.HasModule(RoomModules.DoubleStove) && space.InteriorCells.Count >= 30)
                space.TryPlaceWorkstation(stoveDef, chairDef, shelfDef, shelvesPerStove, GetWallBenchCandidates(space, new IntVec2(3, 1)));

            if (ModCompatVFE.IsDefAvailable("VFE_KitchenSinkCabinet"))
                TryPlaceFromCandidates(space, "VFE_KitchenSinkCabinet", GetWallRectCandidates(space, new IntVec2(2, 1)));

            TryPlaceCleanlinessAccessory(space, tier);
        }

        private static void PopulateButcherFreezer(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveChair(tier);
            string shelfDef = profile.HasModule(RoomModules.MaterialShelves) ? "Shelf" : null;

            if (profile.HasModule(RoomModules.ButcherTable))
            {
                string butcherDef = ModCompatVFE.ResolveButcherTable(tier);
                space.TryPlaceWorkstation(butcherDef, chairDef, shelfDef, shelfDef != null ? 2 : 0, GetWallBenchCandidates(space, new IntVec2(3, 1)));
            }

            if (profile.HasModule(RoomModules.MaterialShelves))
            {
                int extraShelves = Math.Max(2, space.InteriorCells.Count / 14);
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), extraShelves);
            }
        }

        private static void PopulateWorkshop(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveChair(tier);
            List<string> benches = new List<string>();

            if (tier == BaseTier.Zengin && profile.HasModule(RoomModules.Fabrication))
                benches.Add("FabricationBench");
            if (tier != BaseTier.Basit && profile.HasModule(RoomModules.Machining))
                benches.Add("TableMachining");
            if (profile.HasModule(RoomModules.Tailoring))
                benches.Add(tier == BaseTier.Basit ? "HandTailoringBench" : "ElectricTailoringBench");
            if (profile.HasModule(RoomModules.Smithy))
                benches.Add(tier == BaseTier.Basit ? "FueledSmithy" : "ElectricSmithy");
            if (profile.HasModule(RoomModules.Stonecutter))
                benches.Add("TableStonecutter");
            if (profile.HasModule(RoomModules.ArtBench))
                benches.Add("TableSculpting");

            List<CellRect> benchRects = new List<CellRect>();
            List<CellRect> tailorRects = new List<CellRect>();
            List<CellRect> machiningRects = new List<CellRect>();
            List<CellRect> fabRects = new List<CellRect>();

            for (int i = 0; i < benches.Count; i++)
            {
                string benchDef = benches[i];
                BuildingFootprint fp = LayoutCanvas.ResolveFootprint(benchDef);
                if (space.TryPlaceWorkstation(benchDef, chairDef, null, 0, GetWallOrIslandBenchCandidates(space, fp.Size)))
                {
                    PlacedStation placed = FindLatestStation(space, benchDef);
                    if (placed != null)
                    {
                        benchRects.Add(placed.OccupiedRect);

                        if (benchDef == "HandTailoringBench" || benchDef == "ElectricTailoringBench")
                            tailorRects.Add(placed.OccupiedRect);
                        else if (benchDef == "TableMachining")
                            machiningRects.Add(placed.OccupiedRect);
                        else if (benchDef == "FabricationBench")
                            fabRects.Add(placed.OccupiedRect);
                    }
                }
            }

            if (profile.HasModule(RoomModules.ToolCabinets) && tier != BaseTier.Basit && benchRects.Count > 0)
            {
                int targetCabinets = space.InteriorCells.Count >= 64 ? 2 : 1;
                for (int i = 0; i < targetCabinets; i++)
                    space.TryPlaceLinkedFacility("ToolCabinet", benchRects, 6f, GetLinkedFacility2x1Candidates(space));
            }

            if (tailorRects.Count > 0 && ModCompatVFE.IsDefAvailable("VFE_TailorCabinet"))
                space.TryPlaceLinkedFacility("VFE_TailorCabinet", tailorRects, 6f, GetLinkedFacility2x1Candidates(space));

            string machiningCabinet = ModCompatVFE.ResolveMachiningCabinet();
            if (machiningRects.Count > 0 && !string.IsNullOrEmpty(machiningCabinet))
                space.TryPlaceLinkedFacility(machiningCabinet, machiningRects, 6f, GetLinkedFacility2x1Candidates(space));

            if (fabRects.Count > 0 && ModCompatVFE.IsDefAvailable("VFE_FabricationCabinet"))
                space.TryPlaceLinkedFacility("VFE_FabricationCabinet", fabRects, 6f, GetLinkedFacility2x1Candidates(space));

            if (profile.HasModule(RoomModules.MaterialShelves))
            {
                int targetShelves = Math.Max(2, space.InteriorCells.Count / 20);
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), targetShelves);
            }

            if (profile.HasModule(RoomModules.Firefoam) && tier != BaseTier.Basit)
                space.PlaceFirefoamPopper();
        }

        private static void PopulateResearchLab(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveChair(tier);
            int area = space.InteriorCells.Count;
            List<CellRect> hiTechRects = new List<CellRect>();
            List<CellRect> allBenchRects = new List<CellRect>();

            if (tier == BaseTier.Basit)
            {
                if (profile.HasModule(RoomModules.SimpleResearch))
                {
                    int target = area >= 49 ? 2 : 1;
                    for (int i = 0; i < target; i++)
                    {
                        if (space.TryPlaceWorkstation("SimpleResearchBench", chairDef, null, 0, GetWallOrIslandBenchCandidates(space, new IntVec2(3, 2))))
                        {
                            PlacedStation st = FindLatestStation(space, "SimpleResearchBench");
                            if (st != null) allBenchRects.Add(st.OccupiedRect);
                        }
                    }
                }
            }
            else
            {
                bool placedHiTech = false;
                if (profile.HasModule(RoomModules.HiTechResearch))
                {
                    int target = area >= 90 ? 4 : (area >= 49 ? 2 : 1);
                    for (int i = 0; i < target; i++)
                    {
                        if (space.TryPlaceWorkstation("HiTechResearchBench", chairDef, null, 0, GetWallOrIslandBenchCandidates(space, new IntVec2(5, 2))))
                        {
                            placedHiTech = true;
                            PlacedStation st = FindLatestStation(space, "HiTechResearchBench");
                            if (st != null)
                            {
                                hiTechRects.Add(st.OccupiedRect);
                                allBenchRects.Add(st.OccupiedRect);
                            }
                        }
                    }
                }

                if (!placedHiTech && profile.HasModule(RoomModules.SimpleResearch))
                {
                    int target = area >= 49 ? 2 : 1;
                    for (int i = 0; i < target; i++)
                    {
                        if (space.TryPlaceWorkstation("SimpleResearchBench", chairDef, null, 0, GetWallOrIslandBenchCandidates(space, new IntVec2(3, 2))))
                        {
                            PlacedStation st = FindLatestStation(space, "SimpleResearchBench");
                            if (st != null) allBenchRects.Add(st.OccupiedRect);
                        }
                    }
                }

                if (profile.HasModule(RoomModules.MultiAnalyzer) && hiTechRects.Count > 0)
                    space.TryPlaceLinkedFacility("MultiAnalyzer", hiTechRects, 6f, Get2x2Candidates(space));
            }

            if (allBenchRects.Count > 0)
            {
                if (ModCompatVFE.IsDefAvailable("Misc_FileCabinet"))
                    space.TryPlaceLinkedFacility("Misc_FileCabinet", allBenchRects, 6f, ToNorthCandidates(Get1x1WallThenInteriorCandidates(space)));
                if (ModCompatVFE.IsDefAvailable("Facility_ResearchCounter"))
                    space.TryPlaceLinkedFacility("Facility_ResearchCounter", allBenchRects, 6f, ToNorthCandidates(Get1x1WallThenInteriorCandidates(space)));
            }

            if (profile.HasModule(RoomModules.MaterialShelves))
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), area >= 64 ? 2 : 1);

            if (profile.HasModule(RoomModules.Decoration) && tier != BaseTier.Basit)
                TryPlaceFromCandidates(space, "PlantPot", Get1x1WallThenInteriorCandidates(space));

            TryPlaceCleanlinessAccessory(space, tier);
        }

        private static void PopulateDrugLab(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveChair(tier);
            string shelfDef = profile.HasModule(RoomModules.MaterialShelves) ? "Shelf" : null;
            int targetBenches = space.InteriorCells.Count >= 49 ? 2 : 1;
            List<CellRect> benchRects = new List<CellRect>();

            for (int i = 0; i < targetBenches; i++)
            {
                if (space.TryPlaceWorkstation("DrugLab", chairDef, shelfDef, shelfDef != null ? 2 : 0, GetWallBenchCandidates(space, new IntVec2(3, 1))))
                {
                    PlacedStation st = FindLatestStation(space, "DrugLab");
                    if (st != null) benchRects.Add(st.OccupiedRect);
                }
            }

            if (benchRects.Count > 0 && ModCompatVFE.IsDefAvailable("VFE_DrugCabinet"))
                space.TryPlaceLinkedFacility("VFE_DrugCabinet", benchRects, 6f, GetLinkedFacility2x1Candidates(space));

            if (profile.HasModule(RoomModules.MaterialShelves))
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), 2);

            TryPlaceCleanlinessAccessory(space, tier);
        }

        private static void PopulateHydroponics(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            List<IntVec3> placedLamps = new List<IntVec3>();
            CellRect b = space.BoundingInterior;
            int area = space.InteriorCells.Count;
            bool needHeater = profile.HasModule(RoomModules.ClimateControl);
            bool needFirefoam = profile.HasModule(RoomModules.Firefoam) && tier != BaseTier.Basit;
            int reserveCellsForTightRoom = area <= 85
                ? (needHeater ? 1 : 0) + (needFirefoam ? 1 : 0)
                : 0;

            int cols = Math.Max(1, b.Width / 11);
            int rows = Math.Max(1, b.Height / 11);

            List<IntVec3> preferredPodCenters = new List<IntVec3>();
            for (int r = 0; r < rows; r++)
            {
                int z = rows == 1
                    ? b.CenterCell.z
                    : b.maxZ - 5 - (int)Math.Round(r * ((b.Height - 11.0) / Math.Max(1, rows - 1)));
                for (int c = 0; c < cols; c++)
                {
                    int x = cols == 1
                        ? b.CenterCell.x
                        : b.minX + 5 + (int)Math.Round(c * ((b.Width - 11.0) / Math.Max(1, cols - 1)));
                    preferredPodCenters.Add(new IntVec3(x, 0, z));
                }
            }

            for (int i = 0; i < preferredPodCenters.Count; i++)
            {
                IntVec3 center = preferredPodCenters[i];
                if (!space.CanPlaceBuildingChecked("SunLamp", center, Rot4.North, requireWalkabilityPreserved: false))
                    continue;
                if (IsTooCloseToExistingLamp(center, placedLamps))
                    continue;
                if (CountValidHydroponicsBasins(space, center) < 4)
                    continue;
                PlaceHydroponicsPod(space, center, placedLamps, reserveCellsForTightRoom);
            }

            List<IntVec3> candidates = space.GetCenterOutInteriorCells();
            while (true)
            {
                IntVec3 bestCenter = IntVec3.Invalid;
                int bestBasinCount = 0;
                int bestCenterDist = int.MaxValue;

                for (int i = 0; i < candidates.Count; i++)
                {
                    IntVec3 c = candidates[i];
                    if (!space.CanPlaceBuildingChecked("SunLamp", c, Rot4.North, requireWalkabilityPreserved: false))
                        continue;
                    if (IsTooCloseToExistingLamp(c, placedLamps))
                        continue;

                    int count = CountValidHydroponicsBasins(space, c);
                    int dist = Math.Abs(c.x - b.CenterCell.x) + Math.Abs(c.z - b.CenterCell.z);

                    if (count > bestBasinCount || (count == bestBasinCount && dist < bestCenterDist))
                    {
                        bestBasinCount = count;
                        bestCenter = c;
                        bestCenterDist = dist;
                    }
                }

                int minRequired = placedLamps.Count == 0 ? 4 : 12;
                if (!bestCenter.IsValid || bestBasinCount < minRequired)
                    break;

                PlaceHydroponicsPod(space, bestCenter, placedLamps, reserveCellsForTightRoom);
            }

            if (area <= 85 && needHeater)
                TryPlaceFromCandidates(space, "Heater", Get1x1WallThenInteriorCandidates(space));

            if (needFirefoam)
                space.PlaceFirefoamPopper();
        }

        private static bool IsTooCloseToExistingLamp(IntVec3 c, List<IntVec3> placedLamps)
        {
            for (int l = 0; l < placedLamps.Count; l++)
            {
                int dx = Math.Abs(c.x - placedLamps[l].x);
                int dz = Math.Abs(c.z - placedLamps[l].z);
                if (dx < 9 && dz < 9)
                    return true;
            }
            return false;
        }

        private static void PlaceHydroponicsPod(
            RoomLayoutSpace space,
            IntVec3 center,
            List<IntVec3> placedLamps,
            int reserveCells)
        {
            if (!space.TryPlaceBuildingChecked("SunLamp", center, Rot4.North, requireWalkabilityPreserved: false))
                return;

            placedLamps.Add(center);
            for (int b = 0; b < HydroponicsPinwheel.Length; b++)
            {
                var item = HydroponicsPinwheel[b];
                if (item.isOuterCap && reserveCells > 0 && CountUsableFreeInteriorCells(space) - 4 < reserveCells)
                    continue;

                space.TryPlaceBuildingChecked(
                    "HydroponicsBasin",
                    center + item.offset,
                    item.rot,
                    requireWalkabilityPreserved: !item.isOuterCap,
                    allowOnInteractionCell: false,
                    blocksCorridorOverride: false);
            }
        }

        private static int CountUsableFreeInteriorCells(RoomLayoutSpace space)
        {
            int count = 0;
            foreach (IntVec3 c in space.InteriorCells)
            {
                if (!space.Canvas.OccupiedSolidCells.Contains(c) &&
                    !space.Canvas.DoorClearanceCells.Contains(c) &&
                    !space.Canvas.ReservedInteractionCells.Contains(c))
                {
                    count++;
                }
            }
            return count;
        }

        private static int CountValidHydroponicsBasins(RoomLayoutSpace space, IntVec3 lampPos)
        {
            int count = 0;
            for (int b = 0; b < HydroponicsPinwheel.Length; b++)
            {
                var item = HydroponicsPinwheel[b];
                if (space.CanPlaceBuildingChecked("HydroponicsBasin", lampPos + item.offset, item.rot, requireWalkabilityPreserved: false))
                    count++;
            }
            return count;
        }

        private static void PopulateDiningRoom(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveDiningChair(tier);
            int area = space.InteriorCells.Count;

            if (profile.HasModule(RoomModules.DiningTable))
            {
                if (area >= 77)
                {
                    string largeTable = ModCompatVFE.ResolveTable2x4(tier);
                    if (!PlaceTableWithChairs(space, largeTable, chairDef, 8, GetCenterTableCandidates(space, new IntVec2(2, 4))))
                        PlaceTableWithChairs(space, ModCompatVFE.ResolveDiningTable(tier), chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));

                    if (area >= 95)
                        PlaceTableWithChairs(space, ModCompatVFE.ResolveDiningTable(tier), chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));
                }
                else
                {
                    string tableDef = ModCompatVFE.ResolveDiningTable(tier);
                    int maxChairs = area >= 36 ? 4 : 2;
                    PlaceTableWithChairs(space, tableDef, chairDef, maxChairs, GetCenterTableCandidates(space, new IntVec2(2, 2)));
                }
            }

            if (profile.HasModule(RoomModules.MaterialShelves))
                TryPlaceFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)));

            if (profile.HasModule(RoomModules.Recreation))
            {
                if (tier == BaseTier.Basit)
                {
                    string pinDef = GetPlayerTechLevel() <= TechLevel.Neolithic ? "HoopstoneRing" : "HorseshoesPin";
                    TryPlaceFromCandidates(space, pinDef, FilterThrowLaneCandidates(space, Get1x1WallThenInteriorCandidates(space)));
                }
                else
                {
                    PlaceChessWithChairs(space, chairDef);
                }
            }

            if (profile.HasModule(RoomModules.Decoration))
                PlaceMultipleFromCandidates(space, "PlantPot", ToNorthCandidates(Get1x1CornerFirstCandidates(space)), 2);

            if (tier != BaseTier.Basit || profile.FloorPolicy == RoomFloorPolicy.Sterile)
                TryPlaceCleanlinessAccessory(space, tier == BaseTier.Basit ? BaseTier.Orta : tier);
        }

        private static void PopulateRecRoom(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string chairDef = ModCompatVFE.ResolveChair(tier, isLuxury: tier == BaseTier.Zengin);
            bool wantRec = profile.HasModule(RoomModules.Recreation);
            bool wantTv = profile.HasModule(RoomModules.TV) && tier != BaseTier.Basit;

            if (tier == BaseTier.Basit)
            {
                if (wantRec)
                {
                    TechLevel techLevel = GetPlayerTechLevel();
                    if (techLevel <= TechLevel.Neolithic)
                    {
                        TryPlaceFromCandidates(space, "HoopstoneRing", FilterThrowLaneCandidates(space, Get1x1CornerFirstCandidates(space)));
                        if (TryPlaceFromCandidates(space, "GameOfUrBoard", GetCenter1x1Candidates(space), out IntVec3 urPos, out _))
                            PlaceAdjacentChairs(space, urPos, chairDef, 2);
                    }
                    else
                    {
                        TryPlaceFromCandidates(space, "HorseshoesPin", FilterThrowLaneCandidates(space, Get1x1CornerFirstCandidates(space)));
                        if (techLevel >= TechLevel.Medieval)
                            PlaceChessWithChairs(space, chairDef);
                    }
                }

                if (profile.HasModule(RoomModules.DiningTable))
                    PlaceTableWithChairs(space, "Table2x2c", chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));

                if (profile.HasModule(RoomModules.Decoration))
                    TryPlaceFromCandidates(space, "PlantPot", Get1x1CornerFirstCandidates(space));
                return;
            }

            if (tier == BaseTier.Zengin && wantRec)
                TryPlaceBilliardsWithClearance(space);

            if (wantRec)
                PlaceTableWithChairs(space, "PokerTable", chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));

            if (wantTv)
            {
                string tvDef = ModCompatVFE.ResolveTV(tier);
                PlaceTVWithArmchairs(space, tvDef, chairDef, tier == BaseTier.Zengin ? 3 : 2);
            }

            if (wantRec)
                PlaceChessWithChairs(space, chairDef);

            if (profile.HasModule(RoomModules.DiningTable))
                PlaceTableWithChairs(space, ModCompatVFE.ResolveDiningTable(tier), chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));

            if (profile.HasModule(RoomModules.Decoration))
                PlaceMultipleFromCandidates(space, "PlantPot", ToNorthCandidates(Get1x1CornerFirstCandidates(space)), 3);
        }

        private static void PopulateBedroom(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string bedDef = profile.HasModule(RoomModules.DoubleBed) ? "DoubleBed" : "Bed";
            BuildingFootprint bedFp = LayoutCanvas.ResolveFootprint(bedDef);
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, false);

            space.TryPlaceBedWithEndTable(bedDef, endTableDef, placeTwoEndTables: false, space.GetWallBedCandidates(bedFp.Size));

            List<CellRect> bedRects = GetPlacedBedRects(space);
            if (bedRects.Count > 0)
            {
                string dresserDef = ModCompatVFE.ResolveDresser(tier, false);
                space.TryPlaceLinkedFacility(dresserDef, bedRects, 6f, GetWallRectCandidates(space, new IntVec2(2, 1)));
            }

            if (profile.HasModule(RoomModules.Decoration))
                TryPlaceFromCandidates(space, "PlantPot", Get1x1CornerFirstCandidates(space));
        }

        private static void PopulateLuxuryBedroom(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string bedDef = profile.HasModule(RoomModules.DoubleBed)
                ? ModCompatVFE.ResolveRoyalBed(tier)
                : "Bed";
            BuildingFootprint bedFp = LayoutCanvas.ResolveFootprint(bedDef);
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, true);

            space.TryPlaceBedWithEndTable(bedDef, endTableDef, placeTwoEndTables: true, space.GetWallBedCandidates(bedFp.Size));

            List<CellRect> bedRects = GetPlacedBedRects(space);
            if (bedRects.Count > 0)
            {
                string dresserDef = ModCompatVFE.ResolveDresser(tier, true);
                space.TryPlaceLinkedFacility(dresserDef, bedRects, 6f, GetWallRectCandidates(space, new IntVec2(2, 1)));
            }

            if (profile.HasModule(RoomModules.TV) && tier != BaseTier.Basit && bedRects.Count > 0)
                PlaceTVFacingBeds(space, ModCompatVFE.ResolveTV(tier));

            if (profile.HasModule(RoomModules.DiningTable) && space.InteriorCells.Count >= 36)
            {
                string tableDef = ModCompatVFE.ResolveTable1x2(tier);
                string chairDef = ModCompatVFE.ResolveChair(tier, isLuxury: true);
                PlaceTableWithChairs(space, tableDef, chairDef, 2, GetWallOrCenter1x2Candidates(space));
            }

            if (profile.HasModule(RoomModules.Decoration))
                PlaceMultipleFromCandidates(space, "PlantPot", ToNorthCandidates(Get1x1CornerFirstCandidates(space)), tier != BaseTier.Basit ? 3 : 2);
        }

        private static void PopulateBarracks(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            int area = space.InteriorCells.Count;
            bool extra = profile.HasModule(RoomModules.ExtraBeds);
            int targetBeds = extra ? Math.Max(3, area / 8) : Math.Max(2, Math.Min(6, area / 12));
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, false);

            PlaceDormitoryBeds(space, "Bed", endTableDef, targetBeds);

            List<CellRect> bedRects = GetPlacedBedRects(space);
            if (bedRects.Count > 0)
            {
                string dresserDef = ModCompatVFE.ResolveDresser(tier, false);
                int dressers = area >= 70 ? 2 : 1;
                List<CellRect> placedDresserRects = new List<CellRect>(dressers);
                for (int i = 0; i < dressers; i++)
                {
                    IReadOnlyList<CellRect> targets = bedRects;
                    if (placedDresserRects.Count > 0)
                    {
                        List<CellRect> uncovered = FilterUncoveredRects(bedRects, placedDresserRects, 6f);
                        if (uncovered.Count > 0)
                            targets = uncovered;
                    }

                    if (!space.TryPlaceLinkedFacility(dresserDef, targets, 6f, GetLinkedFacility2x1Candidates(space), out PlacedStation placedDresser))
                        break;

                    placedDresserRects.Add(placedDresser.OccupiedRect);
                }
            }

            if (profile.HasModule(RoomModules.DiningTable))
            {
                string chairDef = ModCompatVFE.ResolveDiningChair(tier);
                PlaceTableWithChairs(space, ModCompatVFE.ResolveDiningTable(tier), chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));
            }

            if (profile.HasModule(RoomModules.Decoration))
                TryPlaceFromCandidates(space, "PlantPot", Get1x1CornerFirstCandidates(space));
        }

        private static void PopulateStorage(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            if (profile.HasModule(RoomModules.TradeBeacon) && tier != BaseTier.Basit)
                space.PlaceOrbitalTradeBeacon();

            PlaceAisleShelves(space, "Shelf");

            if (profile.HasModule(RoomModules.Firefoam) && tier != BaseTier.Basit)
                space.PlaceFirefoamPopper();

            space.PlaceAreaScaledLamps(ModCompatVFE.ResolveLamp(tier, false), avoidCenterRows: true);
        }

        private static void PopulateFreezer(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            if (profile.HasModule(RoomModules.TradeBeacon) && tier != BaseTier.Basit)
                space.PlaceOrbitalTradeBeacon();

            PlaceAisleShelves(space, "Shelf");
            space.PlaceAreaScaledLamps(ModCompatVFE.ResolveLamp(tier, false), avoidCenterRows: true);
        }

        private static void PopulateArmory(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            if (profile.HasModule(RoomModules.ArmoryBench) && tier != BaseTier.Basit)
            {
                string chairDef = ModCompatVFE.ResolveChair(tier);
                space.TryPlaceWorkstation("TableMachining", chairDef, null, 0, GetWallBenchCandidates(space, new IntVec2(3, 1)));
            }

            PlaceAisleShelves(space, "Shelf");

            if (profile.HasModule(RoomModules.Firefoam) && tier != BaseTier.Basit)
                space.PlaceFirefoamPopper();

            space.PlaceAreaScaledLamps(ModCompatVFE.ResolveLamp(tier, false), avoidCenterRows: true);
        }

        private static void PopulatePower(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string genDef = tier == BaseTier.Basit ? "WoodFiredGenerator" : "ChemfuelPoweredGenerator";
            int area = space.InteriorCells.Count;
            int targetGens = Math.Max(1, area / 16);

            int placedGens = PlaceMultipleFromCandidates(space, genDef, GetSpaced2x2GeneratorCandidates(space), targetGens);
            if (placedGens < targetGens)
                PlaceMultipleFromCandidates(space, genDef, Get2x2Candidates(space), targetGens - placedGens);

            if (profile.HasModule(RoomModules.MaterialShelves))
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), area >= 64 ? 2 : 1);

            if (tier != BaseTier.Basit)
            {
                if (profile.HasModule(RoomModules.PowerSwitch))
                    TryPlaceFromCandidates(space, "PowerSwitch", GetDoorAdjacentWallCandidates(space));
                if (profile.HasModule(RoomModules.Firefoam))
                    space.PlaceFirefoamPopper();
            }
        }

        private static void PopulateBatteryRoom(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string batteryDef = ModCompatVFE.ResolveBattery(tier);
            int targetBatteries = Math.Max(2, space.InteriorCells.Count / 4);

            if (tier != BaseTier.Basit && profile.HasModule(RoomModules.PowerSwitch))
                TryPlaceFromCandidates(space, "PowerSwitch", GetDoorAdjacentWallCandidates(space));

            PlaceMultipleFromCandidates(space, batteryDef, GetWallBatteryCandidates(space), targetBatteries);

            if (tier != BaseTier.Basit && profile.HasModule(RoomModules.Firefoam))
                space.PlaceFirefoamPopper();

            if (tier != BaseTier.Basit && profile.HasModule(RoomModules.PowerConduit))
            {
                string conduitDef = tier == BaseTier.Zengin ? "HiddenConduit" : "PowerConduit";
                int aisleZ = space.BoundingInterior.CenterCell.z;
                for (int x = space.BoundingInterior.minX; x <= space.BoundingInterior.maxX; x++)
                {
                    IntVec3 c = new IntVec3(x, 0, aisleZ);
                    if (space.InteriorCells.Contains(c))
                        space.Canvas.AddConduit(c, conduitDef);
                }
            }
        }

        private static void PopulateHospital(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            int area = space.InteriorCells.Count;
            bool extra = profile.HasModule(RoomModules.ExtraBeds);
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, false);

            if (tier == BaseTier.Basit)
            {
                int targetBeds = extra ? Math.Min(4, Math.Max(2, area / 10)) : 2;
                PlaceDormitoryBeds(space, "Bed", endTableDef, targetBeds);

                if (profile.HasModule(RoomModules.MedicineShelf))
                    TryPlaceFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)));
                return;
            }

            int placedBeds = 0;
            if (profile.HasModule(RoomModules.VitalsMonitor))
            {
                int clusterCount = (extra && area >= 56) ? 2 : 1;
                int maxPerCluster = area >= 49 ? 4 : 2;

                for (int c = 0; c < clusterCount; c++)
                    placedBeds += space.TryPlaceHospitalCluster("HospitalBed", "VitalsMonitor", maxPerCluster);
            }

            int desiredMinBeds = extra ? Math.Max(4, area / 12) : 2;
            if (placedBeds < desiredMinBeds)
                placedBeds += PlaceDormitoryBeds(space, "HospitalBed", endTableDef, desiredMinBeds - placedBeds);

            List<CellRect> bedRects = GetPlacedBedRects(space);

            if (tier == BaseTier.Zengin && area >= 49 && ModCompatVFE.IsDefAvailable("Bed_OperatingTable"))
            {
                if (TryPlaceFromCandidates(space, "Bed_OperatingTable", space.GetWallBedCandidates(new IntVec2(1, 2)), out PlacedStation opBed))
                    bedRects.Add(opBed.OccupiedRect);
            }

            string vitalsCentre = ModCompatVFE.ResolveVitalsCentre(tier);
            if (!string.IsNullOrEmpty(vitalsCentre) && bedRects.Count > 0)
                space.TryPlaceLinkedFacility(vitalsCentre, bedRects, 6f, GetWallOrCenter3x2Candidates(space));

            if (ModCompatVFE.IsDefAvailable("Facility_IVDrip") && bedRects.Count > 0)
            {
                int dripCount = 0;
                foreach (IntVec3 adj in GetAdjacentToPlacedBeds(space))
                {
                    if (space.TryPlaceBuildingChecked("Facility_IVDrip", adj, Rot4.North))
                    {
                        dripCount++;
                        if (dripCount >= 2) break;
                    }
                }
            }

            if (profile.HasModule(RoomModules.MedicineShelf))
                PlaceMultipleFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)), area >= 70 ? 2 : 1);

            if (profile.HasModule(RoomModules.TV) && bedRects.Count > 0)
                PlaceTVFacingBeds(space, ModCompatVFE.ResolveTV(tier));

            if (profile.HasModule(RoomModules.Decoration))
                TryPlaceFromCandidates(space, "PlantPot", Get1x1CornerFirstCandidates(space));

            TryPlaceCleanlinessAccessory(space, tier);
        }

        private static void PopulatePrison(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, false);
            space.TryPlaceBedWithEndTable("Bed", endTableDef, placeTwoEndTables: false, space.GetWallBedCandidates(new IntVec2(1, 2)));

            if (profile.HasModule(RoomModules.DiningTable))
            {
                string chairDef = tier == BaseTier.Basit ? "Stool" : ModCompatVFE.ResolveDiningChair(tier);
                if (!PlaceTableWithChairs(space, "Table1x2c", chairDef, 1, GetWallOrCenter1x2Candidates(space)))
                    PlaceTableWithChairs(space, "Table2x2c", chairDef, 1, GetCenterTableCandidates(space, new IntVec2(2, 2)));
            }

            if (profile.HasModule(RoomModules.Decoration))
                TryPlaceFromCandidates(space, "PlantPot", Get1x1CornerFirstCandidates(space));
        }

        private static void PopulatePrisonBarracks(RoomLayoutSpace space, BaseTier tier, RoomProfile profile)
        {
            int area = space.InteriorCells.Count;
            bool extra = profile.HasModule(RoomModules.ExtraBeds);
            int targetBeds = extra ? Math.Max(4, area / 8) : Math.Max(3, Math.Min(6, area / 11));
            string endTableDef = ModCompatVFE.ResolveEndTable(tier, false);

            PlaceDormitoryBeds(space, "Bed", endTableDef, targetBeds);

            if (profile.HasModule(RoomModules.DiningTable))
            {
                string chairDef = tier == BaseTier.Basit ? "Stool" : ModCompatVFE.ResolveDiningChair(tier);
                PlaceTableWithChairs(space, "Table2x2c", chairDef, 4, GetCenterTableCandidates(space, new IntVec2(2, 2)));
            }

            if (profile.HasModule(RoomModules.MaterialShelves))
                TryPlaceFromCandidates(space, "Shelf", GetWallRectCandidates(space, new IntVec2(2, 1)));
        }

        private static int PlaceDormitoryBeds(RoomLayoutSpace space, string bedDef, string endTableDef, int targetBeds)
        {
            if (targetBeds <= 0)
                return 0;

            int placed = 0;
            int bedsSinceTable = 0;

            foreach (var cand in space.GetWallBedCandidates(new IntVec2(1, 2)))
            {
                if (placed >= targetBeds)
                    break;

                if (!space.TryPlaceBuildingChecked(bedDef, cand.pos, cand.rot, out PlacedStation bedStation))
                    continue;

                placed++;
                bedsSinceTable++;

                if (!string.IsNullOrEmpty(endTableDef) && (bedsSinceTable >= 2 || targetBeds <= 2))
                {
                    if (space.PlaceEndTablesAtBedHeads(bedStation, endTableDef, 1) > 0)
                        bedsSinceTable = 0;
                }
            }

            if (placed < targetBeds)
            {
                foreach (var cand in GetIslandBedCandidates(space))
                {
                    if (placed >= targetBeds)
                        break;
                    if (space.TryPlaceBuildingChecked(bedDef, cand.pos, cand.rot))
                        placed++;
                }
            }

            return placed;
        }

        private static void PlaceAisleShelves(RoomLayoutSpace space, string shelfDef)
        {
            CellRect b = space.BoundingInterior;
            if (b.Width <= 0 || b.Height <= 0)
                return;

            int centerX = b.CenterCell.x;
            int centerZ = b.CenterCell.z;

            HashSet<int> aisleCols = new HashSet<int>();
            HashSet<int> aisleRows = new HashSet<int>();
            if (space.DoorEntranceCells.Count > 0)
            {
                foreach (IntVec3 d in space.DoorEntranceCells)
                {
                    bool isNsDoor = space.Canvas.DoorCells.Contains(d + new IntVec3(0, 0, 1)) ||
                                    space.Canvas.DoorCells.Contains(d + new IntVec3(0, 0, -1));
                    bool isEwDoor = space.Canvas.DoorCells.Contains(d + new IntVec3(1, 0, 0)) ||
                                    space.Canvas.DoorCells.Contains(d + new IntVec3(-1, 0, 0));

                    if (!isNsDoor && !isEwDoor)
                    {
                        isNsDoor = d.z == b.minZ || d.z == b.maxZ;
                        isEwDoor = d.x == b.minX || d.x == b.maxX;
                    }

                    if (isNsDoor && b.Width >= 4)
                        aisleCols.Add(d.x);
                    if (isEwDoor && b.Height >= 4)
                        aisleRows.Add(d.z);
                }
            }
            if (aisleCols.Count == 0 && b.Width >= 4)
                aisleCols.Add(centerX);
            if (b.Width >= 11)
                aisleCols.Add(centerX - 1);

            HashSet<int> shelfRows = new HashSet<int>();
            for (int z = b.maxZ; z >= b.minZ; z--)
            {
                if (aisleRows.Contains(z))
                    continue;

                if (z == b.maxZ || z == b.minZ)
                {
                    shelfRows.Add(z);
                    continue;
                }

                if (z == b.maxZ - 1 || z == b.minZ + 1)
                    continue;

                int midIdx = (b.maxZ - 2) - z;
                if (midIdx % 3 != 2)
                    shelfRows.Add(z);
            }

            if (b.Height >= 7 && shelfRows.Contains(centerZ))
                shelfRows.Remove(centerZ);

            for (int z = b.maxZ; z >= b.minZ; z--)
            {
                if (!shelfRows.Contains(z))
                    continue;

                for (int x = b.minX; x <= b.maxX - 1; x++)
                {
                    if (aisleCols.Contains(x) || aisleCols.Contains(x + 1))
                        continue;

                    IntVec3 pos = new IntVec3(x, 0, z);
                    if (space.TryPlaceBuildingChecked(shelfDef, pos, Rot4.North))
                        x++;
                }
            }

            for (int z = b.maxZ; z >= b.minZ; z--)
            {
                if (!shelfRows.Contains(z))
                    continue;

                for (int x = b.minX; x <= b.maxX; x++)
                {
                    if (aisleCols.Contains(x))
                        continue;

                    space.TryPlaceBuildingChecked("ShelfSmall", new IntVec3(x, 0, z), Rot4.North);
                }
            }
        }

        private static bool PlaceTableWithChairs(
            RoomLayoutSpace space,
            string tableDef,
            string chairDef,
            int maxChairs,
            IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            foreach (var cand in candidates)
            {
                if (!space.TryPlaceBuildingChecked(tableDef, cand.pos, cand.rot, out PlacedStation table))
                    continue;

                if (!string.IsNullOrEmpty(chairDef) && maxChairs > 0)
                    PlaceChairsAroundRect(space, table.OccupiedRect, chairDef, maxChairs);

                return true;
            }
            return false;
        }

        private static void PlaceChairsAroundRect(RoomLayoutSpace space, CellRect rect, string chairDef, int maxChairs)
        {
            List<(IntVec3 pos, Rot4 rot)> top = new List<(IntVec3, Rot4)>();
            List<(IntVec3 pos, Rot4 rot)> bottom = new List<(IntVec3, Rot4)>();
            List<(IntVec3 pos, Rot4 rot)> left = new List<(IntVec3, Rot4)>();
            List<(IntVec3 pos, Rot4 rot)> right = new List<(IntVec3, Rot4)>();

            for (int x = rect.minX; x <= rect.maxX; x++)
            {
                top.Add((new IntVec3(x, 0, rect.maxZ + 1), Rot4.South));
                bottom.Add((new IntVec3(x, 0, rect.minZ - 1), Rot4.North));
            }
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            {
                left.Add((new IntVec3(rect.minX - 1, 0, z), Rot4.East));
                right.Add((new IntVec3(rect.maxX + 1, 0, z), Rot4.West));
            }

            List<(IntVec3 pos, Rot4 rot)> interleaved = new List<(IntVec3, Rot4)>();
            int maxLen = Math.Max(Math.Max(top.Count, bottom.Count), Math.Max(left.Count, right.Count));
            for (int i = 0; i < maxLen; i++)
            {
                if (i < top.Count) interleaved.Add(top[i]);
                if (i < bottom.Count) interleaved.Add(bottom[i]);
                if (i < left.Count) interleaved.Add(left[i]);
                if (i < right.Count) interleaved.Add(right[i]);
            }

            int placed = 0;
            for (int i = 0; i < interleaved.Count && placed < maxChairs; i++)
            {
                if (space.TryPlaceBuildingChecked(chairDef, interleaved[i].pos, interleaved[i].rot))
                    placed++;
            }
        }

        private static void PlaceChessWithChairs(RoomLayoutSpace space, string chairDef)
        {
            List<IntVec3> centerOut = space.GetCenterOutInteriorCells();
            for (int i = 0; i < centerOut.Count; i++)
            {
                IntVec3 c = centerOut[i];
                if (space.CountWallTouches(c) >= 2)
                    continue;

                bool canEW = space.CanPlaceBuildingChecked(chairDef, c + new IntVec3(-1, 0, 0), Rot4.East) &&
                             space.CanPlaceBuildingChecked(chairDef, c + new IntVec3(1, 0, 0), Rot4.West);
                bool canNS = space.CanPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, 1), Rot4.South) &&
                             space.CanPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, -1), Rot4.North);

                if (!canEW && !canNS)
                    continue;

                if (!space.TryPlaceBuildingChecked("ChessTable", c, Rot4.North))
                    continue;

                if (canEW)
                {
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(-1, 0, 0), Rot4.East);
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(1, 0, 0), Rot4.West);
                }
                else
                {
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, 1), Rot4.South);
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, -1), Rot4.North);
                }
                return;
            }

            for (int i = 0; i < centerOut.Count; i++)
            {
                IntVec3 c = centerOut[i];
                if (space.CountWallTouches(c) >= 2)
                    continue;
                if (!space.TryPlaceBuildingChecked("ChessTable", c, Rot4.North))
                    continue;

                bool placedWest = space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(-1, 0, 0), Rot4.East);
                bool placedEast = space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(1, 0, 0), Rot4.West);
                if (!placedWest && !placedEast)
                {
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, 1), Rot4.South);
                    space.TryPlaceBuildingChecked(chairDef, c + new IntVec3(0, 0, -1), Rot4.North);
                }
                return;
            }
        }

        private static void PlaceAdjacentChairs(RoomLayoutSpace space, IntVec3 target, string chairDef, int maxChairs)
        {
            int placed = 0;
            Rot4[] facing = { Rot4.South, Rot4.West, Rot4.North, Rot4.East };
            for (int i = 0; i < CardinalDirs.Length && placed < maxChairs; i++)
            {
                if (space.TryPlaceBuildingChecked(chairDef, target + CardinalDirs[i], facing[i]))
                    placed++;
            }
        }

        private static bool TryPlaceBilliardsWithClearance(RoomLayoutSpace space)
        {
            IntVec2 size = LayoutCanvas.ResolveFootprint("BilliardsTable").Size;
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.North, Rot4.East };
            IntVec3 center = space.BoundingInterior.CenterCell;

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    CellRect cleared = occ.ExpandedBy(1);
                    if (!space.ContainsAll(cleared))
                        continue;

                    int edgeNear = space.CountWallTouches(cleared);
                    int dist = Math.Abs(occ.CenterCell.x - center.x) + Math.Abs(occ.CenterCell.z - center.z);
                    int score = edgeNear * 15 + dist * 4;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort(CompareScoredCand);

            for (int i = 0; i < cands.Count; i++)
            {
                var cand = cands[i];
                CellRect occ = LayoutGeometry.GetOccupiedRect(cand.pos, cand.rot, size);
                CellRect cleared = occ.ExpandedBy(1);

                bool allFree = true;
                foreach (IntVec3 cell in cleared)
                {
                    if (space.Canvas.OccupiedSolidCells.Contains(cell) ||
                        space.Canvas.DoorClearanceCells.Contains(cell) ||
                        space.ExistingSolidCells.Contains(cell))
                    {
                        allFree = false;
                        break;
                    }
                }
                if (!allFree)
                    continue;

                if (space.TryPlaceBuildingChecked("BilliardsTable", cand.pos, cand.rot))
                {
                    foreach (IntVec3 cell in cleared)
                    {
                        if (!occ.Contains(cell))
                            space.Canvas.DoorClearanceCells.Add(cell);
                    }
                    return true;
                }
            }
            return false;
        }

        private static void PlaceTVWithArmchairs(RoomLayoutSpace space, string tvDef, string chairDef, int maxChairs)
        {
            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(tvDef);
            foreach (var cand in GetWallTVCandidates(space, fp.Size))
            {
                if (!space.TryPlaceBuildingChecked(tvDef, cand.pos, cand.rot, out PlacedStation tv))
                    continue;

                IntVec3 forward = cand.rot.FacingCell;
                IntVec3 perp = new IntVec3(forward.z, 0, -forward.x);
                IntVec3 center = tv.CenterCell;
                Rot4 chairRot = cand.rot.Opposite;

                IntVec3[] watchSlots =
                {
                    center + forward * 2,
                    center + forward * 2 - perp,
                    center + forward * 2 + perp,
                    center + forward * 3,
                    center + forward * 3 - perp,
                    center + forward * 3 + perp
                };

                int placed = 0;
                for (int i = 0; i < watchSlots.Length && placed < maxChairs; i++)
                {
                    if (space.TryPlaceBuildingChecked(chairDef, watchSlots[i], chairRot))
                        placed++;
                }
                return;
            }
        }

        private static void PlaceTVFacingBeds(RoomLayoutSpace space, string tvDef)
        {
            List<IntVec3> headCells = new List<IntVec3>();
            for (int i = 0; i < space.PlacedStations.Count; i++)
            {
                PlacedStation st = space.PlacedStations[i];
                if (!st.IsBed || st.HeadCells == null)
                    continue;

                for (int h = 0; h < st.HeadCells.Count; h++)
                    headCells.Add(st.HeadCells[h]);
            }

            if (headCells.Count == 0)
                return;

            GetTVWatchBounds(tvDef, out int minAlong, out int maxAlong, out int maxAcross);
            BuildingFootprint fp = LayoutCanvas.ResolveFootprint(tvDef);
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();

            foreach (var cand in GetWallTVCandidates(space, fp.Size))
            {
                if (!space.CanPlaceBuildingChecked(tvDef, cand.pos, cand.rot))
                    continue;

                CellRect occ = LayoutGeometry.GetOccupiedRect(cand.pos, cand.rot, fp.Size);
                IntVec3 screenCenter = occ.CenterCell;
                IntVec3 fwd = cand.rot.FacingCell;

                int score = 0;
                for (int h = 0; h < headCells.Count; h++)
                {
                    IntVec3 delta = headCells[h] - screenCenter;
                    int along = delta.x * fwd.x + delta.z * fwd.z;
                    int across = Math.Abs(delta.x * fwd.z - delta.z * fwd.x);
                    if (along >= minAlong && along <= maxAlong && across <= maxAcross)
                        score += 20 - along;
                }

                cands.Add((cand.pos, cand.rot, score));
            }

            cands.Sort(CompareScoredCand);
            if (cands.Count > 0 && cands[0].score > 0)
                space.TryPlaceBuildingChecked(tvDef, cands[0].pos, cands[0].rot);
        }

        private static void GetTVWatchBounds(string tvDef, out int minAlong, out int maxAlong, out int maxAcross)
        {
            switch (tvDef)
            {
                case "MegascreenTelevision":
                    minAlong = 2;
                    maxAlong = 6;
                    maxAcross = 3;
                    break;
                case "FlatscreenTelevision":
                    minAlong = 2;
                    maxAlong = 5;
                    maxAcross = 2;
                    break;
                case "TubeTelevision":
                default:
                    minAlong = 2;
                    maxAlong = 4;
                    maxAcross = 1;
                    break;
            }
        }

        private static TechLevel GetPlayerTechLevel()
        {
            if (Current.Game == null || Faction.OfPlayer?.def == null)
                return TechLevel.Industrial;

            TechLevel tl = Faction.OfPlayer.def.techLevel;
            return tl == TechLevel.Undefined ? TechLevel.Industrial : tl;
        }

        private static void TryPlaceCleanlinessAccessory(RoomLayoutSpace space, BaseTier tier)
        {
            string cleanDef = ModCompatVFE.ResolveCleanlinessAccessory(tier);
            if (!string.IsNullOrEmpty(cleanDef) && ModCompatVFE.IsDefAvailable(cleanDef))
                TryPlaceFromCandidates(space, cleanDef, Get1x1WallThenInteriorCandidates(space));
        }

        private static PlacedStation FindLatestStation(RoomLayoutSpace space, string defName)
        {
            for (int i = space.PlacedStations.Count - 1; i >= 0; i--)
            {
                if (string.Equals(space.PlacedStations[i].DefName, defName, StringComparison.Ordinal))
                    return space.PlacedStations[i];
            }
            return null;
        }

        private static List<CellRect> GetPlacedBedRects(RoomLayoutSpace space)
        {
            List<CellRect> rects = new List<CellRect>();
            for (int i = 0; i < space.PlacedStations.Count; i++)
            {
                if (space.PlacedStations[i].IsBed)
                    rects.Add(space.PlacedStations[i].OccupiedRect);
            }
            return rects;
        }

        private static List<CellRect> FilterUncoveredRects(List<CellRect> targets, List<CellRect> facilities, float maxLinkRadius)
        {
            float maxRadiusSq = maxLinkRadius * maxLinkRadius;
            List<CellRect> uncovered = new List<CellRect>();
            for (int i = 0; i < targets.Count; i++)
            {
                float tx = (targets[i].minX + targets[i].maxX) * 0.5f;
                float tz = (targets[i].minZ + targets[i].maxZ) * 0.5f;
                bool covered = false;
                for (int j = 0; j < facilities.Count; j++)
                {
                    float fx = (facilities[j].minX + facilities[j].maxX) * 0.5f;
                    float fz = (facilities[j].minZ + facilities[j].maxZ) * 0.5f;
                    float dx = tx - fx;
                    float dz = tz - fz;
                    if (dx * dx + dz * dz <= maxRadiusSq + 0.001f)
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered)
                    uncovered.Add(targets[i]);
            }
            return uncovered;
        }

        private static bool HasClearThrowLane(RoomLayoutSpace space, IntVec3 pos, int dist = 5)
        {
            if (dist <= 0)
                return false;

            for (int d = 0; d < CardinalDirs.Length; d++)
            {
                IntVec3 dir = CardinalDirs[d];
                IntVec3 standCell = pos + dir * dist;
                if (!space.InteriorCells.Contains(standCell) ||
                    space.Canvas.OccupiedSolidCells.Contains(standCell) ||
                    space.ExistingSolidCells.Contains(standCell) ||
                    space.WalkBlockingCells.Contains(standCell) ||
                    space.Canvas.DoorCells.Contains(standCell) ||
                    space.Canvas.WallCells.Contains(standCell))
                {
                    continue;
                }

                bool laneClear = true;
                for (int step = 1; step < dist; step++)
                {
                    IntVec3 mid = pos + dir * step;
                    if (!space.InteriorCells.Contains(mid) ||
                        space.Canvas.WallCells.Contains(mid) ||
                        space.Canvas.DoorCells.Contains(mid) ||
                        space.WalkBlockingCells.Contains(mid) ||
                        space.ExistingSolidCells.Contains(mid))
                    {
                        laneClear = false;
                        break;
                    }
                }

                if (laneClear)
                    return true;
            }

            return false;
        }

        private static IEnumerable<IntVec3> FilterThrowLaneCandidates(RoomLayoutSpace space, IEnumerable<IntVec3> candidates, int dist = 5)
        {
            foreach (IntVec3 c in candidates)
            {
                if (HasClearThrowLane(space, c, dist))
                    yield return c;
            }
        }

        private static IEnumerable<IntVec3> GetAdjacentToPlacedBeds(RoomLayoutSpace space)
        {
            for (int i = 0; i < space.PlacedStations.Count; i++)
            {
                PlacedStation st = space.PlacedStations[i];
                if (!st.IsBed)
                    continue;

                for (int h = 0; h < st.HeadCells.Count; h++)
                {
                    IntVec3 head = st.HeadCells[h];
                    for (int d = 0; d < CardinalDirs.Length; d++)
                    {
                        IntVec3 n = head + CardinalDirs[d];
                        if (space.InteriorCells.Contains(n) && !st.OccupiedRect.Contains(n))
                            yield return n;
                    }
                }
            }
        }

        private static bool TryPlaceFromCandidates(RoomLayoutSpace space, string defName, IEnumerable<IntVec3> candidates)
        {
            foreach (IntVec3 c in candidates)
            {
                if (space.TryPlaceBuildingChecked(defName, c, Rot4.North))
                    return true;
            }
            return false;
        }

        private static bool TryPlaceFromCandidates(RoomLayoutSpace space, string defName, IEnumerable<IntVec3> candidates, out IntVec3 placedPos, out Rot4 placedRot)
        {
            foreach (IntVec3 c in candidates)
            {
                if (space.TryPlaceBuildingChecked(defName, c, Rot4.North))
                {
                    placedPos = c;
                    placedRot = Rot4.North;
                    return true;
                }
            }
            placedPos = IntVec3.Zero;
            placedRot = Rot4.North;
            return false;
        }

        private static bool TryPlaceFromCandidates(RoomLayoutSpace space, string defName, IEnumerable<(IntVec3 pos, Rot4 rot)> candidates)
        {
            return TryPlaceFromCandidates(space, defName, candidates, out _);
        }

        private static bool TryPlaceFromCandidates(RoomLayoutSpace space, string defName, IEnumerable<(IntVec3 pos, Rot4 rot)> candidates, out PlacedStation placed)
        {
            foreach (var cand in candidates)
            {
                if (space.TryPlaceBuildingChecked(defName, cand.pos, cand.rot, out placed))
                    return true;
            }
            placed = null;
            return false;
        }

        private static int PlaceMultipleFromCandidates(RoomLayoutSpace space, string defName, IEnumerable<(IntVec3 pos, Rot4 rot)> candidates, int maxCount)
        {
            if (maxCount <= 0)
                return 0;

            int placed = 0;
            foreach (var cand in candidates)
            {
                if (space.TryPlaceBuildingChecked(defName, cand.pos, cand.rot))
                {
                    placed++;
                    if (placed >= maxCount)
                        break;
                }
            }
            return placed;
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallBenchCandidates(RoomLayoutSpace space, IntVec2 size)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            BuildingFootprint fp = new BuildingFootprint(size, true, new IntVec3(0, 0, -1));
            IntVec3 center = space.BoundingInterior.CenterCell;

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    if (!space.ContainsAll(occ))
                        continue;

                    IntVec3 interact = LayoutGeometry.GetInteractionCell(c, rot, fp);
                    if (!space.InteriorCells.Contains(interact))
                        continue;

                    IntVec3 backDir = rot.FacingCell;
                    int backWalls = 0;
                    foreach (IntVec3 cell in occ)
                    {
                        if (space.IsWallOrBoundary(cell + backDir))
                            backWalls++;
                    }
                    if (backWalls == 0)
                        continue;

                    int sideWalls = space.CountWallTouches(occ);
                    int doorPenalty = IsNearDoorEntrance(space, interact) ? 30 : 0;
                    int distCenter = Math.Abs(c.x - center.x) + Math.Abs(c.z - center.z);
                    int score = backWalls * 50 + sideWalls * 5 - doorPenalty - distCenter;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort(CompareScoredCand);
            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallOrIslandBenchCandidates(RoomLayoutSpace space, IntVec2 size)
        {
            foreach (var w in GetWallBenchCandidates(space, size))
                yield return w;

            Rot4[] rots = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            foreach (IntVec3 c in space.GetCenterOutInteriorCells())
            {
                for (int r = 0; r < rots.Length; r++)
                    yield return (c, rots[r]);
            }
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallRectCandidates(RoomLayoutSpace space, IntVec2 size)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            IntVec3 center = space.BoundingInterior.CenterCell;

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    if (!space.ContainsAll(occ))
                        continue;

                    int walls = space.CountWallTouches(occ);
                    int dist = Math.Abs(c.x - center.x) + Math.Abs(c.z - center.z);
                    int score = walls * 25 - dist;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort(CompareScoredCand);
            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetLinkedFacility2x1Candidates(RoomLayoutSpace space)
        {
            Rot4[] rots = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                    yield return (c, rots[r]);
            }
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallOrCenter1x2Candidates(RoomLayoutSpace space)
        {
            foreach (var c in GetWallRectCandidates(space, new IntVec2(1, 2)))
                yield return c;
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallOrCenter3x2Candidates(RoomLayoutSpace space)
        {
            foreach (var c in GetWallRectCandidates(space, new IntVec2(3, 2)))
                yield return c;
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallTVCandidates(RoomLayoutSpace space, IntVec2 size)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.South, Rot4.North, Rot4.East, Rot4.West };
            IntVec3 center = space.BoundingInterior.CenterCell;

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    if (!space.ContainsAll(occ))
                        continue;

                    IntVec3 backDir = rot.Opposite.FacingCell;
                    int backWalls = 0;
                    foreach (IntVec3 cell in occ)
                    {
                        if (space.IsWallOrBoundary(cell + backDir))
                            backWalls++;
                    }
                    if (backWalls == 0)
                        continue;

                    IntVec3 fwd = rot.FacingCell;
                    int openFront = 0;
                    for (int step = 1; step <= 3; step++)
                    {
                        if (space.InteriorCells.Contains(occ.CenterCell + fwd * step))
                            openFront++;
                    }
                    if (openFront < 2)
                        continue;

                    int dist = Math.Abs(c.x - center.x) + Math.Abs(c.z - center.z);
                    int score = backWalls * 40 + openFront * 15 - dist;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort(CompareScoredCand);
            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetIslandBedCandidates(RoomLayoutSpace space)
        {
            Rot4[] rots = { Rot4.South, Rot4.North, Rot4.East, Rot4.West };
            foreach (IntVec3 c in space.GetCenterOutInteriorCells())
            {
                for (int r = 0; r < rots.Length; r++)
                    yield return (c, rots[r]);
            }
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetCenterTableCandidates(RoomLayoutSpace space, IntVec2 size)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = size.x == size.z ? new[] { Rot4.North } : new[] { Rot4.North, Rot4.East };
            IntVec3 center = space.BoundingInterior.CenterCell;

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, size);
                    if (!space.ContainsAll(occ))
                        continue;

                    int dist = Math.Abs(occ.CenterCell.x - center.x) + Math.Abs(occ.CenterCell.z - center.z);
                    int wallPenalty = space.CountWallTouches(occ) * 8;
                    int score = 100 - dist * 10 - wallPenalty;
                    cands.Add((c, rot, score));
                }
            }

            cands.Sort(CompareScoredCand);
            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> Get2x2Candidates(RoomLayoutSpace space)
        {
            foreach (IntVec3 c in space.GetWallCornerAndEdgeCells())
                yield return (c, Rot4.North);
            foreach (IntVec3 c in space.GetCenterOutInteriorCells())
                yield return (c, Rot4.North);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetSpaced2x2GeneratorCandidates(RoomLayoutSpace space)
        {
            CellRect b = space.BoundingInterior;
            for (int z = b.maxZ - 1; z >= b.minZ; z -= 3)
            {
                for (int x = b.minX; x <= b.maxX - 1; x += 3)
                    yield return (new IntVec3(x, 0, z), Rot4.North);
            }
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> GetWallBatteryCandidates(RoomLayoutSpace space)
        {
            List<(IntVec3 pos, Rot4 rot, int score)> cands = new List<(IntVec3, Rot4, int)>();
            Rot4[] rots = { Rot4.South, Rot4.North, Rot4.East, Rot4.West };

            foreach (IntVec3 c in space.InteriorCells)
            {
                for (int r = 0; r < rots.Length; r++)
                {
                    Rot4 rot = rots[r];
                    CellRect occ = LayoutGeometry.GetOccupiedRect(c, rot, new IntVec2(1, 2));
                    if (!space.ContainsAll(occ))
                        continue;

                    IntVec3 backDir = rot.Opposite.FacingCell;
                    int backTouch = 0;
                    foreach (IntVec3 cell in occ)
                    {
                        if (space.IsWallOrBoundary(cell + backDir))
                            backTouch++;
                    }
                    if (backTouch == 0)
                        continue;

                    int sideWall = space.CountWallTouches(occ);
                    cands.Add((c, rot, backTouch * 40 + sideWall * 5));
                }
            }

            cands.Sort(CompareScoredCand);
            for (int i = 0; i < cands.Count; i++)
                yield return (cands[i].pos, cands[i].rot);
        }

        private static IEnumerable<(IntVec3 pos, Rot4 rot)> ToNorthCandidates(IEnumerable<IntVec3> cells)
        {
            foreach (IntVec3 c in cells)
                yield return (c, Rot4.North);
        }

        private static IEnumerable<IntVec3> Get1x1WallThenInteriorCandidates(RoomLayoutSpace space)
        {
            foreach (IntVec3 c in space.GetWallCornerAndEdgeCells())
                yield return c;
            foreach (IntVec3 c in space.GetCenterOutInteriorCells())
                yield return c;
        }

        private static IEnumerable<IntVec3> Get1x1CornerFirstCandidates(RoomLayoutSpace space)
        {
            return space.GetWallCornerAndEdgeCells();
        }

        private static IEnumerable<IntVec3> GetCenter1x1Candidates(RoomLayoutSpace space)
        {
            return space.GetCenterOutInteriorCells();
        }

        private static IEnumerable<IntVec3> GetDoorAdjacentWallCandidates(RoomLayoutSpace space)
        {
            List<(IntVec3 pos, int score)> cands = new List<(IntVec3, int)>();
            foreach (IntVec3 c in space.InteriorCells)
            {
                int walls = space.CountWallTouches(c);
                if (walls == 0)
                    continue;

                int minDoorDist = int.MaxValue;
                foreach (IntVec3 d in space.DoorEntranceCells)
                {
                    int dist = Math.Abs(c.x - d.x) + Math.Abs(c.z - d.z);
                    if (dist < minDoorDist) minDoorDist = dist;
                }
                if (minDoorDist == int.MaxValue)
                    minDoorDist = 0;

                int score = walls * 10 - minDoorDist * 20;
                cands.Add((c, score));
            }

            cands.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = a.pos.z.CompareTo(b.pos.z);
                return cmp != 0 ? cmp : a.pos.x.CompareTo(b.pos.x);
            });

            for (int i = 0; i < cands.Count; i++)
                yield return cands[i].pos;
        }

        private static bool IsNearDoorEntrance(RoomLayoutSpace space, IntVec3 cell)
        {
            foreach (IntVec3 d in space.DoorEntranceCells)
            {
                if (Math.Abs(cell.x - d.x) + Math.Abs(cell.z - d.z) <= 1)
                    return true;
            }
            return false;
        }

        private static int CompareScoredCand((IntVec3 pos, Rot4 rot, int score) a, (IntVec3 pos, Rot4 rot, int score) b)
        {
            int cmp = b.score.CompareTo(a.score);
            if (cmp != 0) return cmp;
            cmp = b.pos.z.CompareTo(a.pos.z);
            if (cmp != 0) return cmp;
            cmp = a.pos.x.CompareTo(b.pos.x);
            return cmp != 0 ? cmp : a.rot.AsInt.CompareTo(b.rot.AsInt);
        }

        private static List<IntVec3> ShiftCells(IEnumerable<IntVec3> cells, IntVec3 origin)
        {
            List<IntVec3> list = new List<IntVec3>();
            if (cells == null)
                return list;

            foreach (IntVec3 c in cells)
                list.Add(c - origin);
            return list;
        }

        private static CellRect ComputeBoundingRect(List<IntVec3> cells)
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
}
