using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace XiaoErduo
{
    // Only the UI thread changes scene ownership. Both the motion deadline and the
    // renderer completion signal have to clear before an automatic transition.
    internal sealed class Behavior
    {
        private readonly PetWindow pet;
        private readonly Random random = new Random();
        private readonly Dictionary<string, Queue<string>> recent = new Dictionary<string, Queue<string>>();
        private readonly Func<long> time;
        private long protectedUntil, next, lease, settle;
        private string leaseSource, phase = "disabled", pending, source = "none", state = "idle";
        private bool wakeThenGreet;
        private int idle;
        public string Mode { get; private set; } = "auto";
        public string Scene { get; private set; }
        public double Frequency { get; private set; } = 1;
        public bool Blocked { get; private set; }
        public bool Ready => time() >= protectedUntil && pet.ActiveAction == null;
        public bool Automatic => Mode == "auto" && !Blocked;
        private bool Busy => state == "thinking" || state == "working";
        public bool FreeToGreet =>
            Automatic && !Busy && Ready && !(leaseSource == "conversation" && time() < lease);

        public Behavior(PetWindow window, Func<long> clock = null)
        {
            pet = window;
            time = clock ?? (() => Clock.Ms);
            pet.ActionChanged += id =>
            {
                if (id == null) source = "none";
            };
            Hold(3000);
        }

        public void SetState(string value, int duration = 0)
        {
            state = value;
            settle = duration > 0 ? time() + duration : 0;
            if (Busy) CancelLease();
            pet.SetState(value == "idle" && Scene == "sleepy" ? "sleepy" : value);
        }

        private void Change(string scene)
        {
            Scene = scene;
            pending = null;
            pet.SetScene(scene);
            if (state == "idle" || state == "sleepy") SetState("idle");
        }

        private void CancelLease()
        {
            lease = 0;
            leaseSource = null;
            wakeThenGreet = false;
        }
        public void CancelGreeting()
        {
            if (leaseSource == "greeting")
            {
                CancelLease();
                next = 0;
            }
        }
        public void Hold(int ms = 3000) { protectedUntil = Math.Max(protectedUntil, time() + ms); }
        public void SetMode(string value)
        {
            Mode = value;
            CancelLease();
            pending = null;
            next = 0;
        }
        public void Select(string scene, string id = null)
        {
            SetMode("manual");
            Change(scene);
            if (id != null)
                Play(id, "manual", 400);
            else if (scene != null)
                Rotate(true);
            else
                Hold();
        }
        public void Play(string id, string origin, int padding = 0)
        {
            var action = Catalog.Action(id);
            pet.Play(id);
            source = origin;
            if (action != null)
            {
                if (!recent.ContainsKey(action.scene)) recent[action.scene] = new Queue<string>();
                var q = recent[action.scene];
                q.Enqueue(id);
                while (q.Count > 3)
                    q.Dequeue();
            }
            Hold((action?.durationMs ?? 1600) + padding);
            var scene = Catalog.Scene(Scene);
            if (scene != null)
                next = time() + (int)(random.Next(scene.intervalMs[0], scene.intervalMs[1] + 1) * Frequency);
        }

        private void Rotate(bool first = false)
        {
            var choices = Catalog.Actions.Where(a => a.scene == Scene && !(Mode == "auto" && a.id == "sleepyWake"))
                              .ToArray();
            if (choices.Length == 0) return;
            var item = choices[0];
            Queue<string> last;
            if (!first && recent.TryGetValue(Scene, out last))
            {
                var pool = choices.Where(a => !last.Contains(a.id)).ToArray();
                if (pool.Length > 0) item = pool[random.Next(pool.Length)];
            }
            Play(item.id, Mode == "manual" ? "manual" : leaseSource == "greeting" ? "greeting" : "scheduler");
        }

        public void Greet()
        {
            if (!FreeToGreet) return;
            wakeThenGreet = Scene == "sleepy";
            Change("welcome");
            leaseSource = "greeting";
            if (wakeThenGreet)
            {
                Play("sleepyWake", "greeting");
                lease = long.MaxValue;
            }
            else
            {
                Rotate();
                lease = time() + 6000;
            }
        }
        private bool AllowModel(string scene)
        {
            var def = Catalog.Scene(scene);
            if (def == null || scene == "welcome") return false;
            if (phase == "disabled") return true;
            if (phase == "off-hours") return def.group != "work";
            return def.group == "work" || scene == "break" || scene == "comfort" ||
                   (scene == "sleepy" && idle >= 180);
        }
        public bool Apply(Decision result, bool automatic, int interval)
        {
            var action = Catalog.Action(result.action);
            if (action == null || result.scene != action.scene) return false;
            if (automatic && (!Automatic || Busy || !Ready || !AllowModel(result.scene) ||
                              (recent.ContainsKey(result.scene) && recent[result.scene].Contains(action.id))))
                return false;
            CancelLease();
            Change(result.scene);
            lease = time() + Math.Max(action.durationMs, Math.Min(900000, interval));
            leaseSource = automatic ? "model" : "conversation";
            Play(action.id, automatic ? "scheduler" : "conversation", 400);
            next = protectedUntil;
            SetState(result.state, result.state == "happy" ? 2600 : 0);
            return true;
        }
        public void Configure(int idleSeconds, string routine, string frequency, bool blocked)
        {
            idle = idleSeconds;
            if (phase != routine && leaseSource != "conversation") CancelLease();
            phase = routine;
            Blocked = blocked;
            if (blocked) CancelGreeting();
            double factor = phase == "off-hours" || frequency == "low" ? 2 : frequency == "high" ? 0.75 : 1;
            if (Frequency != factor)
            {
                long now = time();
                next = now + (long)(Math.Max(0, next - now) * factor / Frequency);
                Frequency = factor;
            }
        }

        public void Step()
        {
            long now = time();
            if (settle > 0 && now >= settle) SetState("idle");
            if (Mode == "paused") return;
            if (Mode == "auto")
            {
                if (now >= lease) CancelLease();
                var target = Busy                                ? "focus"
                             : lease > now                       ? Scene
                             : idle < 30 && phase != "off-hours" ? "focus"
                             : idle < 180                        ? "idle"
                                                                 : "sleepy";
                pending = target == Scene ? null : target;
                if (Blocked || !Ready) return;
                if (wakeThenGreet)
                {
                    wakeThenGreet = false;
                    lease = now + 6000;
                    Rotate();
                    return;
                }
                if (pending != null)
                {
                    Change(pending);
                    Rotate();
                    return;
                }
            }
            if (!Blocked && Ready && Scene != null && now >= next) Rotate();
        }
        public PetBehaviorReport Report()
        {
            string why = Mode == "paused"       ? "paused"
                         : Mode == "manual"     ? "manual"
                         : Blocked              ? "interaction"
                         : Busy                 ? "busy"
                         : lease > time()       ? leaseSource
                         : idle >= 180          ? "long-idle"
                         : idle >= 30           ? "short-idle"
                         : phase == "work"      ? "work-active"
                         : phase == "off-hours" ? "off-hours"
                                                : "active";
            return new PetBehaviorReport { mode = Mode,
                                           scene = Scene,
                                           pendingScene = pending,
                                           action = pet.ActiveAction,
                                           actionSource = source,
                                           ready = true,
                                           reason = why,
                                           activity = idle < 30    ? "active"
                                                      : idle < 180 ? "idle"
                                                                   : "away" };
        }
        public string Describe()
        {
            var why = Report();
            string message;
            switch (why.reason)
            {
            case "interaction":
                message = "正在交互或免打扰，暂缓自动播放";
                break;
            case "busy":
                message = "正在处理对话或任务";
                break;
            case "manual":
                message = "手动选择";
                break;
            case "paused":
                message = "已暂停自动动作";
                break;
            case "model":
                message = "模型建议";
                break;
            case "conversation":
                message = "回应你的对话";
                break;
            case "greeting":
                message = "本地问候";
                break;
            case "work-active":
                message = "工作时段，安静陪伴";
                break;
            case "off-hours":
                message = "非工作时段，降低频率";
                break;
            case "short-idle":
                message = "短暂空闲";
                break;
            case "long-idle":
                message = "长时间离开";
                break;
            default:
                message = "本地自动陪伴";
                break;
            }
            if (!pet.Visible) message = "已隐藏，暂停绘制";
            return (Catalog.Scene(Scene)?.label ?? "基础互动") + " · " + Catalog.Name(pet.ActiveAction) + "　" +
                   message +
                   (pending == null ? ""
                                    : "\n待切换至" + Catalog.Scene(pending)?.label + "，" +
                                          (Blocked ? "正在等待交互结束" : "等待当前动作及保护期结束"));
        }
    }

    internal sealed class Touch
    {
        private string region, last;
        private int step;
        private long lastTap = -10000, rest;
        private static readonly string[] Head = { "tap", "shy", "comfortTilt", "comfortStay" };
        private static readonly string[] Body = { "welcomeBow", "comfortLean", "comfortNuzzle", "comfortStay" };
        public static string Hit(Point pt, Size s)
        {
            if (s.Width <= 0 || s.Height <= 0 || pt.X < 0 || pt.Y < 0 || pt.X > s.Width || pt.Y > s.Height)
                return null;
            double scale = Math.Min(s.Width, s.Height) / 512.0 * 1.08;
            double x = (pt.X - s.Width / 2.0) / scale + 256,
                   y = (pt.Y - s.Height / 2.0 - 8 * s.Height / 260.0) / scale + 256;
            bool Ellipse(int cx, int cy, int rx, int ry) =>
                Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2) <= 1;
            if (x >= 202 && x <= 310 && y >= 246 && y <= 288) return null;
            if (Ellipse(256, 184, 124, 124) || Ellipse(130, 234, 30, 58) || Ellipse(382, 234, 30, 58))
                return "head";
            return Ellipse(242, 338, 58, 30) ? "body" : null;
        }
        public void Reset()
        {
            last = region = null;
            lastTap = -10000;
            step = 0;
            rest = 0;
        }
        public string Tap(string where,long now)
        {
            if (now < lastTap) Reset();
            if (last != null && (now < rest || now - lastTap < 450)) return last;
            step =
                where == region && now - lastTap <= 2200 ? Math.Min(step + 1, 3) : 0;
            lastTap = now;
            region =
                where;
            if (step == 3) rest = now + 3200;
            return last=(where=="head"?Head:Body)[step];
        }
    }
}
