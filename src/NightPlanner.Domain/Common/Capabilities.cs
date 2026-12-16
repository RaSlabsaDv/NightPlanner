namespace NightPlanner.Domain.Common;

/// <summary>Capability sets are stored as distinct, trimmed, ordinally sorted arrays (deterministic order, binary search).</summary>
public static class Capabilities
{
    public static string[] Normalize(IEnumerable<string> capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var capability in capabilities)
            set.Add(Guard.NotBlank(capability, nameof(capabilities)));
        return [.. set];
    }

    /// <summary>True if every element of <paramref name="required"/> is in <paramref name="available"/>. Both must be normalized.</summary>
    public static bool IsSubsetOf(IReadOnlyList<string> required, string[] available)
    {
        for (var i = 0; i < required.Count; i++)
        {
            if (Array.BinarySearch(available, required[i], StringComparer.Ordinal) < 0)
                return false;
        }
        return true;
    }
}
