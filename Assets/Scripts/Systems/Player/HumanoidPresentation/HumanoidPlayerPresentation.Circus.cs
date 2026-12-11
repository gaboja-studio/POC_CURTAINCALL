using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidPlayerPresentation
    {
        readonly CannonMotionPhase circusPhase = new();
        Vector3 previousPresentationPosition, presentationVelocity;
        bool presentationSampleReady;
        HumanCannonStation seatedStation;
        string carryMotion;
        bool wasSeated;
        Vector3 lastSeatedModelPosition, launchVisualOffset;
        float launchBlend, carrySetback;
        string CircusVariant(string motion) => model != null && model.MotionStage > 0 && model.MotionStage < 4 ? motion + "_Cut" + model.MotionStage : motion;
        public string CircusMotion => seatedStation != null ? CircusVariant("CannonLoaded") : circusPhase.Motion == null ? null : CircusVariant(circusPhase.Motion);
        public Vector3 LeftCarryContact { get; private set; }
        public Vector3 RightCarryContact { get; private set; }
        public bool HasCarryContacts { get; private set; }

        void SampleFlightVelocity()
        {
            var p = transform.position;
            if (presentationSampleReady && Time.deltaTime > .00001f)
            {
                var change = p - previousPresentationPosition;
                // Reject teleports; normal remote motion is already NetworkTransform-interpolated.
                if (change.sqrMagnitude < 25f)
                    presentationVelocity = Vector3.Lerp(presentationVelocity, change / Time.deltaTime,
                        1f - Mathf.Exp(-18f * Time.deltaTime));
                else presentationVelocity = Vector3.zero;
            }
            previousPresentationPosition = p;
            presentationSampleReady = true;
            var pilot = GetComponent<HumanCannonPilot>();
            if (pilot != null && pilot.IsFlying && (network == null || network.IsOwner))
                presentationVelocity = pilot.FlightVelocity;
        }

        void ResetCircusMotion()
        {
            circusPhase.Reset(); seatedStation = null; wasSeated = false;
            launchBlend = carrySetback = 0; HasCarryContacts = false; carryMotion = null;
        }

        bool PresentCircusMotion(bool inAir, bool moving)
        {
            if (network == null || !network.IsSpawned || network.State != PlayerState.Normal)
            { ResetCircusMotion(); return false; }
            var system = HumanCannonSystem.Current;
            seatedStation = system != null ? system.SeatedStation(network.OwnerClientId) : null;
            if (seatedStation != null)
            {
                circusPhase.Reset(); airborne = false; landUntil = 0;
                model.Play(CircusVariant("CannonLoaded")); wasSeated = true;
                return true;
            }
            CannonFlightState.Flight flight = default;
            bool flying = system != null && system.TryGetFlight(network.OwnerClientId, out flight);
            if (wasSeated)
            {
                if (flying)
                {
                    launchVisualOffset = lastSeatedModelPosition - model.transform.position;
                    launchBlend = 1f;
                }
                wasSeated = false;
            }
            // Only a segment-zero snapshot uses Flying. A normal pole release advances
            // the segment and joins the same ascent as a trampoline rebound.
            if (flying && flight.StationIndex == CannonFlightState.PoleEntrySource && flight.Segment == 0)
            { circusPhase.Reset(); model.Play("Flying"); return true; }
            // Landing is a presentation blend, not a movement lock. A new jump,
            // walk or crouch must immediately use its current locomotion pose.
            if (!flying && (inAir || moving || mover.IsCrouched))
            { circusPhase.Reset(); return false; }
            string motion = circusPhase.Step(flying, flight.StationIndex, flight.LaunchRevision, flight.Segment,
                presentationVelocity.y, Time.deltaTime);
            if (motion == null) return false;
            airborne = false; landUntil = 0;
            model.Play(CircusVariant(motion));
            return true;
        }

        IHumanCannonCarry CarriedDevice()
        {
            if (network == null || !network.IsSpawned || network.State != PlayerState.Normal) return null;
            return HumanCannonCarry.Held(network.OwnerClientId);
        }

        void PresentCarryLayer(bool carrying)
        {
            if (!carrying) { carryMotion = null; return; }
            string next = CircusVariant("TrampolineCarry");
            if (!model.Animator.HasState(1, Animator.StringToHash(next))) return;
            bool playing = model.Animator.GetCurrentAnimatorStateInfo(1).IsName(next)
                || (model.Animator.IsInTransition(1) && model.Animator.GetNextAnimatorStateInfo(1).IsName(next));
            if (carryMotion == next && playing) return;
            model.Animator.CrossFadeInFixedTime(next, .16f, 1);
            carryMotion = next;
        }

        void ApplyCircusAlignment()
        {
            HasCarryContacts = false;
            if (IsHanging || model == null || !model.Animator.isHuman || !model.Animator.enabled
                || condition.AllLimbsLost || (network != null && network.State != PlayerState.Normal)) return;
            if (seatedStation != null)
            {
                var head = model.Animator.GetBoneTransform(HumanBodyBones.Head);
                if (head == null) return;
                var root = model.transform;
                Vector3 before = root.localPosition;
                // Padded muzzle center equals the existing launch anchor. Keep the skull behind its lip;
                // the lifted face projects forward while chest/arms remain inside the 25-degree barrel.
                Vector3 direction = seatedStation.transform.TransformDirection(new Vector3(0, .4226183f, .9063078f));
                Vector3 target = seatedStation.Muzzle.position - direction * .10f - Vector3.up * .10f;
                root.position += target - head.position;
                alignedModel = root; alignmentOffset = root.localPosition - before;
                lastSeatedModelPosition = root.position;
                return;
            }
            if (launchBlend > 0f)
            {
                var root = model.transform; Vector3 before = root.localPosition;
                root.position += launchVisualOffset * Mathf.SmoothStep(0f, 1f, launchBlend);
                alignedModel = root; alignmentOffset = root.localPosition - before;
                launchBlend = Mathf.Max(0, launchBlend - Time.deltaTime / .22f);
            }
            if (circusPhase.Motion == "FlightLand") model.SettleFlightLanding();
            if (circusPhase.Motion != null)
            {
                bool rebound = circusPhase.Motion == "TrampolineRise" && HumanCannonSystem.Current != null
                    && HumanCannonSystem.Current.IsTrampolineFlight(network.OwnerClientId);
                model.ApplyFlightArms(circusPhase.Motion, rebound);
            }
            var device = CarriedDevice();
            // Put the grip in front of the hips. Only the visual follows this offset.
            if (model.HasTrampolinePose && (device != null || carrySetback > 0f))
            {
                float distance = condition.LostLegCount == 2 ? .34f : .22f;
                carrySetback = Mathf.MoveTowards(carrySetback, device != null ? distance : 0f, 2f * Time.deltaTime);
                var root = model.transform;
                var before = root.localPosition;
                root.position -= transform.forward * carrySetback;
                alignedModel = root;
                alignmentOffset += root.localPosition - before;
            }
            if (device == null) return;
            model.PrepareTrampolineCarry(presentationVelocity, airborne);
            // The portable saw's anchor is the centre of its crossbar. Only the
            // trampoline has a raised padded rail above its movement anchor.
            var center = device.Handle.position + device.CarryRoot.up * (.0325f * device.CarryRoot.lossyScale.y);
            var axis = device.CarryRoot.right;
            if (device is HumanCannonTrampoline trampoline)
            {
                center = trampoline.Handle.position + trampoline.transform.up * (.65f * trampoline.transform.lossyScale.y);
                axis = Vector3.Cross(trampoline.transform.up, trampoline.Surface - trampoline.Handle.position).normalized;
            }
            if (Vector3.Dot(axis, transform.right) < 0) axis = -axis;
            bool left = (condition.LostParts & BodyPart.LeftArm) == 0;
            bool right = (condition.LostParts & BodyPart.RightArm) == 0;
            float spacing = left && right ? .24f : device is HumanCannonTrampoline ? 0f : .12f;
            LeftCarryContact = center - axis * spacing;
            RightCarryContact = center + axis * spacing;
            float CarryDrop(bool isLeft, Vector3 target)
            {
                var wrist = model.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var reach = ArmReach(model.Animator, isLeft, wrist, target);
                var horizontal = Vector3.ProjectOnPlane(reach.position, Vector3.up);
                float vertical = Mathf.Sqrt(Mathf.Max(0f, reach.radius * reach.radius * .96f - horizontal.sqrMagnitude));
                return -reach.position.y - vertical;
            }
            model.LowerForCarry(Mathf.Max(left ? CarryDrop(true, LeftCarryContact) : 0f,
                right ? CarryDrop(false, RightCarryContact) : 0f));
            // A legless carrier hangs from the higher portable bar. Take up
            // only the distance missing at full reach during the landing dip.
            if (model.HasTrampolinePose && condition.LostLegCount == 2 && device is not HumanCannonTrampoline)
            {
                var root = model.transform;
                var before = root.localPosition;
                if (left) Support(true, LeftCarryContact);
                if (right) Support(false, RightCarryContact);
                alignmentOffset += root.localPosition - before;

                void Support(bool isLeft, Vector3 contact)
                {
                    var wrist = model.Animator.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var reach = ArmReach(model.Animator, isLeft, wrist, contact);
                    root.position += reach.position - Vector3.ClampMagnitude(reach.position, reach.radius * .97f);
                }
            }
            Vector3 back = -transform.forward - transform.up * .55f;
            Vector3 side = transform.right * .35f;
            if (left) AlignArmToContact(model.Animator, true, LeftCarryContact, model.HasTrampolinePose ? back - side : Vector3.zero);
            if (right) AlignArmToContact(model.Animator, false, RightCarryContact, model.HasTrampolinePose ? back + side : Vector3.zero);
            HasCarryContacts = left || right;
        }
    }
}
