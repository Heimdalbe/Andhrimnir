namespace Andhrimnir.Domain;

internal static class SlotPacking
{
    internal const int SearchLimit = 100_000;

    public static CapacitySlot[]? Find(int[] demands, IEnumerable<(CapacitySlot Slot, int PlaceMinutes)> availability,
        ref int checksLeft)
    {
        var remaining = Enumerable.Range(0, demands.Length).ToList();
        var greedy = new int[demands.Length];
        var candidates = new List<(CapacitySlot Slot, int PlaceMinutes)>();
        var capacityNeeded = demands.Sum(demand => (long)demand);
        var fewestSlots = 0;
        foreach (var candidate in availability)
        {
            if (candidate.PlaceMinutes < demands[^1])
                continue;

            var slotIndex = candidates.Count;
            candidates.Add(candidate);
            if (capacityNeeded > 0)
            {
                capacityNeeded -= candidate.PlaceMinutes;
                if (capacityNeeded <= 0)
                    fewestSlots = candidates.Count;
            }

            var available = candidate.PlaceMinutes;
            remaining.RemoveAll(index =>
            {
                if (demands[index] > available)
                    return false;

                available -= demands[index];
                greedy[index] = slotIndex;
                return true;
            });
            if (remaining.Count == 0)
                break;
        }

        if (fewestSlots == 0)
            return null;

        var latestSlotCount = candidates.Count;
        var best = remaining.Count == 0 ? greedy : Search(demands, candidates, latestSlotCount, ref checksLeft);
        if (best is null)
            return null;

        while (fewestSlots < latestSlotCount && checksLeft > 0)
        {
            var count = fewestSlots + (latestSlotCount - fewestSlots) / 2;
            var assignment = Search(demands, candidates, count, ref checksLeft);
            if (assignment is null)
            {
                fewestSlots = count + 1;
                continue;
            }

            best = assignment;
            latestSlotCount = count;
        }

        return best.Select(index => candidates[index].Slot).ToArray();
    }

    private static int[]? Search(int[] demands, List<(CapacitySlot Slot, int PlaceMinutes)> candidates,
        int slotCount, ref int checksLeft)
    {
        if (checksLeft == 0)
            return null;

        var available = candidates.Take(slotCount).Select(candidate => candidate.PlaceMinutes).ToArray();
        if (available.Max() < demands[0])
            return null;

        var assignment = new int[demands.Length];
        var nextSlot = new int[demands.Length];
        var triedCapacities = new HashSet<int>?[demands.Length];
        var line = 0;
        while (line >= 0 && checksLeft > 0)
        {
            checksLeft--;
            if (nextSlot[line] == slotCount)
            {
                nextSlot[line] = 0;
                triedCapacities[line]?.Clear();
                line--;
                if (line >= 0)
                    available[assignment[line]] += demands[line];
                continue;
            }

            var slot = nextSlot[line]++;
            var free = available[slot];
            if (free < demands[line] || !(triedCapacities[line] ??= []).Add(free))
                continue;

            available[slot] -= demands[line];
            assignment[line] = slot;
            if (++line == demands.Length)
                return assignment;
        }

        return null;
    }
}
