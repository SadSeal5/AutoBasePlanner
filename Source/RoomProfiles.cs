using System;
using System.Collections.Generic;
using Verse;

namespace AutoBasePlanner
{
    public enum RoomType
    {
        DiningRoom,
        Kitchen,
        ButcherFreezer,
        ResearchLab,
        Workshop,
        Hospital,
        Bedroom,
        LuxuryBedroom,
        Barracks,
        Storage,
        Power,
        Hydroponics,
        Prison,
        RecRoom,
        Freezer,
        DrugLab,
        PrisonBarracks,
        Armory,
        BatteryRoom
    }

    public enum RoomCategory
    {
        Production,
        Living,
        StoragePower,
        MedicalSecurity,
        Saved
    }

    public enum RoomFloorPolicy
    {
        Auto,
        Sterile,
        Metal,
        Wood,
        Stone,
        Concrete,
        None
    }

    public enum RoomSizePreset
    {
        Small,
        Medium,
        Large
    }

    public static class RoomModules
    {
        public const string SimpleResearch = "SimpleResearch";
        public const string HiTechResearch = "HiTechResearch";
        public const string MultiAnalyzer = "MultiAnalyzer";
        public const string Fabrication = "Fabrication";
        public const string ButcherTable = "ButcherTable";
        public const string Cooler = "Cooler";
        public const string VitalsMonitor = "VitalsMonitor";
        public const string ExtraBeds = "ExtraBeds";
        public const string DiningTable = "DiningTable";
        public const string PowerConduit = "PowerConduit";

        public const string DoubleStove = "DoubleStove";
        public const string MaterialShelves = "MaterialShelves";
        public const string Stonecutter = "Stonecutter";
        public const string Smithy = "Smithy";
        public const string Tailoring = "Tailoring";
        public const string Machining = "Machining";
        public const string ArtBench = "ArtBench";
        public const string ToolCabinets = "ToolCabinets";
        public const string Recreation = "Recreation";
        public const string DoubleBed = "DoubleBed";
        public const string Decoration = "Decoration";
        public const string ClimateControl = "ClimateControl";
        public const string Firefoam = "Firefoam";
        public const string TradeBeacon = "TradeBeacon";
        public const string Airlock = "Airlock";
        public const string TV = "TV";
        public const string MedicineShelf = "MedicineShelf";
        public const string PowerSwitch = "PowerSwitch";
        public const string ArmoryBench = "ArmoryBench";
        public const string AutoDoor = "AutoDoor";

        private static readonly HashSet<string> LegacyModules = new HashSet<string>(StringComparer.Ordinal)
        {
            SimpleResearch,
            HiTechResearch,
            MultiAnalyzer,
            Fabrication,
            ButcherTable,
            Cooler,
            VitalsMonitor,
            ExtraBeds,
            DiningTable,
            PowerConduit
        };

        public static readonly string[] AllModules =
        {
            SimpleResearch,
            HiTechResearch,
            MultiAnalyzer,
            Fabrication,
            ButcherTable,
            Cooler,
            VitalsMonitor,
            ExtraBeds,
            DiningTable,
            PowerConduit,
            DoubleStove,
            MaterialShelves,
            Stonecutter,
            Smithy,
            Tailoring,
            Machining,
            ArtBench,
            ToolCabinets,
            Recreation,
            DoubleBed,
            Decoration,
            ClimateControl,
            Firefoam,
            TradeBeacon,
            Airlock,
            TV,
            MedicineShelf,
            PowerSwitch,
            ArmoryBench,
            AutoDoor
        };

        public static bool IsLegacyModule(string module)
        {
            return !string.IsNullOrEmpty(module) && LegacyModules.Contains(module);
        }
    }

    public class RoomProfile : IExposable
    {
        public RoomType Type;
        public RoomSizePreset SizePreset = RoomSizePreset.Medium;
        public RoomFloorPolicy FloorPolicy = RoomFloorPolicy.Auto;
        public bool IncludeWalls = true;
        public List<string> EnabledModules = new List<string>();

        public bool HasModule(string module)
        {
            return !string.IsNullOrEmpty(module) && EnabledModules != null && EnabledModules.Contains(module);
        }

        public void SetModule(string module, bool enabled)
        {
            if (string.IsNullOrEmpty(module))
                return;

            if (EnabledModules == null)
                EnabledModules = new List<string>();

            if (enabled)
            {
                if (!EnabledModules.Contains(module))
                    EnabledModules.Add(module);
            }
            else
            {
                EnabledModules.RemoveAll(m => string.Equals(m, module, StringComparison.Ordinal));
            }
        }

