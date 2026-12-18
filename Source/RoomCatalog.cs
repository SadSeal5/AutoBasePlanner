using System;
using System.Collections.Generic;
using Verse;

namespace AutoBasePlanner
{
    public sealed class RoomDefinition
    {
        public RoomType Type { get; }
        public RoomCategory Category { get; }
        public RoomSizePreset DefaultSizePreset { get; }
        public IntVec2 MinInteriorSize { get; }
        public IntVec2 SmallInterior { get; }
        public IntVec2 MediumInterior { get; }
        public IntVec2 LargeInterior { get; }
        public bool IsColdRoom { get; }
        public bool NeedsHeating { get; }
        public string[] AllowedModules { get; }
        public string[] DefaultModules { get; }

        private readonly HashSet<string> allowedSet;

        public RoomDefinition(
            RoomType type,
            RoomCategory category,
            RoomSizePreset defaultSizePreset,
            IntVec2 minInteriorSize,
            IntVec2 smallInterior,
            IntVec2 mediumInterior,
            IntVec2 largeInterior,
            bool isColdRoom,
            bool needsHeating,
            string[] allowedModules,
            string[] defaultModules)
        {
            Type = type;
            Category = category;
            DefaultSizePreset = defaultSizePreset;
            MinInteriorSize = minInteriorSize;
            SmallInterior = smallInterior;
            MediumInterior = mediumInterior;
            LargeInterior = largeInterior;
            IsColdRoom = isColdRoom;
            NeedsHeating = needsHeating;
            AllowedModules = allowedModules ?? Array.Empty<string>();
            DefaultModules = defaultModules ?? Array.Empty<string>();
            allowedSet = new HashSet<string>(AllowedModules, StringComparer.Ordinal);
        }

        public IntVec2 GetInteriorSize(RoomSizePreset preset) => preset switch
        {
            RoomSizePreset.Small => SmallInterior,
            RoomSizePreset.Large => LargeInterior,
            _ => MediumInterior
        };

        public bool IsModuleAllowed(string module)
        {
            return !string.IsNullOrEmpty(module) && allowedSet.Contains(module);
        }
    }

    public static class RoomCatalog
    {
        private static readonly RoomType[] OrderedTypes = (RoomType[])Enum.GetValues(typeof(RoomType));
        private static readonly Dictionary<RoomType, RoomDefinition> Definitions = new Dictionary<RoomType, RoomDefinition>();
        private static readonly Dictionary<RoomCategory, List<RoomDefinition>> ByCategory = new Dictionary<RoomCategory, List<RoomDefinition>>();

        public static IReadOnlyList<RoomType> AllTypes => OrderedTypes;

