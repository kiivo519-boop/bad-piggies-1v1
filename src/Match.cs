using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BadPiggiesVersus
{
    public enum Msg : byte { Arena = 1, Machine, Start, Touch, Engines, Boom, Pop, Break, State, Result, Back, Surrender, Impact, Shell, Settings }
    public enum Phase { Building, Fighting, Finished }

    // Both computers run the game's real physics for both vehicles. The host decides what breaks,
    // explodes and who wins, and keeps nudging the client's bodies towards its own.
    public sealed partial class Match : MonoBehaviour
    {
        public static Match Current;
        public Phase Phase = Phase.Building;
        public bool Connected, IsHost, InArena;
        public string ArenaId = "";
        public readonly int[] Score = new int[2];

        private NetworkSession network;
        private readonly Lan lan = new Lan();
        private LevelManager level;
        private List<PartRow> mine, theirs;
        private bool applying;
        private string log, root;

        private int LocalSide { get { return IsHost ? 0 : 1; } }

        private void Awake()
        {
            Current = this;
            root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Directory.CreateDirectory(Path.Combine(root, "CoopLogs"));
            string id = Guid.NewGuid().ToString("N");
            log = Path.Combine(root, "CoopLogs/versus-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + id.Substring(0, 6) + ".log");
            network = new NetworkSession(id);
            foreach (string arg in Environment.GetCommandLineArgs()) if (arg == "-coop-test-control") testControl = true;
            LoadSettings();
            Log("START protocol=" + NetworkSession.Protocol + " unity=" + Application.unityVersion);
        }
        public void Log(string text)
        {
            try { File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine); }
            catch (IOException) { }
        }
        private void OnApplicationQuit() { lan.Stop(); network.Stop(); }

        // ---- Connection ----------------------------------------------------------------------
        public bool Searching, Waiting;
        public string Problem = "";
        public void HostGame()
        { Problem = ""; Waiting = true; Searching = false; IsHost = true; network.Command("HOST|0.0.0.0|24680"); lan.Announce(24680); }
        public void FindGame()
        { Problem = ""; Searching = true; Waiting = false; lan.Search(); }
        public void JoinAddress(string address)
        {
            if (Connected || (Waiting && !IsHost)) return; // A second Enter must not break the first attempt.
            Problem = ""; Searching = false; Waiting = true; IsHost = false; lan.Stop(); network.Command("JOIN|" + address + "|24680");
        }
        public void Disconnect()
        { Searching = Waiting = false; lan.Stop(); network.Command("DISCONNECT"); }

        private void OnNetwork(string e)
        {
            int at = e.IndexOf(' ');
            string text = at < 0 ? e : e.Substring(at + 1);
            if (text.StartsWith("V_FROM "))
            {
                try { Receive(Convert.FromBase64String(text.Substring(7))); }
                catch (Exception error) { applying = false; Log("BAD_MESSAGE " + error); }
                return;
            }
            Log("NET " + text);
            if (text.StartsWith("HANDSHAKE_OK "))
            {
                Connected = true; Searching = Waiting = false; lan.Stop(); Problem = "";
                IsHost = text.IndexOf("player=1") >= 0;
                Score[0] = Score[1] = 0; mine = theirs = null;
                if (IsHost && ArenaId == "") ArenaId = DefaultArena;
                if (IsHost) { SendSettings(); OpenArena(ArenaId); }
            }
            else if (text.StartsWith("REJECTED")) Problem = text.IndexOf("VERSION") >= 0 ? "Different mod versions" : "This fight is full";
            else if (text.StartsWith("ERROR")) { if (!IsHost) { Waiting = false; Problem = "Could not connect"; } }
            else if (text.StartsWith("DISCONNECTED") && Connected)
            {
                Connected = false; theirs = mine = null;
                Problem = "Rival left";
                if (!InArena) return;
                if (Phase != Phase.Building) ReturnToBuilding();
                Announce("Rival left", 4);
                if (IsHost && text.IndexOf("local_disconnect") < 0) { Waiting = true; lan.Announce(24680); }
            }
        }
        private void Send(Msg type, Action<BinaryWriter> body)
        {
            if (!Connected) return;
            using (MemoryStream stream = new MemoryStream())
            {
                BinaryWriter w = new BinaryWriter(stream);
                w.Write((byte)type); if (body != null) body(w); w.Flush();
                network.Command("V|" + Convert.ToBase64String(stream.ToArray()));
            }
        }

        public void OpenArena(string id)
        {
            ArenaId = id; mine = theirs = null;
            if (IsHost) Send(Msg.Arena, delegate(BinaryWriter w) { w.Write(id); });
            Log("ARENA " + id);
            LeaveFight();
            // Must be set before the level loads: the part selector reads the stock while waking up.
            InArena = true; loadingArena = true;
            Arena.Load(id);
        }
        private bool loadingArena;
        private void OnLevelWasLoaded(int index)
        {
            Log("SCENE " + Application.loadedLevelName);
            HudReset(); Projectile.Clear(); buttonsReady = zoomed = false;
            level = null; own = enemy = null;
            if (Application.loadedLevelName == "LevelStub") { loadingArena = false; return; }
            // Passing through the loading screen is fine; any other scene means the player left.
            if (!loadingArena) { bool was = InArena; InArena = false; LeaveFight(); if (was) Disconnect(); }
        }

        // ---- Messages ------------------------------------------------------------------------
        private void Receive(byte[] data)
        {
            BinaryReader r = new BinaryReader(new MemoryStream(data));
            Msg type = (Msg)r.ReadByte();
            if (type == Msg.Arena && !IsHost) { OpenArena(r.ReadString()); return; }
            if (type == Msg.Settings && !IsHost) { solidDebris = r.ReadBoolean(); spawn = Mathf.Clamp(r.ReadByte(), 0, SpawnNames.Length - 1); return; }
            if (type == Msg.Machine)
            {
                List<PartRow> rows = Arena.ReadRows(r);
                theirs = rows.Count == 0 ? null : rows;
                Log("OPPONENT_READY parts=" + rows.Count);
                TryStart(); return;
            }
            if (type == Msg.Start && !IsHost)
            { int seed = r.ReadInt32(); List<PartRow> left = Arena.ReadRows(r), right = Arena.ReadRows(r); Begin(seed, left, right); return; }
            if (type == Msg.Back && !IsHost) { if (Phase != Phase.Building) ReturnToBuilding(); return; }
            if (type == Msg.Result && !IsHost) { Finish(r.ReadByte()); return; }
            if (type == Msg.Surrender && IsHost) { if (Phase == Phase.Fighting) Finish(0); return; }
            if (type == Msg.State && !IsHost) { if (Phase != Phase.Building) ReadState(r); return; }
            // Wreckage keeps flying after the result, so breaks and explosions still count.
            if (Phase == Phase.Building || (IsHost && Phase != Phase.Fighting)) return;
            if (type == Msg.Touch)
            {
                int index = r.ReadUInt16(); bool has = r.ReadBoolean(); Vector3 at = new Vector3(r.ReadSingle(), r.ReadSingle(), 0);
                BasePart part = index < parts.Count ? parts[index] : null;
                if (part == null) return;
                if (IsHost) { if (sides[index] == 1) DoTouch(index, has, at); }
                else ApplyTouch(part, has, at);
            }
            else if (type == Msg.Engines)
            {
                int side = r.ReadByte();
                if (IsHost) { if (side == 1) DoEngines(1); } else ApplyEngines(side);
            }
            else if (!IsHost && (type == Msg.Boom || type == Msg.Pop))
            {
                int index = r.ReadUInt16();
                BasePart part = index < parts.Count ? parts[index] : null;
                if (part == null) return;
                applying = true;
                try { if (part is TNT) ((TNT)part).Explode(); else if (part is Balloon) ((Balloon)part).Pop(); }
                finally { applying = false; }
            }
            else if (!IsHost && type == Msg.Impact) { Vector3 at = new Vector3(r.ReadSingle(), r.ReadSingle(), 0); bool heavy = r.ReadBoolean(); Projectile.Landed(at, heavy); ShowImpact(at, heavy); }
            else if (!IsHost && type == Msg.Shell)
            {
                int index = r.ReadUInt16(); Vector3 from = new Vector3(r.ReadSingle(), r.ReadSingle(), 0), v = new Vector3(r.ReadSingle(), r.ReadSingle(), 0);
                ShowShell(index < parts.Count ? parts[index] : null, from, v);
            }
            else if (!IsHost && type == Msg.Break) BreakJoint(r.ReadUInt16());
        }

        // ---- Hooks from the game -------------------------------------------------------------
        public bool OnState(LevelManager.GameState state)
        {
            if (applying || !InArena || !Connected) return false;
            if (Phase == Phase.Building)
            {
                if (state != LevelManager.GameState.Running) return false;
                Ready(); return true;
            }
            // One player must not pause, rewind or leave the physics of a live fight.
            return true;
        }
        public bool OnUi(UIEvent.Type type)
        {
            if (applying || !InArena || !Connected || Phase == Phase.Building) return false;
            if (type == UIEvent.Type.Building && Phase == Phase.Fighting)
            {
                Log("SURRENDER");
                if (IsHost) Finish(1); else Send(Msg.Surrender, null);
            }
            return type != UIEvent.Type.LevelSelection && type != UIEvent.Type.EpisodeSelection;
        }
        private int IndexOf(BasePart part) { int i; return part != null && indices.TryGetValue(part, out i) ? i : -1; }
        public bool IsRight(BasePart part) { return enemy != null && part != null && part.contraption == (IsHost ? enemy : own); }

        public bool OnTouch(BasePart part, bool has, Vector3 at)
        {
            if (applying || Phase == Phase.Building) return false;
            int index = IndexOf(part);
            if (index < 0) return false;
            if (Phase != Phase.Fighting || sides[index] != LocalSide) return true;
            if (IsHost) DoTouch(index, has, at); else Send(Msg.Touch, TouchBody(index, has, at));
            return true;
        }
        private static Action<BinaryWriter> TouchBody(int index, bool has, Vector3 at)
        { return delegate(BinaryWriter w) { w.Write((ushort)index); w.Write(has); w.Write(at.x); w.Write(at.y); }; }
        private void DoTouch(int index, bool has, Vector3 at)
        {
            Send(Msg.Touch, TouchBody(index, has, at));
            ApplyTouch(parts[index], has, at);
        }
        private void ApplyTouch(BasePart part, bool has, Vector3 at)
        {
            applying = true;
            try { if (has) part.ProcessTouch(at); else part.ProcessTouch(); }
            finally { applying = false; }
        }
        public bool OnEngines(Contraption c)
        {
            if (applying || Phase == Phase.Building || (c != own && c != enemy)) return false;
            if (c != own || Phase != Phase.Fighting) return true;
            if (IsHost) DoEngines(0); else Send(Msg.Engines, delegate(BinaryWriter w) { w.Write((byte)1); });
            return true;
        }
        private void DoEngines(int side)
        { Send(Msg.Engines, delegate(BinaryWriter w) { w.Write((byte)side); }); ApplyEngines(side); }
        private void ApplyEngines(int side)
        {
            Contraption c = side == LocalSide ? own : enemy;
            if (c == null) return;
            applying = true;
            try { c.ActivateAllPoweredParts(); } finally { applying = false; }
        }
        // Alone in the arena, or hosting: this computer decides what a shot breaks.
        public bool IsAuthority { get { return IsHost || !Connected; } }
        public void ShotLanded(Vector3 at, BasePart part, Vector3 direction, bool heavy)
        {
            Send(Msg.Impact, delegate(BinaryWriter w) { w.Write(at.x); w.Write(at.y); w.Write(heavy); });
            ShowImpact(at, heavy);
            if (!Connected || Phase == Phase.Fighting) Damage.Apply(at, part, direction, heavy);
        }
        public void ShellFired(BasePart mortar, Vector3 from, Vector3 v)
        {
            int index = Mathf.Max(0, IndexOf(mortar));
            Send(Msg.Shell, delegate(BinaryWriter w) { w.Write((ushort)index); w.Write(from.x); w.Write(from.y); w.Write(v.x); w.Write(v.y); });
            ShowShell(mortar, from, v);
        }
        private static void ShowShell(BasePart mortar, Vector3 from, Vector3 v)
        {
            Projectile.Launch(mortar, from, v, true);
            AudioSource shot = AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.tntExplosion, from);
            if (shot != null) { shot.volume *= 0.4f; shot.pitch = 1.6f; }
            WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, from + v.normalized * 0.8f - Vector3.forward * 2);
        }
        private static void ShowImpact(Vector3 at, bool heavy)
        {
            EffectManager effects = WPFMonoBehaviour.effectManager;
            effects.ShowBreakEffect(WPFMonoBehaviour.gameData.m_bangSprite, at + new Vector3(0, 0, -10), Quaternion.AngleAxis(UnityEngine.Random.Range(-30f, 30f), Vector3.forward));
            effects.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, at - Vector3.forward * 2);
            AudioSource boom = AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.tntExplosion, at);
            if (boom != null) boom.volume *= heavy ? 0.8f : 0.35f;
            if (heavy) effects.CreateParticles(WPFMonoBehaviour.gameData.GetPart(BasePart.PartType.TNT).GetComponent<TNT>().smokeCloud, at - Vector3.forward * 12);
        }

        // TNT and balloons react to collisions, so only the host's collisions count.
        public bool OnBurst(BasePart part, Msg type)
        {
            if (Phase == Phase.Building) return false;
            int index = IndexOf(part);
            if (index < 0) return false;
            if (IsHost) { Send(type, delegate(BinaryWriter w) { w.Write((ushort)index); }); return false; }
            return !applying;
        }

        // ---- Building and starting -----------------------------------------------------------
        private void Ready()
        {
            mine = Arena.Read(level.contraptionProto);
            Arena.Save(mine);
            Send(Msg.Machine, delegate(BinaryWriter w) { Arena.Write(w, mine); });
            Log("READY parts=" + mine.Count);
            TryStart();
        }
        private void TryStart()
        {
            if (!IsHost || mine == null || theirs == null || Phase != Phase.Building || level == null || level.gameState != LevelManager.GameState.Building) return;
            int seed = Environment.TickCount;
            List<PartRow> left = mine, right = theirs;
            Send(Msg.Start, delegate(BinaryWriter w) { w.Write(seed); Arena.Write(w, left); Arena.Write(w, right); });
            Begin(seed, left, right);
        }

        private void Update()
        {
            string e;
            while ((e = network.NextEvent()) != null)
                if (testLag <= 0) OnNetwork(e); else delayed.Enqueue(new KeyValuePair<float, string>(Time.realtimeSinceStartup + testLag * UnityEngine.Random.Range(0.8f, 1.4f), e));
            while (delayed.Count > 0 && delayed.Peek().Key <= Time.realtimeSinceStartup) OnNetwork(delayed.Dequeue().Value);
            string address = Searching ? lan.Take() : null;
            if (address != null) JoinAddress(address.Split('|')[0]);
            if (InArena && level == null) level = FindObjectOfType(typeof(LevelManager)) as LevelManager;
            TryStart();
            TickFight();
            TickHud();
            TickTest();
        }
    }
}
