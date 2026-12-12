using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace XiaoErduo
{
    // Called only by the explicit self-test. Uses the real embedded catalog,
    // image decoder and painter without a visible window or user interaction.
    internal static class RenderTests
    {
        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidDataException("Rendering test failed: " + detail);
        }

        private static double[] Channels(ScenePose p)
        {
            return new[] {
                p.bodyX, p.bodyY, p.headX, p.headY, p.headRotation, p.leftEarRotation,
                p.rightEarRotation, p.tailAmplitude, p.shadowScale, p.eyesClosed,
                p.smile, p.propX, p.propY, p.propRotation, p.propAlpha
            };
        }

        private static void VerifyCurves(SceneActionDefinition action)
        {
            var keys = action.keyframes;
            Require(keys.Length >= 2 && keys[0].at == 0 && keys[keys.Length - 1].at == 1, action.id + " endpoints");
            double firstClosed = keys.Where(k => k.pose.eyesClosed >= 0.5).Select(k => k.at).FirstOrDefault();
            for (int i = 1; i < keys.Length; i++)
            {
                var left = keys[i - 1];
                var right = keys[i];
                Require(right.at > left.at, action.id + " key order");
                var a = Channels(left.pose);
                var b = Channels(right.pose);
                // Check smoothstep interpolation at the keys and three points inside each interval.
                for (int quarter = 0; quarter <= 4; ++quarter)
                {
                    double u = quarter * 0.25;
                    double time = left.at * (1 - u) + right.at * u;
                    double eased = 3 * u * u - 2 * u * u * u;
                    var actual = Channels(PetMotion.Sample(action.id, action, time));
                    for (int c = 0; c < actual.Length; ++c)
                    {
                        double expected = a[c] + (b[c] - a[c]) * eased;
                        // The renderer keeps the eyes shut on entry to the waking pose.
                        if (action.id == "sleepyWake" && c == 9 && time < firstClosed) expected = 1;
                        if (!(Math.Abs(actual[c] - expected) <= 1e-8))
                            throw new InvalidDataException($"Pose mismatch {action.id} key {i}, t={time}, channel {c}");
                    }
                }
            }
        }

        private static int Digest(Bitmap frame, ref byte[] scratch)
        {
            var rect = new Rectangle(Point.Empty, frame.Size);
            var data = frame.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int length = data.Stride * data.Height;
                if (scratch == null || scratch.Length != length) scratch = new byte[length];
                Marshal.Copy(data.Scan0, scratch, 0, length);
            }
            finally { frame.UnlockBits(data); }
            int opaque = 0, hash = 17;
            for (int i = 0; i < scratch.Length; i += 4)
            {
                if (scratch[i + 3] > 128) ++opaque;
                hash = unchecked((hash * 31 + scratch[i + 2]) * 31 + scratch[i + 3]);
            }
            int pixels = frame.Width * frame.Height;
            Require(scratch[3] == 0 && opaque > pixels / 10 && opaque < pixels * 9 / 10,
                "empty frame or missing transparent background");
            return hash;
        }

        internal static void Run(string emptyRoot)
        {
            Directory.CreateDirectory(emptyRoot);
            string[] ids = Catalog.Legacy.Concat(Catalog.Actions.Select(a => a.id)).ToArray();
            Require(Catalog.Scenes.Length == 22 && ids.Length == 119 && ids.Distinct().Count() == 119, "catalog");
            foreach (var action in Catalog.Actions) VerifyCurves(action);
            Require(Math.Abs(PetMotion.Smooth(0.11 / PetMotion.BlendSeconds) - 0.5) < 1e-9, "220ms transition");
            Require(PetMotion.Sample("jump", null, 0.5).bodyY == -20, "jump apex");
            Require(PetMotion.Sample("tap", null, 0.5).eyesClosed == 1, "tap eyes");
            Require(PetMotion.Sample("play", null, 1).propAlpha == 0, "hide ball");
            const int columns = 12, width = 180, height = 180;
            byte[] scratch = null;
            var events = new List<string>();
            var times = new[] { 0, 0.23, 0.52, 0.83, 1 };
            using (var pet = new PetWindow())
            using (var sheet = new Bitmap(columns * width, (ids.Length + columns - 1) / columns * height))
            using (var g = Graphics.FromImage(sheet))
            using (var caption = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(231, 235, 242));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                pet.ActionChanged += id => events.Add(id);
                for (int index = 0; index < ids.Length; ++index)
                {
                    string id = ids[index];
                    var samples = new HashSet<int>();
                    foreach (double time in times)
                    using (var frame = pet.RenderFrameForTest(id, time))
                    {
                        samples.Add(Digest(frame, ref scratch));
                        Require(pet.CachedPropCount <= 2, id + " prop cache");
                        if (id == "snackNibble") Require(pet.CachedPropCount == 2, "snack layers");
                        Require(pet.ActiveAction == null && events.Count == 0, id + " side effects");
                        if (time != 0.52) continue;
                        int x = index % columns * width, y = index / columns * height;
                        g.DrawString(id, caption, Brushes.MidnightBlue, x + 8, y + 2);
                        g.DrawImage(frame, new Rectangle(x + 10, y + 16, 160, 160));
                    }
                    Require(samples.Count >= 4, id + " insufficient motion");
                }
                sheet.Save(Path.Combine(emptyRoot, "sheet.png"), ImageFormat.Png);
                pet.Play("play");
                pet.Play("jump");
                pet.SetCarried(true);
                pet.SetQuiet(true);
                using (pet.RenderFrameForTest("sleepyNod", 0.5))
                    Require(pet.ActiveAction == "jump" && events.SequenceEqual(new[] { "play", "jump" }),
                        "sampling replaced or restarted an active action");
            }
        }
    }
}
