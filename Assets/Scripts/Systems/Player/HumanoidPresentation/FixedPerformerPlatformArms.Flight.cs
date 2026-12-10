using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidModel
    {
        internal void ApplyFlightArms(string phase, bool rebound)
        {
            if (platformArms == null) return;
            platformArms.Fly(phase, LostParts, rebound);
            if (!rebound) return;

            // The cloth takes the load before the torso straightens. Keep the
            // same foot positions through compression and extension.
            float load = platformArms.ReboundLoad;
            if ((LostParts & PlayerCondition.Legs) != PlayerCondition.Legs)
                BendKnees(.105f * load);
            if (spine) spine.rotation = Quaternion.AngleAxis(12f * load, transform.right) * spine.rotation;
        }
    }

    internal sealed partial class FixedPerformerPlatformArms
    {
        // Keep directions in the actor frame so a change of facing doesn't drag the hands.
        struct FlightArm
        {
            public Vector3 upper, forearm;
        }

        FlightArm leftFlight, rightFlight;
        string previousPhase;
        float phaseAge;
        int flightFrame = -2;

        public float ReboundLoad => 1f - Mathf.SmoothStep(0f, 1f, phaseAge / .26f);

        public void Fly(string phase, BodyPart loss, bool rebound)
        {
            bool entering = flightFrame != Time.frameCount - 1;
            if (entering || previousPhase != phase) phaseAge = 0f;
            previousPhase = phase;
            flightFrame = Time.frameCount;
            phaseAge += Time.deltaTime;

            int legsLost = PlayerCondition.CountLimbs(loss & PlayerCondition.Legs);
            bool singleArm = (loss & PlayerCondition.Arms) != 0;
            if ((loss & BodyPart.LeftArm) == 0) Guide(left, ref leftFlight);
            if ((loss & BodyPart.RightArm) == 0) Guide(right, ref rightFlight);

            void Guide(Arm arm, ref FlightArm pose)
            {
                if (!arm.Ready) return;
                if (entering)
                {
                    pose.upper = root.InverseTransformDirection(arm.UpperDirection);
                    pose.forearm = root.InverseTransformDirection((arm.hand.position - arm.elbow.position).normalized);
                }

                float lead = singleArm ? 0f : arm.left ? 1f : -1f;
                float balance = legsLost == 1 ? 12f : 0f;
                float pitch, bend, spread;
                switch (phase)
                {
                    case "CannonRise":
                        // Follow the inclined torso with a soft elbow, then open at the apex.
                        pitch = -54f + 5f * lead;
                        bend = 19f;
                        spread = 9f;
                        break;
                    case "TrampolineRise" when rebound:
                        // Swing forward once, then float apart before the apex.
                        float lift = Mathf.Sin(Mathf.PI * Mathf.Clamp01(phaseAge / .85f));
                        pitch = -12f + 52f * lift + 12f * lead;
                        bend = 34f + 19f * lift;
                        spread = 16f + balance + 13f * (1f - lift);
                        break;
                    case "TrampolineRise":
                        pitch = 9f + 19f * lead;
                        bend = 55f;
                        spread = 17f + balance;
                        break;
                    case "FlightApex":
                        pitch = -22f + 10f * lead;
                        bend = 39f;
                        spread = 36f + balance;
                        break;
                    case "PanicFall":
                        float reach = Mathf.SmoothStep(0f, 1f, phaseAge / .75f);
                        pitch = Mathf.Lerp(-4f, 24f, reach) + 6f * lead;
                        bend = 43f;
                        spread = Mathf.Lerp(40f, 20f, reach) + balance;
                        break;
                    case "FlightLand":
                        pitch = 28f + 4f * lead;
                        bend = 53f;
                        spread = 18f + balance;
                        break;
                    default:
                        return;
                }

                Vector3 side = arm.left ? Vector3.left : Vector3.right;
                Vector3 upper = Direction(pitch, spread, Vector3.up, Vector3.forward, side);
                Vector3 lower = Direction(pitch + bend, spread * .52f, Vector3.up, Vector3.forward, side);
                float follow = 1f - Mathf.Exp(-8f * Time.deltaTime);
                // Limit the first frame of a large turn, especially when letting go overhead.
                float turn = 3.8f * Time.deltaTime;
                pose.upper = Vector3.RotateTowards(pose.upper, Vector3.Slerp(pose.upper, upper, follow), turn, 0f);
                pose.forearm = Vector3.RotateTowards(pose.forearm, Vector3.Slerp(pose.forearm, lower, follow), turn, 0f);

                var original = arm.Read();
                arm.Point(arm.upper, arm.elbow, root.TransformDirection(pose.upper));
                arm.Point(arm.elbow, arm.hand, root.TransformDirection(pose.forearm));
                arm.RelaxPalm(root.TransformDirection(side), root.up);
                if (phase != "FlightLand") return;

                // Match the first pose of the existing platform blend. A one-foot
                // landing keeps its authored balance, while a crawl uses the hand-landing pose.
                var impact = arm.Read();
                arm.Write(original);
                if (legsLost == 0) Pose(arm, Motion.Idle, 0f, legsLost, singleArm, false);
                if (legsLost == 2) Pose(arm, Motion.Land, 1f, legsLost, singleArm, false);
                arm.BlendFrom(impact, Mathf.SmoothStep(0f, 1f, (phaseAge - .08f) / .54f));
            }
        }
    }
}
