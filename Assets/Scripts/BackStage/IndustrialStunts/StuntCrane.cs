using System;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.BackStage
{
    /// <summary>
    /// 임시 구조물용 크레인. 조종석에 앉은 한 사람이 공중그네를 옮긴다. 자리·위치는 호스트가 정하고, 잡기·반동·놓기는 기존 봉 시스템이 맡는다.
    /// 살아 있는 사람이 한 명뿐이고 조종석이 비면 출발점과 도약 지점 사이를 스스로 오간다.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public sealed class StuntCrane : MonoBehaviour
    {
        const string RequestMessage = "CurtainCall.StuntCrane.Request";
        const string StateMessage = "CurtainCall.StuntCrane.State";
        const int RequestSize = 10, StateSize = 25;
        const ulong Nobody = ulong.MaxValue;
        const double SendInterval = .05;
        const float InputTimeout = .5f;
        enum Request : byte { Sit, Leave, Drive, Sync }

        [SerializeField] Transform carriage;
        [Tooltip("앞뒤(Z)로만 움직이는 천장 보")]
        [SerializeField] Transform bridge;
        [Tooltip("조종석. 앞(+Z)이 W 방향이다.")]
        [SerializeField] Transform[] seats = Array.Empty<Transform>();
        [Tooltip("그네가 움직일 수 있는 월드 X/Z 범위")]
        [SerializeField] Rect travel = new(8f, 46f, 6f, 9f);
        [SerializeField] Vector2 start = new(13f, 46.5f);
        [SerializeField] Vector2 leap = new(10f, 52.5f);
        [SerializeField, Min(.1f)] float speed = 1.2f;
        [SerializeField, Min(.05f)] float stopSeconds = .5f;
        [SerializeField, Min(.5f)] float seatReach = 2f;
        [SerializeField, Min(0f)] float shuttleWaitSeconds = 4f;

        NetworkSessionManager session;
        CustomMessagingManager messaging;
        bool registeredHost;
        ulong occupant = Nobody;
        byte seat;
        Vector2 position, velocity, drive, shown;
        double lastDrive, nextSend, nextDrive, received, shuttleAt;
        bool shuttleToLeap = true;
        PlayerMover lockedMover;

        public Vector2 Position => position;
        public ulong Occupant => occupant;

        void Awake() => ResetCrane();
        void OnEnable() => NetworkPlayer.Restarted += HandleRestart;

        void OnDisable()
        {
            NetworkPlayer.Restarted -= HandleRestart;
            ReleaseLocal();
            Disconnect();
            if (session != null) session.ConnectionStateChanged -= Connect;
            session = null;
        }

        void HandleRestart(NetworkPlayer player) => ResetCrane();

        void ResetCrane()
        {
            occupant = Nobody;
            position = shown = start;
            velocity = drive = Vector2.zero;
            shuttleToLeap = true;
            shuttleAt = Time.timeAsDouble + shuttleWaitSeconds;
            Present();
        }

        void Connect(SessionConnectionState state)
        {
            Disconnect();
            ResetCrane();
            if (state != SessionConnectionState.Host && state != SessionConnectionState.Client) return;
            messaging = session.NetworkManager.CustomMessagingManager;
            registeredHost = state == SessionConnectionState.Host;
            if (registeredHost) messaging.RegisterNamedMessageHandler(RequestMessage, ReceiveRequest);
            else
            {
                messaging.RegisterNamedMessageHandler(StateMessage, ReceiveState);
                Send(Request.Sync, 0, Vector2.zero);
            }
        }

        void Disconnect()
        {
            if (messaging != null) messaging.UnregisterNamedMessageHandler(registeredHost ? RequestMessage : StateMessage);
            messaging = null;
        }

        void Update()
        {
            if (session == null && NetworkSessionManager.Instance != null)
            {
                session = NetworkSessionManager.Instance;
                session.ConnectionStateChanged += Connect;
                Connect(session.ConnectionState);
            }
            if (session == null) return;
            TickLocalOperator();
            if (session.IsHost)
            {
                TickHost();
                shown = position;
            }
            else
            {
                float age = Mathf.Clamp((float)(Time.unscaledTimeAsDouble - received), 0f, .1f);
                shown = Vector2.Lerp(shown, position + velocity * age, 1f - Mathf.Exp(-20f * Time.deltaTime));
            }
            Present();
        }

        void TickHost()
        {
            if (occupant != Nobody && !CanOperate(Find(occupant), seat)) occupant = Nobody;
            Vector2 wanted;
            if (occupant != Nobody)
            {
                if (Time.timeAsDouble - lastDrive > InputTimeout) drive = Vector2.zero;
                wanted = drive * speed;
                shuttleAt = Time.timeAsDouble + shuttleWaitSeconds;
            }
            else wanted = ShuttleVelocity();
            velocity = Vector2.MoveTowards(velocity, wanted, speed / stopSeconds * Time.deltaTime);
            var next = position + velocity * Time.deltaTime;
            position = new Vector2(Mathf.Clamp(next.x, travel.xMin, travel.xMax), Mathf.Clamp(next.y, travel.yMin, travel.yMax));
            if (Time.timeAsDouble < nextSend) return;
            nextSend = Time.timeAsDouble + SendInterval;
            foreach (ulong client in session.NetworkManager.ConnectedClientsIds)
                if (client != NetworkManager.ServerClientId) SendState(client);
        }

        Vector2 ShuttleVelocity()
        {
            int alive = 0;
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.State == PlayerState.Normal) alive++;
            if (alive != 1 || Time.timeAsDouble < shuttleAt) return Vector2.zero;
            var target = shuttleToLeap ? leap : start;
            var offset = target - position;
            // 감속 거리 안에서는 남은 거리에 맞춰 늦춘다.
            if (offset.magnitude > .05f) return offset.normalized * Mathf.Min(speed, Mathf.Sqrt(2f * speed / stopSeconds * offset.magnitude));
            shuttleToLeap = !shuttleToLeap;
            shuttleAt = Time.timeAsDouble + shuttleWaitSeconds;
            return Vector2.zero;
        }

        void TickLocalOperator()
        {
            var local = NetworkPlayer.Local;
            bool operating = local != null && local.IsSpawned && occupant == local.OwnerClientId;
            if (!operating) ReleaseLocal();
            if (local == null || !local.TryGetComponent(out PlayerInputReader reader)) return;
            var input = InputGate.IsBlocked ? default : reader.Current;
            if (!operating)
            {
                int near = SeatInReach(local);
                if (near >= 0 && input.InteractTapped) Submit(local, Request.Sit, (byte)near, Vector2.zero);
                return;
            }
            if (lockedMover == null && local.TryGetComponent(out PlayerMover mover)) lockedMover = mover;
            if (lockedMover != null && lockedMover.ControlEnabled) lockedMover.SetControlEnabled(false);
            if (input.InteractLongPressed) { Submit(local, Request.Leave, seat, Vector2.zero); return; }
            if (Time.timeAsDouble < nextDrive) return;
            nextDrive = Time.timeAsDouble + SendInterval;
            var world = seats[seat].rotation * new Vector3(input.Posture, 0f, input.Move);
            Submit(local, Request.Drive, seat, Vector2.ClampMagnitude(new Vector2(world.x, world.z), 1f));
        }

        void ReleaseLocal()
        {
            if (lockedMover == null) return;
            // 사망·포획이 막은 조작은 되살리지 않는다.
            if (lockedMover.TryGetComponent(out NetworkPlayer player) && player.State == PlayerState.Normal)
                lockedMover.SetControlEnabled(true);
            lockedMover = null;
        }

        int SeatInReach(NetworkPlayer player)
        {
            if (occupant != Nobody) return -1;
            for (int i = 0; i < seats.Length; i++) if (CanOperate(player, i)) return i;
            return -1;
        }

        bool CanOperate(NetworkPlayer player, int index)
        {
            if (player == null || !player.IsSpawned || player.State != PlayerState.Normal || player.IsAirborne
                || index < 0 || index >= seats.Length || seats[index] == null) return false;
            if (HumanCannonPoleSystem.Current != null && HumanCannonPoleSystem.Current.HeldBy(player.OwnerClientId) >= 0) return false;
            return (player.LatestOwnerPosition - seats[index].position).sqrMagnitude <= seatReach * seatReach;
        }

        static NetworkPlayer Find(ulong actor)
        {
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.OwnerClientId == actor) return player;
            return null;
        }

        void Submit(NetworkPlayer local, Request request, byte index, Vector2 input)
        {
            if (session.IsHost) Handle(local.OwnerClientId, request, index, input);
            else Send(request, index, input);
        }

        void Handle(ulong actor, Request request, byte index, Vector2 input)
        {
            if (request == Request.Sync) { SendState(actor); return; }
            if (request == Request.Sit)
            {
                if (occupant != Nobody || !CanOperate(Find(actor), index)) return;
                occupant = actor; seat = index; drive = Vector2.zero; lastDrive = Time.timeAsDouble;
                return;
            }
            if (occupant != actor) return;
            if (request == Request.Leave) { occupant = Nobody; drive = Vector2.zero; return; }
            if (!float.IsFinite(input.x) || !float.IsFinite(input.y)) return;
            drive = Vector2.ClampMagnitude(input, 1f);
            lastDrive = Time.timeAsDouble;
        }

        void Send(Request request, byte index, Vector2 input)
        {
            if (messaging == null) return;
            using var writer = new FastBufferWriter(RequestSize, Allocator.Temp);
            writer.WriteValueSafe((byte)request);
            writer.WriteValueSafe(index);
            writer.WriteValueSafe(input);
            messaging.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void ReceiveRequest(ulong sender, FastBufferReader reader)
        {
            if (session == null || !session.IsHost || reader.Length - reader.Position != RequestSize) return;
            reader.ReadValueSafe(out byte request);
            reader.ReadValueSafe(out byte index);
            reader.ReadValueSafe(out Vector2 input);
            if (request <= (byte)Request.Sync) Handle(sender, (Request)request, index, input);
        }

        void SendState(ulong client)
        {
            if (messaging == null) return;
            using var writer = new FastBufferWriter(StateSize, Allocator.Temp);
            writer.WriteValueSafe(occupant);
            writer.WriteValueSafe(seat);
            writer.WriteValueSafe(position);
            writer.WriteValueSafe(velocity);
            messaging.SendNamedMessage(StateMessage, client, writer, NetworkDelivery.ReliableSequenced);
        }

        void ReceiveState(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || reader.Length - reader.Position != StateSize) return;
            reader.ReadValueSafe(out occupant);
            reader.ReadValueSafe(out seat);
            reader.ReadValueSafe(out position);
            reader.ReadValueSafe(out velocity);
            received = Time.unscaledTimeAsDouble;
        }

        void Present()
        {
            if (carriage != null) carriage.position = new Vector3(shown.x, carriage.position.y, shown.y);
            if (bridge != null) bridge.position = new Vector3(bridge.position.x, bridge.position.y, shown.y);
        }

        void OnGUI()
        {
            var local = NetworkPlayer.Local;
            if (local == null || !local.IsSpawned) return;
            string text = occupant == local.OwnerClientId ? "크레인 운전 중 · WASD 이동 · F 길게 눌러 내리기"
                : SeatInReach(local) >= 0 ? "F 크레인 조종석에 앉기" : null;
            if (text != null) GUI.Box(new Rect(Screen.width * .5f - 190f, Screen.height * .72f, 380f, 28f), text);
        }

        void OnDrawGizmosSelected()
        {
            float y = carriage != null ? carriage.position.y : transform.position.y;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(new Vector3(travel.center.x, y, travel.center.y), new Vector3(travel.width, .1f, travel.height));
            Gizmos.DrawWireSphere(new Vector3(leap.x, y, leap.y), 1.5f);
        }
    }
}
