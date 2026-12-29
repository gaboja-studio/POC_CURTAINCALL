using System;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.EscapeRoute
{
    public sealed partial class EscapePursuerBoss
    {
        [Serializable]
        public sealed class SeverablePart
        {
            public string label;
            public BoxCollider hitbox;
            public Renderer[] meshes = Array.Empty<Renderer>();
        }
        // Left/right foot, left/right hand, left/right leg, left/right arm.
        [SerializeField] SeverablePart[] parts = Array.Empty<SeverablePart>();
        public int PartCount => parts.Length;
        public bool IsCut(int index) => index >= 0 && index < 8 && (CurrentMask & (1 << index)) != 0;
        public bool IsPart(Collider collider) => Array.Exists(parts, part => part.hitbox == collider);
        public BoxCollider Hitbox(int index) => index >= 0 && index < parts.Length ? parts[index].hitbox : null;
        public static bool Exposed(byte mask, int index) => index >= 0 && index < 8 && (mask & (1 << index)) == 0
            && (index < 4 || (mask & (1 << (index - 4))) != 0);

        internal bool SawHasLeftEncounter(Vector3 position, Vector3 direction)
        {
            if (!arena) return false;
            var bounds = arena.bounds;
            if (bounds.size.sqrMagnitude <= 0f) return false;
            // Blades that miss all scenery can otherwise fill a launcher's pool forever.
            // Keep blades that can still reach the arena, including from its approach.
            bounds.Expand(bounds.size.magnitude * 2f);
            return !bounds.Contains(position) && !bounds.IntersectRay(new Ray(position, direction));
        }

        public bool TryHitSaw(Vector3 from, Vector3 to, Vector3 normal, float radius, float thickness, out Vector3 contact)
        {
            contact = to;
            if (!NetworkManager.Singleton || !NetworkManager.Singleton.IsServer) return false;
            EscapePursuerBoss target = null;
            int selected = -1;
            float first = float.PositiveInfinity;
            ConsiderSawHit(from, to, normal, radius, thickness, ref target, ref selected, ref first);
            foreach (var boss in reinforcements)
                if (boss) boss.ConsiderSawHit(from, to, normal, radius, thickness, ref target, ref selected, ref first);
            if (!target) return false;
            contact = Vector3.Lerp(from, to, first);
            target.ApplySawHit(selected, contact);
            return true;
        }

        void ConsiderSawHit(Vector3 from, Vector3 to, Vector3 normal, float radius, float thickness,
            ref EscapePursuerBoss target, ref int selected, ref float first)
        {
            if (!CanBeHitBySaw) return;
            for (int i = 0; i < parts.Length && i < 8; i++)
            {
                var hitbox = parts[i].hitbox;
                if (!Exposed(state.Mask, i) || !hitbox) continue;
                // A horizontal saw can sever a limb at its horizontal footprint even if the
                // creature's current pose raises the limb above the fixed firing plane.
                float offset = hitbox.transform.TransformPoint(hitbox.center).y - from.y;
                var lift = Vector3.up * offset;
                if (IntersectPart(hitbox, from + lift, to + lift, normal, radius, thickness, out float t) && t < first)
                { first = t; selected = i; target = this; }
            }
        }

        void ApplySawHit(int selected, Vector3 contact)
        {
            if (state.Phase == Phase.Leaping || state.Phase == Phase.LeapWarning) return;
            state.Mask |= (byte)(1 << selected); state.HitPoint = contact;
            chase.CancelBossAttack();
            Enter(state.Mask == byte.MaxValue ? Phase.Dying : Phase.Hit, EscapeRouteTimer.Current.Clock);
        }

        internal bool TryDevResolveEncounter()
        {
            var timer = EscapeRouteTimer.Current;
            if (!CurtainCall.Dev.DevMode.Enabled || !NetworkManager.Singleton || !NetworkManager.Singleton.IsServer
                || !timer || !timer.HasStarted || IsReinforcement || !arena || !landing) return false;
            if (state.Round != timer.StartedAt) { Restart(null); state.Round = timer.StartedAt; }
            if (EncounterDefeated) return true;

            double now = timer.Clock;
            if (!CombatStarted) BeginReinforcements(now);
            EnsureReinforcements(state.Reinforcements);
            if (reinforcements.Count != state.Reinforcements) return false;
            // Replicate the regular terminal combat state so the exit sees the same encounter result in every view.
            DefeatForScenario(now);
            foreach (var boss in reinforcements) boss.DefeatForScenario(now);
            return EncounterDefeated;
        }

        void DefeatForScenario(double now)
        {
            if (Defeated) return;
            state.Mask = byte.MaxValue;
            state.HitPoint = transform.position;
            if (chase) chase.CancelBossAttack();
            Enter(Phase.Dying, now);
        }

        internal static bool IntersectPart(BoxCollider box, Vector3 from, Vector3 to, Vector3 normal,
            float radius, float thickness, out float enter)
        {
            enter = 0;
            if (!box || !float.IsFinite(from.sqrMagnitude) || !float.IsFinite(to.sqrMagnitude)
                || !float.IsFinite(normal.sqrMagnitude) || normal.sqrMagnitude < .001f
                || !float.IsFinite(radius) || !float.IsFinite(thickness) || radius < 0 || thickness < 0) return false;
            var tr = box.transform;
            var a = tr.InverseTransformPoint(from) - box.center;
            var delta = tr.InverseTransformVector(to - from);
            var scale = tr.lossyScale;
            float leave = 1;
            normal.Normalize();
            for (int axis = 0; axis < 3; axis++)
            {
                if (Mathf.Abs(scale[axis]) < .0001f) return false;
                Vector3 unit = axis == 0 ? tr.right : axis == 1 ? tr.up : tr.forward;
                float d = Mathf.Abs(Vector3.Dot(unit, normal));
                float margin = (radius * Mathf.Sqrt(Mathf.Max(0, 1-d*d)) + thickness * d) / Mathf.Abs(scale[axis]);
                float half = box.size[axis] * .5f + margin;
                if (Mathf.Abs(delta[axis]) < .00001f) { if (Mathf.Abs(a[axis]) > half) return false; continue; }
                float x = (-half - a[axis]) / delta[axis], y = (half - a[axis]) / delta[axis];
                if (x > y) (x, y) = (y, x);
                enter = Mathf.Max(enter, x); leave = Mathf.Min(leave, y);
                if (enter > leave) return false;
            }
            return true;
        }
    }
}
