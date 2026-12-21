using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AnimeWheel.Domain;

namespace AnimeWheel.Application
{
    internal interface IWheelSessionStore
    {
        List<WheelSession> Sessions { get; }
        string LoadError { get; }
        void Save();
    }

    internal interface IWheelSessionRandom
    {
        Task CheckQuota(CancellationToken cancellation);
        Task Generate(WheelSession session, Action<Func<int>, int> generate, CancellationToken cancellation);
    }

    internal sealed class WheelSessionService
    {
        private readonly IWheelSessionStore store;
        private readonly IWheelSessionRandom random;
        private readonly SemaphoreSlim operation = new(1, 1);

        public WheelSessionService(IWheelSessionStore store, IWheelSessionRandom random)
        {
            this.store = store;
            this.random = random;
        }

        public WheelSession Active => store.Sessions.LastOrDefault(session => session.Active);

        public async Task Start(WheelSession session, int[] palette, CancellationToken request, CancellationToken lifetime)
        {
            await operation.WaitAsync(lifetime);
            try
            {
                EnsureWritable();
                if (session.ExternalRequested)
                {
                    try
                    {
                        await random.CheckQuota(request);
                    }
                    catch (Exception exception) when (exception is IOException or OperationCanceledException)
                    {
                        lifetime.ThrowIfCancellationRequested();
                        session.RandomFailure = request.IsCancellationRequested
                            ? "Выбран локальный источник." : exception.Message;
                    }
                }
                await random.Generate(session, session.InitializeDraw, request);
                lifetime.ThrowIfCancellationRequested();
                session.SectorRgb = SectorColors.Assign(session, palette);

                WheelSession previous = Active;
                if (previous != null)
                    End(previous);
                store.Sessions.Add(session);
                store.Save();
            }
            finally
            {
                operation.Release();
            }
        }

        public async Task<WheelStep> Prepare(string sessionId, CancellationToken request, CancellationToken lifetime)
        {
            await operation.WaitAsync(lifetime);
            try
            {
                EnsureWritable();
                WheelSession session = Active;
                if (session?.Id != sessionId)
                    return null;
                if (session.Pending != null)
                    return session.Pending;

                await random.Generate(session, (read, offset) => session.Prepare(read, offset), request);
                lifetime.ThrowIfCancellationRequested();
                if (Active != session)
                    return null;
                store.Save();
                return session.Pending;
            }
            finally
            {
                operation.Release();
            }
        }

        public bool Discard(string sessionId, int number)
        {
            EnsureWritable();
            WheelSession session = Active;
            if (session?.Id != sessionId || !session.Discard(number))
                return false;
            store.Save();
            return true;
        }

        public bool Complete(string sessionId, int number)
        {
            EnsureWritable();
            WheelSession session = Active;
            if (session?.Id != sessionId || !session.Apply(number))
                return false;
            if (session.Winner >= 0) session.WonAt = DateTime.UtcNow.ToString("O");
            store.Save();
            return true;
        }

        public bool Interrupt(string sessionId)
        {
            EnsureWritable();
            WheelSession session = Active;
            if (session?.Id != sessionId)
                return false;
            End(session);
            store.Save();
            return true;
        }

        private static void End(WheelSession session)
        {
            if (session.Pending != null)
                session.Discard(session.Pending.Number);
            if (session.Active)
                session.Interrupted = true;
            else if (session.Winner >= 0)
                session.WonAt = DateTime.UtcNow.ToString("O");
        }

        private void EnsureWritable()
        {
            if (store.LoadError != null)
                throw new IOException(store.LoadError);
        }
    }
}
