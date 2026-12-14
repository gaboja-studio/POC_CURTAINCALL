using CurtainCall.HumanCannon;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>Scene copies retain the Start-connected performance's complete device settings and art overrides.</summary>
    public sealed class RehearsalCannonCourse : MonoBehaviour
    {
        public HumanCannonSystem Cannon;
        public HumanCannonRouteSystem Route;
        public HumanCannonStation[] Stations;
        public HumanCannonTrampoline Trampoline;
        public HumanCannonTransport Transport;
        public Transform StartDeck, MiddleDeck, LowerDeck, FinishDeck;
        public Collider StartFloor, MiddleFloor, LowerFloor, FinishFloor;
        public CurtainCall.UI.GuidesV1.GuideView Guide;
        public CurtainCall.UI.TooltipsV1.TooltipView Tooltip;
        public CurtainCall.UI.SceneIntegration.HumanCannonUiBinding DeviceUi;
        public const float Elevation = 2f;

        public void Prepare(Vector3 origin)
        {
            origin += Vector3.up * Elevation;
            transform.position = origin;
            Transport.SetCourseRoute(transform.TransformPoint(new Vector3(6, 2, 7)), transform.TransformPoint(new Vector3(7, .5f, -5)), transform.rotation);
            Cannon.ConfigurePractice(Stations, origin.y + .15f);
            Route.ConfigurePractice(Transport, origin.y + .15f);
            DeviceUi.ConfigurePractice(Guide, Tooltip);
        }

        public Pose CheckpointPose(int checkpoint, int slot)
        {
            var floor = checkpoint > 0 ? MiddleFloor : StartFloor;
            var b = floor.bounds;
            float x = b.center.x - 3f + (slot % 4) * 1.5f;
            float z = b.center.z - b.extents.z + 1.4f + (slot / 4) * 1.2f;
            return new Pose(new Vector3(x, b.max.y, z), transform.rotation);
        }

        public static bool Contains(Collider floor, Vector3 feet)
        {
            if (floor == null) return false;
            var b = floor.bounds;
            return Mathf.Abs(feet.y - b.max.y) <= .35f && feet.x >= b.min.x && feet.x <= b.max.x
                && feet.z >= b.min.z && feet.z <= b.max.z;
        }

        public bool IsRecoveryDeck(Vector3 feet) => Contains(StartFloor, feet) || Contains(MiddleFloor, feet)
            || Contains(LowerFloor, feet) || Contains(FinishFloor, feet);

        public GameObject CreateFinishWalls()
        {
            var b = FinishFloor.bounds;
            return RehearsalArrivalWalls.Create(transform, "CannonArrivalWalls", b);
        }
    }
}
