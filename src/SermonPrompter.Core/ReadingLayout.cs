namespace SermonPrompter.Core;

/// <summary>A place in the text that stays meaningful when font size or window size changes.</summary>
public readonly record struct ReadingAnchor(int Block, double Fraction);

/// <summary>Maps vertical positions to blocks and word counts.</summary>
public sealed class ReadingLayout(IReadOnlyList<(double Top, double Height, int Words)> blocks)
{
    public ReadingAnchor AnchorAt(double y)
    {
        if (blocks.Count == 0) return default;
        int low = 0, high = blocks.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (blocks[middle].Top <= y) low = middle; else high = middle - 1;
        }
        var (top, height, _) = blocks[low];
        return new(low, height <= 0 ? 0 : Math.Clamp((y - top) / height, 0, 1));
    }

    public double PositionOf(ReadingAnchor anchor)
    {
        if (blocks.Count == 0) return 0;
        var (top, height, _) = blocks[Math.Clamp(anchor.Block, 0, blocks.Count - 1)];
        return top + height * Math.Clamp(anchor.Fraction, 0, 1);
    }

    /// <summary>Share of the sermon's words above y, 0 to 1.</summary>
    public double FractionAt(double y)
    {
        double total = blocks.Sum(b => b.Words);
        if (total == 0) return 0;
        var anchor = AnchorAt(y);
        double above = blocks.Take(anchor.Block).Sum(b => b.Words) + blocks[anchor.Block].Words * anchor.Fraction;
        return above / total;
    }
}
