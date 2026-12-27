using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace BadPiggiesVersus
{
    public sealed class PartRow
    {
        public int X, Y, Type, Rotation;
        public bool Flipped;
    }

    // Everything that turns one of the game's own sandboxes into a two-player arena.
    public static class Arena
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int MaxParts = 200;

        public const int Columns = 12, Rows = 8;
        // Runs while the level wakes up, before it measures its grid and reads its parts.
        public static void Prepare(LevelManager level)
        {
            List<int> rows = new List<int>();
            for (int i = 0; i < Rows; i++) rows.Add((1 << Columns) - 1);
            level.m_constructionGridRows = rows;
            level.m_secondStarConstructionGridRows = new List<int>(rows);
            ModParts.Register();
        }
        // Breaks every joint of one part, including the one that holds a pig inside its frame.
        public static void Detach(BasePart part)
        {
            bool any = false;
            foreach (object entry in (System.Collections.IEnumerable)Joints.GetValue(part.contraption))
            {
                Type t = entry.GetType(); Joint joint = (Joint)t.GetField("joint").GetValue(entry);
                if (joint == null || ((BasePart)t.GetField("partA").GetValue(entry) != part && (BasePart)t.GetField("partB").GetValue(entry) != part)) continue;
                UnityEngine.Object.Destroy(joint); any = true;
            }
            if (any && part.gameObject.activeInHierarchy) part.OnJointBreak(0);
        }

        public static void Load(string id)
        {
            GameManager game = GameManager.Instance;
            SandboxLevels.LevelData data = game.gameData.m_sandboxLevels.GetLevelData(id);
            if (data == null) throw new InvalidOperationException("Unknown arena " + id);
            GameObject holder = GameObject.Find("VersusSandboxSelector");
            if (holder == null)
            {
                // The game keeps the selector of the sandbox menu; the main menu does not have one.
                holder = new GameObject("VersusSandboxSelector");
                holder.SetActive(false);
                SandboxSelector created = holder.AddComponent<SandboxSelector>();
                created.m_sandboxLevels = game.gameData.m_sandboxLevels;
                created.enabled = false;
                holder.SetActive(true);
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            game.OpenSandboxEpisode(holder.GetComponent<SandboxSelector>());
            // Leaving the arena through the pause menu returns to this scene.
            typeof(GameManager).GetField("m_currentEpisode", Hidden).SetValue(game, "MainMenu");
            game.LoadSandboxLevel(id);
        }

        // Equal, finite stock of the original parts for both players.
        public static int Stock(BasePart.PartType type)
        {
            switch (type)
            {
                case BasePart.PartType.Pig: return 1;
                case BasePart.PartType.WoodenFrame: return 60;
                case BasePart.PartType.MetalFrame: return 40;
                case ModParts.Gun: return 3;
                case ModParts.Mortar: return 2;
                case ModParts.Ram: return 6;
                case ModParts.Saw: return 4;
                case ModParts.Gear: return 1;
                case BasePart.PartType.KingPig:
                case BasePart.PartType.Egg:
                case BasePart.PartType.Unknown: return 0;
                default: return 20;
            }
        }

        public static List<PartRow> Read(Contraption source)
        {
            List<PartRow> rows = new List<PartRow>();
            foreach (BasePart part in source.Parts)
            {
                if (part == null) continue;
                PartRow row = new PartRow();
                row.X = part.m_coordX; row.Y = part.m_coordY; row.Type = (int)part.m_partType;
                row.Rotation = (int)part.m_gridRotation; row.Flipped = part.m_flipped;
                rows.Add(row);
            }
            // Same order on both computers, whatever order the parts were placed in.
            rows.Sort(delegate(PartRow a, PartRow b)
            { int c = a.Y.CompareTo(b.Y); if (c == 0) c = a.X.CompareTo(b.X); return c != 0 ? c : a.Type.CompareTo(b.Type); });
            return rows;
        }
        public static void Write(BinaryWriter w, List<PartRow> rows)
        {
            w.Write((byte)rows.Count);
            foreach (PartRow r in rows)
            { w.Write((sbyte)r.X); w.Write((sbyte)r.Y); w.Write((byte)r.Type); w.Write((byte)(r.Rotation | (r.Flipped ? 4 : 0))); }
        }
        // Data from the other computer: never trust counts, types or cells.
        public static List<PartRow> ReadRows(BinaryReader r)
        {
            int count = r.ReadByte();
            if (count > MaxParts) throw new FormatException("Too many parts");
            Dictionary<int, int> used = new Dictionary<int, int>();
            List<PartRow> rows = new List<PartRow>();
            for (int i = 0; i < count; i++)
            {
                PartRow row = new PartRow();
                row.X = r.ReadSByte(); row.Y = r.ReadSByte(); row.Type = r.ReadByte();
                int orientation = r.ReadByte();
                row.Rotation = orientation & 3; row.Flipped = (orientation & 4) != 0;
                if (orientation > 7 || row.Type <= 0 || (row.Type >= (int)BasePart.PartType.MAX && !ModParts.Is((BasePart.PartType)row.Type)) || Math.Abs(row.X) > 40 || row.Y < 0 || row.Y > 40)
                    throw new FormatException("Invalid part");
                int n; used.TryGetValue(row.Type, out n); used[row.Type] = ++n;
                if (n > Stock((BasePart.PartType)row.Type)) throw new FormatException("Part limit " + row.Type);
                rows.Add(row);
            }
            return rows;
        }

        // Builds a vehicle the way LevelManager.BuildContraption does, optionally mirrored.
        public static Contraption Build(List<PartRow> rows, Vector3 position, bool mirrored)
        {
            GameData data = WPFMonoBehaviour.gameData;
            Contraption vehicle = ((Transform)UnityEngine.Object.Instantiate(data.m_contraptionPrefab, position, Quaternion.identity)).GetComponent<Contraption>();
            foreach (PartRow row in rows)
            {
                GameObject prefab = data.GetPart((BasePart.PartType)row.Type);
                if (prefab == null) throw new FormatException("Part missing in this game: " + row.Type);
                GameObject copy = (GameObject)UnityEngine.Object.Instantiate(prefab);
                copy.SetActive(true);
                BasePart part = copy.GetComponent<BasePart>();
                part.PrePlaced();
                vehicle.SetPartAt(mirrored ? -row.X : row.X, row.Y, part, false);
                if (row.Flipped) part.SetFlipped(true); else part.SetRotation((BasePart.GridRotation)row.Rotation);
                if (mirrored) Mirror(part);
            }
            foreach (BasePart part in vehicle.Parts) part.ChangeVisualConnections();
            return vehicle;
        }

        private static void Mirror(BasePart part)
        {
            if (part.m_autoAlign == BasePart.AutoAlignType.FlipVertically) { part.SetFlipped(!part.m_flipped); return; }
            if (part.m_autoAlign != BasePart.AutoAlignType.Rotate) return;
            int original = (int)part.m_gridRotation;
            BasePart.Direction effect = MirrorOf(part.EffectDirection());
            BasePart.JointConnectionDirection joint = MirrorOf(part.GetJointConnectionDirection());
            BasePart.JointConnectionDirection custom = MirrorOf(part.GetCustomJointConnectionDirection());
            int best = original, bestScore = -1;
            for (int r = 0; r < 4; r++)
            {
                part.SetRotation((BasePart.GridRotation)r);
                int score = (part.EffectDirection() == effect ? 6 : 0) + (part.GetJointConnectionDirection() == joint ? 4 : 0)
                    + (part.GetCustomJointConnectionDirection() == custom ? 4 : 0) + (r == original ? 1 : 0);
                if (score > bestScore) { bestScore = score; best = r; }
            }
            part.SetRotation((BasePart.GridRotation)best);
        }
        private static BasePart.Direction MirrorOf(BasePart.Direction d)
        { return d == BasePart.Direction.Left ? BasePart.Direction.Right : d == BasePart.Direction.Right ? BasePart.Direction.Left : d; }
        private static BasePart.JointConnectionDirection MirrorOf(BasePart.JointConnectionDirection d)
        {
            return d == BasePart.JointConnectionDirection.Left ? BasePart.JointConnectionDirection.Right
                : d == BasePart.JointConnectionDirection.Right ? BasePart.JointConnectionDirection.Left : d;
        }

        public static float Ground(float x, float top)
        {
            RaycastHit hit;
            return Physics.Raycast(new Vector3(x, top, 0), -Vector3.up, out hit, 400, 1 << LayerMask.NameToLayer("Ground")) ? hit.point.y : Single.NaN;
        }

        private static readonly FieldInfo Proto = typeof(LevelManager).GetField("m_contraptionProto", Hidden);
        private static readonly FieldInfo Running = typeof(LevelManager).GetField("m_contraptionRunning", Hidden);
        private static readonly FieldInfo Joints = typeof(Contraption).GetField("m_jointMap", Hidden);
        public static void SetProto(LevelManager level, Contraption c) { Proto.SetValue(level, c); }
        public static void SetRunning(LevelManager level, Contraption c) { Running.SetValue(level, c); }
        public static List<Joint> JointsOf(Contraption c)
        {
            List<Joint> list = new List<Joint>();
            foreach (object entry in (System.Collections.IEnumerable)Joints.GetValue(c))
                list.Add((Joint)entry.GetType().GetField("joint").GetValue(entry));
            return list;
        }
        public static void Save(List<PartRow> rows)
        {
            ContraptionDataset data = new ContraptionDataset();
            foreach (PartRow r in rows) data.AddPart(r.X, r.Y, r.Type, (BasePart.GridRotation)r.Rotation, r.Flipped);
            string scene = GameManager.Instance.CurrentSceneName;
            GameProgress.SetInt(scene + "_contraption", 1);
            WPFPrefs.SaveContraptionDataset(scene, data);
            GameProgress.Save();
        }
    }
}
