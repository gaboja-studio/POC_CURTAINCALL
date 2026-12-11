using UnityEngine;

namespace CurtainCall.Player
{
    internal sealed partial class FixedPerformerPlatformArms
    {
        // With both hands available the left palm bears the load while the right
        // carries. A lone hand stays in the ground solver until an actual reach.
        public float CarryWeight { get; set; }

        float carrySwing;

        public void CarryAtSide()
        {
            if (!right.Ready || !left.Ready || CarryWeight <= 0f) return;
            // The loaded arm stays tucked. Follow the support stroke with a
            // little lag so the prop does not swing or drag on the ground.
            float stroke = Vector3.Dot(left.hand.position - left.upper.position, root.forward);
            carrySwing = Mathf.Lerp(carrySwing, Mathf.Clamp(stroke / left.Length, -.5f, .5f),
                1f - Mathf.Exp(-Time.deltaTime * 10f));
            var initial = right.Read();
            var wrist = right.upper.position + right.Length *
                (root.forward * (.45f - carrySwing * .20f) + root.right * .23f - root.up * (.25f + carrySwing * .10f));
            PlaceWrist(right, wrist, root.right);
            OrientHand(right, root.right, .08f);
            right.BlendFrom(initial, CarryWeight);
        }

        public void CrawlReach(bool useLeft, Vector3 point, float reach)
        {
            var arm = useLeft ? left : right;
            if (!arm.Ready || reach <= 0f) return;
            var initial = arm.Read();
            var outward = useLeft ? -root.right : root.right;
            // The prone shoulder is already close to the floor target. Keep
            // the wrist ahead of the elbow even when the prop is under the chest.
            var delta = point - arm.upper.position;
            float ahead = Mathf.Clamp(Vector3.Dot(delta, root.forward), .29f * arm.Length, .70f * arm.Length);
            float height = Mathf.Clamp(Vector3.Dot(delta, root.up), -.64f * arm.Length, .17f * arm.Length);
            var target = arm.upper.position + root.forward * ahead + root.up * height;
            PlaceWrist(arm, target + outward * (.06f * arm.Length), outward);
            OrientHand(arm, outward, .32f);
            arm.BlendFrom(initial, reach);
        }

        public void ReachHip(bool useLeft, Vector3 pocket, float weight)
        {
            var arm = useLeft ? left : right;
            if (!arm.Ready || weight <= 0f) return;
            var initial = arm.Read();
            var outward = useLeft ? -root.right : root.right;
            // The elbow plane must stay continuous even as the wrist crosses
            // under the shoulder. Blend the joint rotations toward a fixed pose
            // at the hip before guiding the hand around the ribs.
            var wrist = pocket + outward * .055f - root.up * .04f;
            PlaceWrist(arm, wrist, outward);
            OrientHand(arm, outward, .60f);
            arm.BlendFrom(initial, weight);

            // Swing the bent arm clear of the ribs, then lift the palm.
            // Keep the current elbow plane and the grip's world orientation.
            float arc = 4f * weight * (1f - weight);
            var axis = Vector3.Cross(-root.up, outward);
            arm.upper.rotation = Quaternion.AngleAxis(38f * arc, axis) * arm.upper.rotation;
            var palm = arm.hand.position + arm.PalmOffset;
            arm.ReachPalm(palm + root.up * (.26f * arm.Length * arc), arm.UpperDirection);
        }

