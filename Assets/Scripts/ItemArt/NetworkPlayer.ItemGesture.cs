using CurtainCall.Player;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.Network.PlayerSync
{
    public sealed partial class NetworkPlayer
    {
        // Only the host knows whether the selected item actually reached the floor.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        internal void ShowDropRpc(Vector3 point, int uid)
        {
            GetComponent<HumanoidPlayerPresentation>()?.ReceiveDropMotion(point, uid);
        }

        public void SendItemGesture(int kind, Vector3 target, bool allowMovement)
        {
            if (IsSpawned && IsOwner && kind >= 0 && kind <= (int)StationGesture.Release) ItemGestureRequestRpc(kind, target, allowMovement);
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ItemGestureRequestRpc(int kind, Vector3 target, bool allowMovement)
        {
            if (kind < 0 || kind > (int)StationGesture.Release || State != PlayerState.Normal ||
                !float.IsFinite(target.x) || !float.IsFinite(target.y) || !float.IsFinite(target.z) ||
                (target-transform.position).sqrMagnitude > 25) return;
            ItemGestureShowRpc(kind,target,allowMovement);
        }
        [Rpc(SendTo.Everyone)]
        void ItemGestureShowRpc(int kind, Vector3 target, bool allowMovement)
        {
            // The owner starts immediately instead of restarting when its RPC returns.
            if (!IsOwner) GetComponent<HumanoidPlayerPresentation>()?.ReceiveItemMotion(kind,target,allowMovement);
        }
    }
}
