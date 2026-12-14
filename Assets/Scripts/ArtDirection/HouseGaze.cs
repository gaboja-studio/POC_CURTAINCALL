using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Reward;
using UnityEngine;

namespace CurtainCall.ArtDirection
{
    // Presentation only. Order by the host's slot number, independent of spawn order.
    internal sealed class HouseGaze
    {
        const double Hold = 3.6;
        readonly NetworkPlayer[] cast = new NetworkPlayer[4];
        Vector2 offset, velocity;
        float aperture;
        Vector3 center;

        internal void Place(bool cannon) => center = FlyTower.LensCenter(cannon);

        internal Vector4 Sample()
        {
            var session = NetworkSessionManager.Instance;
            var net = session ? session.NetworkManager : null;
            double now = net && net.IsListening ? net.ServerTime.Time : Time.timeAsDouble;
            int count = 0;
            var players = NetworkPlayer.All;
            for (int i = 0; i < players.Count && count < cast.Length; i++)
            {
                var actor = players[i];
                if (!actor || !actor.isActiveAndEnabled || !actor.IsSpawned || actor.Slot < 0 ||
                    actor.State != PlayerState.Normal || PerformanceRewards.IsFinishedSpectator(actor) ||
                    (actor.TryGetComponent<PlayerBalance>(out var balance) && balance.HasFallen)) continue;
                int j = count++;
                while (j > 0 && cast[j - 1].Slot > actor.Slot)
                {
                    cast[j] = cast[j - 1];
                    j--;
                }
                cast[j] = actor;
            }
            double turn = System.Math.Floor(now / Hold);
            float phase = (float)(now - turn * Hold);
            int slot = count == 0 ? -1 : (int)(turn % count + count) % count;
            float time = (float)(now % 1800);
            var aim = new Vector2(1.45f * Mathf.Sin(time * .58f), -.47f + .45f * Mathf.Sin(time * .91f));
            if (slot >= 0)
            {
                var head = cast[slot].transform.position + Vector3.up * 1.48f;
                aim = Offset(head - center);
                // Even when a performer stands still, refocus between mask and stance.
                aim += new Vector2(.12f * Mathf.Sin(time * 1.41f), .24f * Mathf.Sin(time * 1.83f));
            }
            System.Array.Clear(cast, 0, count);
            float dt = Mathf.Min(.1f, Time.deltaTime);
            if (dt > 0)
            {
                offset = Vector2.SmoothDamp(offset, Vector2.ClampMagnitude(aim, 2.62f), ref velocity, .2f, 11f, dt);
                float focus = .065f * Mathf.Sin(time * 2.36f) - .22f * (1 - Mathf.SmoothStep(0, 1, phase / .53f));
                aperture = Mathf.Lerp(aperture, focus, 1 - Mathf.Exp(-12 * dt));
            }
            return new Vector4(offset.x, offset.y, aperture, 0);
        }

        // Magnify the very shallow angles from the far end of the 165 m course.
        internal static Vector2 Offset(Vector3 toHead)
        {
            float distance = Mathf.Max(8, -toHead.z);
            float horizontal = Mathf.Atan2(toHead.x, distance);
            float elevation = Mathf.Atan2(toHead.y, distance);
            return Vector2.ClampMagnitude(new Vector2(2.65f * Mathf.Atan(horizontal * 17),
                1.85f * Mathf.Atan(elevation * 6)), 2.48f);
        }
    }
}
