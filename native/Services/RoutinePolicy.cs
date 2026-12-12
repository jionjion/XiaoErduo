using System;
using System.IO;
using static XiaoErduo.StoreIO;

namespace XiaoErduo
{
    // Wall time selects the local schedule. Elapsed time comes from Windows uptime,
    // never from the clock alone, so a clock adjustment cannot count as activity.
    internal sealed class RoutinePolicy
    {
        private readonly string directory;
        private const long Lifetime = 60000, Cooldown = 30 * 60000;
        private long sequence, lastGreeting = -Cooldown, greetingAt, bootTime, breakAt, activeMs;
        private long? lockSince, previousUp, previousClock;
        private bool away, needsActive, previousLock, bootConsidered, counting;
        private int previousIdle;
        private string revision, markerError;
        private RoutineGreeting greeting;
        private BreakReminder reminder;

        internal RoutinePolicy(string path) { directory = path; }

        internal static string Phase(RoutinePreferences pref, DateTime now)
        {
            if (!pref.enabled) return "disabled";
            int day = (int)now.DayOfWeek, current = now.Hour * 60 + now.Minute;
            bool today = pref.workdays.Contains(day), yesterday = pref.workdays.Contains((day + 6) % 7);
            foreach (var period in pref.periods)
            {
                int a = PreferencesStore.Minute(period.start), b = PreferencesStore.Minute(period.end);
                if (a < b ? today && a <= current && current < b :
                    (today && current >= a) || (yesterday && current < b)) return "work";
            }
            return "off-hours";
        }

        internal static QuietStatus Quiet(DesktopPreferences pref, DateTime now, bool? fullscreen, bool locked)
        {
            string reason = null;
            if (pref.quietNow) reason = "manual";
            else if (locked) reason = "locked";
            else
            {
                int a = PreferencesStore.Minute(pref.quietStart), b = PreferencesStore.Minute(pref.quietEnd);
                int minute = now.Hour * 60 + now.Minute;
                if (pref.quietEnabled && (a < b ? minute >= a && minute < b : minute >= a || minute < b))
                    reason = "schedule";
                else if (pref.quietFullscreen && fullscreen != false)
                    reason = fullscreen.HasValue ? "fullscreen" : "unavailable";
            }
            return new QuietStatus { active = reason != null, reason = reason };
        }

        private void ResetAbsence()
        {
            needsActive = true;
            away = false;
            lockSince = null;
            greeting = null;
        }

        private void ResetBreak()
        {
            reminder = null;
            activeMs = 0;
            counting = false;
        }

        internal void Invalidate()
        {
            ResetAbsence();
            ResetBreak();
            previousClock = previousUp = null;
            bootConsidered = true;
        }

        private bool Returned(RoutinePreferences prefs, bool locked, int idle, long up)
        {
            bool active = !locked && idle < 30;
            if (!prefs.returnGreeting) { away = false; lockSince = null; needsActive = true; return false; }
            if (needsActive)
            {
                if (active) needsActive = false;
                return false;
            }
            if (locked && !lockSince.HasValue) lockSince = up;
            if (idle >= prefs.returnAfterMinutes * 60 || up - lockSince >= prefs.returnAfterMinutes * 60000L)
                away = true;
            if (!locked) lockSince = null;
            if (!active) return false;
            bool returned = away;
            away = false;
            return returned;
        }

        private static bool Expired(BreakReminder candidate, long created, long clock, long up) =>
            clock < candidate.createdAt || clock >= candidate.expiresAt || up < created || up - created >= Lifetime;

