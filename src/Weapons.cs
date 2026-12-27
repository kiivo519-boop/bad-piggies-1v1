using System;
using System.Collections.Generic;
using UnityEngine;

namespace BadPiggiesVersus
{
    // A part that holds on to every neighbour, with the same brackets as the game's soda bottle.
    public abstract class BracketPart : ModPart
    {
        private static readonly string[] Sides = { "LeftAttachment", "RightAttachment", "TopAttachment", "BottomAttachment" };
        private static readonly Vector3[] Out = { Vector3.left, Vector3.right, Vector3.up, Vector3.down };
        private bool shownFlipped;
        protected void Brackets()
        {
            m_jointConnectionType = JointConnectionType.Target; m_jointConnectionDirection = JointConnectionDirection.Any;
            Transform bottle = GameManager.Instance.gameData.GetPart(PartType.CokeBottle).transform;
            foreach (string side in Sides)
            {
                Transform source = bottle.FindChild(side);
                GameObject copy = (GameObject)Instantiate(source.gameObject); copy.name = side;
                foreach (Collider c in copy.GetComponents<Collider>()) DestroyImmediate(c);
                copy.transform.parent = transform; copy.transform.localPosition = new Vector3(0, 0, 0.05f); copy.transform.localRotation = source.localRotation;
                copy.SetActive(false);
            }
        }
        private static Direction Nearest(Vector3 v)
        { return Mathf.Abs(v.x) > Mathf.Abs(v.y) ? (v.x > 0 ? Direction.Right : Direction.Left) : (v.y > 0 ? Direction.Up : Direction.Down); }
        public override void ChangeVisualConnections()
        {
            if (contraption == null) return;
            shownFlipped = m_flipped;
            for (int i = 0; i < 4; i++) transform.FindChild(Sides[i]).gameObject.SetActive(contraption.CanConnectTo(this, Nearest(transform.TransformDirection(Out[i]))));
        }
        public override bool ValidatePart()
        {
            foreach (Direction d in new Direction[] { Direction.Left, Direction.Right, Direction.Up, Direction.Down }) if (contraption.CanConnectTo(this, d)) return true;
            return false;
        }
        protected virtual void Update() { if (!Live && shownFlipped != m_flipped) ChangeVisualConnections(); }
    }

