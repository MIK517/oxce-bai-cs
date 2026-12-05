using Oxce.Core.Random;

namespace Oxce.Gameplay.Campaigns;

/// <summary>Running a forecast that may draw, with the campaign's random stream put back afterwards (so the real run draws the same values).</summary>
internal static class RandomStreamScope
{
    /// <summary>Runs <paramref name="run"/> and puts the stream back to where it was, also when it throws.</summary>
    internal static T WithStreamRestored<T>(this IStatefulRandomSource random, Func<T> run)
    {
        var state = random.State;
        try
        {
            return run();
        }
        finally
        {
            random.Restore(state);
        }
    }
}
