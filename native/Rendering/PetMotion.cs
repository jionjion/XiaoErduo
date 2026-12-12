using System;

namespace XiaoErduo
{
    // Values are in the original 512-unit rig. Angles are radians throughout.
    internal static class PetMotion
    {
        public const double Tau = 2 * Math.PI;
        public const double BlendSeconds = 0.22;

        public static int Duration(string id, SceneActionDefinition definition)
        {
            if (definition != null) return definition.durationMs;
            switch (id)
            {
                case "tap": return 750;
                case "jump":
                case "wave":
                case "run": return 900;
                case "shy":
                case "playBow": return 1000;
                case "sleep": return 1200;
                case "bone":
                case "play": return 1600;
                default: return 0;
            }
        }

        public static double Clamp(double progress)
        {
            if (double.IsNaN(progress) || double.IsInfinity(progress)) return 0;
            return Math.Min(1, Math.Max(0, progress));
        }

        public static double Smooth(double progress)
        {
            double t = Clamp(progress);
            return t * t * (3 - 2 * t);
        }

        private static double Mix(double from, double to, double t)
        {
            return from * (1 - t) + to * t;
        }

        // Carry only continuous channels between actions. Eyes, smile and props
        // belong to the new action immediately, even when a previous prop is cached.
        public static ScenePose Blend(ScenePose from, ScenePose to, double t)
        {
            to.bodyX = Mix(from.bodyX, to.bodyX, t);
            to.bodyY = Mix(from.bodyY, to.bodyY, t);
            to.headX = Mix(from.headX, to.headX, t);
            to.headY = Mix(from.headY, to.headY, t);
            to.headRotation = Mix(from.headRotation, to.headRotation, t);
            to.leftEarRotation = Mix(from.leftEarRotation, to.leftEarRotation, t);
            to.rightEarRotation = Mix(from.rightEarRotation, to.rightEarRotation, t);
            to.tailAmplitude = Mix(from.tailAmplitude, to.tailAmplitude, t);
            to.shadowScale = Mix(from.shadowScale, to.shadowScale, t);
            return to;
        }

        private static ScenePose Interpolate(SceneActionDefinition action, double t)
        {
            SceneKeyframe left = null, right = null;
            foreach (var frame in action.keyframes)
            {
                if (frame.at <= t && (left == null || frame.at >= left.at)) left = frame;
                if (frame.at >= t && (right == null || frame.at <= right.at)) right = frame;
            }
            if (left == null) return right == null ? default(ScenePose) : right.pose;
            if (right == null || right.at <= left.at) return left.pose;
            double ratio = Smooth((t - left.at) / (right.at - left.at));
            ScenePose a = left.pose, b = right.pose;
            var sample = Blend(a, b, ratio);
            sample.eyesClosed = Mix(a.eyesClosed, b.eyesClosed, ratio);
            sample.smile = Mix(a.smile, b.smile, ratio);
            sample.propX = Mix(a.propX, b.propX, ratio);
            sample.propY = Mix(a.propY, b.propY, ratio);
            sample.propRotation = Mix(a.propRotation, b.propRotation, ratio);
            sample.propAlpha = Mix(a.propAlpha, b.propAlpha, ratio);
            return sample;
        }

