using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Triforge.Launcher.Model;

/// <summary>Decodes the small tagged-name subset that the launcher can display without the ROM's private glyph map.</summary>
internal static class ChineseLauncherSaveName
{
    public static string ReadNameFromMetadata(string namesFile, int slot)
    {
        if (slot is < 1 or > 3 || !File.Exists(namesFile))
            return null;
        try
        {
            foreach (string line in File.ReadLines(namesFile))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3 || !int.TryParse(parts[0], out int foundSlot) || foundSlot != slot || parts[1] != "zh")
                    continue;
                var name = new StringBuilder(4);
                foreach (string value in parts[2].Split(','))
                {
                    if (!int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codePoint) ||
                        codePoint < 0 || codePoint > 0x10ffff || codePoint is >= 0xd800 and <= 0xdfff)
                        return null;
                    name.Append(char.ConvertFromUtf32(codePoint));
                }
                string result = name.ToString().TrimEnd();
                return result.Length > 0 ? result : null;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public static string ReadTaggedName(byte[] sram, int slotOffset)
    {
        int offset = slotOffset + 0x3d9;
        bool tagged = false;
        for (int i = 0; i < 4; i++)
            tagged |= (sram[offset + i * 2 + 1] & 0xc0) != 0;
        if (!tagged)
            return null;

        var name = new StringBuilder(4);
        for (int i = 0; i < 4; i++)
        {
            int at = offset + i * 2;
            int code = sram[at] | sram[at + 1] << 8;
            if (code == 0x188)
                continue;
            if ((code & 0xff80) == 0x4000)
                name.Append((char)(code & 0x7f));
            else if (code == 0x8241)
                name.Append('林');
            else if (code == 0x806c)
                name.Append('克');
            else
                return string.Empty;
        }
        return name.ToString();
    }
}
