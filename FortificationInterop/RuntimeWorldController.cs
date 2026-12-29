using System;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // Normal loader candidate. Called from its existing main-thread update,
    // rather than polling disk or attaching new hooks inside native load calls.
    internal sealed class RuntimeWorldController : IDisposable
    {
        private readonly RuntimeWorldBoundary boundary;
        private readonly RuntimeNativeSaveHook save;
        private readonly Func<MapStats,bool> registriesReady;
        private readonly Func<RuntimeWorldBoundary,RuntimeFortificationSession> attachSession;
        private readonly Action<Exception> reportHold;
        private MapStats activeEpoch;
        private MapStats queued;
        private RuntimeFortificationSession session;
        private bool retired;

        internal RuntimeWorldController(Func<MapBox,MapStats,bool> nativeAdmission,
            Func<MapStats,bool> completedRegistries,
            Func<RuntimeWorldBoundary,RuntimeFortificationSession> activateExact,
            Action<Exception> markHold)
        {
            registriesReady=completedRegistries ?? throw new ArgumentNullException(nameof(completedRegistries));
            attachSession=activateExact ?? throw new ArgumentNullException(nameof(activateExact));
            reportHold=markHold ?? throw new ArgumentNullException(nameof(markHold));
            boundary=new RuntimeWorldBoundary(nativeAdmission);
            try { save=new RuntimeNativeSaveHook(()=>session,reportHold); }
            catch { boundary.Dispose(); throw; }
        }

        internal void Tick()
        {
            if(retired) return;
            var current=boundary.CurrentMap();
            if(!ReferenceEquals(activeEpoch,current))
            {
                session?.Dispose();
                session=null;
                activeEpoch=null;
            }
            if(queued!=null && !ReferenceEquals(current,queued)) queued=null;
            if(boundary.TryTakeReadyMap(out var accepted) && !ReferenceEquals(accepted,activeEpoch))
                queued=accepted;
            if(queued==null || !registriesReady(queued)) return;
            var target=queued;
            queued=null;
            try
            {
                session=attachSession(boundary);
                if(session==null || !ReferenceEquals(boundary.CurrentMap(),target))
                    throw new InvalidOperationException("Native world changed during verified fortification attachment.");
                activeEpoch=target;
            }
            catch(Exception problem)
            {
                session?.Dispose();
                session=null;
                activeEpoch=null;
                reportHold(problem);
            }
        }

        internal bool ActiveReady => !retired && session!=null && !session.Hold &&
            activeEpoch!=null && ReferenceEquals(boundary.CurrentMap(),activeEpoch);

        internal object PilotReadback => session?.PilotReadback;

        public void Dispose()
        {
            if(retired) return;
            retired=true;
            session?.Dispose();
            session=null;
            save.Dispose();
            boundary.Dispose();
            activeEpoch=null;
            queued=null;
        }
    }
}
