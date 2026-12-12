using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace XiaoErduo
{
    internal sealed class SceneDefinition
    {
        public string id, label, group, description;
        public bool quiet;
        public int[] intervalMs;
    }

    internal struct ScenePose
    {
        public double bodyX, bodyY, headX, headY, headRotation, leftEarRotation, rightEarRotation;
        public double tailAmplitude, shadowScale, eyesClosed, smile, propX, propY, propRotation, propAlpha;
    }

    internal sealed class SceneKeyframe
    {
        public double at;
        public ScenePose pose;
    }

    internal sealed class SceneActionDefinition
    {
        public string id, label, scene, description;
        public int durationMs;
        public SceneKeyframe[] keyframes;
    }

    internal sealed class SceneProp
    {
        public string url;
        public double x, y, width;
        public bool behind;
    }

    internal static class Catalog
    {
        // Matches the embedded scene, motion and prop definitions in Assets/catalog.json.
        private sealed class Data
        {
            public SceneDefinition[] scenes;
            public SceneActionDefinition[] actions;
            public Dictionary<string, SceneProp> props;
        }

        public static readonly string[] Legacy = { "tap",   "jump", "wave", "play", "playBow",
                                                   "sleep", "run",  "bone", "shy" };
        public static readonly string[] LegacyNames = { "摸摸", "跳跃",   "问候", "玩耍", "邀玩",
                                                        "打盹", "原地跑", "骨头", "害羞" };
        private static readonly Data data = new JavaScriptSerializer().Deserialize<Data>(Text("catalog.json"));
        private static readonly Dictionary<string, SceneDefinition> scenes = data.scenes.ToDictionary(s => s.id);
        private static readonly Dictionary<string, SceneActionDefinition> actions =
            data.actions.ToDictionary(a => a.id);
        public static SceneDefinition[] Scenes
        {
            get {
                return data.scenes;
            }
        }
        public static SceneActionDefinition[] Actions
        {
            get {
                return data.actions;
            }
        }
        public static SceneDefinition Scene(string id)
        {
            SceneDefinition s;
            return id != null && scenes.TryGetValue(id, out s) ? s : null;
        }
        public static SceneActionDefinition Action(string id)
        {
            SceneActionDefinition a;
            return id != null && actions.TryGetValue(id, out a) ? a : null;
        }
        public static SceneProp Prop(string id)
        {
            SceneProp p;
            return id != null && data.props.TryGetValue(id, out p) ? p : null;
        }
        public static string Name(string id)
        {
            int i = Array.IndexOf(Legacy, id);
            return i >= 0 ? LegacyNames[i] : Action(id)?.label ?? "待机";
        }
        public static Stream Resource(string name)
        {
            return typeof(Catalog).Assembly.GetManifestResourceStream(name) ??
                   throw new FileNotFoundException(name);
        }
        public static string Text(string name)
        {
            using (var reader = new StreamReader(Resource(name))) return reader.ReadToEnd();
        }
    }
}
