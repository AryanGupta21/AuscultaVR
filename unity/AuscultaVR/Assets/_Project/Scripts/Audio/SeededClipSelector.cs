using System;
using System.Collections.Generic;
using AuscultaVR.Data;

namespace AuscultaVR.Audio
{
    /// <summary>
    /// Implements <see cref="ClipSelectionSettings"/>. Each pool has its own random stream derived
    /// from the seed and the pool key, so with a fixed seed a zone's clip order does not depend on
    /// the order zones are visited.
    /// </summary>
    public sealed class SeededClipSelector : IClipSelector
    {
        sealed class Pool
        {
            public Random Rng;
            public List<int> Order = new List<int>();
            public int Index;
            public ClipEntry Last;
        }

        readonly ClipSelectionSettings settings;
        readonly int seed;
        readonly Dictionary<string, Pool> pools = new Dictionary<string, Pool>();

        public SeededClipSelector(ClipSelectionSettings settings)
        {
            this.settings = settings;
            seed = settings.useFixedSeed ? settings.seed : Environment.TickCount;
        }

        public ClipEntry Next(string poolKey, IReadOnlyList<ClipEntry> pool)
        {
            if (pool == null || pool.Count == 0) return null;
            if (!pools.TryGetValue(poolKey, out var state))
            {
                state = new Pool { Rng = new Random(seed ^ StableHash(poolKey)) };
                pools.Add(poolKey, state);
            }

            var clip = settings.mode == ClipSelectionMode.Random ? NextRandom(state, pool) : NextShuffled(state, pool);
            state.Last = clip;
            return clip;
        }

        ClipEntry NextRandom(Pool state, IReadOnlyList<ClipEntry> pool)
        {
            int index = state.Rng.Next(pool.Count);
            if (settings.avoidImmediateRepeat && pool.Count > 1 && pool[index] == state.Last)
                index = (index + 1 + state.Rng.Next(pool.Count - 1)) % pool.Count;
            return pool[index];
        }

        ClipEntry NextShuffled(Pool state, IReadOnlyList<ClipEntry> pool)
        {
            if (state.Index >= state.Order.Count || state.Order.Count != pool.Count)
                Reshuffle(state, pool);
            return pool[state.Order[state.Index++]];
        }

        void Reshuffle(Pool state, IReadOnlyList<ClipEntry> pool)
        {
            state.Order.Clear();
            for (int i = 0; i < pool.Count; i++) state.Order.Add(i);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = state.Rng.Next(i + 1);
                (state.Order[i], state.Order[j]) = (state.Order[j], state.Order[i]);
            }
            state.Index = 0;

            if (settings.avoidImmediateRepeat && pool.Count > 1 && pool[state.Order[0]] == state.Last)
                (state.Order[0], state.Order[1]) = (state.Order[1], state.Order[0]);
        }

        // string.GetHashCode is not guaranteed stable between runs.
        static int StableHash(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in text)
                    hash = (hash ^ c) * 16777619;
                return hash;
            }
        }
    }
}
