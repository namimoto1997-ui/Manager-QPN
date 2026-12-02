using QpnManager.Application.Import;
using Xunit;

namespace QpnManager.Tests.Application;

public sealed class BatchChunkerTests
{
    [Fact]
    public void Splits_into_parameter_sized_chunks_keeping_every_item_in_order()
    {
        var chunks = BatchChunker.Split(Enumerable.Range(0, 10).ToList(), 3).ToList();

        Assert.Equal([3, 3, 3, 1], chunks.Select(c => c.Count));
        Assert.Equal(Enumerable.Range(0, 10), chunks.SelectMany(c => c));
    }

    [Fact]
    public void A_batch_no_larger_than_the_size_stays_one_chunk()
    {
        var chunks = BatchChunker.Split(new[] { "a", "b" }, 400).ToList();

        var only = Assert.Single(chunks);
        Assert.Equal(["a", "b"], only);
    }

    [Fact]
    public void Empty_input_produces_no_chunk()
        => Assert.Empty(BatchChunker.Split(Array.Empty<int>(), 5));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_size_is_rejected(int size)
        => Assert.Throws<ArgumentOutOfRangeException>(() => BatchChunker.Split(new[] { 1 }, size).ToList());
}
