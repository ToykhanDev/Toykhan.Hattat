namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// A property of every code point in two stages: the code points are cut into blocks of 256, equal blocks are kept
/// once, and an index says which block each range of 256 code points uses. The value of a code point is
/// <c>Blocks[Index[codePoint >> 8] * 256 + (codePoint &amp; 0xFF)]</c>. Blocks are numbered in the order in which they first
/// occur, so the same values always give the same tables.
/// </summary>
internal sealed class TwoStageTable
{
    public const int BlockSize = 256;

    public const int BlockShift = 8;

    private TwoStageTable(ushort[] index, byte[] blocks)
    {
        Index = index;
        Blocks = blocks;
    }

    /// <summary>For each of the 0x1100 ranges of 256 code points, the number of the block that holds its values.</summary>
    public ushort[] Index { get; }

    /// <summary>The distinct blocks, one after the other, 256 values each.</summary>
    public byte[] Blocks { get; }

    public int BlockCount => Blocks.Length / BlockSize;

    public static TwoStageTable Build(string name, int[] values)
    {
        if (values.Length != UnicodeDataBuilder.CodePointCount)
        {
            throw GenerationException.CannotRun($"{name}: expected a value for each of the {UnicodeDataBuilder.CodePointCount} code points");
        }

        var index = new ushort[values.Length / BlockSize];
        var blocks = new List<byte>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        var key = new char[BlockSize];
        for (var block = 0; block < index.Length; block++)
        {
            for (var i = 0; i < BlockSize; i++)
            {
                var value = values[block * BlockSize + i];
                if (value is < 0 or > 255)
                {
                    throw GenerationException.CannotRun($"{name}: the value {value} of U+{block * BlockSize + i:X4} does not fit in a byte");
                }

                key[i] = (char)value;
            }

            var text = new string(key);
            if (!numbers.TryGetValue(text, out var number))
            {
                number = numbers.Count;
                numbers.Add(text, number);
                foreach (var value in key)
                {
                    blocks.Add((byte)value);
                }
            }

            index[block] = checked((ushort)number);
        }

        var table = new TwoStageTable(index, blocks.ToArray());

        // The table must give back every value it was made from.
        for (var codePoint = 0; codePoint < values.Length; codePoint++)
        {
            if (table.Get(codePoint) != values[codePoint])
            {
                throw GenerationException.CannotRun($"{name}: the table gives {table.Get(codePoint)} for U+{codePoint:X4}, not {values[codePoint]}");
            }
        }

        return table;
    }

    public int Get(int codePoint) => Blocks[(Index[codePoint >> BlockShift] << BlockShift) | (codePoint & (BlockSize - 1))];
}
