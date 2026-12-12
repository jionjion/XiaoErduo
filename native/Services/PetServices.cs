using System;
using System.IO;

namespace XiaoErduo
{
    // UI-thread façade. The worker used by the model accesses only the independently
    // locked NotebookStore. Snapshots are fresh copies, so edits never modify saved state.
    internal sealed class PetServices
    {
        private readonly PreferencesStore preferences;
        private readonly ProductivityStore productivity;
        private readonly RoutinePolicy policy;
        private DateTime local = DateTime.Now;
        private long up, lastNotice = -30000;
        private bool sampled, locked;
        private bool? fullscreen;
        private int idle;
        private string lastChange;

        public NotebookStore Notebook { get; }
        public StartupStatus Startup { get; set; } = new StartupStatus();
        public BehaviorSnapshot Behavior { get; set; } = new BehaviorSnapshot();
        public bool Visible { get; set; } = true;
        public event Action Changed;

        public PetServices(string dataRoot)
        {
            string root = Path.GetFullPath(dataRoot);
            string desktop = Path.Combine(root, "desktop");
            Notebook = new NotebookStore(Path.Combine(root, "companion"));
            preferences = new PreferencesStore(desktop);
            productivity = new ProductivityStore(desktop, Notebook);
            policy = new RoutinePolicy(desktop);
        }

        private long Clock => new DateTimeOffset(sampled ? local : DateTime.Now).ToUnixTimeMilliseconds();

        public DesktopSnapshot Tick(DateTime now, int idleSeconds, bool? fullscreen, bool locked, long uptimeSeconds)
        {
            this.fullscreen = fullscreen;
            this.locked = locked;
            local = now;
            up = uptimeSeconds < 0 || uptimeSeconds > long.MaxValue / 1000 ? -1 : uptimeSeconds * 1000;
            idle = idleSeconds;
            sampled = true;
            return Refresh(true);
        }

        public DesktopSnapshot Snapshot() => Refresh(false);

        public DesktopSnapshot SetPreferences(DesktopPreferences value, string expectedRevision)
        {
            preferences.Save(value, expectedRevision);
            return Refresh(true);
        }

        public DesktopSnapshot Command(ProductivityCommand command, string expectedRevision)
        {
            if (command == null) throw new InvalidOperationException("请指定操作。");
            productivity.Process(Clock, false, command, expectedRevision);
            return Refresh(true);
        }

        private DesktopSnapshot Refresh(bool advance)
        {
            long clock = Clock;
            var state = new DesktopSnapshot {
                behavior = Behavior, startup = Startup,
                fullscreenDetection = fullscreen.HasValue ? "available" : sampled ? "unavailable" : "checking"
            };
            state.behavior.visibility = Visible ? "visible" : "hidden";
            try { state.preferences = preferences.Snapshot(); }
            catch (InvalidOperationException ex) { state.runtimeError = ex.Message; }
            try { state.productivity = productivity.Process(clock, advance); }
            catch (InvalidOperationException ex) { state.runtimeError = state.runtimeError ?? ex.Message; }
            var p = state.preferences.value;
            state.routine.phase = RoutinePolicy.Phase(p.routine, sampled ? local : DateTime.Now);
            state.quiet = RoutinePolicy.Quiet(p, sampled ? local : DateTime.Now, fullscreen, locked);
            if (state.runtimeError != null)
            {
                policy.Invalidate();
                if (!state.quiet.active) state.quiet = new QuietStatus { active = true, reason = "unavailable" };
            }
            else if (sampled)
                policy.Observe(state, clock, up, idle, locked);
            if (advance)
            {
                string stamp = string.Join("|", state.preferences.revision, state.productivity.revision,
                    state.runtimeError, state.quiet.reason, state.routine.phase, state.routine.error,
                    state.routine.greeting?.id, state.breakReminder.reminder?.id, state.breakReminder.error,
                    state.startup.error, state.startup.enabled.ToString(), state.behavior.visibility,
                    state.behavior.pet?.reason, state.behavior.pet?.action, state.behavior.pet?.scene,
                    state.behavior.pet?.pendingScene, state.behavior.pet?.mode, state.behavior.pet?.activity);
                if (lastChange != stamp)
                {
                    lastChange = stamp;
                    Changed?.Invoke();
                }
            }
            return state;
        }

        public DesktopNotice TakeNotice()
        {
            if (!Visible || !sampled || up < 0 || up - lastNotice < 30000) return null;
            var state = Snapshot();
            if (state.quiet.active || !state.productivity.notices.Exists(n => n.status == "pending" && n.deliveredAt == null)) return null;
            DesktopNotice selected = null;
            try { productivity.Process(Clock, true, claim: n => selected = n); }
            catch (InvalidOperationException) { return null; }
            if (selected != null) { lastNotice = up; Changed?.Invoke(); }
            return selected;
        }

        public RoutineGreeting TakeGreeting(string id)
        {
            if (!Visible || !sampled || string.IsNullOrEmpty(id)) return null;
            var state = Snapshot();
            if (state.quiet.active || state.routine.greeting?.id != id) return null;
            var result = policy.TakeGreeting(id, Clock, up);
            Changed?.Invoke();
            return result;
        }

        public BreakReminder TakeBreakReminder(string id)
        {
            if (!Visible || !sampled || string.IsNullOrEmpty(id)) return null;
            var state = Snapshot();
            if (state.quiet.active || state.breakReminder.reminder?.id != id) return null;
            var result = policy.TakeBreak(id, Clock, up);
            Changed?.Invoke();
            return result;
        }
    }
}
