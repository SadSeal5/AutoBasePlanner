using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace AutoBasePlanner
{
    public enum BaseTier { Auto, Basit, Orta, Zengin }
    public enum BaseStyle { Megabase, Kasaba, DagUssu }
    public enum PlacementMode { SadecePlan, InsaatTaslagi }
    public enum BuildingMaterialRole { None, Wall, Door, Furniture, Metal, Fabric }

    public static class EnumLabels
    {
        public static string GetTierLabel(BaseTier tier) => tier switch
        {
            BaseTier.Auto => "ABP_Tier_Auto".Translate(),
            BaseTier.Basit => "ABP_Tier_Basit".Translate(),
            BaseTier.Orta => "ABP_Tier_Orta".Translate(),
            BaseTier.Zengin => "ABP_Tier_Zengin".Translate(),
            _ => tier.ToString()
        };

        public static string GetModeLabel(PlacementMode mode) => mode switch
        {
            PlacementMode.SadecePlan => "ABP_Mode_PlanOnly".Translate(),
            PlacementMode.InsaatTaslagi => "ABP_Mode_Blueprint".Translate(),
            _ => mode.ToString()
        };

        public static string GetRoomTypeLabel(RoomType type) => $"ABP_RoomType_{type}".Translate();

        public static string GetRoomCategoryLabel(RoomCategory category) => $"ABP_RoomCategory_{category}".Translate();

        public static string GetFloorPolicyLabel(RoomFloorPolicy policy) => $"ABP_FloorPolicy_{policy}".Translate();

        public static string GetSizePresetLabel(RoomSizePreset preset) => $"ABP_RoomSize_{preset}".Translate();

        public static string GetModuleLabel(string module) => $"ABP_Module_{module}".Translate();
    }

    internal struct CachedDef<T> where T : Def
    {
        private T cached;
        private string cachedName;
        private bool resolved;

        public T Resolve(string defName)
        {
            if (string.IsNullOrEmpty(defName) || DefDatabase<T>.DefCount == 0)
                return null;

            if (!resolved || !string.Equals(cachedName, defName, StringComparison.Ordinal))
            {
                cachedName = defName;
                cached = DefDatabase<T>.GetNamedSilentFail(defName);
                resolved = true;
            }
            return cached;
        }

        public void Invalidate()
        {
            cached = null;
            cachedName = null;
            resolved = false;
        }
    }

    public class BlueprintCell : IExposable
    {
        public IntVec3 Offset;
        public string BuildingDefName;
        public int RotationInt;
        public bool IsMineDesignation;
        public string StuffDefName;
        public string TerrainDefName;

        private CachedDef<ThingDef> buildingCache;
        private CachedDef<ThingDef> stuffCache;
        private CachedDef<TerrainDef> terrainCache;

        public ThingDef BuildingDef => buildingCache.Resolve(BuildingDefName);
        public ThingDef StuffDef => stuffCache.Resolve(StuffDefName);
        public TerrainDef TerrainDef => terrainCache.Resolve(TerrainDefName);
        public Rot4 Rotation => new Rot4(RotationInt);

        public BlueprintCell()
        {
            InvalidateDefCache();
        }

        public BlueprintCell(
            IntVec3 offset,
            string defName,
            Rot4 rot,
            bool isMine = false,
            string stuffDefName = null,
            string terrainDefName = null)
        {
            Offset = offset;
            BuildingDefName = defName;
            RotationInt = rot.AsInt;
            IsMineDesignation = isMine;
            StuffDefName = stuffDefName;
            TerrainDefName = terrainDefName;
            InvalidateDefCache();
        }

        private void InvalidateDefCache()
        {
            buildingCache.Invalidate();
            stuffCache.Invalidate();
            terrainCache.Invalidate();
        }

        public BlueprintCell GetRotated(Rot4 globalRot)
        {
            ThingDef def = DefDatabase<ThingDef>.DefCount > 0 ? BuildingDef : null;
            BuildingFootprint fp = LayoutGeometry.GetFootprint(BuildingDefName, def);
            IntVec3 rotatedOffset = LayoutGeometry.RotateOffset(Offset, Rotation, globalRot, fp.Size, fp.IsRotatable, out Rot4 resultRot);
            return new BlueprintCell(rotatedOffset, BuildingDefName, resultRot, IsMineDesignation, StuffDefName, TerrainDefName);
        }

        public BlueprintCell GetMirroredX()
        {
            ThingDef def = DefDatabase<ThingDef>.DefCount > 0 ? BuildingDef : null;
            BuildingFootprint fp = LayoutGeometry.GetFootprint(BuildingDefName, def);
            IntVec3 mirroredOffset = LayoutGeometry.MirrorOffsetX(Offset, Rotation, fp.Size, fp.IsRotatable, out Rot4 mirroredRot);
            return new BlueprintCell(mirroredOffset, BuildingDefName, mirroredRot, IsMineDesignation, StuffDefName, TerrainDefName);
        }

        public BlueprintCell Transform(Rot4 rot, bool mirrored)
        {
            BlueprintCell cell = this;
            if (mirrored)
                cell = cell.GetMirroredX();
            if (rot != Rot4.North)
                cell = cell.GetRotated(rot);
            else if (!mirrored && !string.IsNullOrEmpty(cell.BuildingDefName) && cell.Rotation != Rot4.North)
            {
                ThingDef def = DefDatabase<ThingDef>.DefCount > 0 ? cell.BuildingDef : null;
                BuildingFootprint fp = LayoutGeometry.GetFootprint(cell.BuildingDefName, def);
                if (!fp.IsRotatable)
                    cell = cell.GetRotated(Rot4.North);
            }
            return cell;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Offset, "Offset");
            Scribe_Values.Look(ref BuildingDefName, "BuildingDefName");
            Scribe_Values.Look(ref RotationInt, "RotationInt", 0);
            Scribe_Values.Look(ref IsMineDesignation, "IsMineDesignation", false);
            Scribe_Values.Look(ref StuffDefName, "StuffDefName");
            Scribe_Values.Look(ref TerrainDefName, "TerrainDefName");
            InvalidateDefCache();
        }
    }

    public class PendingPlannedBuilding : IExposable
    {
        public IntVec3 Cell;
        public string BuildingDefName;
        public int RotationInt;
        public string StuffDefName;

        private CachedDef<ThingDef> buildingCache;
        private CachedDef<ThingDef> stuffCache;

        public ThingDef BuildingDef => buildingCache.Resolve(BuildingDefName);
        public ThingDef StuffDef => stuffCache.Resolve(StuffDefName);
        public Rot4 Rotation => new Rot4(RotationInt);

        public PendingPlannedBuilding()
        {
            InvalidateDefCache();
        }

        public PendingPlannedBuilding(IntVec3 cell, string buildingDefName, Rot4 rotation, string stuffDefName = null)
        {
            Cell = cell;
            BuildingDefName = buildingDefName;
            RotationInt = rotation.AsInt;
            StuffDefName = stuffDefName;
            InvalidateDefCache();
        }

        private void InvalidateDefCache()
        {
            buildingCache.Invalidate();
            stuffCache.Invalidate();
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Cell, "Cell");
            Scribe_Values.Look(ref BuildingDefName, "BuildingDefName");
            Scribe_Values.Look(ref RotationInt, "RotationInt", 0);
            Scribe_Values.Look(ref StuffDefName, "StuffDefName");
            InvalidateDefCache();
        }
    }

    public class PendingPlannedTerrain : IExposable
    {
        public IntVec3 Cell;
        public string TerrainDefName;

        private CachedDef<TerrainDef> terrainCache;

        public TerrainDef TerrainDef => terrainCache.Resolve(TerrainDefName);

        public PendingPlannedTerrain()
        {
            terrainCache.Invalidate();
        }

        public PendingPlannedTerrain(IntVec3 cell, string terrainDefName)
        {
            Cell = cell;
            TerrainDefName = terrainDefName;
            terrainCache.Invalidate();
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Cell, "Cell");
            Scribe_Values.Look(ref TerrainDefName, "TerrainDefName");
            terrainCache.Invalidate();
        }
    }

    public class SavedVariation : IExposable
    {
        public string Name = "Custom Variation";
        public BaseTier Tier = BaseTier.Orta;
        public BaseStyle Style = BaseStyle.Megabase;
        public RoomType RoomTag = RoomType.DiningRoom;
        public bool HasRoomTag;
        public List<BlueprintCell> Cells = new List<BlueprintCell>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref Name, "Name", "Custom Variation");
            Scribe_Values.Look(ref Tier, "Tier", BaseTier.Orta);
            Scribe_Values.Look(ref Style, "Style", BaseStyle.Megabase);
            Scribe_Values.Look(ref RoomTag, "RoomTag", RoomType.DiningRoom);
            Scribe_Values.Look(ref HasRoomTag, "HasRoomTag", false);
            Scribe_Collections.Look(ref Cells, "Cells", LookMode.Deep);
            if (Cells == null) Cells = new List<BlueprintCell>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                Cells.RemoveAll(c => c == null);
        }
    }

    public class AutoBasePlannerSettings : ModSettings
    {
        public const int CurrentSettingsVersion = 2;

        public List<SavedVariation> CustomVariations = new List<SavedVariation>();
        public List<RoomProfile> RoomProfiles = new List<RoomProfile>();
        public int ProfileRevision;
        public bool UseVanillaExpandedFurniture = true;
        public int SettingsVersion = CurrentSettingsVersion;
        private bool profilesEnsured;

        public AutoBasePlannerSettings()
        {
            EnsureRoomProfiles();
        }

        public void EnsureRoomProfiles()
        {
            if (profilesEnsured && RoomProfiles != null && SettingsVersion >= CurrentSettingsVersion)
                return;

            if (RoomProfiles == null)
                RoomProfiles = new List<RoomProfile>();
            else
                RoomProfiles.RemoveAll(p => p == null);

            bool upgrading = SettingsVersion < CurrentSettingsVersion;
            Dictionary<RoomType, RoomProfile> byType = new Dictionary<RoomType, RoomProfile>();

            for (int i = 0; i < RoomProfiles.Count; i++)
            {
                RoomProfile p = RoomProfiles[i];
                if (p.EnabledModules == null)
                    p.EnabledModules = new List<string>();

                if (!byType.ContainsKey(p.Type))
                    byType.Add(p.Type, p);
            }

            if (byType.Count != RoomProfiles.Count)
            {
                RoomProfiles.Clear();
                foreach (RoomProfile p in byType.Values)
                    RoomProfiles.Add(p);
            }

            IReadOnlyList<RoomType> allTypes = RoomCatalog.AllTypes;
            for (int i = 0; i < allTypes.Count; i++)
            {
                RoomType type = allTypes[i];
                if (!byType.TryGetValue(type, out RoomProfile profile))
                {
                    profile = RoomProfileDefaults.CreateDefault(type);
                    RoomProfiles.Add(profile);
                    byType[type] = profile;
                    continue;
                }

                if (upgrading)
                {
                    RoomDefinition def = RoomCatalog.Get(type);
                    profile.EnabledModules.RemoveAll(m => !def.IsModuleAllowed(m));

                    for (int m = 0; m < def.DefaultModules.Length; m++)
                    {
                        string modName = def.DefaultModules[m];
                        if (!RoomModules.IsLegacyModule(modName) && !profile.HasModule(modName))
                            profile.SetModule(modName, true);
                    }
                }
            }

            if (upgrading)
                SettingsVersion = CurrentSettingsVersion;

            profilesEnsured = true;
        }

        public RoomProfile GetOrCreateRoomProfile(RoomType type)
        {
            EnsureRoomProfiles();

            for (int i = 0; i < RoomProfiles.Count; i++)
            {
                RoomProfile p = RoomProfiles[i];
                if (p != null && p.Type == type)
                {
                    if (p.EnabledModules == null)
                        p.EnabledModules = new List<string>();
                    return p;
                }
            }

            RoomProfile created = RoomProfileDefaults.CreateDefault(type);
            RoomProfiles.Add(created);
            return created;
        }

        public void ResetRoomProfile(RoomType type)
        {
            if (RoomProfiles == null)
                RoomProfiles = new List<RoomProfile>();

            RoomProfiles.RemoveAll(p => p == null || p.Type == type);
            RoomProfiles.Add(RoomProfileDefaults.CreateDefault(type));
            profilesEnsured = false;
            MarkProfilesChanged();
        }

        public void MarkProfilesChanged()
        {
            ProfileRevision++;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                profilesEnsured = false;
            Scribe_Values.Look(ref SettingsVersion, "SettingsVersion", 0, true);
            Scribe_Values.Look(ref UseVanillaExpandedFurniture, "UseVanillaExpandedFurniture", true);
            Scribe_Collections.Look(ref CustomVariations, "CustomVariations", LookMode.Deep);
            if (CustomVariations == null) CustomVariations = new List<SavedVariation>();

            Scribe_Collections.Look(ref RoomProfiles, "RoomProfiles", LookMode.Deep);
            if (RoomProfiles == null) RoomProfiles = new List<RoomProfile>();
            else RoomProfiles.RemoveAll(p => p == null);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                EnsureRoomProfiles();
        }
    }

    public class AutoBasePlannerMod : Mod
    {
        public static AutoBasePlannerSettings Settings;

        public AutoBasePlannerMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<AutoBasePlannerSettings>();
        }

        public override string SettingsCategory()
        {
            return "ABP_ModName".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            ModSettingsWindow.DoWindowContents(inRect, Settings, WriteSettings);
        }
    }
}
