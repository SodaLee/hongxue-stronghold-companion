// QuinCoach 0.7 · the two groups are alternatives, only the highlighted half is active.
namespace HongxueCompanion.Core.Services;

public enum SoloSide { None, Left, Right }

public static class SoloOpening
{
    // Solo has a central gap around 35% of the screen. Co-op uses a continuous row.
    public static bool Grouped(IReadOnlyList<CovenantBanState> core, int width)
    {
        if (width < 1 || core.Count is not (8 or 10)) return false;
        var xs = core.Select(c => c.X / width).Order().ToArray();
        return xs[core.Count / 2 - 1] is > .14 and < .29 && xs[core.Count / 2] is > .41 and < .56;
    }

    public static SoloSide Selection(IReadOnlyList<CovenantBanState> core, int width)
    {
        if (!Grouped(core, width)) return SoloSide.None;
        int left = core.Count(c => !c.IsBanned && c.X < width * .35);
        int right = core.Count(c => !c.IsBanned && c.X >= width * .35);
        return Vote(left, right, core.Count / 2);
    }

    private static SoloSide Vote(int left, int right, int half)
    {
        // At most one noisy disc per group. Reject a tie or an unfinished transition.
        int tolerance = half >= 4 ? 1 : 0;
        if (left >= half - tolerance && right <= tolerance) return SoloSide.Left;
        if (right >= half - tolerance && left <= tolerance) return SoloSide.Right;
        return SoloSide.None;
    }

    // Once both sets of names are known, switching requires only a visual check.
    // Use rows with a real middle gap. The lower row can stay visible after scrolling.
    public static SoloSide VisibleSide(BanScreenPixels pixels)
    {
        int left = 0, right = 0, half = 0;
        foreach (var row in BanIconGrid.Detect(pixels, .13, .68).GroupBy(s => s.Row))
        {
            var cells = row.OrderBy(s => s.CenterX).ToArray();
            if (cells.Length is not (4 or 6)) continue;
            int n = cells.Length / 2;
            if (cells[n-1].CenterX / pixels.Width is not (> .14 and < .29) ||
                cells[n].CenterX / pixels.Width is not (> .41 and < .56)) continue;
            half += n;
            left += cells.Take(n).Count(c => c.GreenFraction >= BanIconBrightness.BannedThreshold);
            right += cells.Skip(n).Count(c => c.GreenFraction >= BanIconBrightness.BannedThreshold);
        }
        return half is >= 2 and <= 5 ? Vote(left, right, half) : SoloSide.None;
    }

    public static CovenantBanState[] Select(IReadOnlyList<CovenantBanState> core, SoloSide side)
    {
        if (side == SoloSide.None) throw new ArgumentException("A visible group is required.", nameof(side));
        return core.OrderBy(c => c.X).Select((c, i) =>
            c with { IsBanned = (i < core.Count / 2) != (side == SoloSide.Left) }).ToArray();
    }

    // Season I: the 5+5 pool has 10+6 additional icons. The smaller 4+4 pool has one row.
    public static int RequiredAdditional(int coreCount) => coreCount switch { 10 => 16, 8 => 10, _ => 0 };

    public static BanCovenantReadResult Merge(BanCovenantReadResult top, BanCovenantReadResult lower)
    {
        int target = RequiredAdditional(top.Core.Count);
        var seen = top.Additional.Concat(lower.Additional).GroupBy(c => c.Name).ToArray();
        // A single frame may already have all labels. Otherwise require overlap with the
        // first screenshot or a shared core name, plus a complete set of unique labels.
        bool related = lower.Core.Any(c => top.Core.Any(t => t.Name == c.Name)) ||
            lower.Additional.Any(c => top.Additional.Any(t => t.Name == c.Name));
        bool complete = lower.SawAdditionalHeader && related && seen.Length == target &&
            lower.AdditionalSlots <= target && top.AdditionalSlots <= target &&
            seen.All(g => g.All(c => c.IsBanned == g.First().IsBanned));
        if (!complete) return lower with { NeedsScroll = true };
        return lower with
        {
            Additional = seen.Select(g => g.Last()).OrderBy(c => c.X).ToArray(),
            AdditionalSlots = target, UnnamedAdditional = [], HasIncompleteAdditionalRows = false,
            NeedsScroll = false
        };
    }
}
