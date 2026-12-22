using System;

namespace DoiSach.AddIn
{
    /// <summary>Tính MinSize + SplitterDistance hợp lệ cho SplitContainer (không phụ thuộc WinForms để test được).</summary>
    static class SplitLayout
    {
        /// <summary>Trả (min1, min2, distance) luôn thỏa: min1 &lt;= distance &lt;= width - splitter - min2.</summary>
        public static (int Min1, int Min2, int Distance) Compute(int width, int splitterWidth, int wantMin, double ratio = 0.5)
        {
            if (splitterWidth < 0) splitterWidth = 0;
            int usable = Math.Max(0, width - splitterWidth);
            int min = Math.Max(0, Math.Min(wantMin, usable / 3));
            int lo = min, hi = Math.Max(lo, usable - min);
            int dist = (int)Math.Round(usable * ratio);
            if (dist < lo) dist = lo;
            if (dist > hi) dist = hi;
            return (min, min, dist);
        }
    }
}
