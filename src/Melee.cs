using System.Collections.Generic;
using UnityEngine;

namespace BadPiggiesVersus
{
    // Parts that hurt what they touch. Both computers show sparks; only the deciding one breaks things.
    public abstract class MeleePart : BracketPart
    {
        private readonly Dictionary<BasePart, float> next = new Dictionary<BasePart, float>();
        private static float lastSparks;
        public override Direction EffectDirection() { return Rotate(Direction.Right, m_gridRotation); }
        protected Vector3 Forward { get { return transform.right; } }
        protected static BasePart Victim(Collision c, BasePart self)
        {
            BasePart part = Damage.PartOf(c.collider);
            return part == null || part.contraption == self.contraption || part.gameObject.layer == Debris.Layer ? null : part;
        }
        protected bool Bite(BasePart victim, Vector3 at, int strength, float pause)
        {
            float when; if (next.TryGetValue(victim, out when) && Time.time < when) return false;
            next[victim] = Time.time + pause;
            if (Time.time - lastSparks > 0.12f)
            {
                lastSparks = Time.time;
                WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, at - Vector3.forward * 2);
                AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.collisionMetalDamage, at);
            }
            Match m = Match.Current;
            if (m != null && m.IsAuthority && (!m.Connected || m.Phase == Phase.Fighting)) for (int i = 0; i < strength && victim != null; i++) Damage.Hit(victim);
            return true;
        }
    }

    // The harder the charge, the more it breaks. Only the pointed side hurts.
    public sealed class RamPart : MeleePart
    {
        private const float Dent = 4, Smash = 9;
        public override void Setup()
        {
            m_mass = 2; m_autoAlign = AutoAlignType.Rotate; m_jointConnectionStrength = JointConnectionStrength.HighlyExtreme;
            BoxCollider box = gameObject.AddComponent<BoxCollider>(); box.size = new Vector3(1.1f, 0.55f, 1); box.center = new Vector3(0.12f, 0, 0);
            Brackets();
            ModParts.Quad("ram", 1.3f, 1, transform, new Vector3(0.12f, 0, -0.02f));
        }
        public override void OnCollisionEnter(Collision c)
        {
            base.OnCollisionEnter(c);
            BasePart victim = Victim(c, this);
            if (victim == null || c.contacts.Length == 0) return;
            Vector3 at = c.contacts[0].point;
            if (Vector3.Dot(at - transform.position, Forward) < 0.1f) return;
            float force = c.relativeVelocity.magnitude;
            if (force >= Dent) Bite(victim, at, force >= Smash ? 2 : 1, 0.4f);
        }
    }

    // Needs an engine, like a powered wheel. Slow on armour, but never stops.
    public sealed class SawPart : MeleePart
    {
        private const float Pause = 0.55f;
        private bool on; private float power, spin; private Transform blade; private AudioSource sound;
        public override void Setup()
        {
            MotorWheel wheel = GameManager.Instance.gameData.GetPart(PartType.MotorWheel).GetComponent<MotorWheel>();
            m_mass = 1.5f; m_powerConsumption = wheel.m_powerConsumption; m_autoAlign = AutoAlignType.Rotate; m_jointConnectionStrength = JointConnectionStrength.HighlyExtreme;
            SphereCollider disc = gameObject.AddComponent<SphereCollider>(); disc.radius = 0.55f; disc.center = new Vector3(0.32f, 0, 0);
            Brackets();
            ModParts.Quad("saw_arm", 1, 1, transform, new Vector3(-0.06f, 0, -0.02f));
            ModParts.Quad("blade", 1.2f, 1.2f, transform, new Vector3(0.32f, 0, -0.04f)).name = "Blade";
        }
        public override void Initialize()
        {
            foreach (BasePart part in contraption.Parts)
                if (part != null && part != this) foreach (Collider c in part.GetComponentsInChildren<Collider>()) if (c.enabled) Physics.IgnoreCollision(collider, c);
        }
        public override void InitializeEngine() { power = Mathf.Min(1.5f, contraption.GetEnginePowerFactor(this)); if (power <= 0) on = false; }
        public override bool CanBeEnabled() { return power > 0; }
        public override bool HasOnOffToggle() { return true; }
        public override bool IsEnabled() { return on; }
        public override void SetEnabled(bool enabled) { on = enabled; contraption.UpdateEngineStates(ConnectedComponent); }
        protected override void OnTouch() { SetEnabled(!on); }
        public override void OnCollisionStay(Collision c)
        {
            base.OnCollisionStay(c);
            if (!on || spin < 0.6f || c.contacts.Length == 0) return;
            BasePart victim = Victim(c, this);
            if (victim != null) Bite(victim, c.contacts[0].point, 1, Pause / Mathf.Max(0.5f, power));
        }
        protected override void Update()
        {
            base.Update();
            if (!Live) return;
            spin = Mathf.MoveTowards(spin, on ? 1 : 0, Time.deltaTime * 2);
            if (blade == null) blade = transform.FindChild("Blade");
            blade.Rotate(0, 0, -900 * spin * Time.deltaTime);
            if (on && sound == null) sound = AudioManager.Instance.SpawnCombinedLoopingEffect(AudioManager.Instance.CommonAudioCollection.electricEngine, transform).audio;
            if (sound != null) { sound.volume = 0.5f * spin; sound.pitch = 1 + 0.8f * spin; }
        }
    }

    // Lets go of everything it holds. Each colour has its own button.
    public sealed class DetachPart : BracketPart
    {
        // Freed pieces stay solid this long, so a launched bomb does not turn into harmless debris.
        public const float Flight = 8;
        private bool used;
        public override void Setup() { Setup(0); }
        public void Setup(int colour)
        {
            m_mass = 0.5f; m_jointConnectionStrength = JointConnectionStrength.High; m_interactiveRadius = 0.5f;
            gameObject.AddComponent<BoxCollider>().size = new Vector3(0.9f, 0.9f, 1);
            Brackets();
            ModParts.Quad("detach" + colour, 1, 1, transform, new Vector3(0, 0, -0.02f));
        }
        public override void Initialize() { contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1); }
        protected override void OnTouch()
        {
            if (used) return;
            used = true;
            contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
            AudioManager.Instance.SpawnOneShotEffect(AudioManager.Instance.CommonAudioCollection.bottleCork, transform.position);
            Debris.Released(contraption, Flight);
            // The broken joints themselves reach the other computer like any other break.
            if (Match.Current != null && Match.Current.IsAuthority) Arena.Detach(this);
        }
    }
}
