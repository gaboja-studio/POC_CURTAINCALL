using CurtainCall.Tightrope;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidModel
    {
        sealed class RopeShoe
        {
            public Mesh mesh;
            public FixedPerformerSurfacePin sole;
            public readonly FixedPerformerSurfacePin[] footprint = new FixedPerformerSurfacePin[21];
            public HangGripGeometry support;
            public Vector3 normal;
            public float lift;
            public Vector3 ankleTarget;
            public Quaternion rotation;
        }

        readonly RopeShoe leftShoe = new(), rightShoe = new();
        int footLane = TightropeCourse.NoLane;
        TightropeCourse footCourse;
        float ropeGaitOrigin, gaitDirection, strideLength, lastDistance, swingWeight;
        internal bool HasRopeFooting => poseWardrobe && poseWardrobe.fixedCostume && hips &&
            (LostParts & PlayerCondition.Legs) != PlayerCondition.Legs;

        internal void ReleaseRopeFeet() => footLane = TightropeCourse.NoLane;

        // Lead with one surviving shoe. Centering a wide stance would put the rope
        // between both feet. Use the same skinned sole as ordinary rope footing.
        internal Vector3 RescueLandingSupport(bool leadLeft)
        {
            bool left = (LostParts & BodyPart.LeftLeg) == 0 && leftLeg.ankle;
            bool right = (LostParts & BodyPart.RightLeg) == 0 && rightLeg.ankle;
            if (!left && !right)
                return hips && spine ? hips.position - Vector3.up * Vector3.Distance(hips.position, spine.position)
                    : transform.position;

            bool useLeft = left && (leadLeft || !right);
            var leg = useLeft ? leftLeg : rightLeg;
            if (HasRopeFooting)
            {
                var shoe = useLeft ? leftShoe : rightShoe;
                var sole = Sole(shoe, useLeft ? 0 : 1);
                if (sole != null)
                {
                    Vector3 support = sole.Position();
                    foreach (var pad in shoe.footprint)
                        if (pad != null) support.y = Mathf.Min(support.y, pad.Position().y);
                    return support;
                }
            }
            return leg.ankle.position - Vector3.up * transform.TransformVector(Vector3.up * leg.neutralFoot.y).magnitude;
        }

        // The pin follows the deformed underside of the current costume, including swapped shoes.
        FixedPerformerSurfacePin Sole(RopeShoe shoe, int side)
        {
            var skin = poseWardrobe.segments[side];
            if (!skin || !skin.sharedMesh) return null;
            if (skin.sharedMesh == shoe.mesh) return shoe.sole;
            shoe.mesh = skin.sharedMesh;
            shoe.sole = null;
            if (!shoe.mesh.isReadable) return null;
            var toBody = transform.worldToLocalMatrix * skin.localToWorldMatrix;
            var binder = new FixedPerformerSurfacePin.Binder(skin);
            var verts = binder.vertices;
            float bottom = float.PositiveInfinity;
            foreach (var v in verts) bottom = Mathf.Min(bottom, toBody.MultiplyPoint3x4(v).y);
            Vector3 sum = Vector3.zero;
            Vector3 minimum = Vector3.one * float.PositiveInfinity;
            Vector3 maximum = Vector3.one * float.NegativeInfinity;
            int count = 0;
            foreach (var v in verts)
            {
                var p = toBody.MultiplyPoint3x4(v);
                if (p.y > bottom + .065f) continue;
                minimum = Vector3.Min(minimum, p);
                maximum = Vector3.Max(maximum, p);
                sum += p;
                count++;
            }
            if (count == 0) return null;
            var toSkin = toBody.inverse;
            var soleCenter = (minimum + maximum) * .5f;
            soleCenter.y = sum.y / count;
            var size = maximum - minimum;
            int sample = 0;
            for (int z = -3; z <= 3; z++)
                for (int x = -1; x <= 1; x++)
                {
                    var origin = soleCenter + new Vector3(size.x * .31f * x, .14f, size.z * .16f * z);
                    shoe.footprint[sample++] = binder.Ray(toSkin.MultiplyPoint3x4(origin), toSkin.MultiplyVector(Vector3.down));
                }
            shoe.sole = shoe.footprint[10];
            return shoe.sole;
        }

        internal void ApplyRopeFeet(TightropeCourse course, int lane, float distance, HangGripGeometry rope,
            Vector3 center, Vector3 forward, bool moving, float deltaTime)
        {
            if (!HasRopeFooting) return;
            bool left = (LostParts & BodyPart.LeftLeg) == 0 && Sole(leftShoe, 0) != null;
            bool right = (LostParts & BodyPart.RightLeg) == 0 && Sole(rightShoe, 1) != null;
            if (!left && !right) return;
            var leg = left ? leftLeg : rightLeg;

            float facing = Vector3.Dot(forward, rope.Axis) < 0f ? -1f : 1f;
            if (footLane != lane || footCourse != course || Mathf.Abs(distance - lastDistance) > strideLength)
            {
                strideLength = LegLength(leg) * 1.02f;
                gaitDirection = facing;
                ropeGaitOrigin = distance;
                swingWeight = 0f;
                footLane = lane;
                footCourse = course;
            }
            float cycle = strideLength;
            if (cycle < .001f) return;
            lastDistance = distance;
            swingWeight = Mathf.MoveTowards(swingWeight, moving ? 1f : 0f, deltaTime * 8f);
            float phase = (distance - ropeGaitOrigin) * gaitDirection / cycle;
            float lower = 0f;
            if (left) Plan(leftLeg, leftShoe, 0, -1f);
            if (right) Plan(rightLeg, rightShoe, .5f, 1f);
            hips.position -= Vector3.up * lower;
            if (left) SeatRopeShoe(leftLeg, leftShoe, forward);
            if (right) SeatRopeShoe(rightLeg, rightShoe, forward);

            void Plan(SupportLeg limb, RopeShoe shoe, float offset, float side)
            {
                float t = Mathf.Repeat(phase + offset, 1f);
                float swing = Mathf.Clamp01((t - .5f) * 2f);
                float arc = Mathf.Sin(Mathf.PI * swing);
                arc *= arc;
                // A planted shoe keeps the same lane station as the body advances or reverses.
                float planted = (.25f - t) * cycle;
                float advance = planted + Mathf.SmoothStep(0f, 1f, swing) * cycle;
                if (swing > 0f)
                {
                    advance = Mathf.Lerp(planted + (swing < .5f ? 0f : cycle), advance, swingWeight);
                }
                if (!left || !right)
                {
                    // A single surviving leg has its own compress / push / catch cycle.
                    // Retain its authored fore-aft reach and brief hop; at rest center the foot.
                    var relative = shoe.sole.Position() - transform.position;
                    advance = Mathf.Clamp(Vector3.Dot(relative, forward), -cycle*.28f, cycle*.28f) * swingWeight;
                    arc = Mathf.Sin(Mathf.PI * Mathf.Clamp01((Mathf.Repeat(gaitMotion != SupportMotion.None ?
                        lastGaitPhase : Animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f) - .68f) / .32f));
                }
                float along = advance * (left && right ? gaitDirection : facing);
                var segment = rope;
                Vector3 station = rope.Nearest(center + rope.Axis * along);
                if (course && course.TryGetGripGeometry(lane, distance + along, out var neighbour, out var point))
                { segment = neighbour; station = point; }
                Vector3 tangent = segment.Axis * facing;
                Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, tangent).normalized;
                Vector3 outside = Vector3.Cross(normal, tangent);
                float lift = arc * swingWeight;
                shoe.support = segment;
                shoe.normal = normal;
                shoe.lift = cycle * .13f * lift;
                var top = station + normal * segment.RadiusAt(station, normal);
                var site = top + normal * shoe.lift;
                if (left && right) site += outside * (side * cycle * .18f * lift);
                shoe.rotation = Quaternion.LookRotation(tangent, normal) * limb.neutralRotation;
                limb.ankle.rotation = shoe.rotation;
                shoe.ankleTarget = site + limb.ankle.position - shoe.sole.Position();
                var delta = limb.thigh.position - shoe.ankleTarget;
                float reach = LegLength(limb) * .985f;
                float height = Mathf.Sqrt(Mathf.Max(0f, reach*reach - Vector3.ProjectOnPlane(delta, Vector3.up).sqrMagnitude));
                lower = Mathf.Max(lower, delta.y - height);
            }
        }

        // Heel and toe can deform differently as the knee flexes. Test the actual sole
        // after bending the leg, then seat the first point that meets a braided strand.
        static void SeatRopeShoe(SupportLeg leg, RopeShoe shoe, Vector3 forward)
        {
            PlaceRopeShoe(leg, shoe, forward);
            float rise = float.NegativeInfinity;
            int highest = -1;
            for (int i = 0; i < shoe.footprint.Length; i++)
            {
                var pin = shoe.footprint[i];
                if (pin == null) continue;
                float gap = Correction(pin.Position());
                if (gap > rise) { rise = gap; highest = i; }
            }
            if (highest < 0) return;
            // Check between pads around the loaded strand as well as directly under the pads.
            Vector3 loaded = shoe.footprint[highest].Position();
            for (int z = Mathf.Max(0, highest/3 - 1); z <= Mathf.Min(6, highest/3 + 1); z++)
                for (int x = Mathf.Max(0, highest%3 - 1); x <= Mathf.Min(2, highest%3 + 1); x++)
                {
                    int i = z*3 + x;
                    var neighbour = shoe.footprint[i];
                    if (neighbour != null && i != highest)
                        rise = Mathf.Max(rise, Correction((loaded + neighbour.Position()) * .5f));
                }
            shoe.ankleTarget += shoe.normal * (rise + shoe.lift);
            PlaceRopeShoe(leg, shoe, forward);

            float Correction(Vector3 point)
            {
                float surface = HangGripProfile.SurfaceHeight(shoe.support, point, shoe.normal);
                if (surface < 0f) return float.NegativeInfinity;
                return surface - Vector3.Dot(point - shoe.support.Nearest(point), shoe.normal);
            }
        }

        static float LegLength(SupportLeg leg) => Vector3.Distance(leg.thigh.position, leg.shin.position) +
            Vector3.Distance(leg.shin.position, leg.ankle.position);

        static void PlaceRopeShoe(SupportLeg leg, RopeShoe shoe, Vector3 forward)
        {
            var delta = shoe.ankleTarget - leg.thigh.position;
            float femur = Vector3.Distance(leg.thigh.position, leg.shin.position);
            float shin = Vector3.Distance(leg.shin.position, leg.ankle.position);
            float reach = Mathf.Clamp(delta.magnitude, Mathf.Abs(femur - shin) + .00001f, femur + shin - .00001f);
            var axis = delta.normalized;
            var bend = Vector3.ProjectOnPlane(forward, axis).normalized;
            float along = (femur*femur - shin*shin + reach*reach) / (2f*reach);
            var knee = leg.thigh.position + axis*along + bend*Mathf.Sqrt(Mathf.Max(0f, femur*femur - along*along));
            Aim(leg.thigh, leg.shin, knee);
            Aim(leg.shin, leg.ankle, shoe.ankleTarget);
            leg.ankle.rotation = shoe.rotation;
        }
    }
}
