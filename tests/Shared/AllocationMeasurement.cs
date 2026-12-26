using Xunit;

namespace Oxce.TestSupport;

// Tests that assert exactly zero bytes with GC.GetAllocatedBytesForCurrentThread run alone, after the parallel tests.
// Running alone is not enough: a background collection that earlier tests left running can end during the measurement.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AllocationMeasurement
{
    public const string Name = "Allocation measurement";

    /// <summary>
    /// The thread's allocated bytes, to be taken from its bytes after what is measured. The runtime counts the unused rest of the thread's
    /// allocation buffer (up to 8 KB) as allocated when a background collection takes the buffer away. A blocking collection first ends a
    /// background one and empties the buffer, so nothing is left to be counted.
    /// </summary>
    public static long Start()
    {
        GC.Collect();
        return GC.GetAllocatedBytesForCurrentThread();
    }
}
