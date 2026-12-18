using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace AutoBasePlanner
{
    public static class ModSettingsWindow
    {
        private const float NameWriteDebounceSeconds = 0.5f;
        private static string importBuffer = string.Empty;
        private static string statusMessage = string.Empty;
        private static bool statusIsError;
        private static Vector2 scrollPosition;
        private static bool pendingNameWrite;
        private static float lastNameEditTime;
        private static int lastDrawFrame = -1;

        public static void DoWindowContents(Rect inRect, AutoBasePlannerSettings settings, Action writeSettings)
        {
            if (settings == null)
                return;

            int currentFrame = RealTime.frameCount;
            if (lastDrawFrame >= 0 && (currentFrame < lastDrawFrame || currentFrame - lastDrawFrame > 2))
            {
                statusMessage = string.Empty;
                statusIsError = false;
            }
            lastDrawFrame = currentFrame;

            if (settings.CustomVariations == null)
                settings.CustomVariations = new List<SavedVariation>();

            Text.Font = GameFont.Small;
            float y = inRect.y;

            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "ABP_Settings_ImportTitle".Translate());
            y += 26f;

            const float importBtnW = 110f;
            const float pasteImportBtnW = 155f;
            const float gap = 6f;
            float fieldW = Mathf.Max(120f, inRect.width - importBtnW - pasteImportBtnW - (gap * 2f));

            Rect fieldRect = new Rect(inRect.x, y, fieldW, 30f);
            Rect importRect = new Rect(fieldRect.xMax + gap, y, importBtnW, 30f);
            Rect pasteImportRect = new Rect(importRect.xMax + gap, y, pasteImportBtnW, 30f);

            importBuffer = Widgets.TextField(fieldRect, importBuffer ?? string.Empty);

            if (Widgets.ButtonText(importRect, "ABP_Settings_Import".Translate()))
            {
                TryImportCode(importBuffer, settings, writeSettings);
            }

            if (Widgets.ButtonText(pasteImportRect, "ABP_Settings_PasteImport".Translate()))
            {
                string clip = GUIUtility.systemCopyBuffer ?? string.Empty;
                if (!TryImportCode(clip, settings, writeSettings) && clip.Length <= 2048)
                    importBuffer = clip;
            }

            y += 34f;

            if (!string.IsNullOrEmpty(statusMessage))
            {
                const float clearBtnW = 24f;
                const float statusGap = 6f;
                float msgW = Mathf.Max(80f, inRect.width - clearBtnW - statusGap);
                float statusH = Mathf.Max(24f, Text.CalcHeight(statusMessage, msgW));

                Color prevColor = GUI.color;
                GUI.color = statusIsError ? Color.red : new Color(0.45f, 0.9f, 0.45f);
                Widgets.Label(new Rect(inRect.x, y, msgW, statusH), statusMessage);
                GUI.color = prevColor;

                if (Widgets.ButtonText(new Rect(inRect.x + msgW + statusGap, y, clearBtnW, 24f), "X"))
                {
                    statusMessage = string.Empty;
                    statusIsError = false;
                    SoundDefOf.Click?.PlayOneShotOnCamera();
                }

                y += statusH + 4f;
            }
            else
            {
                y += 26f;
            }

            Widgets.DrawLineHorizontal(inRect.x, y, inRect.width);
            y += 6f;

            bool useVfe = settings.UseVanillaExpandedFurniture;
            Widgets.CheckboxLabeled(new Rect(inRect.x, y, inRect.width, 26f), "ABP_Settings_UseVFE".Translate(), ref useVfe);
            if (useVfe != settings.UseVanillaExpandedFurniture)
            {
                settings.UseVanillaExpandedFurniture = useVfe;
                settings.MarkProfilesChanged();
                pendingNameWrite = false;
                writeSettings?.Invoke();
                SoundDefOf.Tick_Tiny?.PlayOneShotOnCamera();
            }
            y += 28f;

            List<string> detectedModules = ModCompatVFE.GetDetectedModuleNames();
            string modulesSummary = detectedModules.Count > 0
                ? string.Join(", ", detectedModules)
                : "ABP_Settings_DetectedVFENone".Translate().Resolve();
            string detectedText = "ABP_Settings_DetectedVFE".Translate(modulesSummary);
            float detectedHeight = Mathf.Max(22f, Text.CalcHeight(detectedText, inRect.width));
            Color prevModColor = GUI.color;
            GUI.color = detectedModules.Count > 0 ? new Color(0.65f, 0.9f, 0.65f) : Color.gray;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, detectedHeight), detectedText);
            GUI.color = prevModColor;
            y += detectedHeight + 6f;

            Widgets.DrawLineHorizontal(inRect.x, y, inRect.width);
            y += 6f;

            List<SavedVariation> variations = settings.CustomVariations;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "ABP_Settings_SavedListTitle".Translate(variations.Count));
            y += 28f;

            Rect listOutRect = new Rect(inRect.x, y, inRect.width, Mathf.Max(60f, inRect.yMax - y));
            if (variations.Count == 0)
            {
                Color prevColor = GUI.color;
                GUI.color = Color.gray;
                Widgets.Label(listOutRect, "ABP_Settings_EmptyList".Translate());
                GUI.color = prevColor;
                return;
            }

            const float rowHeight = 32f;
            const float rowStride = 38f;
            Rect viewRect = new Rect(0f, 0f, listOutRect.width - 16f, variations.Count * rowStride);

            bool dirty = false;
            int removeIndex = -1;

            Widgets.BeginScrollView(listOutRect, ref scrollPosition, viewRect);

            const float tierW = 90f;
            const float roomTagW = 145f;
            const float countW = 80f;
            const float copyW = 110f;
            const float deleteW = 70f;
            const float colGap = 6f;
            float fixedTotal = tierW + roomTagW + countW + copyW + deleteW + (colGap * 5f);
            float nameW = Mathf.Max(120f, viewRect.width - fixedTotal);

            for (int i = 0; i < variations.Count; i++)
            {
                SavedVariation v = variations[i];
                if (v == null)
                    continue;

                float rowY = i * rowStride;
                if (i % 2 == 1)
                    Widgets.DrawLightHighlight(new Rect(0f, rowY, viewRect.width, rowHeight));

                float x = 0f;
                Rect nameRect = new Rect(x, rowY, nameW, rowHeight);
                x += nameW + colGap;

                Rect tierRect = new Rect(x, rowY, tierW, rowHeight);
                x += tierW + colGap;

                Rect roomTagRect = new Rect(x, rowY, roomTagW, rowHeight);
                x += roomTagW + colGap;

                Rect countRect = new Rect(x, rowY, countW, rowHeight);
                x += countW + colGap;

                Rect copyRect = new Rect(x, rowY, copyW, rowHeight);
                x += copyW + colGap;

                Rect deleteRect = new Rect(x, rowY, deleteW, rowHeight);

                string currentName = v.Name ?? string.Empty;
                string editedName = Widgets.TextField(nameRect, currentName);
                if (editedName.Length > VariationCodec.MaxNameLength)
                    editedName = editedName.Substring(0, VariationCodec.MaxNameLength);
                if (!string.Equals(editedName, currentName, StringComparison.Ordinal))
                {
                    v.Name = editedName;
                    settings.MarkProfilesChanged();
                    pendingNameWrite = true;
                    lastNameEditTime = Time.realtimeSinceStartup;
                }

                if (Widgets.ButtonText(tierRect, EnumLabels.GetTierLabel(v.Tier)))
                {
                    v.Tier = (BaseTier)(((int)v.Tier % 3) + 1);
                    dirty = true;
                    SoundDefOf.Tick_Tiny?.PlayOneShotOnCamera();
                }

                string tagLabel = v.HasRoomTag
                    ? EnumLabels.GetRoomTypeLabel(v.RoomTag)
                    : "ABP_Settings_RoomTagNone".Translate().Resolve();
                if (Widgets.ButtonText(roomTagRect, tagLabel))
                {
                    v.RoomTag = RoomCatalog.CycleRoomTag(ref v.HasRoomTag, v.RoomTag);
                    dirty = true;
                    SoundDefOf.Tick_Tiny?.PlayOneShotOnCamera();
                }

                TextAnchor prevAnchor = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(countRect, "ABP_Settings_CellCount".Translate(v.Cells?.Count ?? 0));
                Text.Anchor = prevAnchor;

                if (Widgets.ButtonText(copyRect, "ABP_Settings_CopyCode".Translate()))
                {
                    if (pendingNameWrite)
                    {
                        pendingNameWrite = false;
                        writeSettings?.Invoke();
                    }
                    string encoded = VariationCodec.Encode(v);
                    if (string.IsNullOrEmpty(encoded))
                    {
                        SetStatus("ABP_Codec_ErrTooLarge".Translate(), true);
                        SoundDefOf.ClickReject?.PlayOneShotOnCamera();
                    }
                    else
                    {
                        GUIUtility.systemCopyBuffer = encoded;
                        SetStatus("ABP_Settings_Copied".Translate(v.Name ?? string.Empty), false);
                        SoundDefOf.Tick_High?.PlayOneShotOnCamera();
                    }
                }

                if (Widgets.ButtonText(deleteRect, "ABP_Settings_Delete".Translate()))
                {
                    removeIndex = i;
                    SoundDefOf.Click?.PlayOneShotOnCamera();
                }
            }

            Widgets.EndScrollView();

            if (removeIndex >= 0)
            {
                string removedName = variations[removeIndex]?.Name ?? string.Empty;
                variations.RemoveAt(removeIndex);
                dirty = true;
                SetStatus("ABP_Settings_Deleted".Translate(removedName), false);
            }

            if (dirty)
            {
                settings.MarkProfilesChanged();
                pendingNameWrite = false;
                writeSettings?.Invoke();
            }
            else if (pendingNameWrite && Time.realtimeSinceStartup - lastNameEditTime >= NameWriteDebounceSeconds)
            {
                pendingNameWrite = false;
                writeSettings?.Invoke();
            }
        }

        private static bool TryImportCode(string rawCode, AutoBasePlannerSettings settings, Action writeSettings)
        {
            if (VariationCodec.TryDecode(rawCode, out SavedVariation decoded, out string error))
            {
                settings.CustomVariations.Add(decoded);
                settings.MarkProfilesChanged();
                pendingNameWrite = false;
                writeSettings?.Invoke();
                importBuffer = string.Empty;
                SetStatus("ABP_Settings_ImportSuccess".Translate(decoded.Name, decoded.Cells?.Count ?? 0), false);
                SoundDefOf.Tick_High?.PlayOneShotOnCamera();
                return true;
            }

            SetStatus("ABP_Settings_ImportError".Translate(error ?? string.Empty), true);
            SoundDefOf.ClickReject?.PlayOneShotOnCamera();
            return false;
        }

        private static void SetStatus(string message, bool isError)
        {
            statusMessage = message;
            statusIsError = isError;
        }
    }
}
