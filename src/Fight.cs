using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BadPiggiesVersus
{
    public sealed partial class Match
    {
        private sealed class Target { public Vector3 Position, Velocity; public float Angle, Spin; public bool Fresh; }

        private const float SendInterval = 0.05f, Grace = 1f, ResultTime = 4f;
        private Contraption own, enemy;
        private readonly List<BasePart> parts = new List<BasePart>();
        private readonly List<int> sides = new List<int>();
        private readonly Dictionary<BasePart, int> indices = new Dictionary<BasePart, int>();
        private readonly List<Rigidbody> bodies = new List<Rigidbody>();
        private readonly List<Target> targets = new List<Target>();
        private readonly List<Joint> joints = new List<Joint>();
        private readonly List<bool> broken = new List<bool>();
        private readonly BasePart[] pigs = new BasePart[2];
        private readonly bool[] pigInside = new bool[2];
        private float started, finished, nextSend;
        private int winner = -1;
        private int statesReceived; private float errorSum, errorMax; private int errorCount;

        private void Begin(int seed, List<PartRow> left, List<PartRow> right)
        {
            if (level == null) level = FindObjectOfType(typeof(LevelManager)) as LevelManager;
            if (level == null || Phase != Phase.Building) { Log("BEGIN_IGNORED"); return; }
            Contraption original = level.contraptionProto;
            Vector3 origin = original.transform.position;
            Contraption leftMachine = null, rightMachine = null;
            applying = true;
            try
            {
                level.constructionUI.CancelDrag();
                if (level.gameState != LevelManager.GameState.Building) level.SetGameState(LevelManager.GameState.Building);
                Vector3 leftPosition = Place(origin, SpawnLeft[spawn]), rightPosition = Place(origin, SpawnRight[spawn]);
                leftMachine = Arena.Build(left, leftPosition, false);
                rightMachine = Arena.Build(right, rightPosition, true);
                // Same order and same random sequence on both computers.
                for (int side = 0; side < 2; side++)
                {
                    Contraption machine = side == 0 ? leftMachine : rightMachine;
                    UnityEngine.Random.seed = seed + side;
                    if (side == LocalSide)
                    {
                        Contraption previousEnemy = enemy;
                        Arena.SetProto(level, machine);
                        level.SetGameState(LevelManager.GameState.Running);
                        own = level.contraptionRunning; enemy = previousEnemy;
                    }
                    else
                    {
                        Contraption visible = level.contraptionRunning;
                        enemy = machine.Clone();
                        machine.SetVisible(false);
                        // Some parts look themselves up through the level's running vehicle.
                        Arena.SetRunning(level, enemy);
                        enemy.StartContraption();
                        Arena.SetRunning(level, visible);
                    }
                }
                original.SetVisible(false);
                Track(IsHost ? own : enemy, 0);
                Track(IsHost ? enemy : own, 1);
            }
            catch (Exception e)
            {
                Log("BEGIN_FAILED " + e);
                Arena.SetProto(level, original);
                applying = false;
                Phase = Phase.Fighting;
                ReturnToBuilding();
                return;
            }
            finally
            {
                Arena.SetProto(level, original);
                if (leftMachine != null) Destroy(leftMachine.gameObject);
                if (rightMachine != null) Destroy(rightMachine.gameObject);
                applying = false;
            }
            Projectile.Clear(); Damage.Reset();
            Phase = Phase.Fighting; winner = -1; started = Time.time; nextSend = 0;
            statesReceived = errorCount = 0; errorSum = errorMax = 0;
            mine = theirs = null;
            if (!IsHost) foreach (Joint joint in joints) if (joint != null) { joint.breakForce = Single.PositiveInfinity; joint.breakTorque = Single.PositiveInfinity; }
            // The arena may be away from the building place: do not make the camera fly there.
            Transform eye = WPFMonoBehaviour.ingameCamera.transform;
            if (pigs[LocalSide] != null) eye.position = new Vector3(pigs[LocalSide].transform.position.x, pigs[LocalSide].transform.position.y, eye.position.z);
            Announce("FIGHT!", 1.5f);
            Log("FIGHT parts=" + parts.Count + " bodies=" + bodies.Count + " joints=" + joints.Count + " seed=" + seed);
        }

        private Vector3 Place(Vector3 origin, float offset)
        {
            if (offset == 0) return origin;
            float x = origin.x + offset;
            float ground = Single.NegativeInfinity, reference = Single.NegativeInfinity;
            for (int i = level.gridXmin - 1; i <= level.gridXmax + 1; i++)
            {
                float here = Arena.Ground(x + i, origin.y + 40), there = Arena.Ground(origin.x + i, origin.y + 1);
                if (here > ground) ground = here;
                if (there > reference) reference = there;
            }
            if (Single.IsInfinity(ground)) return new Vector3(x, origin.y, origin.z);
            float lift = Single.IsInfinity(reference) ? 0.6f : Mathf.Clamp(origin.y - reference, 0.6f, 3f);
            return new Vector3(x, ground + lift, origin.z);
        }

        private void Track(Contraption c, int side)
        {
            if (side == 0) { parts.Clear(); sides.Clear(); indices.Clear(); bodies.Clear(); targets.Clear(); joints.Clear(); broken.Clear(); }
            foreach (BasePart part in c.Parts)
            {
                indices[part] = parts.Count; parts.Add(part); sides.Add(side);
                if (part is Rope) continue; // Rope segments follow the parts they are tied to.
                foreach (Rigidbody body in part.GetComponentsInChildren<Rigidbody>(true)) { bodies.Add(body); targets.Add(new Target()); }
            }
            foreach (Joint joint in Arena.JointsOf(c)) { joints.Add(joint); broken.Add(joint == null); }
            pigs[side] = c.FindPig();
            pigInside[side] = pigs[side] != null && pigs[side].enclosedInto != null;
        }

        public BasePart OpponentOf(BasePart part)
        { return Phase == Phase.Building ? null : pigs[IsRight(part) ? 0 : 1]; }

        private bool Lost(int side)
        {
            BasePart pig = pigs[side];
            if (pig == null) return true;
            if (pigInside[side] && pig.enclosedInto == null) return true;
            if (pig.contraption.ComponentPartCount(pig.ConnectedComponent) <= 1) return true;
            LevelManager.CameraLimits limits = level.m_cameraLimits;
            Vector3 p = pig.transform.position;
            return p.y < limits.topLeft.y - limits.size.y || p.x < limits.topLeft.x - limits.size.x * 0.1f || p.x > limits.topLeft.x + limits.size.x * 1.1f;
        }

        // Works in practice runs as well as in fights.
        private void TickWorld()
        {
            if (!InArena || level == null || level.gameState != LevelManager.GameState.Running) return;
            Contraption mineRunning = level.contraptionRunning;
            Springs.Tick(mineRunning, IsAuthority); Springs.Tick(enemy, IsAuthority);
            Debris.Tick(solidDebris, mineRunning, enemy);
        }

        private void TickFight()
        {
            TickWorld();
            if (Phase == Phase.Building) return;
            if (level == null || own == null) { LeaveFight(); return; }
            if (IsHost)
            {
                for (int i = 0; i < joints.Count; i++) if (!broken[i] && joints[i] == null)
                { broken[i] = true; int index = i; Send(Msg.Break, delegate(BinaryWriter w) { w.Write((ushort)index); }); }
                if (Phase == Phase.Fighting && Time.time - started > Grace)
                {
                    bool left = Lost(0), right = Lost(1);
                    if (left || right) Finish(left && right ? 2 : left ? 1 : 0);
                }
            }
            if (IsHost && Phase == Phase.Finished && Time.time - finished > ResultTime) { Send(Msg.Back, null); ReturnToBuilding(); }
        }

        private void FixedUpdate()
        {
            if (Phase == Phase.Building) return;
            if (IsHost)
            {
                if (Time.realtimeSinceStartup < nextSend) return;
                nextSend = Time.realtimeSinceStartup + SendInterval;
                Send(Msg.State, WriteState);
                return;
            }
            for (int i = 0; i < bodies.Count; i++) if (targets[i].Fresh) { targets[i].Fresh = false; if (bodies[i] != null) Correct(bodies[i], targets[i]); }
        }

        private void WriteState(BinaryWriter w)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody b = bodies[i];
                if (b == null || !b.gameObject.activeInHierarchy || b.isKinematic) continue;
                w.Write((ushort)i);
                w.Write(b.position.x); w.Write(b.position.y); w.Write((short)(Mathf.DeltaAngle(0, b.rotation.eulerAngles.z) * 90));
                w.Write(Pack(b.velocity.x)); w.Write(Pack(b.velocity.y)); w.Write(Pack(b.angularVelocity.z));
            }
        }
        private static short Pack(float v) { return (short)Mathf.Clamp(v * 100, -32000, 32000); }

        private void ReadState(BinaryReader r)
        {
            statesReceived++;
            while (r.BaseStream.Position < r.BaseStream.Length)
            {
                int i = r.ReadUInt16();
                float x = r.ReadSingle(), y = r.ReadSingle(), angle = r.ReadInt16() / 90f;
                float vx = r.ReadInt16() / 100f, vy = r.ReadInt16() / 100f, spin = r.ReadInt16() / 100f;
                if (i >= bodies.Count || Single.IsNaN(x) || Single.IsNaN(y) || Mathf.Abs(x) > 100000 || Mathf.Abs(y) > 100000) continue;
                Target t = targets[i];
                t.Position = new Vector3(x, y, 0); t.Velocity = new Vector3(vx, vy, 0); t.Angle = angle; t.Spin = spin; t.Fresh = true;
            }
        }

        // Small errors are removed through velocity, so nothing visibly jumps and joints stay calm.
        private void Correct(Rigidbody b, Target t)
        {
            if (!b.gameObject.activeInHierarchy || b.isKinematic) return;
            Vector3 delta = t.Position - b.position; delta.z = 0;
            float turn = Mathf.DeltaAngle(b.rotation.eulerAngles.z, t.Angle), distance = delta.magnitude;
            errorSum += distance; errorCount++; if (distance > errorMax) errorMax = distance;
            if (distance < 0.02f && Mathf.Abs(turn) < 1 && t.Velocity.sqrMagnitude < 0.0025f && b.velocity.sqrMagnitude < 0.0025f) return;
            if (distance > 1.5f || Mathf.Abs(turn) > 75)
            {
                b.position = new Vector3(t.Position.x, t.Position.y, b.position.z);
                Vector3 euler = b.rotation.eulerAngles; euler.z = t.Angle; b.rotation = Quaternion.Euler(euler);
                b.velocity = t.Velocity; b.angularVelocity = new Vector3(0, 0, t.Spin);
                return;
            }
            b.velocity = t.Velocity + delta * 6;
            b.angularVelocity = new Vector3(0, 0, t.Spin + turn * Mathf.Deg2Rad * 6);
        }

        private void BreakJoint(int index)
        {
            if (index >= joints.Count || joints[index] == null) return;
            BasePart owner = joints[index].GetComponent<BasePart>();
            Destroy(joints[index]);
            if (owner != null && owner.gameObject.activeInHierarchy) owner.OnJointBreak(0);
        }

        private void Finish(int winningSide)
        {
            if (Phase != Phase.Fighting) return;
            Phase = Phase.Finished; finished = Time.time; winner = winningSide;
            if (winningSide < 2) Score[winningSide]++;
            if (IsHost) Send(Msg.Result, delegate(BinaryWriter w) { w.Write((byte)winningSide); });
            bool won = winningSide == LocalSide;
            Announce(winningSide == 2 ? "DRAW!" : won ? "you win!" : "you lose!", ResultTime);
            if (won) level.PlayVictorySound();
            Log("RESULT winner=" + winningSide + " score=" + Score[0] + ":" + Score[1] + " time=" + (Time.time - started)
                + " states=" + statesReceived + " meanError=" + (errorCount == 0 ? 0 : errorSum / errorCount) + " maxError=" + errorMax);
        }

        private void ReturnToBuilding()
        {
            Contraption oldEnemy = enemy;
            applying = true;
            try
            {
                if (level != null) level.SetGameState(LevelManager.GameState.Building);
                if (oldEnemy != null) { oldEnemy.StopContraption(); oldEnemy.gameObject.SetActive(false); Destroy(oldEnemy.gameObject); }
            }
            catch (Exception e) { Log("RETURN_FAILED " + e); }
            finally { applying = false; }
            LeaveFight();
            Log("BUILDING");
        }
        private void LeaveFight()
        {
            Projectile.Clear(); Damage.Reset();
            Phase = Phase.Building; own = enemy = null; pigs[0] = pigs[1] = null;
            parts.Clear(); sides.Clear(); indices.Clear(); bodies.Clear(); targets.Clear(); joints.Clear(); broken.Clear();
        }

        // The game's own camera widens for birds; let it widen for a nearby opponent too.
        public Rect ExpandView(Rect box)
        {
            if (Phase == Phase.Building || pigs[1 - LocalSide] == null) return box;
            Vector3 p = pigs[1 - LocalSide].transform.position;
            if (Mathf.Abs(p.x - box.center.x) > 40 || Mathf.Abs(p.y - box.center.y) > 16) return box;
            Contraption.AddToBoundingBox(ref box, new Vector2(p.x - 1.5f, p.y - 1.5f), new Vector2(p.x + 1.5f, p.y + 1.5f));
            return box;
        }
    }
}
