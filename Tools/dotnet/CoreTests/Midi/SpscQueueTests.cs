using System.Threading;
using StefanWebb.Cadence.Midi;
using Xunit;

namespace StefanWebb.Cadence.Tests.Midi
{
    public class SpscQueueTests
    {
        [Fact]
        public void EnqueueDequeue_PreservesOrder_AndReportsFull()
        {
            var q = new SpscQueue<int>(4);
            Assert.Equal(4, q.Capacity);
            for (var i = 0; i < 4; i++) Assert.True(q.TryEnqueue(i));
            Assert.False(q.TryEnqueue(99));
            Assert.Equal(1, q.DroppedCount);
            Assert.Equal(4, q.Count);
            Assert.True(q.TryPeek(out var p));
            Assert.Equal(0, p);
            for (var i = 0; i < 4; i++)
            {
                Assert.True(q.TryDequeue(out var v));
                Assert.Equal(i, v);
            }
            Assert.False(q.TryDequeue(out _));
            Assert.True(q.IsEmpty);
        }

        [Fact]
        public void Capacity_RoundsUpToPowerOfTwo()
        {
            Assert.Equal(8, new SpscQueue<byte>(5).Capacity);
            Assert.Equal(1, new SpscQueue<byte>(1).Capacity);
        }

        [Fact]
        public void WrapsAround_ManyTimes()
        {
            var q = new SpscQueue<long>(8);
            long next = 0, expect = 0;
            for (var round = 0; round < 1000; round++)
            {
                for (var k = 0; k < 5; k++) Assert.True(q.TryEnqueue(next++));
                for (var k = 0; k < 5; k++)
                {
                    Assert.True(q.TryDequeue(out var v));
                    Assert.Equal(expect++, v);
                }
            }
        }

        [Fact]
        public void TwoThreads_TransferEveryItemInOrder()
        {
            const int count = 2_000_000;
            var q = new SpscQueue<SequencerEvent>(256);
            var producer = new Thread(() =>
            {
                for (var i = 0; i < count; i++)
                {
                    var e = new SequencerEvent { Tick = i, Bar = i ^ 0x5555 };
                    while (!q.TryEnqueue(e)) Thread.SpinWait(1);
                }
            });
            producer.Start();
            long expected = 0;
            var ok = true;
            while (expected < count)
            {
                if (q.TryDequeue(out var e))
                {
                    if (e.Tick != expected || e.Bar != ((int)expected ^ 0x5555)) { ok = false; break; }
                    expected++;
                }
                else Thread.SpinWait(1);
            }
            producer.Join();
            Assert.True(ok, $"Out of order or torn item at {expected}");
            Assert.Equal(count, expected);
        }

        [Fact]
        public void Clear_EmptiesQueue()
        {
            var q = new SpscQueue<int>(16);
            for (var i = 0; i < 10; i++) q.TryEnqueue(i);
            q.Clear();
            Assert.Equal(0, q.Count);
            Assert.True(q.TryEnqueue(5));
            Assert.True(q.TryDequeue(out var v));
            Assert.Equal(5, v);
        }
    }
}