        public void Interact(BodyPart loss, string action, float phase, bool crawling, Vector3 point)
        {
            if ((loss & PlayerCondition.Arms) == PlayerCondition.Arms) return;
            bool useLeft = (loss & BodyPart.RightArm) != 0;
            var arm = useLeft ? left : right;
            if (!arm.Ready) return;
            var outward = useLeft ? -root.right : root.right;
            bool strike = action == "ItemStrike";
            bool pull = action == "ItemPull";
            float engage = Ease(0f, .18f, phase) * (1f - Ease(.79f, 1f, phase));
            float grip = strike ? Ease(.02f, .24f, phase) * (1f - Ease(.67f, .98f, phase))
                : pull ? Ease(.23f, .40f, phase) * (1f - Ease(.74f, .92f, phase))
                : Ease(.14f, .42f, phase) * (1f - Ease(.65f, .91f, phase));
            var initial = arm.Read();
            if (crawling)
            {
                // Keep the chest low. Only the working arm leaves the support pose.
                float height = Mathf.Clamp(Vector3.Dot(point - arm.upper.position, root.up) / arm.Length, -.55f, .02f);
                float distance = .76f;
                if (pull) distance -= .40f * Ease(.40f, .75f, phase);
                if (strike)
                {
                    float lift = Ease(0f, .34f, phase) * (1f - Ease(.34f, .55f, phase));
                    height = Mathf.Lerp(height, .30f, lift);
                    distance -= lift * .33f;
                }
                var target = arm.upper.position + arm.Length *
                    (root.forward * distance + root.up * height + outward * .20f);
                PlaceWrist(arm, target, outward);
            }
            // The standing clips already supply the wind-up, contact and recoil.
            // Keep the knuckles in line with the forearm through the strike.
            OrientHand(arm, outward, strike ? .04f : pull ? .16f : .42f * grip);
            arm.BlendFrom(initial, engage);
            ShapeHand(arm, strike || pull ? Mathf.Lerp(.18f, .91f, grip) : .22f + grip * .26f,
                !strike && !pull, engage);
            if (crawling || (loss & PlayerCondition.Arms) != 0 || !left.Ready) return;
            var rest = left.Read();
            OrientHand(left, -root.right, .25f);
            left.BlendFrom(rest, engage);
            ShapeHand(left, .26f, false, engage);
        }

        void ReachHighPanel(Arm working, BodyPart loss, Vector3 point, float weight, bool keyboard = false)
        {
            if (!working.Ready) return;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            float raise = weight * Mathf.InverseLerp(.05f, .48f, Vector3.Dot(point - working.upper.position, root.up));
            var look = head.rotation;
            hips.rotation = Quaternion.AngleAxis(-67f * raise, root.right) * hips.rotation;
            hips.position += root.forward * (.16f * raise) + root.up * (.09f * raise);
            head.rotation = Quaternion.AngleAxis(8f * raise, root.right) * look;

            // Once upright the ground is beyond the spare arm's reach.
            // Both hands type, or the spare palm braces against the panel.
            if (keyboard || (loss & PlayerCondition.Arms) != 0 || !left.Ready || raise <= 0f) return;
            var initial = left.Read();
            var brace = point - root.right * .18f - root.up * .20f - root.forward * .11f;
            PlaceWrist(left, brace, -root.right);
            if (fingers) left.FaceAnatomicalPalm(fingers, root.up, root.forward, false);
            left.BlendFrom(initial, raise);
            ShapeHand(left, .12f, false, raise);
        }

        public void TypeAt(BodyPart loss, Vector3 point, bool keyboard, bool crawling,
            float weight, bool tapLeft, float stroke)
        {
            if ((loss & PlayerCondition.Arms) == PlayerCondition.Arms) return;
            bool useLeft = (loss & BodyPart.RightArm) != 0;
            bool pair = keyboard && (loss & PlayerCondition.Arms) == 0;
            if (crawling) ReachHighPanel(useLeft ? left : right, loss, point, weight, keyboard);
            if (!crawling)
            {
                var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                spine.rotation = Quaternion.AngleAxis((keyboard ? 17f : 7f) * weight, root.right) * spine.rotation;
            }
            if (pair || useLeft) Press(left, !pair || tapLeft);
            if (!useLeft) Press(right, !pair || !tapLeft);

            void Press(Arm arm, bool active)
            {
                if (!arm.Ready || !fingers) return;
                var initial = arm.Read();
                var outward = arm.left ? -root.right : root.right;
                float tap = active ? stroke : 0f;
                var normal = keyboard ? root.up : -root.forward;
                var along = keyboard ? root.forward - root.up * (crawling ? .12f : .35f) : root.forward + root.up * .20f;
                var key = point + normal * (keyboard ? .085f : .022f);
                if (pair) key += outward * .092f;
                var tip = key + normal * (.026f * (1f - tap));
                var wrist = tip - along.normalized * (.34f * arm.Length);
                PlaceWrist(arm, wrist, outward);
                arm.FaceAnatomicalPalm(fingers, along.normalized, keyboard ? -root.up : -outward, false);
                arm.BlendFrom(initial, weight);
                ShapeHand(arm, keyboard ? .21f : .52f, true, weight);
                var index = fingers.joints[arm.left ? 3 : 18];
                if (index.bone)
                    index.bone.localRotation *= Quaternion.AngleAxis(index.limit * .18f * tap * weight, index.axis);
            }
        }