    // Two armoured halves that slide apart while a weapon of the same vehicle fires past them.
    public sealed class DoorPart : BracketPart
    {
        public const float OpenTime = 0.35f, Reach = 4.3f;
        private static readonly List<DoorPart> all = new List<DoorPart>();
        private float openUntil, gap;
        public bool IsOpen { get { return gap > 0.55f; } }
        public override void Setup()
        {
            m_mass = 1.5f; m_autoAlign = AutoAlignType.Rotate; m_jointConnectionStrength = JointConnectionStrength.HighlyExtreme;
            gameObject.AddComponent<BoxCollider>().size = new Vector3(0.4f, 1, 1);
            Brackets();
            ModParts.Quad("plate", 0.44f, 0.5f, transform, new Vector3(0, 0.25f, 0)).name = "Upper";
            GameObject lower = ModParts.Quad("plate", 0.44f, 0.5f, transform, new Vector3(0, -0.25f, 0)); lower.name = "Lower"; lower.transform.localRotation = Quaternion.AngleAxis(180, Vector3.forward);
        }
        private void OnEnable() { all.Add(this); }
        private void OnDisable() { all.Remove(this); }
        // Opens every door near the weapon. True when the shot has to wait for them.
        public static bool OpenFor(BasePart weapon)
        {
            bool any = false;
            foreach (DoorPart door in all)
                if (door.contraption == weapon.contraption && door.ConnectedComponent == weapon.ConnectedComponent && Vector3.Distance(door.transform.position, weapon.transform.position) < Reach)
                {
                    any = true;
                    if (door.gap < 0.1f) AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.springBoxingGloveWinding, door.transform.position);
                    door.openUntil = Time.time + OpenTime + 0.7f;
                }
            return any;
        }
        private void FixedUpdate() { gap = Mathf.MoveTowards(gap, Live && Time.time < openUntil ? 1 : 0, Time.deltaTime / (OpenTime * 0.85f)); }
        protected override void Update()
        {
            base.Update();
            float half = 1 - 0.82f * gap;
            Slide("Upper", 1, half); Slide("Lower", -1, half);
        }
        private void Slide(string name, float side, float half)
        { Transform t = transform.FindChild(name); t.localScale = new Vector3(1, half, 1); t.localPosition = new Vector3(0, side * (0.5f - 0.25f * half), 0); }
    }

    public abstract class WeaponPart : BracketPart
    {
        protected abstract float Reload { get; }
        protected abstract Vector3 Aim();       // Direction of the barrel in the world.
        protected abstract void Shoot(Vector3 direction);
        protected float ready; private float fireAt = -1; private Transform picture; private Vector3 rest;
        protected float Kick { get { return Mathf.Clamp01((ready - Time.time) / Reload); } }
        protected void Weapon(string art, float shift)
        {
            m_mass = 1; m_autoAlign = AutoAlignType.FlipVertically; m_interactiveRadius = 0.6f; m_jointConnectionStrength = JointConnectionStrength.High;
            gameObject.AddComponent<BoxCollider>().size = new Vector3(0.9f, 0.8f, 1);
            Brackets();
            GameObject pivot = new GameObject("Pivot"); pivot.transform.parent = transform; pivot.transform.localPosition = Vector3.zero;
            ModParts.Quad(art, 1.5f, 1, pivot.transform, new Vector3(shift, 0, 0));
        }
        public override Direction EffectDirection() { return m_flipped ? Direction.Left : Direction.Right; }
        public override bool CanBeEnabled() { return true; }
        public override bool HasOnOffToggle() { return false; }
        public override bool IsEnabled() { return Time.time < ready; } // Green button while reloading.
        protected override void OnTouch()
        {
            Match m = Match.Current;
            // The client hears about shots over the network, so its clock may run a little behind.
            if (m == null || Time.time < ready - (m.IsAuthority ? 0 : 0.6f)) return;
            ready = Time.time + Reload;
            fireAt = Time.time + (DoorPart.OpenFor(this) ? DoorPart.OpenTime : 0);
        }
        private void FixedUpdate()
        {
            if (!Live || fireAt < 0 || Time.time < fireAt) return;
            fireAt = -1;
            Vector3 direction = Aim();
            Shoot(direction);
            if (rigidbody != null && Match.Current != null && Match.Current.IsAuthority) rigidbody.AddForce(-direction * 2, ForceMode.Impulse);
        }
        protected override void Update()
        {
            base.Update();
            if (picture == null) { picture = transform.FindChild("Pivot"); rest = picture.GetChild(0).localPosition; }
            // Barrel kicks back and creeps forward again while reloading.
            float left = Live ? Kick : 0;
            picture.GetChild(0).localPosition = rest - new Vector3(0.22f * left * left, 0, 0);
            Vector3 aim = transform.InverseTransformDirection(Aim());
            Quaternion turn = Quaternion.AngleAxis(Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg, Vector3.forward);
            picture.localRotation = Live ? Quaternion.Slerp(picture.localRotation, turn, Time.deltaTime * 8) : turn;
        }
        protected BasePart Prey() { return Live && Match.Current != null ? Match.Current.OpponentOf(this) : null; }
    }

    // The alien gun: a fast straight bolt.
    public sealed class GunPart : WeaponPart
    {
        private const float MaxTurn = 15;
        protected override float Reload { get { return 2.5f; } }
        public override void Setup() { Weapon("gun", 0.13f); }
        // The barrel follows the opponent's pig, but only a little: the vehicle still has to face it.
        protected override Vector3 Aim()
        {
            Vector3 forward = transform.right; forward.z = 0; forward.Normalize();
            BasePart prey = Prey();
            if (prey == null) return forward;
            Vector3 to = prey.transform.position - transform.position; to.z = 0;
            float turn = Vector3.Angle(forward, to) * (Vector3.Cross(forward, to).z < 0 ? -1 : 1);
            // Something far off to the side or behind is not a target.
            if (Mathf.Abs(turn) > 45) return forward;
            return Quaternion.AngleAxis(Mathf.Clamp(turn, -MaxTurn, MaxTurn), Vector3.forward) * forward;
        }
        protected override void Shoot(Vector3 direction)
        {
            Projectile.Launch(this, transform.position, direction * 24, false);
            AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.springBoxingGloveShoot, transform.position);
        }
    }

    // Artillery: lobs a heavy shell over walls and hills onto the place where the opponent is now.
    public sealed class MortarPart : WeaponPart
    {
        public const float Gravity = 14;
        private const float MinRange = 7, MaxRange = 125, MaxLean = 25;
        private float nextSolution; private Vector3 velocity;
        protected override float Reload { get { return 6; } }
        public override void Setup() { Weapon("mortar", 0.04f); m_mass = 2; }

        private static bool Solve(float dx, float dy, float angle, out float speed)
        {
            float c = Mathf.Cos(angle * Mathf.Deg2Rad), below = 2 * c * c * (dx * Mathf.Tan(angle * Mathf.Deg2Rad) - dy);
            speed = below <= 0 ? 0 : Mathf.Sqrt(Gravity * dx * dx / below);
            return below > 0;
        }
        private static bool Clear(Vector3 from, Vector3 v, float time)
        {
            Vector3 at = from;
            for (float t = 0; t < time * 0.93f; t += 0.12f)
            {
                Vector3 step = v * 0.12f; RaycastHit hit;
                if (Physics.Raycast(at, step.normalized, out hit, step.magnitude, 1 << LayerMask.NameToLayer("Ground"))) return false;
                at += step; v.y -= Gravity * 0.12f;
            }
            return true;
        }
        private Vector3 Solution()
        {
            if (Time.time < nextSolution) return velocity;
            nextSolution = Time.time + 0.2f;
            float side = transform.right.x < 0 ? -1 : 1, dx = 30, dy = 0;
            BasePart prey = Prey();
            if (prey != null)
            {
                Vector3 to = prey.transform.position - transform.position;
                if (to.x * side > 0) { dx = Mathf.Clamp(Mathf.Abs(to.x), MinRange, MaxRange); dy = to.y; }
            }
            Vector3 from = transform.position; from.z = 0;
            Vector3 best = Vector3.zero;
            // High arc first; flatter ones only when rock is in the way.
            foreach (float angle in new float[] { 62, 52, 42, 32, 72 })
            {
                float speed; if (!Solve(dx, dy, angle, out speed)) continue;
                Vector3 v = new Vector3(side * speed * Mathf.Cos(angle * Mathf.Deg2Rad), speed * Mathf.Sin(angle * Mathf.Deg2Rad), 0);
                if (best == Vector3.zero) best = v;
                if (Clear(from, v, dx / Mathf.Abs(v.x))) { best = v; break; }
            }
            if (best == Vector3.zero) best = new Vector3(side * 10, 17, 0);
            // The mount levels itself, but not on a vehicle that is tipping over.
            Vector3 flat = transform.right; flat.z = 0; flat.x = Mathf.Abs(flat.x);
            float lean = Mathf.Atan2(transform.up.y < 0 ? 5 : flat.y, transform.up.y < 0 ? -1 : flat.x) * Mathf.Rad2Deg * side;
            float extra = lean - Mathf.Clamp(lean, -MaxLean, MaxLean);
            return velocity = Quaternion.AngleAxis(extra, Vector3.forward) * best;
        }
        protected override Vector3 Aim()
        {
            if (!Live) return Quaternion.AngleAxis(m_flipped ? -50 : 50, Vector3.forward) * (m_flipped ? Vector3.left : Vector3.right);
            return Solution().normalized;
        }
        protected override void Shoot(Vector3 direction)
        {
            // Only the deciding computer aims; the other one is told the exact flight.
            if (!Match.Current.IsAuthority) return;
            Vector3 v = Solution(); float spread = 1 + UnityEngine.Random.Range(-0.012f, 0.012f);
            Match.Current.ShellFired(this, transform.position, v * spread);
        }
    }

    public sealed class Projectile : MonoBehaviour
    {
        private static readonly List<Projectile> flying = new List<Projectile>();
        private BasePart owner; private Vector3 velocity; private float born, life; private bool waiting;
        public bool Heavy;

        public static void Launch(BasePart owner, Vector3 from, Vector3 velocity, bool heavy)
        {
            GameObject o = new GameObject(heavy ? "VersusShell" : "VersusShot");
            from.z = -1; o.transform.position = from;
            Projectile p = o.AddComponent<Projectile>(); p.owner = owner; p.velocity = velocity; p.born = Time.time; p.life = heavy ? 14 : 1.5f; p.Heavy = heavy;
            ModParts.Quad(heavy ? "shell" : "shot", heavy ? 0.9f : 0.8f, heavy ? 0.9f : 0.8f, o.transform, Vector3.zero);
            TrailRenderer trail = o.AddComponent<TrailRenderer>();
            trail.sharedMaterial = ModParts.Art("shot"); trail.time = heavy ? 0.35f : 0.18f; trail.startWidth = heavy ? 0.25f : 0.45f; trail.endWidth = 0;
            p.Turn(); flying.Add(p);
        }
        public static void Clear() { foreach (Projectile p in flying.ToArray()) if (p != null) Destroy(p.gameObject); flying.Clear(); }
        // The host says where a shot landed: remove the matching one here.
        public static void Landed(Vector3 at, bool heavy)
        {
            Projectile best = null; float nearest = 15;
            foreach (Projectile p in flying) if (p != null && p.Heavy == heavy) { Vector3 d = p.transform.position - at; d.z = 0; if (d.magnitude < nearest) { nearest = d.magnitude; best = p; } }
            if (best != null) Destroy(best.gameObject);
        }
        private void OnDestroy() { flying.Remove(this); }
        private void Turn() { transform.rotation = Quaternion.AngleAxis(Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg, Vector3.forward); }
        private void FixedUpdate()
        {
            if (Time.time - born > life) { Destroy(gameObject); return; }
            if (waiting) return;
            Vector3 from = transform.position, step = velocity * Time.fixedDeltaTime; from.z = 0;
            RaycastHit[] hits = Physics.RaycastAll(from, step.normalized, step.magnitude);
            Array.Sort(hits, delegate(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); });
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.isTrigger) continue;
                BasePart part = Damage.PartOf(hit.collider);
                if (part != null && (part == owner || (part is DoorPart && ((DoorPart)part).IsOpen))) continue;
                Vector3 at = hit.point; at.z = -1; transform.position = at;
                if (Match.Current != null && Match.Current.IsAuthority) { Match.Current.ShotLanded(hit.point, part, velocity.normalized, Heavy); Destroy(gameObject); }
                else { waiting = true; foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false; }
                return;
            }
            transform.position += step;
            if (Heavy) { velocity.y -= MortarPart.Gravity * Time.fixedDeltaTime; Turn(); }
        }
    }

    public static class Damage
    {
        private const float ShellRadius = 2.1f; private const int ShellParts = 5;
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
            if (t == ModParts.Door || t == ModParts.Ram) armor += 2;
            if (t == ModParts.Saw) armor++;
            if (t == BasePart.PartType.Pig || (part.enclosedPart != null && part.enclosedPart.m_partType == BasePart.PartType.Pig)) armor++;
            return armor;
        }
        public static void Apply(Vector3 at, BasePart part, Vector3 direction, bool heavy)
        {
            List<Rigidbody> pushed = new List<Rigidbody>(); List<BasePart> near = new List<BasePart>();
            foreach (Collider c in Physics.OverlapSphere(at, heavy ? ShellRadius : 1.3f))
            {
                Rigidbody body = c.attachedRigidbody;
                if (body == null || body.isKinematic || c.gameObject.layer == Debris.Layer) continue;
                BasePart p = PartOf(c);
                if (p != null && !near.Contains(p)) near.Add(p);
                if (pushed.Contains(body)) continue;
                pushed.Add(body);
                Vector3 away = body.position - at; away.z = 0;
                // A nudge against light parts, never enough to throw a whole vehicle over.
                body.AddForce((away.normalized + (heavy ? Vector3.up * 0.3f : direction)).normalized * (heavy ? 4 : 2.5f) * Mathf.Min(1, body.mass), ForceMode.Impulse);
            }
            if (!heavy) { if (part != null) Hit(part); return; }
            near.Sort(delegate(BasePart a, BasePart b) { return (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude); });
            if (part != null) { near.Remove(part); near.Insert(0, part); }
            for (int i = 0; i < near.Count && i < ShellParts; i++) if (near[i] != null) Hit(near[i]);
        }
        public static void Hit(BasePart part)
        {
            if (part == null) return;
            if (part is TNT) { ((TNT)part).Explode(); return; }
            if (part.enclosedPart is TNT) { ((TNT)part.enclosedPart).Explode(); return; }
            if (part is Balloon) { ((Balloon)part).Pop(); return; }
            int count; hits.TryGetValue(part, out count); hits[part] = ++count;
            if (count >= Armor(part)) { hits[part] = 0; Arena.Detach(part); }
        }
    }

    // Pieces that are no longer joined to a pig. With the switch off they only touch the ground.
    public static class Debris
    {
        // Nothing in the game's levels uses this built-in layer, and wheels do not feel it either.
        public const int Layer = 2;
        private static bool ready; private static float next;
        private static readonly Dictionary<Contraption, float> released = new Dictionary<Contraption, float>();
        public static void Released(Contraption c, float time) { released[c] = Time.time + time; }
        public static void Tick(bool solid, Contraption a, Contraption b)
        {
            if (Time.time < next) return;
            next = Time.time + 0.15f;
            if (!ready)
            {
                ready = true;
                foreach (string name in new string[] { "Contraption", "AttachedSandbag", "DroppedSandbag", "NonCollidingPart", "Bird", "Ignore Raycast" }) Physics.IgnoreLayerCollision(Layer, LayerMask.NameToLayer(name), true);
            }
            if (!solid) { Drop(a); Drop(b); }
        }
        private static void Drop(Contraption c)
        {
            if (c == null || !c.isRunning || c.FindPig() == null) return;
            float until; if (released.TryGetValue(c, out until)) { if (Time.time < until) return; released.Remove(c); }
            foreach (BasePart part in c.Parts)
                if (part != null && !(part is Rope) && part.gameObject.layer != Layer && part.m_partType != BasePart.PartType.Pig && !c.IsConnectedToPig(part, null)) Move(part.transform);
        }
        private static void Move(Transform t) { t.gameObject.layer = Layer; foreach (Transform child in t) Move(child); }
    }

    // The original game keeps stretching the picture of a spring whose joint is gone.
    public static class Springs
    {
        private const float Longest = 3.5f;
        private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        private static readonly System.Reflection.FieldInfo Body = typeof(Spring).GetField("m_connectedBody", Hidden), Picture = typeof(Spring).GetField("m_visualization", Hidden);
        public static void Tick(Contraption c, bool authority)
        {
            if (c == null || !c.isRunning) return;
            foreach (BasePart part in c.Parts.ToArray())
            {
                Spring spring = part as Spring; if (spring == null) continue;
                Rigidbody other = (Rigidbody)Body.GetValue(spring); if (other == null) continue;
                ConfigurableJoint joint = spring.GetComponent<ConfigurableJoint>();
                bool torn = Vector3.Distance(spring.transform.position, other.position) > Longest, own = other.transform.IsChildOf(spring.transform);
                if (joint != null && torn && (authority || own)) { UnityEngine.Object.DestroyImmediate(joint); joint = null; if (!own) spring.OnJointBreak(0); }
                if (joint != null) continue;
                Body.SetValue(spring, null);
                Transform picture = ((GameObject)Picture.GetValue(spring)).transform;
                Vector3 scale = picture.localScale; scale.y = 1; picture.localScale = scale; picture.localPosition = Vector3.zero;
            }
        }
    }
}