        static RoomCatalog()
        {
            foreach (RoomCategory cat in Enum.GetValues(typeof(RoomCategory)))
                ByCategory[cat] = new List<RoomDefinition>();

            Register(new RoomDefinition(
                RoomType.DiningRoom,
                RoomCategory.Living,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.DiningTable,
                    RoomModules.MaterialShelves,
                    RoomModules.Recreation,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.DiningTable,
                    RoomModules.MaterialShelves,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.RecRoom,
                RoomCategory.Living,
                RoomSizePreset.Medium,
                new IntVec2(7, 7),
                new IntVec2(7, 7),
                new IntVec2(9, 9),
                new IntVec2(13, 11),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.Recreation,
                    RoomModules.TV,
                    RoomModules.DiningTable,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.Recreation,
                    RoomModules.TV,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Bedroom,
                RoomCategory.Living,
                RoomSizePreset.Medium,
                new IntVec2(4, 4),
                new IntVec2(4, 4),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.DoubleBed,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.LuxuryBedroom,
                RoomCategory.Living,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(9, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.DoubleBed,
                    RoomModules.DiningTable,
                    RoomModules.Decoration,
                    RoomModules.TV,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.DoubleBed,
                    RoomModules.DiningTable,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Barracks,
                RoomCategory.Living,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.ExtraBeds,
                    RoomModules.DiningTable,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.ExtraBeds,
                    RoomModules.DiningTable,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Kitchen,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 5),
                new IntVec2(9, 7),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.DoubleStove,
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.DoubleStove,
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.ButcherFreezer,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(9, 9),
                isColdRoom: true,
                needsHeating: false,
                allowedModules: new[]
                {
                    RoomModules.ButcherTable,
                    RoomModules.MaterialShelves,
                    RoomModules.Cooler,
                    RoomModules.Airlock,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.ButcherTable,
                    RoomModules.MaterialShelves,
                    RoomModules.Cooler,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.ResearchLab,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.SimpleResearch,
                    RoomModules.HiTechResearch,
                    RoomModules.MultiAnalyzer,
                    RoomModules.MaterialShelves,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.SimpleResearch,
                    RoomModules.HiTechResearch,
                    RoomModules.MultiAnalyzer,
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Workshop,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(7, 7),
                new IntVec2(7, 7),
                new IntVec2(9, 9),
                new IntVec2(13, 11),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.Stonecutter,
                    RoomModules.Smithy,
                    RoomModules.Tailoring,
                    RoomModules.Machining,
                    RoomModules.Fabrication,
                    RoomModules.ArtBench,
                    RoomModules.ToolCabinets,
                    RoomModules.MaterialShelves,
                    RoomModules.Firefoam,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.Stonecutter,
                    RoomModules.Smithy,
                    RoomModules.Tailoring,
                    RoomModules.Machining,
                    RoomModules.Fabrication,
                    RoomModules.ToolCabinets,
                    RoomModules.MaterialShelves,
                    RoomModules.Firefoam,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.DrugLab,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 5),
                new IntVec2(9, 7),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Hydroponics,
                RoomCategory.Production,
                RoomSizePreset.Medium,
                new IntVec2(9, 9),
                new IntVec2(9, 9),
                new IntVec2(11, 11),
                new IntVec2(23, 11),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.ClimateControl,
                    RoomModules.Firefoam,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.ClimateControl,
                    RoomModules.Firefoam,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Storage,
                RoomCategory.StoragePower,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(9, 9),
                new IntVec2(13, 11),
                isColdRoom: false,
                needsHeating: false,
                allowedModules: new[]
                {
                    RoomModules.TradeBeacon,
                    RoomModules.Firefoam,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.TradeBeacon,
                    RoomModules.Firefoam,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Freezer,
                RoomCategory.StoragePower,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(9, 9),
                new IntVec2(13, 11),
                isColdRoom: true,
                needsHeating: false,
                allowedModules: new[]
                {
                    RoomModules.Cooler,
                    RoomModules.Airlock,
                    RoomModules.TradeBeacon,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.Cooler,
                    RoomModules.Airlock,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Armory,
                RoomCategory.StoragePower,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.ArmoryBench,
                    RoomModules.Firefoam,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.ArmoryBench,
                    RoomModules.Firefoam,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Power,
                RoomCategory.StoragePower,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: false,
                allowedModules: new[]
                {
                    RoomModules.MaterialShelves,
                    RoomModules.Firefoam,
                    RoomModules.PowerSwitch,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.MaterialShelves,
                    RoomModules.Firefoam,
                    RoomModules.PowerSwitch,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.BatteryRoom,
                RoomCategory.StoragePower,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 5),
                new IntVec2(9, 7),
                isColdRoom: false,
                needsHeating: false,
                allowedModules: new[]
                {
                    RoomModules.Firefoam,
                    RoomModules.PowerSwitch,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.Firefoam,
                    RoomModules.PowerSwitch,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Hospital,
                RoomCategory.MedicalSecurity,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(9, 7),
                new IntVec2(11, 11),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.VitalsMonitor,
                    RoomModules.ExtraBeds,
                    RoomModules.MedicineShelf,
                    RoomModules.TV,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.VitalsMonitor,
                    RoomModules.ExtraBeds,
                    RoomModules.MedicineShelf,
                    RoomModules.TV,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.Prison,
                RoomCategory.MedicalSecurity,
                RoomSizePreset.Small,
                new IntVec2(4, 4),
                new IntVec2(4, 4),
                new IntVec2(5, 5),
                new IntVec2(7, 5),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.DiningTable,
                    RoomModules.Decoration,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.DiningTable,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));

            Register(new RoomDefinition(
                RoomType.PrisonBarracks,
                RoomCategory.MedicalSecurity,
                RoomSizePreset.Medium,
                new IntVec2(5, 5),
                new IntVec2(5, 5),
                new IntVec2(7, 7),
                new IntVec2(11, 9),
                isColdRoom: false,
                needsHeating: true,
                allowedModules: new[]
                {
                    RoomModules.ExtraBeds,
                    RoomModules.DiningTable,
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.AutoDoor,
                    RoomModules.PowerConduit
                },
                defaultModules: new[]
                {
                    RoomModules.ExtraBeds,
                    RoomModules.DiningTable,
                    RoomModules.MaterialShelves,
                    RoomModules.ClimateControl,
                    RoomModules.PowerConduit
                }));
        }

        private static void Register(RoomDefinition def)
        {
            Definitions[def.Type] = def;
            ByCategory[def.Category].Add(def);
        }

        public static RoomDefinition Get(RoomType type)
        {
            return Definitions.TryGetValue(type, out RoomDefinition def) ? def : Definitions[RoomType.DiningRoom];
        }

        public static IReadOnlyList<RoomDefinition> GetByCategory(RoomCategory category)
        {
            return ByCategory.TryGetValue(category, out List<RoomDefinition> list)
                ? list
                : Array.Empty<RoomDefinition>();
        }

        public static IntVec2 GetPresetInteriorSize(RoomType type, RoomSizePreset preset)
        {
            return Get(type).GetInteriorSize(preset);
        }

        public static IntVec2 GetPresetExteriorSize(RoomType type, RoomSizePreset preset, bool includeWalls)
        {
            IntVec2 interior = GetPresetInteriorSize(type, preset);
            return includeWalls ? new IntVec2(interior.x + 2, interior.z + 2) : interior;
        }

        public static bool IsModuleAllowed(RoomType type, string module)
        {
            return Get(type).IsModuleAllowed(module);
        }

        public static int MaxDragCells => 625;

        public static RoomType CycleRoomTag(ref bool hasRoomTag, RoomType currentTag)
        {
            if (!hasRoomTag)
            {
                hasRoomTag = true;
                return OrderedTypes[0];
            }

            int idx = Array.IndexOf(OrderedTypes, currentTag);
            if (idx < 0 || idx + 1 >= OrderedTypes.Length)
            {
                hasRoomTag = false;
                return currentTag;
            }

            return OrderedTypes[idx + 1];
        }
    }
}
