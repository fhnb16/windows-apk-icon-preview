using System;
using System.Threading;

namespace ApkIcons
{
    /// <summary>
    /// В трее живёт только один экземпляр. Программа, запущенная вручную, просит прежний экземпляр закрыться
    /// и занимает его место, поэтому на экране всегда именно та версия, которую запустили.
    /// </summary>
    static class SingleInstance
    {
        static readonly Mutex Running = new Mutex(false, @"Local\ApkIcons.Running");
        static readonly EventWaitHandle ExitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ApkIcons.Exit");

        public static bool TryAcquire(int milliseconds = 0)
        {
            try { return Running.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }    // прежний экземпляр завершился
        }

        public static void TakeOver()
        {
            if (TryAcquire()) return;
            ExitRequest.Set();
            if (!TryAcquire(15000)) throw new TimeoutException("Программа уже запущена и не отвечает. Завершите её через диспетчер задач.");
            ExitRequest.Reset();
        }

        public static void OnExitRequested(Action action) =>
            ThreadPool.RegisterWaitForSingleObject(ExitRequest, (s, timedOut) => action(), null, Timeout.Infinite, true);
    }
}
