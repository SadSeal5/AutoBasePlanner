using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace AutoBasePlanner
{
    public class Dialog_CustomizeRoom : Window
    {
        private readonly RoomType roomType;
        private readonly Action onChanged;
        private RoomProfile fallbackProfile;
        private Vector2 scrollPosition;

        public override Vector2 InitialSize => new Vector2(500f, 520f);

        public Dialog_CustomizeRoom(RoomType roomType, Action onChanged = null)
        {
            this.roomType = roomType;
            this.onChanged = onChanged;
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
        }

        private RoomProfile ActiveProfile
        {
            get
            {
                if (AutoBasePlannerMod.Settings != null)
                    return AutoBasePlannerMod.Settings.GetOrCreateRoomProfile(roomType);

                return fallbackProfile ??= RoomProfileDefaults.CreateDefault(roomType);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            RoomProfile profile = ActiveProfile;
            float y = inRect.y;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 32f), "ABP_RoomDialog_Title".Translate(EnumLabels.GetRoomTypeLabel(roomType)));
            Text.Font = GameFont.Small;
            y += 38f;

            const float gap = 8f;
            float halfW = (inRect.width - gap) / 2f;
            Rect sizeRect = new Rect(inRect.x, y, halfW, 30f);
            Rect floorRect = new Rect(sizeRect.xMax + gap, y, halfW, 30f);

            if (Widgets.ButtonText(sizeRect, "ABP_HUD_RoomSize".Translate(EnumLabels.GetSizePresetLabel(profile.SizePreset))))
            {
                profile.SizePreset = (RoomSizePreset)(((int)profile.SizePreset + 1) % 3);
                NotifyChanged();
            }

            if (Widgets.ButtonText(floorRect, "ABP_HUD_RoomFloor".Translate(EnumLabels.GetFloorPolicyLabel(profile.FloorPolicy))))
            {
                profile.FloorPolicy = (RoomFloorPolicy)(((int)profile.FloorPolicy + 1) % 7);
                NotifyChanged();
            }

            y += 38f;

            bool includeWalls = profile.IncludeWalls;
            Widgets.CheckboxLabeled(new Rect(inRect.x, y, inRect.width, 28f), "ABP_RoomDialog_IncludeWalls".Translate(), ref includeWalls);
            if (includeWalls != profile.IncludeWalls)
            {
                profile.IncludeWalls = includeWalls;
                NotifyChanged();
            }

            y += 34f;
            Widgets.DrawLineHorizontal(inRect.x, y, inRect.width);
            y += 8f;

            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "ABP_RoomDialog_ModulesHeader".Translate());
            y += 28f;

            const float bottomBarH = 34f;
            float bottomBarY = inRect.yMax - bottomBarH;
            Rect listOutRect = new Rect(inRect.x, y, inRect.width, Mathf.Max(60f, bottomBarY - y - 10f));

            RoomDefinition def = RoomCatalog.Get(roomType);
            string[] modules = def.AllowedModules;
            int rows = (modules.Length + 1) / 2;
            const float rowStride = 32f;
            const float rowHeight = 28f;
            float viewHeight = rows * rowStride;
            float viewWidth = viewHeight > listOutRect.height ? listOutRect.width - 16f : listOutRect.width;
            Rect viewRect = new Rect(0f, 0f, viewWidth, viewHeight);

            Widgets.BeginScrollView(listOutRect, ref scrollPosition, viewRect);

            const float colGap = 12f;
            float colW = (viewRect.width - colGap) / 2f;

            for (int i = 0; i < modules.Length; i++)
            {
                string module = modules[i];
                int row = i / 2;
                int col = i % 2;

                Rect cellRect = new Rect(col * (colW + colGap), row * rowStride, colW, rowHeight);
                if (row % 2 == 1 && col == 0)
                    Widgets.DrawLightHighlight(new Rect(0f, row * rowStride, viewRect.width, rowHeight));

                bool wasEnabled = profile.HasModule(module);
                bool isEnabled = wasEnabled;
                Widgets.CheckboxLabeled(cellRect, EnumLabels.GetModuleLabel(module), ref isEnabled);
                if (isEnabled != wasEnabled)
                {
                    profile.SetModule(module, isEnabled);
                    NotifyChanged();
                }
            }

            Widgets.EndScrollView();

            Rect resetRect = new Rect(inRect.x, bottomBarY, 190f, bottomBarH);
            if (Widgets.ButtonText(resetRect, "ABP_RoomDialog_Reset".Translate()))
            {
                if (AutoBasePlannerMod.Settings != null)
                    AutoBasePlannerMod.Settings.ResetRoomProfile(roomType);
                else
                    fallbackProfile = RoomProfileDefaults.CreateDefault(roomType);

                AutoBasePlannerMod.Settings?.Write();
                onChanged?.Invoke();
                SoundDefOf.Click?.PlayOneShotOnCamera();
            }

            Rect closeRect = new Rect(inRect.xMax - 130f, bottomBarY, 130f, bottomBarH);
            if (Widgets.ButtonText(closeRect, "ABP_RoomDialog_Close".Translate()))
            {
                Close();
            }
        }

        private void NotifyChanged()
        {
            if (AutoBasePlannerMod.Settings != null)
            {
                AutoBasePlannerMod.Settings.MarkProfilesChanged();
                AutoBasePlannerMod.Settings.Write();
            }
            onChanged?.Invoke();
            SoundDefOf.Tick_Tiny?.PlayOneShotOnCamera();
        }
    }
}
