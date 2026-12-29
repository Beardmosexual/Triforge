using System;
using System.IO;

namespace Triforge.RomData;

/// <summary>
/// An IPS patch: how a hack of the game is given (the player's own ROM, the patch beside it). "PATCH", then records
/// (where: 3 bytes, how many: 2, high byte first, then the bytes; a count of 0: a run, its length 2 bytes and its
/// byte), then "EOF" (and maybe the length the file is cut to).
/// </summary>
public static class Ips
{
    /// <summary>The file is an IPS patch ("PATCH" at its start).</summary>
    public static bool Is(ReadOnlySpan<byte> file) => file.StartsWith("PATCH"u8);

    public static byte[] Apply(byte[] rom, byte[] patch)
    {
        if (patch.Length < 8 || !Is(patch))
            throw new InvalidDataException("This is not an IPS patch.");
        byte[] r = (byte[])rom.Clone();
        int p = 5;
        int Next(int n)
        {
            if (p + n > patch.Length)
                throw new InvalidDataException("The IPS patch ends too early.");
            int v = 0;
            for (; n > 0; n--)
                v = v << 8 | patch[p++];
            return v;
        }
        while (true)
        {
            int at = Next(3);
            if (at == 0x454f46)   // "EOF"
                break;
            int count = Next(2);
            bool run = count == 0;
            int fill = 0;
            if (run)
            {
                count = Next(2);
                fill = Next(1);
            }
            else if (p + count > patch.Length)
                throw new InvalidDataException("The IPS patch ends too early.");
            if (at + count > r.Length)
                Array.Resize(ref r, at + count);
            if (run)
                r.AsSpan(at, count).Fill((byte)fill);
            else
            {
                patch.AsSpan(p, count).CopyTo(r.AsSpan(at));
                p += count;
            }
        }
        if (patch.Length - p == 3)
            Array.Resize(ref r, Next(3));
        return r;
    }
}
