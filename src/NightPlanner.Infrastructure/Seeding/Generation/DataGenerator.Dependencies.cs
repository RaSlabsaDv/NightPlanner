using NightPlanner.Domain.Observations;

namespace NightPlanner.Infrastructure.Seeding.Generation;

internal sealed partial class DataGenerator
{
    private sealed record DependencyResult(
        List<IReadOnlyList<long>> Chains,
        List<long> LongChain,
        List<IReadOnlyList<long>> Diamonds,
        List<DependencyEdge> CrossNightLagEdges,
        List<DependencyEdge> CompletedPredecessorEdges);

    /// <summary>
    /// Disjoint structures inside one program each: chains, one long chain, diamonds, cross-night lags, and edges from
    /// a Completed history OB. An OB is used by at most one structure and edges only follow each structure's order,
    /// so the graph is acyclic by construction.
    /// </summary>
    private DependencyResult GenerateDependencies(ObservationResult observations)
    {
        var rng = Rng("dependencies");
        var pendingByProgram = _programs
            .Select(p => observations.NormalPending.Where(o => o.ProgramId == p.Id).ToList())
            .ToList();
        var used = new HashSet<long>(); // membership only; never iterated

        List<ObservationBlock> Take(int programIndex, int count)
        {
            var free = pendingByProgram[programIndex].Where(o => !used.Contains(o.Id)).ToList();
            rng.Shuffle(free);
            var taken = free.Take(count).ToList();
            foreach (var ob in taken)
                used.Add(ob.Id);
            return taken;
        }

        int ProgramWithFree(int count)
        {
            var candidates = Enumerable.Range(0, _programs.Count)
                .Where(i => pendingByProgram[i].Count(o => !used.Contains(o.Id)) >= count)
                .ToList();
            if (candidates.Count == 0)
                throw new InvalidOperationException($"No program has {count} free Pending OBs; the scale profile is inconsistent.");
            return candidates[rng.Next(0, candidates.Count)];
        }

        int Lag() => rng.Next(0, 25) * 5;

        var result = new DependencyResult([], [], [], [], []);

        // First, while every program still has free Pending OBs: edges from a Completed history OB.
        for (var k = 0; k < observations.GeneralHistory.Count && result.CompletedPredecessorEdges.Count < _profile.CompletedRootEdges; k++)
        {
            var root = observations.GeneralHistory[k];
            var programIndex = (int)root.ProgramId - 1;
            if (pendingByProgram[programIndex].All(o => used.Contains(o.Id)))
                continue;
            var successor = Take(programIndex, 1)[0];
            var lag = Lag();
            AddEdge(root, successor, lag);
            result.CompletedPredecessorEdges.Add(new(root.Id, successor.Id, lag));
        }
        if (result.CompletedPredecessorEdges.Count < _profile.CompletedRootEdges)
            throw new InvalidOperationException("Not enough free Pending OBs for completed-predecessor edges.");


        // Long chain in the program with the most Pending OBs (lowest index on ties).
        var richest = Enumerable.Range(0, _programs.Count).OrderByDescending(i => pendingByProgram[i].Count).ThenBy(i => i).First();
        var longChain = Take(richest, _profile.LongChainLength);
        if (longChain.Count < _profile.LongChainLength)
            throw new InvalidOperationException("Not enough Pending OBs for the long chain.");
        AddChain(longChain, Lag);
        result.LongChain.AddRange(longChain.Select(o => o.Id));

        for (var d = 0; d < _profile.Diamonds; d++)
        {
            var nodes = Take(ProgramWithFree(4), 4);
            var (top, left, right, bottom) = (nodes[0], nodes[1], nodes[2], nodes[3]);
            AddEdge(top, left, Lag());
            AddEdge(top, right, Lag());
            AddEdge(left, bottom, Lag());
            AddEdge(right, bottom, Lag());
            result.Diamonds.Add([top.Id, left.Id, right.Id, bottom.Id]);
        }

        for (var c = 0; c < _profile.Chains; c++)
        {
            var length = rng.Next(2, 7);
            var chain = Take(ProgramWithFree(length), length);
            AddChain(chain, Lag);
            result.Chains.Add(chain.Select(o => o.Id).ToList());
        }

        for (var e = 0; e < _profile.CrossNightLagEdges; e++)
        {
            var pair = Take(ProgramWithFree(2), 2);
            var lag = rng.Next(780, 1441); // 13–24 h: the successor cannot run on the same night
            AddEdge(pair[0], pair[1], lag);
            result.CrossNightLagEdges.Add(new(pair[0].Id, pair[1].Id, lag));
        }

        return result;
    }

    private void AddChain(List<ObservationBlock> chain, Func<int> lag)
    {
        for (var i = 1; i < chain.Count; i++)
            AddEdge(chain[i - 1], chain[i], lag());
    }

    private void AddEdge(ObservationBlock predecessor, ObservationBlock successor, int lag) =>
        _dependencies.Add(new Dependency(predecessor, successor, lag));
}
