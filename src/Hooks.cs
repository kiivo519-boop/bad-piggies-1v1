using System;
using System.IO;
using UnityEngine;

namespace BadPiggiesVersus
{
    // Called from the patched Assembly-CSharp. Outside a 1v1 match every hook leaves the game untouched.
    public static class Hooks
    {
        private static bool loaded;
        private static Match M { get { return Match.Current; } }

        public static string GetSavePath()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../CoopSaves"));
            Directory.CreateDirectory(path);
            return path;
        }
        public static void Initialize()
        {
            if (loaded) return;
            loaded = true;
            Application.runInBackground = true;
            GameObject manager = new GameObject("BadPiggiesVersus");
            UnityEngine.Object.DontDestroyOnLoad(manager);
            manager.AddComponent(typeof(Match));
        }
        public static bool BlockState(int state) { return M != null && M.OnState((LevelManager.GameState)state); }
        public static bool BlockUi(UIEvent e) { return M != null && M.OnUi(e.type); }
        public static bool BlockTouch(BasePart part) { return M != null && M.OnTouch(part, false, Vector3.zero); }
        public static bool BlockTouchAt(BasePart part, Vector3 at) { return M != null && M.OnTouch(part, true, at); }
        public static bool BlockEngines(Contraption c) { return M != null && M.OnEngines(c); }
        public static bool BlockExplode(TNT part) { return M != null && M.OnBurst(part, Msg.Boom); }
        public static bool BlockPop(Balloon part) { return M != null && M.OnBurst(part, Msg.Pop); }
        // The game would turn a weapon away from the frame it was just attached to.
        public static bool KeepFacing(BasePart part) { return part is BracketPart; }
        public static bool InArena() { return M != null && M.InArena; }
        public static int Stock(int type) { return Arena.Stock((BasePart.PartType)type); }

        // Both vehicles number their connected components from zero. Without this, hits between
        // opponents look like hits inside one vehicle and make no sound, dust or damage.
        public static int Component(BasePart part)
        { return part.ConnectedComponent + (M != null && M.IsRight(part) ? 100000 : 0); }

        public static void BeforeLevel(LevelManager level) { if (InArena()) Arena.Prepare(level); }
        public static void PartOrder(System.Collections.Generic.Dictionary<BasePart.PartType, int> order) { ModParts.Order(order); }

        // Powered wheels always push to the right. The right-hand vehicle faces left, and the lever reverses either.
        private static bool Leftward(BasePart part) { return (M != null && M.IsRight(part)) ^ GearPart.Reversed(part); }
        public static Vector3 WheelForward(BasePart part) { return Leftward(part) ? -Vector3.forward : Vector3.forward; }
        public static Vector3 WheelRight(Transform t, BasePart part) { return Leftward(part) ? -t.right : t.right; }
        public static float WheelTurn(BasePart part) { return Leftward(part) ? 360f : -360f; }

        public static Rect ExpandView(Rect box) { return M == null ? box : M.ExpandView(box); }
    }
}
