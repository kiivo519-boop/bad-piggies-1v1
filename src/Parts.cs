using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace BadPiggiesVersus
{
    // Parts the PC game does not have. They are ordinary BasePart objects, so the game's own editor,
    // joints, engines, buttons and saves treat them like any other part.
    public static class ModParts
    {
        public const BasePart.PartType Gun = (BasePart.PartType)42, Gear = (BasePart.PartType)43, Track = (BasePart.PartType)44;
        public const int Last = 44;
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private static GameObject shelf;
        public static bool Is(BasePart.PartType type) { return (int)type > (int)BasePart.PartType.MAX && (int)type <= Last; }

        public static Material Art(string name)
        {
            Material m;
            if (materials.TryGetValue(name, out m) && m != null) return m;
            byte[] data;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".png"))
            { data = new byte[s.Length]; int at = 0; while (at < data.Length) at += s.Read(data, at, data.Length - at); }
            Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, true);
            texture.LoadImage(data); texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
            UnityEngine.Object.DontDestroyOnLoad(texture);
            // The shader of the game's own part sprites.
            m = new Material(GameManager.Instance.gameData.GetPart(BasePart.PartType.WoodenFrame).renderer.sharedMaterial.shader);
            m.mainTexture = texture; UnityEngine.Object.DontDestroyOnLoad(m);
            materials[name] = m;
            return m;
        }
        // A size in grid cells; the game's sprites use 38.4 pixels per cell.
        private static SpriteData Data(string name, float width, float height)
        {
            string id = "versus_" + name;
            SpriteData found = RuntimeSpriteDatabase.Instance.Find(id);
            if (found != null) return found;
            int w = Mathf.RoundToInt(width * 38.4f), h = Mathf.RoundToInt(height * 38.4f);
            SpriteData data = new SpriteData(id, id, "", null, 0, 0, w, h, 0, 0, 0, 0, w, h, 1, 0, "", new Rect(0, 0, 1, 1));
            ((Dictionary<string, SpriteData>)typeof(RuntimeSpriteDatabase).GetField("m_data", Hidden).GetValue(RuntimeSpriteDatabase.Instance))[id] = data;
            return data;
        }
        public static void Dress(Sprite sprite, string name, float width, float height)
        { sprite.SelectSprite(Data(name, width, height), true); sprite.renderer.sharedMaterial = Art(name); }

        public static GameObject Quad(string art, float width, float height, Transform parent, Vector3 at)
        {
            GameObject o = new GameObject("Visualization");
            Mesh mesh = new Mesh();
            float x = width / 2, y = height / 2;
            mesh.vertices = new Vector3[] { new Vector3(-x, -y, 0), new Vector3(-x, y, 0), new Vector3(x, y, 0), new Vector3(x, -y, 0) };
            mesh.uv = new Vector2[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            // Both sides: a flipped part is turned around.
            mesh.triangles = new int[] { 0, 1, 2, 2, 3, 0, 2, 1, 0, 0, 3, 2 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); UnityEngine.Object.DontDestroyOnLoad(mesh);
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            o.AddComponent<MeshRenderer>().sharedMaterial = Art(art);
            if (parent != null) o.transform.parent = parent;
            o.transform.localPosition = at;
            return o;
        }

        public static void Register()
        {
            GameData data = GameManager.Instance.gameData;
            if (shelf != null) return;
            shelf = new GameObject("VersusParts"); shelf.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(shelf);
            Add<GunPart>(data, Gun, "gun_icon"); Add<GearPart>(data, Gear, "gear"); Add<TrackPart>(data, Track, "track_icon");
            // The pig has an opinion about every part it sees placed.
            Dictionary<BasePart.PartType, GameData.PartReaction> moods = (Dictionary<BasePart.PartType, GameData.PartReaction>)typeof(GameData).GetField("m_partReactions", Hidden).GetValue(data);
            moods[Gun] = new GameData.PartReaction(20, 15); moods[Gear] = new GameData.PartReaction(8, 0); moods[Track] = new GameData.PartReaction(15, 0);
        }
        private static void Add<T>(GameData data, BasePart.PartType type, string icon) where T : ModPart
        {
            GameObject o = new GameObject("Part_" + typeof(T).Name); o.transform.parent = shelf.transform;
            GameObject picture = new GameObject("Icon_" + typeof(T).Name); picture.transform.parent = shelf.transform;
            picture.layer = data.GetPart(BasePart.PartType.WoodenFrame).GetComponent<BasePart>().m_constructionIconSprite.gameObject.layer;
            picture.AddComponent<MeshFilter>(); picture.AddComponent<MeshRenderer>().sharedMaterial = Art(icon);
            Sprite sprite = picture.AddComponent<Sprite>();
            sprite.m_id = Data(icon, 1, 1).id; sprite.m_updateCollider = false;
            T part = o.AddComponent<T>();
            part.Setup(); part.m_partType = type; part.m_constructionIconSprite = sprite;
            data.m_parts.Add(o);
        }
        public static void Order(Dictionary<BasePart.PartType, int> order)
        {
            // Right after the pig, frames and wheels, where they are easy to find.
            order[Gun] = -3; order[Gear] = -2; order[Track] = -1;
        }

        public static float Tnt(string field)
        { TNT tnt = GameManager.Instance.gameData.GetPart(BasePart.PartType.TNT).GetComponent<TNT>(); return field == "impulse" ? tnt.m_explosionImpulse : tnt.m_explosionRadius; }

        // ---- Buttons shown during the fight --------------------------------------------------
        public static bool AddButtons()
        {
            GameObject gui = GameObject.Find("InGameGUI");
            Transform row = gui == null ? null : gui.transform.FindChild("InGameFlightMenu/PartButtons");
            if (row == null) return false;
            ButtonList list = row.GetComponent<ButtonList>();
            List<GameObject> buttons = (List<GameObject>)typeof(ButtonList).GetField("m_buttons", Hidden).GetValue(list);
            GameObject source = null;
            foreach (GameObject b in buttons)
            {
                GadgetButton g = b.GetComponent<GadgetButton>();
                if (g != null && Is(g.m_partType)) return true;
                if (g != null && g.m_partType == BasePart.PartType.TNT) source = b;
            }
            if (source == null) return false;
            AddButton(buttons, source, Gun, BasePart.Direction.Right, "gun_button", 1);
            AddButton(buttons, source, Gun, BasePart.Direction.Left, "gun_button", -1);
            AddButton(buttons, source, Gear, BasePart.Direction.Right, "gear_button", 1);
            AddButton(buttons, source, Track, BasePart.Direction.Right, "track_button", 1);
            return true;
        }
        private static void AddButton(List<GameObject> buttons, GameObject source, BasePart.PartType type, BasePart.Direction direction, string art, float side)
        {
            GameObject o = (GameObject)UnityEngine.Object.Instantiate(source);
            o.name = "VersusButton_" + type + direction;
            o.transform.parent = source.transform.parent; o.transform.localPosition = source.transform.localPosition; o.transform.localScale = source.transform.localScale;
            GadgetButton g = o.GetComponent<GadgetButton>(); g.m_partType = type; g.m_direction = direction;
            Transform old = o.transform.FindChild("Gadget");
            // The game resets the scale of "Gadget", so the mirrored picture is its child.
            GameObject picture = Quad(art, 2, 2, old, new Vector3(0, 0, -0.05f));
            picture.layer = o.layer; picture.renderer.enabled = false; picture.transform.localScale = new Vector3(side, 1, 1);
            old.GetComponent<MeshFilter>().sharedMesh = null; UnityEngine.Object.Destroy(old.GetComponent<Sprite>());
            buttons.Add(o);
        }
        // GadgetButton hides only its direct children.
        public static void TickButtons()
        {
            GameObject gui = GameObject.Find("InGameGUI");
            Transform row = gui == null ? null : gui.transform.FindChild("InGameFlightMenu/PartButtons");
            if (row == null || !row.gameObject.activeInHierarchy) return;
            foreach (Transform b in row)
                if (b.name.StartsWith("VersusButton_")) { Renderer r = b.FindChild("Gadget/Visualization").renderer; if (r.enabled != b.renderer.enabled) r.enabled = b.renderer.enabled; }
        }
    }

    public abstract class ModPart : BasePart
    {
        public abstract void Setup();
        protected bool Live { get { return contraption != null && contraption.isRunning; } }
    }

    // The lever: every powered wheel and track joined to it drives the other way.
    public sealed class GearPart : ModPart
    {
        private static readonly List<GearPart> all = new List<GearPart>();
        private bool reversed;
        public override void Setup()
        {
            m_mass = 0.5f; m_jointConnectionType = JointConnectionType.None; m_jointConnectionDirection = JointConnectionDirection.None;
            m_jointConnectionStrength = JointConnectionStrength.High;
            gameObject.AddComponent<BoxCollider>().size = new Vector3(0.7f, 0.7f, 1);
            ModParts.Quad("gear", 1, 1, transform, Vector3.zero);
        }
        private void OnEnable() { all.Add(this); }
        private void OnDisable() { all.Remove(this); }
        public override bool CanBeEnclosed() { return true; }
        public override bool ValidatePart() { return m_enclosedInto != null; }
        public override bool CanBeEnabled() { return true; }
        public override bool HasOnOffToggle() { return true; }
        public override bool IsEnabled() { return reversed; }
        public override void SetEnabled(bool enabled)
        {
            reversed = enabled;
            transform.FindChild("Visualization").renderer.sharedMaterial = ModParts.Art(enabled ? "gear_back" : "gear");
            AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.rotatePart, transform.position);
        }
        protected override void OnTouch() { SetEnabled(!reversed); }
        public static bool Reversed(BasePart wheel)
        {
            for (int i = 0; i < all.Count; i++)
                if (all[i].reversed && all[i].contraption == wheel.contraption && all[i].ConnectedComponent == wheel.ConnectedComponent) return true;
            return false;
        }
    }

    // Three cells long: slower than wheels, but heavy, stable and strong.
    public sealed class TrackPart : ModPart
    {
        private const float TopSpeed = 9;
        private bool on; private float force, speed, travel, contactTime = -1; private Vector3 point, normal; private Rigidbody other;
        private Renderer picture; private AudioSource sound;
        public override void Setup()
        {
            MotorWheel wheel = GameManager.Instance.gameData.GetPart(PartType.MotorWheel).GetComponent<MotorWheel>();
            m_mass = 3; m_powerConsumption = wheel.m_powerConsumption * 2; m_interactiveRadius = 0.9f;
            m_gridXmin = -1; m_gridXmax = 1;
            m_jointConnectionType = JointConnectionType.Target; m_jointConnectionDirection = JointConnectionDirection.Up;
            m_jointConnectionStrength = JointConnectionStrength.HighlyExtreme;
            CapsuleCollider c = gameObject.AddComponent<CapsuleCollider>();
            c.direction = 0; c.radius = 0.42f; c.height = 2.95f; c.center = new Vector3(0, -0.05f, 0);
            PhysicMaterial slick = new PhysicMaterial("VersusTrack"); slick.dynamicFriction = slick.staticFriction = 0.15f; slick.frictionCombine = PhysicMaterialCombine.Minimum;
            DontDestroyOnLoad(slick); c.sharedMaterial = slick;
            ModParts.Quad("track0", 3, 1, transform, Vector3.zero);
        }
        public override bool CanBeEnabled() { return force > 0; }
        public override bool HasOnOffToggle() { return true; }
        public override bool IsEnabled() { return on; }
        public override bool ValidatePart()
        { return contraption.CanConnectTo(this, Direction.Up); }
        public override void Initialize()
        {
            // The outer thirds hold on to frames above them as well.
            for (int side = -1; side <= 1; side += 2)
            {
                BasePart frame = contraption.FindPartAt(m_coordX + side, m_coordY + 1);
                if (frame == null || !frame.IsPartOfChassis()) continue;
                frame.EnsureRigidbody();
                FixedJoint joint = gameObject.AddComponent<FixedJoint>(); joint.connectedBody = frame.rigidbody;
                joint.breakForce = contraption.GetJointConnectionStrength(m_jointConnectionStrength) + contraption.GetJointConnectionStrength(frame.GetJointConnectionStrength());
                contraption.AddJointToMap(this, frame, joint);
            }
            foreach (BasePart part in contraption.Parts)
                if (part != null && part != this) foreach (Collider c in part.GetComponentsInChildren<Collider>()) if (c.enabled) Physics.IgnoreCollision(collider, c);
        }
        public override void InitializeEngine()
        {
            float factor = contraption.GetEnginePowerFactor(this);
            force = GameManager.Instance.gameData.GetPart(PartType.MotorWheel).GetComponent<MotorWheel>().m_force * 2.2f * factor;
            speed = TopSpeed * factor;
        }
        protected override void OnTouch() { SetEnabled(!on); }
        public override void SetEnabled(bool enabled) { on = enabled; contraption.UpdateEngineStates(ConnectedComponent); }
        public override void OnCollisionStay(Collision c)
        {
            base.OnCollisionStay(c);
            Vector3 p = Vector3.zero, n = Vector3.zero; int count = 0;
            foreach (ContactPoint contact in c.contacts) { p += contact.point; n += contact.normal; count++; }
            if (count == 0 || n == Vector3.zero) return;
            // Prefer the most level surface: the ground rather than a wall or an opponent in front.
            n.Normalize();
            if (Time.time - contactTime < 0.03f && Vector3.Dot(normal, transform.up) > Vector3.Dot(n, transform.up)) return;
            point = p / count; normal = n; other = c.rigidbody; contactTime = Time.time;
        }
        private void FixedUpdate()
        {
            if (!Live || rigidbody == null) return;
            float drive = Hooks.WheelForward(this).z;
            if (Time.time - contactTime > 0.1f) { travel += on ? drive * speed * Time.deltaTime : 0; return; }
            InitializeEngine();
            Vector3 along = Vector3.Cross(normal, Vector3.forward);
            float now = Vector3.Dot(rigidbody.velocity - (other == null ? Vector3.zero : other.velocity), along);
            travel += now * Time.deltaTime;
            float grip = GameManager.Instance.gameData.GetPart(PartType.MotorWheel).GetComponent<MotorWheel>().m_force;
            float push = on ? Mathf.Clamp((drive * speed - now) * 12, -force, force) : Mathf.Clamp(-now * 8, -grip, grip);
            rigidbody.AddForceAtPosition(push * along, point, ForceMode.Force);
            if (other != null && !other.isKinematic) other.AddForceAtPosition(-push * along, point, ForceMode.Force);
        }
        private void Update()
        {
            if (!Live) return;
            if (picture == null) picture = transform.FindChild("Visualization").renderer;
            int frame = Mathf.FloorToInt(travel * 18) % 3; if (frame < 0) frame += 3;
            picture.sharedMaterial = ModParts.Art("track" + frame);
            if (on && sound == null) sound = AudioManager.Instance.SpawnCombinedLoopingEffect(AudioManager.Instance.CommonAudioCollection.motorWheelLoop, transform).audio;
            if (sound != null) sound.volume = on ? 0.35f : 0;
        }
    }

    // The alien gun. One shot knocks one wooden part off; metal and the pig's own frame need more.
    public sealed class GunPart : ModPart
    {
        public const float Reload = 2.5f;
        private float ready;
        public override void Setup()
        {
            m_mass = 1; m_autoAlign = AutoAlignType.FlipVertically; m_interactiveRadius = 0.6f;
            m_jointConnectionType = JointConnectionType.Target; m_jointConnectionDirection = JointConnectionDirection.Down;
            m_jointConnectionStrength = JointConnectionStrength.High;
            gameObject.AddComponent<BoxCollider>().size = new Vector3(0.9f, 0.9f, 1);
            ModParts.Quad("gun", 1.4f, 1, transform, Vector3.zero);
        }
        public override Direction EffectDirection() { return m_flipped ? Direction.Left : Direction.Right; }
        public override bool CanBeEnabled() { return true; }
        public override bool HasOnOffToggle() { return false; }
        public override bool IsEnabled() { return Time.time < ready; } // Green button while reloading.
        public override bool ValidatePart() { return contraption.CanConnectTo(this, Direction.Down); }
        protected override void OnTouch()
        {
            Match m = Match.Current;
            // The client hears about shots over the network, so its clock may run a little behind.
            if (m == null || Time.time < ready - (m.IsAuthority ? 0 : 0.6f)) return;
            ready = Time.time + Reload;
            Vector3 forward = Aim();
            Shot.Fire(this, transform.position + transform.up * 0.17f, forward);
            if (rigidbody != null && m.IsAuthority) rigidbody.AddForce(-forward * 2, ForceMode.Impulse);
            AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.springBoxingGloveShoot, transform.position);
        }
        // The barrel follows the opponent's pig, but only a little: the vehicle still has to face it.
        private const float MaxTurn = 15;
        private Vector3 Aim()
        {
            Vector3 forward = transform.right; forward.z = 0; forward.Normalize();
            BasePart prey = Match.Current == null ? null : Match.Current.OpponentOf(this);
            if (prey == null) return forward;
            Vector3 to = prey.transform.position - transform.position; to.z = 0;
            float turn = Vector3.Angle(forward, to) * (Vector3.Cross(forward, to).z < 0 ? -1 : 1);
            // Something far off to the side or behind is not a target.
            if (Mathf.Abs(turn) > 45) return forward;
            return Quaternion.AngleAxis(Mathf.Clamp(turn, -MaxTurn, MaxTurn), Vector3.forward) * forward;
        }
        private void Update()
        {
            if (!Live) return;
            // Barrel kicks back and creeps forward again while reloading.
            float left = Mathf.Clamp01((ready - Time.time) / Reload);
            Transform picture = transform.FindChild("Visualization");
            picture.localPosition = new Vector3(-0.22f * left * left, 0, 0);
            Vector3 aim = transform.InverseTransformDirection(Aim());
            picture.localRotation = Quaternion.Slerp(picture.localRotation, Quaternion.AngleAxis(Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg, Vector3.forward), Time.deltaTime * 8);
        }
    }

    public sealed class Shot : MonoBehaviour
    {
        private const float Speed = 24, Life = 1.5f;
        private static readonly List<Shot> flying = new List<Shot>();
        private GunPart gun; private Vector3 velocity; private float born; private bool waiting;

        public static void Fire(GunPart gun, Vector3 from, Vector3 direction)
        {
            GameObject o = new GameObject("VersusShot");
            from.z = -1; o.transform.position = from;
            Shot shot = o.AddComponent<Shot>(); shot.gun = gun; shot.velocity = direction * Speed; shot.born = Time.time;
            ModParts.Quad("shot", 0.8f, 0.8f, o.transform, Vector3.zero);
            TrailRenderer trail = o.AddComponent<TrailRenderer>();
            trail.sharedMaterial = ModParts.Art("shot"); trail.time = 0.18f; trail.startWidth = 0.45f; trail.endWidth = 0;
            flying.Add(shot);
        }
        public static void Clear() { foreach (Shot s in flying.ToArray()) if (s != null) Destroy(s.gameObject); flying.Clear(); }
        // The host says where a shot landed: remove the matching one here.
        public static void Landed(Vector3 at)
        {
            Shot best = null; float nearest = 12;
            foreach (Shot s in flying) if (s != null) { Vector3 d = s.transform.position - at; d.z = 0; if (d.magnitude < nearest) { nearest = d.magnitude; best = s; } }
            if (best != null) Destroy(best.gameObject);
        }
        private void OnDestroy() { flying.Remove(this); }
        private void FixedUpdate()
        {
            if (Time.time - born > Life) { Destroy(gameObject); return; }
            if (waiting) return;
            Vector3 from = transform.position, step = velocity * Time.fixedDeltaTime; from.z = 0;
            RaycastHit[] hits = Physics.RaycastAll(from, step.normalized, step.magnitude);
            Array.Sort(hits, delegate(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); });
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.isTrigger) continue;
                BasePart part = Damage.PartOf(hit.collider);
                if (part != null && part == gun) continue;
                Vector3 at = hit.point; at.z = -1; transform.position = at;
                if (Match.Current != null && Match.Current.IsAuthority) { Match.Current.ShotLanded(hit.point, part, velocity.normalized); Destroy(gameObject); }
                else { waiting = true; foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false; }
                return;
            }
            transform.position += step;
        }
    }

    public static class Damage
    {
        private static readonly Dictionary<BasePart, int> hits = new Dictionary<BasePart, int>();
        public static void Reset() { hits.Clear(); }
        public static BasePart PartOf(Collider c)
        {
            for (Transform t = c.transform; t != null; t = t.parent) { BasePart p = t.GetComponent<BasePart>(); if (p != null) return p; }
            return null;
        }
        public static int Armor(BasePart part)
        {
            int armor = 1;
            BasePart.PartType t = part.m_partType;
            if (t == BasePart.PartType.MetalFrame || t == BasePart.PartType.MetalWing || t == BasePart.PartType.MetalTail || t == ModParts.Track) armor++;
            if (t == BasePart.PartType.Pig || (part.enclosedPart != null && part.enclosedPart.m_partType == BasePart.PartType.Pig)) armor++;
            return armor;
        }
        public static void Apply(Vector3 at, BasePart part, Vector3 direction)
        {
            List<Rigidbody> pushed = new List<Rigidbody>();
            foreach (Collider c in Physics.OverlapSphere(at, 1.3f))
            {
                Rigidbody body = c.attachedRigidbody;
                if (body == null || body.isKinematic || pushed.Contains(body)) continue;
                pushed.Add(body);
                Vector3 away = body.position - at; away.z = 0;
                // A little nudge against light parts, never enough to throw a whole vehicle over.
                body.AddForce((away.normalized + direction).normalized * 2.5f * Mathf.Min(1, body.mass), ForceMode.Impulse);
            }
            if (part == null) return;
            if (part is TNT) { ((TNT)part).Explode(); return; }
            if (part.enclosedPart is TNT) { ((TNT)part.enclosedPart).Explode(); return; }
            if (part is Balloon) { ((Balloon)part).Pop(); return; }
            int count; hits.TryGetValue(part, out count); hits[part] = ++count;
            if (count >= Armor(part)) { hits[part] = 0; Arena.Detach(part); }
        }
    }
}
