using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace IntegratedImageProcessingApp.Services
{
    // Capacity includes the running item. One worker preserves order and bounds RAM.
    internal sealed class InspectionPersistenceQueue
    {
        private readonly object sync = new object();
        private readonly Queue<Action> items = new Queue<Action>();
        private readonly int capacity;
        private int outstanding;
        private bool accepting = true;
        private TaskCompletionSource<bool> idle = CompletedIdle();
        private long failedWorkCount;

        private static TaskCompletionSource<bool> CompletedIdle()
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            completion.SetResult(true);
            return completion;
        }

        public int OutstandingCount { get { lock (sync) return outstanding; } }
        public long FailedWorkCount { get { lock (sync) return failedWorkCount; } }

        public InspectionPersistenceQueue(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException("capacity");
            this.capacity = capacity;
        }

        public bool TryEnqueue(Action action)
        {
            string reason;
            return TryEnqueue(action, out reason);
        }

        public bool TryEnqueue(Action action, out string reason)
        {
            if (action == null) throw new ArgumentNullException("action");
            lock (sync)
            {
                if (!accepting) { reason = "保存佇列正在關閉。"; return false; }
                if (outstanding >= capacity) { reason = "保存佇列已滿。"; return false; }
                reason = null;
                items.Enqueue(action);
                outstanding++;
                if (outstanding == 1)
                {
                    idle = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    try { Task.Run((Action)Run); }
                    catch (Exception error)
                    {
                        items.Dequeue();
                        outstanding = 0;
                        idle.TrySetResult(true);
                        reason = "無法啟動保存工作：" + error.Message;
                        return false;
                    }
                }
                return true;
            }
        }

        private void Run()
        {
            while (true)
            {
                Action action;
                lock (sync) { action = items.Dequeue(); }
                try { action(); }
                catch (Exception error)
                {
                    lock (sync) { failedWorkCount++; }
                    // A throwing trace listener must never strand the queue's idle task.
                    try { System.Diagnostics.Trace.TraceError("Persistence work failed: {0}", error); }
                    catch (Exception) { }
                }
                lock (sync)
                {
                    outstanding--;
                    if (outstanding == 0) { idle.TrySetResult(true); return; }
                }
            }
        }

        public Task CompleteAsync()
        {
            lock (sync) { accepting = false; return idle.Task; }
        }

        // Cancelling shutdown restores admission without abandoning accepted work.
        public void ResumeAccepting()
        {
            lock (sync) { accepting = true; }
        }
    }
}
