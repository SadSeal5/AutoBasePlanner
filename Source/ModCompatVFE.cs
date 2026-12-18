using System;
using System.Collections.Generic;
using Verse;

namespace AutoBasePlanner
{
    public static class ModCompatVFE
    {
        public static HashSet<string> SimulatedAvailableDefs;

        private static readonly (string Label, string[] ProbeDefs)[] ModuleProbes =
        {
            ("Core", new[] { "Seat_ModernChair", "Table_LightEndTable", "Misc_FileCabinet", "Bin_Small", "Table_RoyalEndTable", "Table_RoyalDresser", "VFE_RoyalLamp", "Seat_RoyalChair" }),
            ("Medical", new[] { "VFEM_Wall_Sterile", "Facility_IVDrip", "Facility_VitalsCentre", "Facility_ResearchCounter", "Bed_OperatingTable" }),
            ("Production", new[] { "VFE_KitchenSinkCabinet", "VFE_TableButcherElectric", "VFE_TailorCabinet", "VFE_FabricationCabinet", "VFE_MachiningCabinet", "VFE_DrugCabinet" }),
            ("Spacer", new[] { "Table_IlluminatedEndTable", "Table_IlluminatedDresser", "Seat_AdvChair", "Table_interactive_2x2c", "Light_SpacerLamp", "VFES_AirPurifier" }),
            ("Power", new[] { "VFE_AdvancedBattery" }),
            ("Security", new[] { "VFES_Turret_MilitaryTurret" }),
            ("Architect", new[] { "VFEArch_FineWall", "VFEArch_CellWall", "VFEArch_ArmoredWall", "VFEArch_LogWall" })
        };

        private static bool IsIntegrationEnabled => AutoBasePlannerMod.Settings?.UseVanillaExpandedFurniture ?? true;

        public static bool IsDefAvailable(string defName)
        {
            if (string.IsNullOrEmpty(defName) || !IsIntegrationEnabled)
                return false;

            return IsRawDefPresent(defName);
        }

        private static bool IsRawDefPresent(string defName)
        {
            if (string.IsNullOrEmpty(defName))
                return false;

            if (SimulatedAvailableDefs != null)
                return SimulatedAvailableDefs.Contains(defName);

            return DefDatabase<ThingDef>.DefCount > 0 && DefDatabase<ThingDef>.GetNamedSilentFail(defName) != null;
        }

        public static bool IsDefResearched(string defName)
        {
            if (string.IsNullOrEmpty(defName))
                return false;

            if (DefDatabase<ThingDef>.DefCount == 0)
                return true;

            ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return d != null && d.IsResearchFinished;
        }

        public static string Resolve(string preferredVfeDef, string fallbackDef)
        {
            return IsDefAvailable(preferredVfeDef) ? preferredVfeDef : fallbackDef;
        }

        public static string ResolveChain(params string[] defsInPriorityOrder)
        {
            if (defsInPriorityOrder == null || defsInPriorityOrder.Length == 0)
                return null;

            for (int i = 0; i < defsInPriorityOrder.Length - 1; i++)
            {
                string candidate = defsInPriorityOrder[i];
                if (IsDefAvailable(candidate))
                    return candidate;
            }

            return defsInPriorityOrder[defsInPriorityOrder.Length - 1];
        }

        public static bool IsWallDefName(string defName)
        {
            if (string.IsNullOrEmpty(defName))
                return false;

            return string.Equals(defName, "Wall", StringComparison.Ordinal) ||
                   string.Equals(defName, "VFEM_Wall_Sterile", StringComparison.Ordinal) ||
                   (defName.StartsWith("VFEArch_", StringComparison.Ordinal) && defName.EndsWith("Wall", StringComparison.Ordinal));
        }

        public static string ResolveWallDef(RoomType type, RoomFloorPolicy floorPolicy, BaseTier tier)
        {
            bool isSterileRoom = type == RoomType.Kitchen ||
                                 type == RoomType.Hospital ||
                                 type == RoomType.ResearchLab ||
                                 type == RoomType.DrugLab;

            if ((floorPolicy == RoomFloorPolicy.Sterile ||
                 (floorPolicy == RoomFloorPolicy.Auto && isSterileRoom && tier == BaseTier.Zengin)) &&
                IsDefAvailable("VFEM_Wall_Sterile") &&
                IsDefResearched("VFEM_Wall_Sterile"))
            {
                return "VFEM_Wall_Sterile";
            }

            if ((type == RoomType.Prison || type == RoomType.PrisonBarracks) &&
                IsDefAvailable("VFEArch_CellWall") &&
                IsDefResearched("VFEArch_CellWall"))
            {
                return "VFEArch_CellWall";
            }

            if (tier == BaseTier.Zengin &&
                (type == RoomType.LuxuryBedroom || type == RoomType.DiningRoom || type == RoomType.RecRoom) &&
                IsDefAvailable("VFEArch_FineWall") &&
                IsDefResearched("VFEArch_FineWall"))
            {
                return "VFEArch_FineWall";
            }

            return "Wall";
        }

