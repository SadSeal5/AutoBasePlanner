using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Verse;

namespace AutoBasePlanner
{
    public static class VariationCodec
    {
        public const string Prefix = "ABP1:";
        public const int MaxDecodedBytes = 2 * 1024 * 1024;
        public const int MaxCellCount = 25000;
        public const int MaxNameLength = 128;
        public const int MinOffset = -512;
        public const int MaxOffset = 512;
        private const string PayloadVersion = "V1";
        private const int MaxBase64Length = 4 * 1024 * 1024;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static string Encode(SavedVariation variation)
        {
            if (variation == null)
                throw new ArgumentNullException(nameof(variation));

            List<BlueprintCell> sourceCells = variation.Cells;
            List<BlueprintCell> validCells = new List<BlueprintCell>(sourceCells != null ? sourceCells.Count : 0);
            if (sourceCells != null)
            {
                for (int i = 0; i < sourceCells.Count; i++)
                {
                    if (sourceCells[i] != null)
                        validCells.Add(sourceCells[i]);
                }
            }

            StringBuilder sb = new StringBuilder(64 + validCells.Count * 32);
            string name = string.IsNullOrEmpty(variation.Name) ? "Custom Variation" : variation.Name;
            if (name.Length > MaxNameLength)
                name = name.Substring(0, MaxNameLength);
            sb.Append(PayloadVersion)
              .Append('\t').Append(EncodeField(name))
              .Append('\t').Append(((int)variation.Tier).ToString(CultureInfo.InvariantCulture))
              .Append('\t').Append(((int)variation.Style).ToString(CultureInfo.InvariantCulture))
              .Append('\t').Append(validCells.Count.ToString(CultureInfo.InvariantCulture));
            if (variation.HasRoomTag)
                sb.Append('\t').Append(variation.RoomTag.ToString());

            for (int i = 0; i < validCells.Count; i++)
            {
                BlueprintCell cell = validCells[i];
                int rot = ((cell.RotationInt % 4) + 4) % 4;
                sb.Append('\n')
                  .Append(cell.Offset.x.ToString(CultureInfo.InvariantCulture))
                  .Append('\t').Append(cell.Offset.z.ToString(CultureInfo.InvariantCulture))
                  .Append('\t').Append(EncodeField(cell.BuildingDefName))
                  .Append('\t').Append(rot.ToString(CultureInfo.InvariantCulture))
                  .Append('\t').Append(cell.IsMineDesignation ? '1' : '0')
                  .Append('\t').Append(EncodeField(cell.StuffDefName))
                  .Append('\t').Append(EncodeField(cell.TerrainDefName));
            }

            byte[] payloadBytes = StrictUtf8.GetBytes(sb.ToString());
            if (payloadBytes.Length > MaxDecodedBytes)
                return string.Empty;

            using (MemoryStream compressedStream = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(compressedStream, CompressionLevel.Optimal, true))
                {
                    gzip.Write(payloadBytes, 0, payloadBytes.Length);
                }
                return Prefix + Convert.ToBase64String(compressedStream.ToArray());
            }
        }

