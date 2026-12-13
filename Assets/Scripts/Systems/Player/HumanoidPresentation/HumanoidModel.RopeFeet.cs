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
            public float lift, station, arc;
            public Vector3 ankleTarget;
            public Quaternion rotation;
        }

        readonly RopeShoe leftShoe = new(), rightShoe = new();
        int footLane = TightropeCourse.NoLane;
        TightropeCourse footCourse;
        BodyPart ropeLegLoss;
        float ropeGaitOrigin, gaitDirection, strideLength, lastDistance, swingWeight;
        RopeShoe loadedShoe;
        float stepDirection, stepOrigin, stepStart, startArc, restGap, restStation, settleTime;
        internal bool HasRopeFooting => poseWardrobe && poseWardrobe.fixedCostume && hips &&
            (LostParts & PlayerCondition.Legs) != PlayerCondition.Legs;

        internal void ReleaseRopeFeet()
        {
            footLane = TightropeCourse.NoLane;
            footCourse = null;
        }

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

        // Store both soles in lane coordinates. Only the free shoe travels between
        // stations. The root, collision and balance use the original course motion.
        void WalkRope(float distance, bool moving, float dt)
        {
            float step = strideLength * .5f;
            float travel = distance - lastDistance;
            var free = loadedShoe == leftShoe ? rightShoe : leftShoe;
            if (Mathf.Abs(travel) < .00001f)
            {
                // A repeated network sample must not end the step mid-transfer.
                if (moving) return;
                if (stepDirection != 0f)
                {
                    // Keep the support where it landed. Bring the other shoe down
                    // on the opposite side of the body in a shorter resting stance.
                    stepDirection = 0f;
                    stepStart = free.station;
                    startArc = free.arc;
                    settleTime = 0f;
                    float side = Mathf.Sign(distance - loadedShoe.station);
                    restStation = loadedShoe.station + side * restGap;
                }
                if (settleTime >= 1f) return;
                settleTime = Mathf.Min(1f, settleTime + dt / .19f);
                float ease = Mathf.SmoothStep(0f, 1f, settleTime);
                free.station = Mathf.Lerp(stepStart, restStation, ease);
                float adjustment = Mathf.Min(1f, Mathf.Abs(stepStart - restStation) / restGap);
                free.arc = Mathf.Lerp(startArc, 0f, ease) + .35f * adjustment * Mathf.Sin(Mathf.PI * ease);
                return;
            }

            float direction = Mathf.Sign(travel);
            if (direction != stepDirection)
            {
                // From double support start with the leading foot loaded. If the
                // direction changes mid-step, return the airborne foot instead.
                if (free.arc <= .001f && (free.station - loadedShoe.station) * direction > 0f)
                    (loadedShoe, free) = (free, loadedShoe);
                stepDirection = direction;
                stepOrigin = lastDistance;
                stepStart = free.station;
                startArc = free.arc;
            }

            float end = loadedShoe.station + direction * step * .5f;
            while ((distance - end) * direction >= 0f)
            {
                free.station = loadedShoe.station + direction * step;
                free.arc = 0f;
                (loadedShoe, free) = (free, loadedShoe);
                stepOrigin = end;
                stepStart = free.station;
                startArc = 0f;
                end += direction * step;
            }

            float progress = Mathf.InverseLerp(stepOrigin, end, distance);
            float swing = Mathf.InverseLerp(.045f, .955f, progress);
            float blend = Mathf.SmoothStep(0f, 1f, swing);
            free.station = Mathf.Lerp(stepStart, loadedShoe.station + direction * step, blend);
            float lift = Mathf.Sin(Mathf.PI * swing);
            free.arc = Mathf.Lerp(startArc, 0f, blend) + (1f - startArc) * lift * lift;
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
            float legLength = LegLength(leg);
            bool hopping = !left || !right;
            var loss = LostParts & PlayerCondition.Legs;
            if (footLane != lane || footCourse != course || loss != ropeLegLoss || facing != gaitDirection
                || Mathf.Abs(distance - lastDistance) > strideLength)
            {
                float tempo = Settings.GameSettings.Base.Presentation.RopeMotionTempo;
                strideLength = hopping ? legLength * 2.9f / tempo
                    : legLength * Mathf.Clamp(1.13f / tempo, 1.45f, 2.06f);
                ropeLegLoss = loss;
                gaitDirection = facing;
                ropeGaitOrigin = distance;
                swingWeight = 0f;
                lastDistance = distance;
                restGap = legLength * .58f;
                leftShoe.station = distance + facing * restGap * .5f;
                rightShoe.station = distance - facing * restGap * .5f;
                leftShoe.arc = rightShoe.arc = stepDirection = 0f;
                settleTime = 1f;
                loadedShoe = leftShoe;
                footLane = lane;
                footCourse = course;
            }
            float cycle = strideLength;
            if (cycle < .001f) return;
            if (!hopping) WalkRope(distance, moving, deltaTime);
            lastDistance = distance;
            float phase = (distance - ropeGaitOrigin) * gaitDirection / cycle;
            swingWeight = Mathf.MoveTowards(swingWeight, moving ? 1f : 0f, deltaTime * (moving || hopping ? 8f : 4f));
            float hopStance = legLength * 1.05f / cycle;
            if (hopping && SupportFor(Animator.GetCurrentAnimatorStateInfo(0).shortNameHash) == SupportMotion.Walk)
            {
                float t = Mathf.Repeat(phase, 1f);
                // GroundOn compresses the knee during the first 68% of its pose
                // cycle. Match that compression to the actual rope contact.
                float posePhase = t < hopStance ? .68f * t / hopStance
                    : Mathf.Lerp(.68f, 1f, Mathf.InverseLerp(hopStance, 1f, t));
                GroundOn(leg, SupportMotion.Walk, posePhase);
            }
            if (!hopping && swingWeight > 0f)
            {
                // Dampen the clip's pelvis roll in the model frame. The parent
                // still carries the player's actual balance lean.
                Vector3 across = rightLeg.thigh.position - leftLeg.thigh.position;
                Quaternion level = Quaternion.FromToRotation(across, transform.right);
                hips.rotation = Quaternion.Slerp(Quaternion.identity, level, .62f * swingWeight) * hips.rotation;
                float sway = Vector3.Dot(hips.position - transform.position, transform.right);
                hips.position -= transform.right * (sway * .55f * swingWeight);

                // Keep both legs in reach as the clip shifts the pelvis fore and aft.
                // Otherwise one heel pulls the whole body down on alternate steps.
                Vector3 along = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
                float ahead = Vector3.Dot(hips.position - center, along);
                hips.position -= along * ((ahead + legLength * .09f) * swingWeight);

                // Reserve reach for the next landing instead of straightening the
                // support knee completely each time the free shoe passes it.
                float halfStep = cycle * .25f;
                float walkingHeight = Mathf.Sqrt(legLength * legLength - halfStep * halfStep);
                // Include the height of the ankle above the sole.
                float ankleHeight = legLength * .18f;
                float excess = hips.position.y - center.y - walkingHeight - ankleHeight - rope.RadiusAt(center, Vector3.up);
                hips.position -= Vector3.up * (Mathf.Max(0f, excess) * swingWeight);
            }
            if (!hopping && swingWeight < 1f)
            {
                // Settle the weight between the soles even when the last step
                // ended near full extension. Do not recenter the planted foot.
                float midpoint = (leftShoe.station + rightShoe.station) * .5f;
                hips.position += rope.Axis * ((midpoint - distance) * (1f - swingWeight));
            }
            float lower = 0f;
            if (left) Plan(leftLeg, leftShoe, -1f);
            if (right) Plan(rightLeg, rightShoe, 1f);
            hips.position -= Vector3.up * lower;
            if (left) SeatRopeShoe(leftLeg, leftShoe, forward, !hopping);
            if (right) SeatRopeShoe(rightLeg, rightShoe, forward, !hopping);

            void Plan(SupportLeg limb, RopeShoe shoe, float side)
            {
                float along = shoe.station - distance;
                float arc = shoe.arc;
                if (hopping)
                {
                    float t = Mathf.Repeat(phase, 1f);
                    float flight = Mathf.InverseLerp(hopStance, 1f, t);
                    float halfStance = hopStance * cycle * .5f;
                    float advance = t < hopStance ? halfStance - t * cycle : Mathf.SmoothStep(-halfStance, halfStance, flight);
                    along = advance * swingWeight * facing;
                    arc = Mathf.Sin(Mathf.PI * flight) * swingWeight;
                }
                var segment = rope;
                Vector3 station = rope.Nearest(center + rope.Axis * along);
                if (course && course.TryGetGripGeometry(lane, distance + along, out var neighbour, out var point))
                { segment = neighbour; station = point; }
                Vector3 tangent = segment.Axis * facing;
                Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, tangent).normalized;
                Vector3 outside = Vector3.Cross(normal, tangent);
                shoe.support = segment;
                shoe.normal = normal;
                shoe.lift = legLength * (hopping ? .24f : .115f) * arc;
                var top = station + normal * segment.RadiusAt(station, normal);
                var site = top + normal * shoe.lift;
                if (!hopping) site += outside * (side * legLength * .19f * arc);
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
        void SeatRopeShoe(SupportLeg leg, RopeShoe shoe, Vector3 forward, bool twoFeet)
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
            // The target already includes the swing arc. A shoe over the edge
            // should keep that height instead of following the rounded surface down.
            float correction = rise + shoe.lift;
            if (shoe.lift > 0f && twoFeet) correction = Mathf.Max(correction, -.005f);
            shoe.ankleTarget += shoe.normal * correction;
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
