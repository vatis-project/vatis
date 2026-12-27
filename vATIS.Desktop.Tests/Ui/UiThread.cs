// <copyright file="UiThread.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;
using Avalonia.Threading;

namespace Vatsim.Vatis.Tests.Ui;

/// <summary>
/// Avalonia binds its global UI dispatcher to the thread that first touches it, and xunit hands each test a
/// different thread pool thread, so controls created on one test's thread fail thread checks on the next. This
/// fixture claims the dispatcher for one dedicated thread before any test runs and queues all control work on it.
/// </summary>
internal static class UiThread
{
    private static readonly ManualResetEventSlim s_bound = new(false);
    private static readonly BlockingCollection<Action> s_work = new();
    private static readonly Thread s_thread = new Thread(Run) { IsBackground = true, Name = "UiThread" };

    [ModuleInitializer]
    internal static void Initialize()
    {
        // Start the thread without waiting on it: blocking here while it JITs its first method can deadlock
        // the JIT module lock. The first caller of Run waits for the binding instead.
        s_thread.Start();
    }

    private static void Run()
    {
        // Touch the dispatcher here so this thread, not whichever test happens to run first, owns it.
        _ = Dispatcher.UIThread;
        s_bound.Set();
        foreach (var action in s_work.GetConsumingEnumerable())
        {
            action();
        }
    }

    /// <summary>
    /// Runs the action on the dedicated UI thread and rethrows anything it throws on the calling thread.
    /// </summary>
    internal static void Run(Action action)
    {
        s_bound.Wait();
        var done = new ManualResetEventSlim();
        Exception? failure = null;
        s_work.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failure = e;
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        if (failure != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}