using System.Text;

namespace ICQ6Telegram.Config;

/// <summary>
/// Pure C# Byte-mode QR Code encoder (versions 1..10, ECC Level L) outputting crisp SVG for Telegram QR login.
/// </summary>
public static class QrSvgEncoder
{
    private static readonly int[] DataCap = [0, 19, 34, 55, 80, 108, 136, 156, 194, 232, 274];
    private static readonly int[] EcCount = [0, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18];
    private static readonly int[] Blocks  = [0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4];
    private static readonly int[][] AlignCoords =
    [
        [], [], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34],
        [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]
    ];

    private static readonly byte[] GfExp = new byte[512];
    private static readonly byte[] GfLog = new byte[256];

    static QrSvgEncoder()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            GfExp[i] = (byte)x;
            GfLog[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++)
            GfExp[i] = GfExp[i - 255];
    }

    private static byte GfMul(byte a, byte b) => (a == 0 || b == 0) ? (byte)0 : GfExp[GfLog[a] + GfLog[b]];

    private static byte[] RsGen(int deg)
    {
        var g = new byte[] { 1 };
        for (int i = 0; i < deg; i++)
        {
            var next = new byte[g.Length + 1];
            byte factor = GfExp[i];
            for (int j = 0; j < g.Length; j++)
            {
                next[j] ^= g[j];
                next[j + 1] ^= GfMul(g[j], factor);
            }
            g = next;
        }
        return g;
    }

    private static byte[] RsRemainder(byte[] data, int ecLen)
    {
        var gen = RsGen(ecLen);
        var buf = new byte[data.Length + ecLen];
        Array.Copy(data, buf, data.Length);
        for (int i = 0; i < data.Length; i++)
        {
            byte c = buf[i];
            if (c == 0) continue;
            for (int j = 0; j < gen.Length; j++)
                buf[i + j] ^= GfMul(gen[j], c);
        }
        var ec = new byte[ecLen];
        Array.Copy(buf, data.Length, ec, 0, ecLen);
        return ec;
    }

    public static bool[,] EncodeMatrix(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        int ver = 0;
        for (int v = 1; v <= 10; v++)
        {
            int hdrBytes = v >= 10 ? 3 : 2;
            if (payload.Length + hdrBytes <= DataCap[v])
            {
                ver = v;
                break;
            }
        }
        if (ver == 0)
            throw new ArgumentException("QR payload exceeds version 10 capacity.");

        int dataTotal = DataCap[ver];
        int ecPerBlk = EcCount[ver];
        int nBlocks = Blocks[ver];

        var bits = new List<int>(dataTotal * 8);
        void PushBits(int val, int len)
        {
            for (int b = len - 1; b >= 0; b--)
                bits.Add((val >> b) & 1);
        }

        PushBits(0b0100, 4);
        PushBits(payload.Length, ver >= 10 ? 16 : 8);
        foreach (byte ch in payload)
            PushBits(ch, 8);
        int remBits = Math.Min(4, dataTotal * 8 - bits.Count);
        for (int i = 0; i < remBits; i++) bits.Add(0);
        while (bits.Count % 8 != 0) bits.Add(0);

        var codewords = new List<byte>(dataTotal);
        for (int i = 0; i < bits.Count; i += 8)
        {
            int val = 0;
            for (int j = 0; j < 8; j++) val = (val << 1) | bits[i + j];
            codewords.Add((byte)val);
        }
        byte[] pads = [0xEC, 0x11];
        int pIdx = 0;
        while (codewords.Count < dataTotal)
            codewords.Add(pads[pIdx++ & 1]);

        int shortLen = dataTotal / nBlocks;
        int extra = dataTotal % nBlocks;
        int pos = 0;
        var dBlocks = new byte[nBlocks][];
        var eBlocks = new byte[nBlocks][];
        for (int b = 0; b < nBlocks; b++)
        {
            int blen = shortLen + (b >= nBlocks - extra ? 1 : 0);
            dBlocks[b] = codewords.GetRange(pos, blen).ToArray();
            eBlocks[b] = RsRemainder(dBlocks[b], ecPerBlk);
            pos += blen;
        }

        var interleaved = new List<byte>(dataTotal + nBlocks * ecPerBlk);
        int maxDLen = shortLen + (extra > 0 ? 1 : 0);
        for (int i = 0; i < maxDLen; i++)
            for (int b = 0; b < nBlocks; b++)
                if (i < dBlocks[b].Length) interleaved.Add(dBlocks[b][i]);
        for (int i = 0; i < ecPerBlk; i++)
            for (int b = 0; b < nBlocks; b++)
                interleaved.Add(eBlocks[b][i]);

        int size = ver * 4 + 17;
        var mat = new bool[size, size];
        var isFn = new bool[size, size];

        void SetFn(int r, int c, bool dark)
        {
            if (r >= 0 && r < size && c >= 0 && c < size)
            {
                mat[r, c] = dark;
                isFn[r, c] = true;
            }
        }

        void DrawFinder(int r0, int c0)
        {
            for (int dr = -1; dr <= 7; dr++)
                for (int dc = -1; dc <= 7; dc++)
                {
                    int rr = r0 + dr, cc = c0 + dc;
                    if (rr < 0 || rr >= size || cc < 0 || cc >= size) continue;
                    bool border = dr == -1 || dr == 7 || dc == -1 || dc == 7;
                    bool ring = dr == 0 || dr == 6 || dc == 0 || dc == 6;
                    bool center = dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4;
                    SetFn(rr, cc, !border && (ring || center));
                }
        }

        DrawFinder(0, 0);
        DrawFinder(0, size - 7);
        DrawFinder(size - 7, 0);

        var coords = AlignCoords[ver];
        foreach (int r in coords)
            foreach (int c in coords)
            {
                if (isFn[r, c]) continue;
                for (int dr = -2; dr <= 2; dr++)
                    for (int dc = -2; dc <= 2; dc++)
                        SetFn(r + dr, c + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
            }

        for (int i = 8; i < size - 8; i++)
        {
            if (!isFn[6, i]) SetFn(6, i, (i & 1) == 0);
            if (!isFn[i, 6]) SetFn(i, 6, (i & 1) == 0);
        }
        SetFn(4 * ver + 9, 8, true);

        for (int i = 0; i < 9; i++)
        {
            isFn[8, i] = true;
            isFn[i, 8] = true;
        }
        for (int i = size - 8; i < size; i++)
        {
            isFn[8, i] = true;
            isFn[i, 8] = true;
        }

        // Write version info for ver >= 7
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int verBits = (ver << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((verBits >> i) & 1) == 1;
                int a = size - 11 + i % 3;
                int b = i / 3;
                SetFn(a, b, bit);
                SetFn(b, a, bit);
            }
        }

        int bitIdx = 0;
        int totalBits = interleaved.Count * 8;
        int dir = -1;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < size; step++)
            {
                int r = dir < 0 ? size - 1 - step : step;
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j;
                    if (isFn[r, c]) continue;
                    bool bit = false;
                    if (bitIdx < totalBits)
                    {
                        bit = ((interleaved[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) == 1;
                        bitIdx++;
                    }
                    if (((r + c) & 1) == 0) bit = !bit;
                    mat[r, c] = bit;
                }
            }
            dir = -dir;
        }

        // ECC L (01) + mask 0 (000) -> BCH(15,5)
        int fmt = 0b01000 ^ 0;
        int fRem = fmt;
        for (int i = 0; i < 10; i++) fRem = (fRem << 1) ^ ((fRem >> 9) * 0x537);
        int fmtBits = ((fmt << 10) | fRem) ^ 0x5412;
        for (int i = 0; i < 15; i++)
        {
            bool dark = ((fmtBits >> i) & 1) == 1;
            // Copy 1 (around top-left finder): LSB (i=0) at (0,8) .. MSB (i=14) at (8,0)
            if (i < 6) mat[i, 8] = dark;
            else if (i == 6) mat[7, 8] = dark;
            else if (i == 7) mat[8, 8] = dark;
            else if (i == 8) mat[8, 7] = dark;
            else mat[8, 14 - i] = dark;

            // Copy 2 (top-right horizontal & bottom-left vertical): LSB (i=0) at (8,size-1) .. MSB (i=14) at (size-1,8)
            if (i < 8) mat[8, size - 1 - i] = dark;
            else mat[size - 15 + i, 8] = dark;
        }
        return mat;
    }

    public static string RenderSvg(string text)
    {
        var mat = EncodeMatrix(text);
        int n = mat.GetLength(0);
        int quiet = 4;
        int total = n + quiet * 2;
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total} {total}\" shape-rendering=\"crispEdges\">");
        sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/>");
        sb.Append("<path fill=\"#000000\" d=\"");
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                if (mat[r, c])
                    sb.Append($"M{c + quiet},{r + quiet}h1v1h-1z");
            }
        }
        sb.Append("\"/></svg>");
        return sb.ToString();
    }
}
