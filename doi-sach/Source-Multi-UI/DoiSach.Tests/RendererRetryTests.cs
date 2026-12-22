using System;
using System.Runtime.InteropServices;
using DoiSach.App;
using Xunit;

namespace DoiSach.Tests
{
    public class RendererRetryTests
    {
        [Theory]
        [InlineData(unchecked((int)0x80010001))]
        [InlineData(unchecked((int)0x8001010A))]
        public void RetriesTransientPowerPointRejection(int code)
        {
            int calls = 0, pauses = 0;
            var result = Renderer.RetryBusy(() =>
            {
                if (++calls < 3) throw new COMException("busy", code);
                return 42;
            }, _ => pauses++);
            Assert.Equal(42, result);
            Assert.Equal(3, calls);
            Assert.Equal(2, pauses);
        }

        [Fact]
        public void StopsAfterBoundedAttempts()
        {
            int calls = 0;
            Assert.Throws<COMException>(() => Renderer.RetryBusy<int>(() =>
            {
                calls++;
                throw new COMException("busy", unchecked((int)0x80010001));
            }, _ => { }));
            Assert.Equal(6, calls);
        }

        [Fact]
        public void DoesNotRetryOtherComFailures()
        {
            int calls = 0;
            Assert.Throws<COMException>(() => Renderer.RetryBusy<int>(() =>
            {
                calls++;
                throw new COMException("other", unchecked((int)0x80004005));
            }, _ => { }));
            Assert.Equal(1, calls);
        }
    }
}
