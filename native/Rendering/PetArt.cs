using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace XiaoErduo
{
    // Each pet owns its images. Only the ten moving body layers are permanent.
    // A scene can show up to two props (the bowl and the biscuit).
    internal sealed class PetArt : IDisposable
    {
        private const string Bone = "layered/bone_treat.png";
        private const string Ball = "layered/toy_ball.png";
        private const string Biscuit = "scenes/snack_biscuit.png";
        private readonly Dictionary<string, Bitmap> body = new Dictionary<string, Bitmap>();
        private readonly List<KeyValuePair<string, Bitmap>> props = new List<KeyValuePair<string, Bitmap>>(2);
        private readonly ImageAttributes fade = new ImageAttributes();
        private readonly ColorMatrix opacity = new ColorMatrix();
        private readonly double scale;
        private readonly int edge;
        private Font sleepFont;

        public PetArt(int pixels)
        {
            edge = pixels;
            scale = pixels * 1.08 / 512;
            try
            {
                Add("shadow", 320);
                Add("tail", 92);
                Add("body", 240);
                Add("left_ear", 112);
                Add("right_ear", 112);
                Add("head", 280);
                Add("eyes_open", 166);
                Add("eyes_closed", 166);
                Add("mouth_idle", 66);
                Add("mouth_happy", 88);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Add(string name, int width)
        {
            body.Add(name, Load("layered/" + name + ".png", width));
        }

        private Bitmap Load(string path, double width)
        {
            // Decode once at load time. Keep a little extra resolution for
            // rotation and subpixel movement, without retaining the source PNG.
            using (var stream = Catalog.Resource("dog/" + path))
            using (var original = new Bitmap(stream))
            {
                int w = Math.Min(original.Width, (int)Math.Ceiling(width * scale * 1.5));
                int h = Math.Max(1, (int)Math.Round(w * (double)original.Height / original.Width));
                var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                try
                {
                    using (var g = Graphics.FromImage(result))
                    using (var edges = new ImageAttributes())
                    {
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(original, new Rectangle(0, 0, w, h), 0, 0, original.Width,
                            original.Height, GraphicsUnit.Pixel, edges);
                    }
                    return result;
                }
                catch
                {
                    result.Dispose();
                    throw;
                }
            }
        }

        private Bitmap Prop(string path, double width)
        {
            for (int i = 0; i < props.Count; ++i)
            {
                var found = props[i];
                if (found.Key != path) continue;
                if (i + 1 != props.Count)
                {
                    props.RemoveAt(i);
                    props.Add(found);
                }
                return found.Value;
            }
            if (props.Count == 2)
            {
                props[0].Value.Dispose();
                props.RemoveAt(0);
            }
            var image = Load(path, width);
            props.Add(new KeyValuePair<string, Bitmap>(path, image));
            return image;
        }

        public void Prepare(string id, SceneActionDefinition definition)
        {
            if (definition != null)
            {
                var prop = Catalog.Prop(definition.scene);
                Prop(prop.url, prop.width);
                if (id == "snackNibble") Prop(Biscuit, 95);
            }
            else if (id == "bone") Prop(Bone, 140);
            else if (id == "play") Prop(Ball, 70);
        }

        internal int PropCount { get { return props.Count; } }

        private void Draw(Graphics g, Bitmap image, double x, double y, double width,
            double radians = 0, double alpha = 1)
        {
            if (alpha <= 0) return;
            var saved = g.Save();
            g.TranslateTransform((float)x, (float)y);
            if (radians != 0) g.RotateTransform((float)(radians * 360 / PetMotion.Tau));
            float ratio = (float)(width / image.Width);
            g.ScaleTransform(ratio, ratio);
            g.TranslateTransform(-0.5f * image.Width, -0.5f * image.Height);
            var rect = new Rectangle(0, 0, image.Width, image.Height);
            if (alpha < 1)
            {
                opacity.Matrix33 = (float)alpha;
                fade.SetColorMatrix(opacity);
                g.DrawImage(image, rect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, fade);
            }
            else g.DrawImage(image, rect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            g.Restore(saved);
        }

        private void DrawProp(Graphics g, SceneProp prop, ScenePose pose)
        {
            if (pose.propAlpha <= 0) return;
            Draw(g, Prop(prop.url, prop.width), prop.x + pose.propX, prop.y + pose.propY,
                prop.width, pose.propRotation, pose.propAlpha);
        }

        public void Paint(Graphics g, string state, string id, SceneActionDefinition action,
            ScenePose a, ScenePose idle, PetMotion.BasePose rest, double seconds,
            double pointer, bool carried, double sleepingSeconds)
        {
            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TranslateTransform(edge * 0.5f, edge * (0.5f + 8f / 260));
            g.ScaleTransform((float)scale, (float)scale);
            g.TranslateTransform(-256, -256);
            var prop = action == null ? null : Catalog.Prop(action.scene);
            double slow = Math.Sin(seconds * PetMotion.Tau * 0.35);
            bool sleepy = state == "sleepy" && id != "sleepyWake";
            bool closed = sleepy || seconds % 4.2 > 3.95 || idle.eyesClosed >= 0.5 || a.eyesClosed >= 0.5;
            bool smile = a.smile >= 0.5 || (action == null && state == "happy");

            Draw(g, body["shadow"], 256, 450, 320 * (1 + idle.shadowScale + a.shadowScale));
            if (prop != null && prop.behind) DrawProp(g, prop, a);
            Draw(g, body["tail"], 130 + idle.bodyX + a.bodyX, 380 + rest.Breath * 2 + idle.bodyY + a.bodyY, 92, rest.Tail);
            Draw(g, body["body"], 256 + idle.bodyX + a.bodyX, 356 + rest.Breath * 2 + idle.bodyY + a.bodyY, 240);

            var beforeHead = g.Save();
            g.TranslateTransform((float)(256 + a.headX),
                (float)(218 + rest.Breath * 3 + rest.HeadY + idle.headY + a.headY - (carried ? 4 : 0)));
            double turn = pointer * 0.06 + slow * 0.015 + rest.Rotation + idle.headRotation + a.headRotation - (carried ? 0.035 : 0);
            g.RotateTransform((float)(Math.Max(-0.2, Math.Min(0.2, turn)) * 360 / PetMotion.Tau));
            Draw(g, body["left_ear"], 128, 0, 112, -0.05 + slow * 0.035 + idle.leftEarRotation + a.leftEarRotation + (carried ? 0.06 : 0));
            Draw(g, body["right_ear"], -128, 0, 112, 0.05 - slow * 0.035 + idle.rightEarRotation + a.rightEarRotation - (carried ? 0.06 : 0));
            Draw(g, body["head"], 0, -40, 280);
            Draw(g, body[closed ? "eyes_closed" : "eyes_open"], 0, -30, 166);
            if (smile) Draw(g, body["mouth_happy"], 0, 40, 88);
            else Draw(g, body["mouth_idle"], 0, 26, 66);
            if (id == "snackNibble") Draw(g, Prop(Biscuit, 95), 0, 48, 95, 0, a.propAlpha);
            g.Restore(beforeHead);

            if (id == "bone") Draw(g, Prop(Bone, 140), 256, 404, 140, 0, a.propAlpha);
            if (id == "play") Draw(g, Prop(Ball, 70), 358 + a.propX, 415 + a.propY, 66, a.propRotation, a.propAlpha);
            if (prop != null && !prop.behind) DrawProp(g, prop, a);
            if (sleepy) DrawSleep(g, sleepingSeconds);
            g.ResetTransform();
        }

        private void DrawSleep(Graphics g, double seconds)
        {
            if (sleepFont == null) sleepFont = new Font("Segoe UI", 24, FontStyle.Bold, GraphicsUnit.Pixel);
            g.ResetTransform();
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(edge / 260f, edge / 260f);
            for (int i = 0; i < 3; ++i)
            {
                double age = seconds - 0.45 * i;
                if (age <= 0) continue;
                double t = age % 2.8 / 2.8;
                double alpha = t < 0.18 ? t / 0.18 : t < 0.72 ? 1 - 0.1 * (t - 0.18) / 0.54 : 0.9 * (1 - t) / 0.28;
                float shift = (float)PetMotion.Smooth(t);
                float size = (i == 0 ? 15 : i == 1 ? 20 : 26) * (0.82f + shift * 0.34f);
                var saved = g.Save();
                g.TranslateTransform(212 - shift * 36 - size, 122 - shift * 64 - size);
                g.ScaleTransform(size / 24, size / 24);
                using (var glow = new SolidBrush(Color.FromArgb((int)(217 * alpha), 255, 255, 255)))
                using (var ink = new SolidBrush(Color.FromArgb((int)(209 * alpha), 70, 82, 120)))
                {
                    g.DrawString("Z", sleepFont, glow, 0, 1);
                    g.DrawString("Z", sleepFont, ink, 0, 0);
                }
                g.Restore(saved);
            }
        }

        public void Dispose()
        {
            foreach (var image in body.Values) image.Dispose();
            body.Clear();
            foreach (var entry in props) entry.Value.Dispose();
            props.Clear();
            fade.Dispose();
            sleepFont?.Dispose();
        }
    }
}
