using System;
using System.Collections.Generic;

public static class CandidateSelector
{
    public static List<CandidateData> Select(
        IReadOnlyList<CandidateData> pool,
        int count,
        System.Random rng)
    {
        if (pool == null)
            throw new ArgumentNullException(nameof(pool));
        if (rng == null)
            throw new ArgumentNullException(nameof(rng));
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "Count must be >= 0.");
        if (count > pool.Count)
            throw new ArgumentException(
                $"Requested {count} candidates but pool only has {pool.Count}.",
                nameof(count));

        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] == null)
                throw new ArgumentException($"Pool contains null at index {i}.", nameof(pool));
        }

        var working = new List<CandidateData>(pool.Count);
        for (int i = 0; i < pool.Count; i++)
            working.Add(pool[i]);

        // Fisher–Yates partial shuffle for first `count` slots.
        for (int i = 0; i < count; i++)
        {
            int j = rng.Next(i, working.Count);
            (working[i], working[j]) = (working[j], working[i]);
        }

        return working.GetRange(0, count);
    }
}
