using System;
using System.Reflection;
using System.Linq;
using HarmonyLib;

namespace WorldBoxFortificationInterop
{
    // Optional later loader attachment. Choose the outer native serializer,
    // since currentWorldToSavedMap can hold a reference serialized later.
    internal sealed class RuntimeNativeSaveHook : IDisposable
    {
        private const string PatchId="drift.worldbox.fortification.runtime.save";
        private static RuntimeNativeSaveHook active;
        private readonly Harmony harmony = new Harmony(PatchId);
        private readonly MethodInfo target;
        private readonly Func<RuntimeFortificationSession> verifiedSession;
        private readonly Action<Exception> recordHold;
        internal int OpenedSaveWindows { get; private set; }

        internal RuntimeNativeSaveHook(Func<RuntimeFortificationSession> session, Action<Exception> requestHold)
        {
            if(active!=null) throw new InvalidOperationException("Only one native save adapter can be attached.");
            verifiedSession=session ?? throw new ArgumentNullException(nameof(session));
            recordHold=requestHold ?? throw new ArgumentNullException(nameof(requestHold));
            target=AccessTools.DeclaredMethod(typeof(SaveManager),"saveMapData",new[]{typeof(string),typeof(bool)});
            if(target==null || !target.IsStatic || target.ReturnType!=typeof(SavedMap))
                throw new InvalidOperationException("Original outer save serializer contract drift.");
            var existing=Harmony.GetPatchInfo(target);
            if(existing!=null &&
                (existing.Postfixes.Count!=0 || existing.Transpilers.Count!=0 || existing.Finalizers.Count!=0 ||
                 existing.Prefixes.Any(p=>!ApprovedAdmissionPrefix(p)) ||
                 existing.Prefixes.GroupBy(p=>p.owner).Any(group=>group.Count()!=1)))
                throw new InvalidOperationException("Unknown outer save patches: " +
                    string.Join(", ",existing.Owners));
            active=this;
            try
            {
                harmony.Patch(target,prefix:new HarmonyMethod(Method(nameof(Before)))
                    { priority=Priority.Last, after=new[]{"replaybox.mod.build719","driftai.companion.lab"} },
                    finalizer:new HarmonyMethod(Method(nameof(After))));
            }
            catch
            {
                Dispose();
                throw;
            }
        }
        private static bool ApprovedAdmissionPrefix(Patch p)
        {
            var m=p?.PatchMethod;
            if(m==null || !m.IsStatic || m.ReturnType!=typeof(bool)) return false;
            string ownerType=m.DeclaringType?.FullName;
            var args=m.GetParameters();
            if(args.Length!=1) return false;
            return p.owner=="replaybox.mod.build719" && p.priority==Priority.First &&
                ownerType=="ReplayBox.SaveCompatibility" && m.Name=="FilterDirectorySave" &&
                args[0].ParameterType==typeof(string).MakeByRefType() ||
                p.owner=="driftai.companion.lab" && p.priority==Priority.Normal &&
                ownerType=="WorldBoxCompanionLab.LabLoop" && m.Name=="RestrictNativeSavePath" &&
                args[0].ParameterType==typeof(string);
        }

        private static MethodInfo Method(string name) =>
            typeof(RuntimeNativeSaveHook).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);

        private static void Before(bool __runOriginal, out RuntimeFortificationSession __state)
        {
            __state=null;
            var run=active;
            if(!__runOriginal || run==null) return;
            try
            {
                var session=run.verifiedSession();
                if(session!=null && session.BeginSave(World.world?.map_stats))
                {
                    __state=session;
                    run.OpenedSaveWindows++;
                }
            }
            catch(Exception problem)
            {
                // Never skip an original native save after an adapter error.
                // The owner supplies the existing guarded release hold.
                run?.recordHold(problem);
            }
        }
        private static void After(RuntimeFortificationSession __state)
        {
            try { __state?.EndSave(); }
            catch(Exception problem) { active?.recordHold(problem); }
        }
        public void Dispose()
        {
            if(!ReferenceEquals(active,this)) return;
            harmony.Unpatch(target,HarmonyPatchType.Prefix,PatchId);
            harmony.Unpatch(target,HarmonyPatchType.Finalizer,PatchId);
            active=null;
        }
    }
}
