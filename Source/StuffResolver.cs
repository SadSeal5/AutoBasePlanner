using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace AutoBasePlanner
{
    public static class TechAnalyzer
    {
        private static ResearchProjectDef electricityDef;
        private static ResearchProjectDef fabricationDef;
        private static bool initialized;

        private static void EnsureInitialized()
        {
            if (initialized) return;
            if (DefDatabase<ResearchProjectDef>.DefCount == 0) return;
            electricityDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("Electricity");
            fabricationDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("Fabrication");
            initialized = true;
        }

        public static BaseTier GetAutoTier()
        {
            EnsureInitialized();
            if (fabricationDef != null && fabricationDef.IsFinished) return BaseTier.Zengin;
            if (electricityDef != null && electricityDef.IsFinished) return BaseTier.Orta;
            return BaseTier.Basit;
        }
    }

    public sealed class MaterialPalette
    {
        public ThingDef WallMaterial { get; init; }
        public ThingDef DoorMaterial { get; init; }
        public ThingDef FurnitureMaterial { get; init; }
        public ThingDef MetalMaterial { get; init; }
        public ThingDef FabricMaterial { get; init; }
    }

    public static class StuffResolver
    {
        private sealed class CacheEntry
        {
            public int CachedTick;
            public MaterialPalette Palette;
        }

        private const int CacheDurationTicks = 60;
        private static readonly ConditionalWeakTable<Map, CacheEntry> PaletteCache = new ConditionalWeakTable<Map, CacheEntry>();

        private static readonly HashSet<string> PreciousOrEndgameDefNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Plasteel",
            "Uranium",
            "Gold",
            "Silver",
            "Jade",
            "Bioferrite",
            "Hyperweave",
            "Thrumbofur",
            "DevilstrandCloth"
        };

        private static MaterialPalette fallbackPalette;

        private static MaterialPalette GetFallbackPalette()
        {
            if (DefDatabase<ThingDef>.DefCount == 0)
                return new MaterialPalette();

            if (fallbackPalette != null && fallbackPalette.WallMaterial != null)
                return fallbackPalette;

            fallbackPalette = new MaterialPalette
            {
                WallMaterial = ThingDefOf.WoodLog,
                DoorMaterial = ThingDefOf.WoodLog,
                FurnitureMaterial = ThingDefOf.WoodLog,
                MetalMaterial = ThingDefOf.Steel,
                FabricMaterial = ThingDefOf.Cloth
            };
            return fallbackPalette;
        }

        private static bool IsPreciousOrEndgameMaterial(ThingDef def)
        {
            if (def == null)
                return false;

            if (def == ThingDefOf.Plasteel ||
                def == ThingDefOf.Uranium ||
                def == ThingDefOf.Gold ||
                def == ThingDefOf.Silver)
            {
                return true;
            }

            return !string.IsNullOrEmpty(def.defName) && PreciousOrEndgameDefNames.Contains(def.defName);
        }

        public static MaterialPalette GetPalette(Map map)
        {
            if (map == null) return GetFallbackPalette();

            int currentTick = Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            if (PaletteCache.TryGetValue(map, out CacheEntry entry) &&
                currentTick >= entry.CachedTick &&
                currentTick - entry.CachedTick < CacheDurationTicks &&
                entry.Palette != null)
            {
                return entry.Palette;
            }

            MaterialPalette built = BuildPalette(map);
            if (entry == null)
            {
                PaletteCache.Add(map, new CacheEntry { CachedTick = currentTick, Palette = built });
            }
            else
            {
                entry.CachedTick = currentTick;
                entry.Palette = built;
            }

            return built;
        }

        public static BuildingMaterialRole ClassifyRole(ThingDef bDef)
        {
            if (bDef == null || !bDef.MadeFromStuff || bDef.stuffCategories == null || bDef.stuffCategories.Count == 0)
                return BuildingMaterialRole.None;

            if (LayoutGeometry.IsWallDef(bDef) ||
                bDef == ThingDefOf.Barricade || bDef.defName == "Barricade")
                return BuildingMaterialRole.Wall;

            if (AcceptsOnlyCategories(bDef, StuffCategoryDefOf.Fabric, StuffCategoryDefOf.Leathery) ||
                bDef == ThingDefOf.Sandbags ||
                bDef.defName == "Armchair")
                return BuildingMaterialRole.Fabric;

            if (LayoutGeometry.IsDoorDef(bDef))
                return BuildingMaterialRole.Door;

            if (bDef.defName.StartsWith("Turret_", StringComparison.Ordinal) ||
                bDef.defName.StartsWith("VFES_Turret_", StringComparison.Ordinal) ||
                AcceptsOnlyCategories(bDef, StuffCategoryDefOf.Metallic))
                return BuildingMaterialRole.Metal;

            return BuildingMaterialRole.Furniture;
        }

        public static ThingDef ResolveBuildingStuff(ThingDef bDef, ThingDef savedStuff, MaterialPalette palette)
        {
            if (bDef == null || !bDef.MadeFromStuff) return null;
            if (IsCompatibleStuff(bDef, savedStuff)) return savedStuff;
            return ResolveFor(bDef, palette);
        }

        public static ThingDef ResolveFor(ThingDef bDef, MaterialPalette palette)
        {
            if (bDef == null || !bDef.MadeFromStuff) return null;

            MaterialPalette active = palette ?? GetFallbackPalette();
            BuildingMaterialRole role = ClassifyRole(bDef);
            ThingDef candidate = role switch
            {
                BuildingMaterialRole.Wall => active.WallMaterial,
                BuildingMaterialRole.Door => active.DoorMaterial,
                BuildingMaterialRole.Metal => active.MetalMaterial,
                BuildingMaterialRole.Fabric => active.FabricMaterial,
                BuildingMaterialRole.Furniture => active.FurnitureMaterial,
                _ => null
            };

            if (IsCompatibleStuff(bDef, candidate))
                return candidate;

            if (role == BuildingMaterialRole.Door && IsCompatibleStuff(bDef, active.MetalMaterial))
                return active.MetalMaterial;

            return GenStuff.DefaultStuffFor(bDef);
        }

        private static MaterialPalette BuildPalette(Map map)
        {
            Dictionary<ThingDef, int> counted = map.resourceCounter?.AllCountedAmounts;
            if (counted == null || counted.Count == 0)
                return GetFallbackPalette();

            return new MaterialPalette
            {
                WallMaterial = ResolveWallMaterial(counted),
                DoorMaterial = ResolveDoorMaterial(counted),
                FurnitureMaterial = ResolveFurnitureMaterial(counted),
                MetalMaterial = ResolveMetalMaterial(counted),
                FabricMaterial = ResolveFabricMaterial(counted)
            };
        }

        private static ThingDef ResolveWallMaterial(Dictionary<ThingDef, int> counted)
        {
            ThingDef bestPreferred = null;
            float bestPreferredHp = -1f;
            int bestPreferredCount = -1;

            ThingDef bestFallback = null;
            float bestFallbackHp = -1f;
            int bestFallbackCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count <= 0 || !IsAllowedWallStone(def)) continue;

                float hp = GetStatFactor(def, StatDefOf.MaxHitPoints);
                if (count >= 120)
                {
                    if (IsBetterByScore(hp, count, def, bestPreferredHp, bestPreferredCount, bestPreferred))
                    {
                        bestPreferred = def;
                        bestPreferredHp = hp;
                        bestPreferredCount = count;
                    }
                }

                if (IsBetterByScore(hp, count, def, bestFallbackHp, bestFallbackCount, bestFallback))
                {
                    bestFallback = def;
                    bestFallbackHp = hp;
                    bestFallbackCount = count;
                }
            }

            if (bestPreferred != null) return bestPreferred;
            if (bestFallback != null) return bestFallback;
            return ThingDefOf.WoodLog;
        }

        private static bool IsAllowedWallStone(ThingDef def)
        {
            if (def == null || !HasCategory(def, StuffCategoryDefOf.Stony) || !IsCompatibleStuff(ThingDefOf.Wall, def))
                return false;

            if (def == ThingDefOf.Steel || IsPreciousOrEndgameMaterial(def))
                return false;

            return !string.Equals(def.defName, "Steel", StringComparison.Ordinal);
        }

        private static ThingDef ResolveDoorMaterial(Dictionary<ThingDef, int> counted)
        {
            ThingDef bestNonStony = FindBestDoorCandidate(counted, 25, nonStonyOnly: true, allowPrecious: false)
                ?? FindBestDoorCandidate(counted, 1, nonStonyOnly: true, allowPrecious: false);

            if (bestNonStony != null) return bestNonStony;

            if (IsCompatibleStuff(ThingDefOf.Door, ThingDefOf.WoodLog))
                return ThingDefOf.WoodLog;
            if (IsCompatibleStuff(ThingDefOf.Door, ThingDefOf.Steel))
                return ThingDefOf.Steel;

            return FindBestDoorCandidate(counted, 1, nonStonyOnly: false, allowPrecious: false)
                ?? FindBestDoorCandidate(counted, 1, nonStonyOnly: false, allowPrecious: true)
                ?? GenStuff.DefaultStuffFor(ThingDefOf.Door);
        }

        private static ThingDef FindBestDoorCandidate(Dictionary<ThingDef, int> counted, int minCount, bool nonStonyOnly, bool allowPrecious)
        {
            ThingDef best = null;
            float bestScore = float.MinValue;
            int bestCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count < minCount || !IsCompatibleStuff(ThingDefOf.Door, def)) continue;
                if (nonStonyOnly && HasCategory(def, StuffCategoryDefOf.Stony)) continue;
                if (!allowPrecious && IsPreciousOrEndgameMaterial(def)) continue;

                float openSpeed = GetStatFactor(def, StatDefOf.DoorOpenSpeed);
                float score = openSpeed * 100f - def.BaseMarketValue * 0.1f;
                if (def == ThingDefOf.WoodLog) score += 40f;
                else if (def == ThingDefOf.Steel) score += 20f;
                else if (def.stuffProps.canSuggestUseDefaultStuff) score += 5f;

                if (IsBetterByScore(score, count, def, bestScore, bestCount, best))
                {
                    best = def;
                    bestScore = score;
                    bestCount = count;
                }
            }

            return best;
        }

        private static ThingDef ResolveFurnitureMaterial(Dictionary<ThingDef, int> counted)
        {
            ThingDef bestWoody = FindBestCategoryMaterial(counted, StuffCategoryDefOf.Woody, 50, ThingDefOf.Bed, preferWoodOrDefault: true)
                ?? FindBestCategoryMaterial(counted, StuffCategoryDefOf.Woody, 1, ThingDefOf.Bed, preferWoodOrDefault: true);
            if (bestWoody != null) return bestWoody;

            ThingDef bestMetal = FindBestCategoryMaterial(counted, StuffCategoryDefOf.Metallic, 50, ThingDefOf.Bed, preferWoodOrDefault: true)
                ?? FindBestCategoryMaterial(counted, StuffCategoryDefOf.Metallic, 1, ThingDefOf.Bed, preferWoodOrDefault: true);
            if (bestMetal != null) return bestMetal;

            return ThingDefOf.WoodLog;
        }

        private static ThingDef FindBestCategoryMaterial(Dictionary<ThingDef, int> counted, StuffCategoryDef category, int minCount, ThingDef targetDef, bool preferWoodOrDefault)
        {
            ThingDef best = null;
            float bestScore = float.MinValue;
            int bestCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count < minCount || !HasCategory(def, category) || !IsCompatibleStuff(targetDef, def)) continue;
                if (IsPreciousOrEndgameMaterial(def)) continue;

                float score = 0f;
                if (preferWoodOrDefault)
                {
                    if (def == ThingDefOf.WoodLog) score += 100f;
                    else if (def == ThingDefOf.Steel) score += 50f;
                    else if (def.stuffProps.canSuggestUseDefaultStuff) score += 20f;
                    score -= def.BaseMarketValue * 0.1f;
                }
                else
                {
                    score = GetStatFactor(def, StatDefOf.MaxHitPoints);
                }

                if (IsBetterByScore(score, count, def, bestScore, bestCount, best))
                {
                    best = def;
                    bestScore = score;
                    bestCount = count;
                }
            }

            return best;
        }

        private static ThingDef ResolveMetalMaterial(Dictionary<ThingDef, int> counted)
        {
            ThingDef best = FindBestMetalCandidate(counted, 75)
                ?? FindBestMetalCandidate(counted, 1);

            return best ?? ThingDefOf.Steel;
        }

        private static ThingDef FindBestMetalCandidate(Dictionary<ThingDef, int> counted, int minCount)
        {
            ThingDef best = null;
            float bestScore = float.MinValue;
            int bestCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count < minCount || !IsValidStuff(def) || !HasCategory(def, StuffCategoryDefOf.Metallic)) continue;
                if (IsPreciousOrEndgameMaterial(def)) continue;

                float score = -def.BaseMarketValue;
                if (def == ThingDefOf.Steel) score += 1000f;
                else if (def.stuffProps.canSuggestUseDefaultStuff) score += 50f;

                if (IsBetterByScore(score, count, def, bestScore, bestCount, best))
                {
                    best = def;
                    bestScore = score;
                    bestCount = count;
                }
            }

            return best;
        }

        private static ThingDef ResolveFabricMaterial(Dictionary<ThingDef, int> counted)
        {
            ThingDef best = FindBestFabricCandidate(counted, 45)
                ?? FindBestFabricCandidate(counted, 1);

            return best ?? ThingDefOf.Cloth;
        }

        private static ThingDef FindBestFabricCandidate(Dictionary<ThingDef, int> counted, int minCount)
        {
            ThingDef best = null;
            float bestScore = float.MinValue;
            int bestCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count < minCount || !IsValidStuff(def)) continue;
                if (!HasCategory(def, StuffCategoryDefOf.Fabric) && !HasCategory(def, StuffCategoryDefOf.Leathery)) continue;
                if (IsPreciousOrEndgameMaterial(def)) continue;

                float score = -def.BaseMarketValue * 10f + Math.Min(count, 500) * 0.01f;
                if (def == ThingDefOf.Cloth) score += 1000f;
                else if (def.stuffProps.canSuggestUseDefaultStuff) score += 50f;

                if (IsBetterByScore(score, count, def, bestScore, bestCount, best))
                {
                    best = def;
                    bestScore = score;
                    bestCount = count;
                }
            }

            return best;
        }

        private static readonly string[] StoneBlockDefNames =
        {
            "BlocksGranite",
            "BlocksLimestone",
            "BlocksSandstone",
            "BlocksSlate",
            "BlocksMarble"
        };

        public static string ResolveBestStoneBlockDefName(Map map, string preferredDefName = null)
        {
            Dictionary<ThingDef, int> counted = map?.resourceCounter?.AllCountedAmounts;
            if (counted == null || counted.Count == 0)
                return null;

            if (!string.IsNullOrEmpty(preferredDefName))
            {
                foreach (var kvp in counted)
                {
                    if (kvp.Value > 0 && kvp.Key != null && string.Equals(kvp.Key.defName, preferredDefName, StringComparison.Ordinal))
                        return kvp.Key.defName;
                }
            }

            ThingDef bestPreferred = null;
            float bestPreferredHp = -1f;
            int bestPreferredCount = -1;

            ThingDef bestFallback = null;
            float bestFallbackHp = -1f;
            int bestFallbackCount = -1;

            foreach (var kvp in counted)
            {
                ThingDef def = kvp.Key;
                int count = kvp.Value;
                if (count <= 0 || def == null || Array.IndexOf(StoneBlockDefNames, def.defName) < 0)
                    continue;

                float hp = GetStatFactor(def, StatDefOf.MaxHitPoints);
                if (count >= 150 && IsBetterByScore(hp, count, def, bestPreferredHp, bestPreferredCount, bestPreferred))
                {
                    bestPreferred = def;
                    bestPreferredHp = hp;
                    bestPreferredCount = count;
                }

                if (IsBetterByScore(hp, count, def, bestFallbackHp, bestFallbackCount, bestFallback))
                {
                    bestFallback = def;
                    bestFallbackHp = hp;
                    bestFallbackCount = count;
                }
            }

            return (bestPreferred ?? bestFallback)?.defName;
        }

        private static bool IsBetterByScore(float score, int count, ThingDef def, float bestScore, int bestCount, ThingDef best)
        {
            if (best == null) return true;
            if (score > bestScore) return true;
            if (score < bestScore) return false;
            if (count != bestCount) return count > bestCount;
            return string.CompareOrdinal(def.defName, best.defName) < 0;
        }

        private static float GetStatFactor(ThingDef stuff, StatDef stat)
        {
            return stuff.stuffProps?.statFactors != null
                ? stuff.stuffProps.statFactors.GetStatFactorFromList(stat)
                : 1f;
        }

        private static bool IsValidStuff(ThingDef stuff)
        {
            return stuff != null && stuff.IsStuff && stuff.stuffProps?.categories != null;
        }

        private static bool HasCategory(ThingDef stuff, StuffCategoryDef category)
        {
            return IsValidStuff(stuff) && category != null && stuff.stuffProps.categories.Contains(category);
        }

        private static bool AcceptsOnlyCategories(ThingDef bDef, StuffCategoryDef catA, StuffCategoryDef catB = null)
        {
            if (bDef?.stuffCategories == null || bDef.stuffCategories.Count == 0) return false;
            for (int i = 0; i < bDef.stuffCategories.Count; i++)
            {
                StuffCategoryDef cat = bDef.stuffCategories[i];
                if (cat != catA && (catB == null || cat != catB))
                    return false;
            }
            return true;
        }

        public static bool IsCompatibleStuff(ThingDef bDef, ThingDef stuff)
        {
            if (bDef?.stuffCategories == null || !IsValidStuff(stuff)) return false;
            List<StuffCategoryDef> stuffCats = stuff.stuffProps.categories;
            for (int i = 0; i < bDef.stuffCategories.Count; i++)
            {
                if (stuffCats.Contains(bDef.stuffCategories[i]))
                    return true;
            }
            return false;
        }
    }
}