        internal void Observe(DesktopSnapshot result, long clock, long up, int idle, bool locked)
        {
            var pref = result.preferences.value;
            var routine = pref.routine;
            bool first = !bootConsidered;
            bootConsidered = true;
            if (idle < 0 || up < 0 || clock < 0)
            {
                Invalidate();
                result.routine.error = "系统活动采样暂不可用，本次问候已跳过。";
                result.breakReminder.error = "休息提醒采样暂不可用，本次已跳过。";
                return;
            }
            if (revision != null && result.preferences.revision != revision)
            {
                ResetAbsence();
                ResetBreak();
            }
            revision = result.preferences.revision;
            long elapsed = up - (previousUp ?? up), wall = clock - (previousClock ?? clock);
            if (elapsed < 0 || elapsed > 30000 || wall < 0 || wall > 30000 || Math.Abs(wall - elapsed) > 2000)
            {
                greeting = null;
                if (!previousLock || elapsed < 0) ResetAbsence();
                ResetBreak();
            }
            bool active = !locked && idle < 30;
            bool allowed = active && !result.quiet.active && up - lastGreeting >= Cooldown && markerError == null;
            if (greeting != null && (!allowed || Expired(greeting, greetingAt, clock, up) ||
                (greeting.kind == "boot" ? !routine.bootGreeting || up > 600000 : !routine.returnGreeting)))
                greeting = null;
            bool returned = Returned(routine, locked, idle, up);
            bool boot = first && routine.bootGreeting && up <= 600000 && clock >= up;
            if (allowed && (boot || (returned && greeting?.kind != "boot")))
            {
                greetingAt = up;
                bootTime = clock - up;
                greeting = new RoutineGreeting {
                    id = "routine-" + (++sequence), kind = boot ? "boot" : "return",
                    createdAt = clock, expiresAt = clock + Lifetime,
                    message = boot ? "我在这里，今天也陪着你。" : "欢迎回来，继续陪着你。"
                };
            }
            var breaks = pref.breakReminder;
            string focus = result.productivity.focus?.status;
            if (!breaks.enabled || result.routine.phase != "work" || result.quiet.active || locked ||
                focus == "running" || focus == "paused" || idle >= breaks.resetAfterMinutes * 60)
                ResetBreak();
            else
            {
                if (reminder != null)
                {
                    if (!active || Expired(reminder, breakAt, clock, up)) reminder = null;
                }
                else if (counting && active && previousIdle < 30)
                {
                    activeMs += elapsed;
                    if (activeMs >= breaks.afterMinutes * 60000L)
                    {
                        activeMs = 0;
                        breakAt = up;
                        reminder = new BreakReminder { id = "break-" + (++sequence), createdAt = clock,
                            expiresAt = clock + Lifetime, message = "陪你坐了一会儿，起来活动一下吧。" };
                    }
                }
                counting = true;
            }
            previousIdle = idle;
            previousLock = locked;
            previousUp = up;
            previousClock = clock;
            Copy(result);
        }

        internal void Copy(DesktopSnapshot result)
        {
            result.routine.error = markerError;
            if (greeting != null)
                result.routine.greeting = new RoutineGreeting { id = greeting.id, kind = greeting.kind,
                    createdAt = greeting.createdAt, expiresAt = greeting.expiresAt, message = greeting.message };
            if (reminder != null)
                result.breakReminder.reminder = new BreakReminder { id = reminder.id, createdAt = reminder.createdAt,
                    expiresAt = reminder.expiresAt, message = reminder.message };
        }

        private bool ClaimBoot(long now)
        {
            return Locked(directory, "boot-greeting", () => {
                string path = Path.Combine(directory, "boot-greeting.json");
                string raw = Read(path, 1024);
                if (now < bootTime || now - bootTime > 600000) return false;
                if (raw != null)
                {
                    var previous = Fields(Json().DeserializeObject(raw), "bootTimeMs lastClaimMs");
                    var a = previous["bootTimeMs"];
                    var b = previous["lastClaimMs"];
                    Require((a is int || a is long || a is decimal || a is double) &&
                        (b is int || b is long || b is decimal || b is double));
                    double time = Convert.ToDouble(a), last = Convert.ToDouble(b);
                    Require(time >= 0 && last >= time && last <= 8640000000000000L && last - time <= 600000);
                    if (bootTime <= time + 120000 || now - last < Cooldown) return false;
                }
                Write(path, Json().Serialize(new { bootTimeMs = bootTime, lastClaimMs = now }) + "\n", raw);
                return true;
            });
        }

        internal RoutineGreeting TakeGreeting(string id, long now, long up)
        {
            if (greeting == null || greeting.id != id) return null;
            var result = greeting;
            greeting = null;
            if (Expired(result, greetingAt, now, up)) return null;
            try
            {
                if (result.kind == "boot" && !ClaimBoot(now)) return null;
            }
            catch (Exception)
            {
                markerError = "问候记录暂不可用，本次运行已暂停问候，请检查本地数据后重启。";
                ResetAbsence();
                return null;
            }
            lastGreeting = up;
            return result;
        }

        internal BreakReminder TakeBreak(string id, long now, long up)
        {
            if (reminder == null || reminder.id != id) return null;
            var result = reminder;
            reminder = null;
            activeMs = 0;
            return Expired(result, breakAt, now, up) ? null : result;
        }
    }
}
