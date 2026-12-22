using DoiSach.AddIn;
using Xunit;

namespace DoiSach.Tests
{
    public class SplitLayoutTests
    {
        [Theory]
        [InlineData(150, 4)]   // bề rộng mặc định của SplitContainer lúc mới tạo (gây lỗi 1.0.5)
        [InlineData(0, 4)]
        [InlineData(500, 4)]
        [InlineData(620, 4)]
        [InlineData(1000, 4)]
        [InlineData(1900, 4)]
        public void Distance_luon_hop_le(int width, int splitter)
        {
            var (min1, min2, dist) = SplitLayout.Compute(width, splitter, 300);
            Assert.True(min1 >= 0 && min2 >= 0);
            Assert.True(dist >= min1, "distance >= Panel1MinSize");
            Assert.True(dist <= System.Math.Max(min1, width - splitter - min2), "distance <= Width - Panel2MinSize");
            Assert.True(min1 + min2 + splitter <= System.Math.Max(width, splitter + min1 + min2) );
        }

        [Fact]
        public void Du_rong_thi_giu_min_300_va_chia_doi()
        {
            var (min1, min2, dist) = SplitLayout.Compute(1004, 4, 300);
            Assert.Equal(300, min1); Assert.Equal(300, min2); Assert.Equal(500, dist);
        }
    }
}