        public static bool TryDecode(string input, out SavedVariation variation, out string error)
        {
            variation = null;
            error = null;

            if (string.IsNullOrWhiteSpace(input))
            {
                error = "ABP_Codec_ErrEmpty".Translate();
                return false;
            }

            string trimmed = input.Trim();
            if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal))
            {
                error = "ABP_Codec_ErrPrefix".Translate();
                return false;
            }

            string base64Part = trimmed.Substring(Prefix.Length).Trim();
            if (base64Part.Length == 0 || base64Part.Length > MaxBase64Length)
            {
                error = base64Part.Length == 0
                    ? "ABP_Codec_ErrBase64".Translate()
                    : "ABP_Codec_ErrTooLarge".Translate();
                return false;
            }

            byte[] compressedBytes;
            try
            {
                compressedBytes = Convert.FromBase64String(base64Part);
            }
            catch (FormatException)
            {
                error = "ABP_Codec_ErrBase64".Translate();
                return false;
            }

            if (compressedBytes.Length == 0)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            byte[] decodedBytes;
            try
            {
                using (MemoryStream inStream = new MemoryStream(compressedBytes))
                using (GZipStream gzip = new GZipStream(inStream, CompressionMode.Decompress))
                using (MemoryStream outStream = new MemoryStream())
                {
                    byte[] buffer = new byte[8192];
                    int totalRead = 0;
                    while (true)
                    {
                        int maxToRead = Math.Min(buffer.Length, (MaxDecodedBytes + 1) - totalRead);
                        int read = gzip.Read(buffer, 0, maxToRead);
                        if (read <= 0)
                            break;

                        totalRead += read;
                        if (totalRead > MaxDecodedBytes)
                        {
                            error = "ABP_Codec_ErrTooLarge".Translate();
                            return false;
                        }

                        outStream.Write(buffer, 0, read);
                    }

                    decodedBytes = outStream.ToArray();
                }
            }
            catch (Exception)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            string payloadText;
            try
            {
                payloadText = StrictUtf8.GetString(decodedBytes);
            }
            catch (DecoderFallbackException)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            return TryParsePayload(payloadText, out variation, out error);
        }

        private static bool TryParsePayload(string payloadText, out SavedVariation variation, out string error)
        {
            variation = null;
            error = null;

            if (string.IsNullOrEmpty(payloadText))
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            int firstNewline = payloadText.IndexOf('\n');
            int headerLength = firstNewline >= 0 ? firstNewline : payloadText.Length;
            if (headerLength == 0 || headerLength > 2048)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            string headerLine = firstNewline >= 0 ? payloadText.Substring(0, firstNewline) : payloadText;
            string[] headerParts = TrimTrailingCarriageReturn(headerLine).Split('\t');
            if ((headerParts.Length != 5 && headerParts.Length != 6) ||
                !string.Equals(headerParts[0], PayloadVersion, StringComparison.Ordinal))
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            if (!TryDecodeField(headerParts[1], out string name) ||
                !int.TryParse(headerParts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tierInt) ||
                !Enum.IsDefined(typeof(BaseTier), tierInt) ||
                !int.TryParse(headerParts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int styleInt) ||
                !Enum.IsDefined(typeof(BaseStyle), styleInt) ||
                !int.TryParse(headerParts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cellCount) ||
                cellCount <= 0)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            bool hasRoomTag = false;
            RoomType roomTag = RoomType.DiningRoom;
            if (headerParts.Length == 6 && !string.IsNullOrEmpty(headerParts[5]))
            {
                if (!Enum.TryParse(headerParts[5], false, out roomTag) || !Enum.IsDefined(typeof(RoomType), roomTag))
                {
                    error = "ABP_Codec_ErrCorrupt".Translate();
                    return false;
                }
                hasRoomTag = true;
            }

            if (cellCount > MaxCellCount)
            {
                error = "ABP_Codec_ErrTooManyCells".Translate();
                return false;
            }

            int newlineCount = 0;
            if (firstNewline >= 0)
            {
                for (int i = firstNewline; i < payloadText.Length; i++)
                {
                    if (payloadText[i] == '\n')
                    {
                        newlineCount++;
                        if (newlineCount > MaxCellCount + 5)
                        {
                            error = "ABP_Codec_ErrCorrupt".Translate();
                            return false;
                        }
                    }
                }
            }

            if (newlineCount != cellCount)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            string[] lines = payloadText.Split('\n');
            if (lines.Length != cellCount + 1)
            {
                error = "ABP_Codec_ErrCorrupt".Translate();
                return false;
            }

            List<BlueprintCell> cells = new List<BlueprintCell>(cellCount);
            for (int i = 1; i <= cellCount; i++)
            {
                string[] parts = TrimTrailingCarriageReturn(lines[i]).Split('\t');
                if (parts.Length != 7)
                {
                    error = "ABP_Codec_ErrCorrupt".Translate();
                    return false;
                }

                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int offsetX) ||
                    offsetX < MinOffset || offsetX > MaxOffset ||
                    !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int offsetZ) ||
                    offsetZ < MinOffset || offsetZ > MaxOffset ||
                    !TryDecodeField(parts[2], out string buildingDefName) ||
                    !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rotInt) ||
                    rotInt < 0 || rotInt > 3 ||
                    !TryParseMineFlag(parts[4], out bool isMine) ||
                    !TryDecodeField(parts[5], out string stuffDefName) ||
                    !TryDecodeField(parts[6], out string terrainDefName))
                {
                    error = "ABP_Codec_ErrCorrupt".Translate();
                    return false;
                }

                cells.Add(new BlueprintCell(
                    new IntVec3(offsetX, 0, offsetZ),
                    buildingDefName,
                    new Rot4(rotInt),
                    isMine,
                    stuffDefName,
                    terrainDefName));
            }

            string resolvedName = string.IsNullOrEmpty(name) ? "Custom Variation" : name;
            if (resolvedName.Length > MaxNameLength)
                resolvedName = resolvedName.Substring(0, MaxNameLength);

            variation = new SavedVariation
            {
                Name = resolvedName,
                Tier = (BaseTier)tierInt,
                Style = (BaseStyle)styleInt,
                RoomTag = roomTag,
                HasRoomTag = hasRoomTag,
                Cells = cells
            };
            return true;
        }

        private static string TrimTrailingCarriageReturn(string line)
        {
            return line.Length > 0 && line[line.Length - 1] == '\r'
                ? line.Substring(0, line.Length - 1)
                : line;
        }

        private static bool TryParseMineFlag(string raw, out bool isMine)
        {
            if (string.Equals(raw, "1", StringComparison.Ordinal))
            {
                isMine = true;
                return true;
            }
            if (string.Equals(raw, "0", StringComparison.Ordinal))
            {
                isMine = false;
                return true;
            }
            isMine = false;
            return false;
        }

        private static string EncodeField(string value)
        {
            if (value == null)
                return string.Empty;

            StringBuilder sb = new StringBuilder(value.Length + 1);
            sb.Append(':');
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    default:
                        sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        private static bool TryDecodeField(string raw, out string value)
        {
            if (raw.Length == 0)
            {
                value = null;
                return true;
            }

            if (raw[0] != ':')
            {
                value = null;
                return false;
            }

            StringBuilder sb = new StringBuilder(raw.Length - 1);
            for (int i = 1; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '\\')
                {
                    if (i + 1 >= raw.Length)
                    {
                        value = null;
                        return false;
                    }

                    char esc = raw[++i];
                    switch (esc)
                    {
                        case '\\':
                            sb.Append('\\');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        default:
                            value = null;
                            return false;
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }

            value = sb.ToString();
            return true;
        }
    }
}
