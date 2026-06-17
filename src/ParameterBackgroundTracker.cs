using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RevitConnector.Logging;
using Autodesk.DataExchange.Interface;

namespace SampleConnector
{
    // Tracks parameter creation tasks per exchange and triggers a refresh when complete
    internal class ParameterBackgroundTracker
    {
        private static readonly Lazy<ParameterBackgroundTracker> lazy =
            new Lazy<ParameterBackgroundTracker>(() => new ParameterBackgroundTracker());

        public static ParameterBackgroundTracker Instance => lazy.Value;

        private readonly ConcurrentDictionary<string, List<Task>> map = new ConcurrentDictionary<string, List<Task>>();
        private readonly ConcurrentDictionary<string, List<Exception>> failures = new ConcurrentDictionary<string, List<Exception>>();

        private ParameterBackgroundTracker() { }

        private string KeyFor(string exchangeId, string collectionId) => $"{exchangeId}:{collectionId}";

        public void RegisterParameterTask(string exchangeId, string collectionId, Task task)
        {
            if (task == null) return;

            var key = KeyFor(exchangeId, collectionId);
            var list = map.GetOrAdd(key, _ => new List<Task>());

            lock (list)
            {
                list.Add(task);
            }

            // Attach continuation to clean up and trigger refresh when all complete
            task.ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    try
                    {
                        var ex = t.Exception?.Flatten().InnerException ?? t.Exception;
                        var failList = failures.GetOrAdd(key, _ => new List<Exception>());
                        lock (failList) { failList.Add(ex); }
                    }
                    catch { }
                }

                TryTriggerRefresh(exchangeId, collectionId);
            }, TaskScheduler.Default);
        }

        private void TryTriggerRefresh(string exchangeId, string collectionId)
        {
            var key = KeyFor(exchangeId, collectionId);
            if (!map.TryGetValue(key, out var list)) return;

            Task[] tasks;
            lock (list)
            {
                tasks = list.ToArray();
            }

            if (tasks.Length == 0) return;

            Task.WhenAll(tasks).ContinueWith(t =>
            {
                try
                {
                    ConnectorLogger.Info($"All parameter tasks completed for Exchange={exchangeId}");

                    var client = ParameterBackgroundTrackerClientAccessor.Client;
                    if (client == null)
                    {
                        ConnectorLogger.Warning("No client available to trigger viewable generation");
                    }
                    else
                    {
                        // Retry/backoff when triggering viewable generation
                        int maxRetries = 3;
                        int delayMs = 5000;
                        bool triggered = false;
                        for (int attempt = 1; attempt <= maxRetries; attempt++)
                        {
                            try
                            {
                                ConnectorLogger.Info($"Triggering GenerateViewableAsync for Exchange={exchangeId} attempt={attempt}");
#pragma warning disable CS0618
                                var task = client.GenerateViewableAsync(exchangeId, collectionId);
                                if (!task.Wait(15000))
                                {
                                    throw new TimeoutException($"GenerateViewableAsync timed out on attempt {attempt}");
                                }
#pragma warning restore CS0618
                                triggered = true;
                                break;
                            }
                            catch (Exception ex)
                            {
                                ConnectorLogger.Warning($"GenerateViewable attempt {attempt} failed: {ex.Message}");
                                var failList = failures.GetOrAdd(key, _ => new List<Exception>());
                                lock (failList) { failList.Add(ex); }
                                ThreadSleep(delayMs);
                                delayMs *= 2; // exponential backoff
                            }
                        }

                        if (!triggered)
                        {
                            ConnectorLogger.Error($"Failed to trigger GenerateViewableAsync after {maxRetries} attempts for Exchange={exchangeId}");
                        }
                    }
                }
                finally
                {
                    map.TryRemove(key, out _);
                }
            }, TaskScheduler.Default);
        }

        private static void ThreadSleep(int ms)
        {
            try { System.Threading.Thread.Sleep(ms); } catch { }
        }

        public IList<string> GetFailureReport(string exchangeId, string collectionId)
        {
            var key = KeyFor(exchangeId, collectionId);
            if (failures.TryGetValue(key, out var list))
            {
                lock (list)
                {
                    return list.Select(e => e.ToString()).ToList();
                }
            }
            return new List<string>();
        }
    }

    // Static accessor for IClient - set by the model when available
    internal static class ParameterBackgroundTrackerClientAccessor
    {
        public static IClient Client { get; set; }
    }
}