        public static string ResolveDoorDef(RoomProfile profile, BaseTier tier)
        {
            if (profile != null && profile.HasModule(RoomModules.AutoDoor) && tier != BaseTier.Basit)
                return "Autodoor";

            return "Door";
        }

        public static string ResolveChair(BaseTier tier, bool isLuxury = false)
        {
            if (tier == BaseTier.Basit)
                return "Stool";

            if (tier == BaseTier.Orta)
                return Resolve("Seat_ModernChair", "DiningChair");

            return isLuxury
                ? ResolveChain("Seat_RoyalChair", "Seat_AdvChair", "Armchair")
                : ResolveChain("Seat_AdvChair", "Seat_ModernChair", "Armchair");
        }

        public static string ResolveTable1x2(BaseTier tier)
        {
            return "Table1x2c";
        }

        public static string ResolveDiningTable(BaseTier tier)
        {
            return tier == BaseTier.Zengin
                ? Resolve("Table_interactive_2x2c", "Table2x2c")
                : "Table2x2c";
        }

        public static string ResolveTable2x4(BaseTier tier)
        {
            return "Table2x4c";
        }

        public static string ResolveDiningChair(BaseTier tier)
        {
            if (tier == BaseTier.Zengin)
                return ResolveChain("Seat_AdvChair", "Seat_ModernChair", "DiningChair");

            if (tier == BaseTier.Orta)
                return Resolve("Seat_ModernChair", "DiningChair");

            return "DiningChair";
        }

        public static string ResolveTV(BaseTier tier)
        {
            return tier == BaseTier.Zengin ? "FlatscreenTelevision" : "TubeTelevision";
        }

        public static string ResolveRoyalBed(BaseTier tier)
        {
            return tier == BaseTier.Zengin ? "RoyalBed" : "DoubleBed";
        }

        public static string ResolveEndTable(BaseTier tier, bool luxury)
        {
            if (tier == BaseTier.Zengin)
                return ResolveChain("Table_IlluminatedEndTable", luxury ? "Table_RoyalEndTable" : "Table_LightEndTable", "EndTable");

            if (tier == BaseTier.Orta)
                return Resolve("Table_LightEndTable", "EndTable");

            return "EndTable";
        }

        public static string ResolveDresser(BaseTier tier, bool luxury)
        {
            if (tier == BaseTier.Zengin)
                return ResolveChain("Table_IlluminatedDresser", luxury ? "Table_RoyalDresser" : "Dresser", "Dresser");

            return "Dresser";
        }

        public static string ResolveLamp(BaseTier tier, bool luxury)
        {
            if (tier == BaseTier.Basit)
                return "TorchLamp";

            if (tier == BaseTier.Zengin)
                return ResolveChain("Light_SpacerLamp", luxury ? "VFE_RoyalLamp" : "StandingLamp", "StandingLamp");

            return "StandingLamp";
        }

        public static string ResolveButcherTable(BaseTier tier)
        {
            return tier != BaseTier.Basit
                ? Resolve("VFE_TableButcherElectric", "TableButcher")
                : "TableButcher";
        }

        public static string ResolveBattery(BaseTier tier)
        {
            return tier == BaseTier.Zengin
                ? Resolve("VFE_AdvancedBattery", "Battery")
                : "Battery";
        }

        public static string ResolveMachiningCabinet()
        {
            return Resolve("VFE_MachiningCabinet", null);
        }

        public static string ResolveVitalsCentre(BaseTier tier)
        {
            return tier == BaseTier.Zengin
                ? Resolve("Facility_VitalsCentre", null)
                : null;
        }

        public static string ResolveCleanlinessAccessory(BaseTier tier)
        {
            if (tier == BaseTier.Zengin)
                return ResolveChain("VFES_AirPurifier", "Bin_Small", null);

            if (tier == BaseTier.Orta)
                return Resolve("Bin_Small", null);

            return null;
        }

        public static List<string> GetDetectedModuleNames()
        {
            List<string> detected = new List<string>();
            for (int i = 0; i < ModuleProbes.Length; i++)
            {
                string[] probes = ModuleProbes[i].ProbeDefs;
                for (int j = 0; j < probes.Length; j++)
                {
                    if (IsRawDefPresent(probes[j]))
                    {
                        detected.Add(ModuleProbes[i].Label);
                        break;
                    }
                }
            }
            return detected;
        }
    }
}