        public RoomProfile Clone()
        {
            return new RoomProfile
            {
                Type = Type,
                SizePreset = SizePreset,
                FloorPolicy = FloorPolicy,
                IncludeWalls = IncludeWalls,
                EnabledModules = EnabledModules != null ? new List<string>(EnabledModules) : new List<string>()
            };
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Type, "Type", RoomType.DiningRoom);
            Scribe_Values.Look(ref SizePreset, "SizePreset", RoomSizePreset.Medium);
            Scribe_Values.Look(ref FloorPolicy, "FloorPolicy", RoomFloorPolicy.Auto);
            Scribe_Values.Look(ref IncludeWalls, "IncludeWalls", true);
            Scribe_Collections.Look(ref EnabledModules, "EnabledModules", LookMode.Value);
            if (EnabledModules == null)
                EnabledModules = new List<string>();
        }
    }

    public static class RoomProfileDefaults
    {
        public static RoomProfile CreateDefault(RoomType type)
        {
            RoomDefinition def = RoomCatalog.Get(type);
            return new RoomProfile
            {
                Type = type,
                SizePreset = def.DefaultSizePreset,
                FloorPolicy = RoomFloorPolicy.Auto,
                IncludeWalls = true,
                EnabledModules = new List<string>(def.DefaultModules)
            };
        }

        public static string ResolveFloorTerrainDefName(RoomType type, RoomFloorPolicy policy, BaseTier tier, Map map = null)
        {
            switch (policy)
            {
                case RoomFloorPolicy.None:
                    return null;
                case RoomFloorPolicy.Sterile:
                    return "SterileTile";
                case RoomFloorPolicy.Metal:
                    return "MetalTile";
                case RoomFloorPolicy.Wood:
                    return "WoodPlankFloor";
                case RoomFloorPolicy.Concrete:
                    return "Concrete";
                case RoomFloorPolicy.Stone:
                    return MapStoneBlockToTileDefName(StuffResolver.ResolveBestStoneBlockDefName(map)) ?? "TileGranite";
                case RoomFloorPolicy.Auto:
                default:
                    return ResolveAutoFloorTerrainDefName(type, tier, map);
            }
        }

        private static string ResolveAutoFloorTerrainDefName(RoomType type, BaseTier tier, Map map)
        {
            BaseTier effectiveTier = tier == BaseTier.Auto ? BaseTier.Orta : tier;

            switch (type)
            {
                case RoomType.Kitchen:
                case RoomType.Hospital:
                case RoomType.ResearchLab:
                case RoomType.DrugLab:
                    if (effectiveTier == BaseTier.Zengin)
                    {
                        if (map != null && DefDatabase<TerrainDef>.DefCount > 0)
                        {
                            TerrainDef sterile = DefDatabase<TerrainDef>.GetNamedSilentFail("SterileTile");
                            if (sterile != null && !sterile.IsResearchFinished)
                                return "MetalTile";
                        }
                        return "SterileTile";
                    }
                    return effectiveTier == BaseTier.Orta ? "MetalTile" : "WoodPlankFloor";

                case RoomType.DiningRoom:
                case RoomType.RecRoom:
                case RoomType.Bedroom:
                case RoomType.LuxuryBedroom:
                case RoomType.Barracks:
                case RoomType.Prison:
                case RoomType.PrisonBarracks:
                    if (effectiveTier == BaseTier.Zengin)
                        return MapStoneBlockToTileDefName(StuffResolver.ResolveBestStoneBlockDefName(map, "BlocksMarble")) ?? "TileMarble";
                    return "WoodPlankFloor";

                case RoomType.Storage:
                case RoomType.Freezer:
                case RoomType.Armory:
                case RoomType.Power:
                case RoomType.BatteryRoom:
                case RoomType.Workshop:
                case RoomType.ButcherFreezer:
                case RoomType.Hydroponics:
                default:
                    return effectiveTier == BaseTier.Basit ? "WoodPlankFloor" : "Concrete";
            }
        }

        private static string MapStoneBlockToTileDefName(string blockDefName)
        {
            return blockDefName switch
            {
                "BlocksGranite" => "TileGranite",
                "BlocksMarble" => "TileMarble",
                "BlocksLimestone" => "TileLimestone",
                "BlocksSlate" => "TileSlate",
                "BlocksSandstone" => "TileSandstone",
                _ => null
            };
        }
    }
}
