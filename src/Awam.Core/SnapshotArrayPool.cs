using System;
using System.Collections.Generic;

namespace Awam.Core;

/// <summary>
/// Small generational recycler for snapshot arrays. Arrays rented in the current sample are kept hot for
/// <see cref="RetainedGenerations"/> samples so recently published snapshots stay valid while UI consumers
/// finish reading them; after that they may be reused for same-sized snapshots. Free arrays are capped to
/// bound resident memory, and rent/copy never allocates in steady state when process/device counts repeat.
/// </summary>
internal sealed class SnapshotArrayPool<T>
{
    const int RetainedGenerations = 8;
    const int MaxFreeArrays = 24;
    const int MaxFreePerLength = 4;

    readonly struct LiveEntry
    {
        public readonly T[] Array;
        public readonly long Generation;
        public LiveEntry(T[] array, long generation) { Array = array; Generation = generation; }
    }

    readonly List<LiveEntry> _live = new(64);
    readonly Dictionary<int, List<T[]>> _free = new();
    long _generation;
    int _freeCount;

    /// <summary>Starts a new sample generation and releases arrays that are older than the retention window.</summary>
    public void BeginSample()
    {
        _generation++;
        long cutoff = _generation - RetainedGenerations;
        int write = 0;
        for (int i = 0; i < _live.Count; i++)
        {
            var entry = _live[i];
            if (entry.Generation <= cutoff)
            {
                if (_freeCount < MaxFreeArrays)
                {
                    if (!_free.TryGetValue(entry.Array.Length, out var list))
                    {
                        list = new List<T[]>(2);
                        _free[entry.Array.Length] = list;
                    }
                    if (list.Count < MaxFreePerLength)
                    {
                        list.Add(entry.Array);
                        _freeCount++;
                    }
                }
            }
            else
            {
                if (write != i) _live[write] = entry;
                write++;
            }
        }
        if (write < _live.Count) _live.RemoveRange(write, _live.Count - write);
    }

    public T[] Rent(int length)
    {
        if (length <= 0) return [];
        T[] result;
        if (_free.TryGetValue(length, out var list) && list.Count > 0)
        {
            int last = list.Count - 1;
            result = list[last];
            list.RemoveAt(last);
            _freeCount--;
        }
        else
        {
            result = new T[length];
        }
        _live.Add(new LiveEntry(result, _generation));
        return result;
    }

    public void Clear()
    {
        _live.Clear();
        _free.Clear();
        _freeCount = 0;
        _generation = 0;
    }
}