        public static ScenePose Sample(string id, SceneActionDefinition action, double progress)
        {
            double t = Clamp(progress);
            if (action != null)
            {
                var sample = Interpolate(action, t);
                if (id == "sleepyWake")
                {
                    foreach (var frame in action.keyframes)
                    {
                        if (frame.pose.eyesClosed < 0.5) continue;
                        if (t < frame.at) sample.eyesClosed = 1;
                        break;
                    }
                }
                return sample;
            }
            var a = new ScenePose();
            if (id == null) return a;
            double e = Math.Sin(Math.PI * t), sway = Math.Sin(t * 2 * Tau) * e;
            switch (id)
            {
                case "tap":
                    a.headY = 7 * e; a.headRotation = -0.07 * e; a.tailAmplitude = 0.1 * e;
                    a.eyesClosed = t > 0.25 && t < 0.65 ? 1 : 0;
                    a.smile = 1;
                    break;
                case "jump":
                    a.bodyY = a.headY = -20 * e; a.shadowScale = -0.16 * e;
                    a.leftEarRotation = -0.09 * e; a.rightEarRotation = 0.09 * e;
                    a.smile = 1;
                    break;
                case "wave":
                    a.headRotation = 0.12 * e + sway * 0.035; a.leftEarRotation = -0.08 * e;
                    a.rightEarRotation = sway * 0.08; a.tailAmplitude = 0.14 * e;
                    a.smile = 1;
                    break;
                case "play":
                    a.bodyX = sway * 5; a.headX = sway * 3; a.headRotation = -sway * 0.07;
                    a.tailAmplitude = 0.2 * e; a.smile = 1;
                    a.propX = sway * 12; a.propY = -Math.Abs(sway) * 8; a.propRotation = sway * 0.25;
                    a.propAlpha = Math.Min(1, Math.Min(t, 1 - t) * 6);
                    break;
                case "playBow":
                    a.bodyY = 3 * e; a.headY = 10 * e; a.headRotation = 0.06 * e;
                    a.leftEarRotation = 0.05 * e; a.rightEarRotation = -0.05 * e;
                    a.tailAmplitude = 0.12 * e; a.smile = 1;
                    break;
                case "sleep":
                    a.headY = 8 * e; a.headRotation = 0.05 * e; a.eyesClosed = 1;
                    break;
                case "run":
                    double step = Math.Abs(sway);
                    a.bodyY = -step * 6; a.headY = -step * 5; a.headRotation = sway * 0.045;
                    a.leftEarRotation = -sway * 0.08; a.rightEarRotation = sway * 0.08;
                    a.shadowScale = -step * 0.05;
                    break;
                case "bone":
                    a.headY = 7 * e + Math.Sin(t * 4 * Tau) * e * 2;
                    a.headRotation = 0.04 * e; a.tailAmplitude = 0.12 * e; a.smile = 1;
                    a.propAlpha = Math.Min(1, Math.Min(t, 1 - t) * 6);
                    break;
                case "shy":
                    a.headY = 6 * e; a.headRotation = -0.13 * e;
                    a.leftEarRotation = 0.06 * e; a.rightEarRotation = -0.06 * e;
                    a.eyesClosed = t > 0.3 && t < 0.7 ? 1 : 0;
                    break;
            }
            return a;
        }

        public enum Fidget { HeadTilt, LookAround, TailWag, EarPerk, DrowsyNod, BodyShake, Hop }
        public static readonly double[] FidgetSeconds = { 1.5, 2, 1.5, 1.2, 2, 0.8, 1 };

        public static ScenePose IdleMotion(Fidget kind, double progress)
        {
            var p = new ScenePose();
            double t = Clamp(progress);
            double e = Math.Sin(t * Math.PI);
            switch (kind)
            {
                case Fidget.HeadTilt: p.headRotation = e * 0.15; break;
                case Fidget.LookAround: p.headRotation = Math.Sin(t * Tau) * 0.12; break;
                case Fidget.TailWag: p.tailAmplitude = e * 0.2; break;
                case Fidget.EarPerk: p.leftEarRotation = e * 0.08; p.rightEarRotation = -e * 0.08; break;
                case Fidget.DrowsyNod:
                    p.headY = e * 12; p.eyesClosed = t > 0.25 && t < 0.75 ? 1 : 0;
                    break;
                case Fidget.BodyShake:
                    p.bodyX = Math.Sin(t * 4 * Tau) * e * 4; p.headRotation = p.bodyX * 0.01;
                    break;
                case Fidget.Hop:
                    p.bodyY = p.headY = -e * 18; p.shadowScale = -e * 0.15;
                    break;
            }
            return p;
        }

        public struct BasePose
        {
            public double HeadY, Rotation, Breath, Tail;
            public BasePose Add(BasePose value, double scale)
            {
                return new BasePose {
                    HeadY = HeadY + value.HeadY * scale, Rotation = Rotation + value.Rotation * scale,
                    Breath = Breath + value.Breath * scale, Tail = Tail + value.Tail * scale
                };
            }
        }

        public static BasePose Rest(double seconds, string state, string id, bool calm, ScenePose a, ScenePose idle)
        {
            bool asleep = state == "sleepy" || id == "sleep";
            double speed = asleep ? 2 : calm || id == "shy" ? 4 : state == "happy" || id != null ? 12 : 6;
            double amplitude = asleep ? 0.04 + a.tailAmplitude * 0.5 :
                (calm ? 0.05 : 0.16) + idle.tailAmplitude + a.tailAmplitude;
            return new BasePose {
                HeadY = state == "sleepy" && id != "sleepyWake" ? 8 : state == "error" ? 5 : 0,
                Rotation = state == "thinking" ? 0.08 : state == "error" ? -0.06 : 0,
                Breath = Math.Sin(seconds * Tau * (asleep ? 0.35 : 0.8)),
                Tail = Math.Sin(seconds * speed) * amplitude
            };
        }
    }
}
