using System;
using System.Text;

namespace FarmLink.Starter;

/// <summary>A small QR code (version 3, 29 x 29, error correction L) for an address of up to 53 letters.</summary>
internal static class QrCode
{
    private const int Size = 29, DataLength = 55, CheckLength = 15;

    public static bool[,] Make(string text)
    {
        byte[] letters = Encoding.ASCII.GetBytes(text);
        if (letters.Length > DataLength - 2)
            throw new ArgumentException("The address is too long for this code.");

        StringBuilder bits = new("0100" + Convert.ToString(letters.Length, 2).PadLeft(8, '0')); // bytes, and how many
        foreach (byte letter in letters)
            bits.Append(Convert.ToString(letter, 2).PadLeft(8, '0'));
        bits.Append("0000");
        byte[] all = new byte[DataLength + CheckLength];
        for (int i = 0; i < DataLength; i++)
            all[i] = i * 8 < bits.Length ? Convert.ToByte(bits.ToString(i * 8, 8), 2) : (byte)((i - bits.Length / 8) % 2 == 0 ? 0xEC : 0x11);
        AddCheck(all);

        bool[,] dark = new bool[Size, Size], taken = new bool[Size, Size]; // [x, y]
        void Set(int x, int y, bool on) { dark[x, y] = on; taken[x, y] = true; }
        foreach ((int left, int top) in new[] { (0, 0), (Size - 7, 0), (0, Size - 7) }) // the three big squares
            for (int y = -1; y <= 7; y++)
                for (int x = -1; x <= 7; x++)
                    if (left + x is >= 0 and < Size && top + y is >= 0 and < Size)
                        Set(left + x, top + y, Math.Max(Math.Abs(x - 3), Math.Abs(y - 3)) is 3 or 0 or 1);
        const int Small = Size - 7; // the middle of the small one
        for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                Set(Small + x, Small + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
        for (int i = 8; i < Size - 8; i++)
        {
            Set(i, 6, i % 2 == 0);
            Set(6, i, i % 2 == 0);
        }
        const int Format = 0b111011111000100; // level L with mask 0
        for (int i = 0; i < 15; i++)
        {
            bool on = (Format >> i & 1) == 1;
            Set(8, i < 6 ? i : i < 8 ? i + 1 : Size - 15 + i, on);
            Set(i < 8 ? Size - 1 - i : i < 9 ? 7 : 14 - i, 8, on);
        }
        Set(8, Size - 8, true);

        int next = 0;
        for (int right = Size - 1; right > 0; right -= 2) // up and down in columns of two, from the right
        {
            if (right == 6)
                right = 5;
            for (int i = 0; i < Size; i++)
                for (int x = right; x > right - 2; x--)
                {
                    int y = (right + 1 & 2) == 0 ? Size - 1 - i : i;
                    if (taken[x, y])
                        continue;
                    bool on = next < all.Length * 8 && (all[next / 8] >> 7 - next % 8 & 1) == 1;
                    dark[x, y] = on ^ (x + y) % 2 == 0;
                    next++;
                }
        }
        return dark;
    }

    /// <summary>Reed-Solomon: the bytes that let a camera repair what it misread.</summary>
    private static void AddCheck(byte[] all)
    {
        byte[] divisor = new byte[CheckLength];
        divisor[CheckLength - 1] = 1;
        for (int i = 0, root = 1; i < CheckLength; i++, root = Times(root, 2))
            for (int j = 0; j < CheckLength; j++)
                divisor[j] = (byte)(Times(divisor[j], root) ^ (j + 1 < CheckLength ? divisor[j + 1] : 0));
        byte[] rest = new byte[CheckLength];
        for (int i = 0; i < DataLength; i++)
        {
            int factor = all[i] ^ rest[0];
            Array.Copy(rest, 1, rest, 0, CheckLength - 1);
            rest[CheckLength - 1] = 0;
            for (int j = 0; j < CheckLength; j++)
                rest[j] ^= (byte)Times(divisor[j], factor);
        }
        rest.CopyTo(all, DataLength);
    }

    private static int Times(int a, int b)
    {
        int product = 0;
        for (int i = 7; i >= 0; i--)
            product = product << 1 ^ (product >> 7) * 0x11D ^ (b >> i & 1) * a;
        return product;
    }
}