        public void Socket(BodyPart loss, Vector3 point, bool crawling, float phase, bool removing)
        {
            if ((loss & PlayerCondition.Arms) == PlayerCondition.Arms) return;
            bool useLeft = (loss & BodyPart.RightArm) != 0;
            var arm = useLeft ? left : right;
            if (!arm.Ready) return;
            float reach = Ease(.03f, .44f, phase) * (1f - Ease(.56f, .96f, phase));
            float push = Ease(.32f, .49f, phase) * (1f - Ease(.51f, .68f, phase));
            if (crawling) ReachHighPanel(arm, loss, point, reach);
            if (!crawling)
            {
                var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                spine.rotation = Quaternion.AngleAxis(10f * reach, root.right) * spine.rotation;
            }
            var initial = arm.Read();
            var outward = useLeft ? -root.right : root.right;
            var target = point - root.forward * Mathf.Lerp(.19f, .085f, push) + outward * .04f;
            if (crawling) target -= root.up * .08f;
            PlaceWrist(arm, target, outward);
            if (crawling && fingers)
            {
                var forearm = (arm.hand.position - arm.elbow.position).normalized;
                arm.FaceAnatomicalPalm(fingers, Vector3.Slerp(forearm, root.forward, .55f), -outward, false);
            }
            else OrientHand(arm, outward, .12f);
            arm.BlendFrom(initial, reach);
            float close = removing ? Ease(.30f, .43f, phase) : 1f - Ease(.55f, .66f, phase);
            ShapeHand(arm, Mathf.Lerp(.18f, .64f, close), false, reach);
        }

        public void RaiseLamp(bool useLeft, bool crawling, Vector3 forward)
        {
            var arm = useLeft ? left : right;
            if (!arm.Ready || !fingers) return;
            if (!crawling)
            {
                var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                var turn = Quaternion.FromToRotation(root.forward, forward);
                spine.rotation = Quaternion.Slerp(Quaternion.identity, turn, .35f) * spine.rotation;
            }
            var outward = useLeft ? -root.right : root.right;
            // Keep the wrist ahead of the elbow even when aiming across the body.
            var along = Vector3.Slerp(root.forward, forward, .72f);
            var wrist = arm.upper.position + arm.Length *
                (along * .76f + outward * .14f - root.up * (crawling ? .04f : .26f));
            if (crawling) wrist.y = Mathf.Max(wrist.y, arm.upper.position.y - .08f);
            PlaceWrist(arm, wrist, outward);
            var up = Vector3.ProjectOnPlane(root.up, along).normalized;
            arm.FaceAnatomicalPalm(fingers, along, Vector3.Cross(up, along) * (useLeft ? 1f : -1f), false);
        }

        static float Ease(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

        void PlaceWrist(Arm arm, Vector3 wrist, Vector3 outward)
        {
            var pole = outward * .62f - root.forward - root.up * .46f;
            arm.ReachPalm(wrist + arm.PalmOffset, pole);
            arm.AlignSleeve(wardrobe.segments[arm.left ? 2 : 3], root.forward);
        }

        void OrientHand(Arm arm, Vector3 outward, float pronation)
        {
            if (!fingers || fingers.joints.Length != 30) return;
            var forearm = (arm.hand.position - arm.elbow.position).normalized;
            var normal = Vector3.ProjectOnPlane(-outward - root.up * pronation, forearm);
            if (normal.sqrMagnitude < .001f) return;
            arm.FaceAnatomicalPalm(fingers, forearm, normal.normalized, shareRoll: false);
        }

        void ShapeHand(Arm arm, float closure, bool pinch, float weight)
        {
            if (!fingers || fingers.joints.Length != 30) return;
            int start = arm.left ? 0 : 15;
            for (int i = 0; i < 15; i++)
            {
                var joint = fingers.joints[start + i];
                if (!joint.bone) continue;
                int digit = i / 3;
                float amount = digit == 0 ? closure * .62f :
                    pinch && digit == 1 ? closure * .43f : closure * (.84f + .04f * digit);
                var target = joint.open * Quaternion.AngleAxis(joint.limit * amount, joint.axis);
                joint.bone.localRotation = Quaternion.Slerp(joint.bone.localRotation, target, weight);
            }
        }
    }
}
