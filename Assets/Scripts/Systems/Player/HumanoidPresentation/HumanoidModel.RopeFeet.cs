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
        BodyPart ropeLegLoss;
        float ropeGaitOrigin, gaitDirection, strideLength, lastDistance, swingWeight;
        bool leftFootAhead, wasWalking;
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
                // A hop covers most of its distance in flight. Only the loaded
                // part of either stride must fit within the leg's reach.
                // Two shoes share a half-cycle on the braid. Limit their separation
                // by shortening the cycle itself so a loaded shoe never has to slide.
                float tempo = Settings.GameSettings.Base.Presentation.RopeMotionTempo;
                strideLength = hopping ? legLength * 2.9f / tempo
                    : legLength * Mathf.Clamp(.81f / tempo, 1.20f, 1.48f);
                ropeLegLoss = loss;
                gaitDirection = facing;
                ropeGaitOrigin = distance;
                swingWeight = 0f;
                leftFootAhead = true;
                wasWalking = false;
                footLane = lane;
                footCourse = course;
            }
            else if (!hopping && moving && !wasWalking && swingWeight == 0f)
            {
                // Resume from the settled leading foot on the same lane.
                ropeGaitOrigin = lastDistance - (leftFootAhead ? 0f : .5f * strideLength * gaitDirection);
            }
            float cycle = strideLength;
            if (cycle < .001f) return;
            lastDistance = distance;
            float phase = (distance - ropeGaitOrigin) * gaitDirection / cycle;
            // Keep the leading shoe on its side of the body when settling, even
            // if a network correction nudges a stopped player across mid-stride.
            if (wasWalking && !moving && !hopping)
                leftFootAhead = Mathf.Abs(Mathf.DeltaAngle(phase * 360f, 0f)) < 90f;
            wasWalking = moving;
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
            float lower = 0f;
            if (left) Plan(leftLeg, leftShoe, 0, -1f);
            if (right) Plan(rightLeg, rightShoe, .5f, 1f);
            hips.position -= Vector3.up * lower;
            if (left) SeatRopeShoe(leftLeg, leftShoe, forward, !hopping);
            if (right) SeatRopeShoe(rightLeg, rightShoe, forward, !hopping);

            void Plan(SupportLeg limb, RopeShoe shoe, float offset, float side)
            {
                float t = Mathf.Repeat(phase + (hopping ? 0f : offset), 1f);
                float advance, arc;
                if (hopping)
                {
                    float flight = Mathf.InverseLerp(hopStance, 1f, t);
                    float halfStance = hopStance * cycle * .5f;
                    advance = (t < hopStance ? halfStance - t * cycle : Mathf.SmoothStep(-halfStance, halfStance, flight)) * swingWeight;
                    arc = Mathf.Sin(Mathf.PI * flight) * swingWeight;
                }
                else
                {
                    // A planted shoe stays at the same lane station during forward or backward travel.
                    float planted = (.25f - t) * cycle;
                    float swing = Mathf.Clamp01((t - .5f) * 2f);
                    advance = planted + Mathf.SmoothStep(0f, 1f, swing) * cycle;
                    const float halfStance = .295f;
                    float stance = (leftFootAhead ? -side : side) * legLength * halfStance;
                    advance = Mathf.SmoothStep(stance, advance, swingWeight);
                    // During starts and stops the shoes can still be abreast when
                    // the gait has faded. Keep the passing shoe up until toes clear.
                    arc = Mathf.Sin(Mathf.PI * swing) * swingWeight;
                    if (t >= .5f)
                    {
                        // The other shoe is half a cycle ahead and stays planted.
                        float support = Mathf.SmoothStep(-stance, (.75f - t) * cycle, swingWeight);
                        float spacing = Mathf.Clamp01(Mathf.Abs(advance - support) / (2f * halfStance * legLength));
                        float clearance = Mathf.Sqrt(1f - Mathf.Pow(spacing, 6f));
                        arc = Mathf.Max(arc, clearance * (2f - clearance));
                    }
                }
                float along = advance * facing;
                var segment = rope;
                Vector3 station = rope.Nearest(center + rope.Axis * along);
                if (course && course.TryGetGripGeometry(lane, distance + along, out var neighbour, out var point))
                { segment = neighbour; station = point; }
                Vector3 tangent = segment.Axis * facing;
                Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, tangent).normalized;
                Vector3 outside = Vector3.Cross(normal, tangent);
                shoe.support = segment;
                shoe.normal = normal;
                shoe.lift = legLength * (hopping ? .24f : .16f) * arc;
                var top = station + normal * segment.RadiusAt(station, normal);
                var site = top + normal * shoe.lift;
                if (left && right) site += outside * (side * legLength * .51f * arc);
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
            if (twoFeet && shoe.lift > 0f)
            {
                // Let the moving knee follow the shoe slightly past the supporting calf.
                var side = Vector3.Cross(shoe.normal, forward);
                forward += side * ((shoe == leftShoe ? -1f : 1f) * shoe.lift / LegLength(leg) * 2f);
            }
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
            // A passing shoe can be over the round edge or wholly off the
            // braid. Keep its arc referenced to the crest until it sets down.
            if (shoe.lift > 0f && twoFeet) rise = Mathf.Max(rise, -.01f);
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
