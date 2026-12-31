// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.ExceptionServices;

namespace TCGEngine.Games.Magic;

/// <summary>Many independent pieces of work on several threads, their results in the order they were asked for.</summary>
internal static class OrderedWork
{
    /// <summary>How many pieces one thread takes at a time.</summary>
    private const int BlockSize = 128;

    /// <summary>More threads than this share one allocator and one garbage collector to no gain (measured on the catalogue).</summary>
    private const int MostThreads = 12;

    /// <summary>The results of one block, up to the piece that failed when one did.</summary>
    private sealed record Block<T>(T[] Results, int Done, ExceptionDispatchInfo? Failure);

    /// <summary>Runs <paramref name="work"/> for every index and yields the results by index.</summary>
    /// <remarks>
    /// <para>
    /// The threads are its own and not the shared pool's: a host answers its players from the pool, and a client draws
    /// its progress, while the catalogue is read. One core is left to them, and a single block needs no thread.
    /// </para>
    /// <para>
    /// The caller sees what one thread would have shown: every result before the first failing index, then that
    /// failure as it was thrown. A caller that stops early stops the threads after their current block.
    /// </para>
    /// </remarks>
    internal static IEnumerable<T> Run<T>(int count, Func<int, T> work)
    {
        var blockCount = (count + BlockSize - 1) / BlockSize;
        var threads = Math.Min(Math.Min(Environment.ProcessorCount - 1, MostThreads), blockCount);
        if (threads < 2)
        {
            for (var index = 0; index < count; index++)
                yield return work(index);
            yield break;
        }

        var blocks = new TaskCompletionSource<Block<T>>?[blockCount];
        for (var index = 0; index < blocks.Length; index++)
            blocks[index] = new TaskCompletionSource<Block<T>>();

        var taken = -1;
        var stopped = false;
        for (var thread = 0; thread < threads; thread++)
            new Thread(TakeBlocks) { IsBackground = true, Name = "TCGEngine ordered work", Priority = ThreadPriority.BelowNormal }.Start();

        try
        {
            for (var index = 0; index < blocks.Length; index++)
            {
                var block = blocks[index]!.Task.GetAwaiter().GetResult();
                blocks[index] = null; // what was handed over belongs to the caller
                for (var piece = 0; piece < block.Done; piece++)
                    yield return block.Results[piece];
                block.Failure?.Throw();
            }
        }
        finally
        {
            Volatile.Write(ref stopped, true);
        }

        void TakeBlocks()
        {
            while (!Volatile.Read(ref stopped) && Interlocked.Increment(ref taken) is var index && index < blockCount)
            {
                var results = new T[Math.Min(BlockSize, count - index * BlockSize)];
                var done = 0;
                ExceptionDispatchInfo? failure = null;
                try
                {
                    for (; done < results.Length; done++)
                        results[done] = work(index * BlockSize + done);
                }
                catch (Exception error)
                {
                    failure = ExceptionDispatchInfo.Capture(error);
                }
                blocks[index]!.SetResult(new Block<T>(results, done, failure));
            }
        }
    }
}
