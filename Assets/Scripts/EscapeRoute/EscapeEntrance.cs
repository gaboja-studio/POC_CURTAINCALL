using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Telemetry.Pipeline;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.SpaceLink;
using CurtainCall.WaitingRoom;
using TMPro;
using UnityEngine;

namespace CurtainCall.EscapeRoute
{
    /// <summary>Waiting-room assembly only. The stairs and camera switch belong to the escape scene.</summary>
    public sealed class EscapeEntrance : MonoBehaviour
    {
        [SerializeField] BoxCollider assemblyArea;
        [SerializeField] GameObject forwardBarrier, returnBarrier;
        [SerializeField] TMP_Text worldLabel, hudLabel;
        [SerializeField] GameObject hudRoot;
        public static EscapeEntrance Current { get; private set; }
        public IReadOnlyList<ulong> Participants => EscapeSceneTransfer.EnsureExists().Participants;
        public bool Departed => snapshot.stage == (int)EscapeAssemblyState.Stage.Departed;
        public BoxCollider AssemblyArea => assemblyArea;
        public bool IsPassageOpen => ExplorationState.Instance != null && ExplorationState.Instance.IsOpen(StructureAKeyRoute.EscapeDoor);
        // The destination owns this trigger after the loading transition.
        public BoxCollider FirstPersonArea => EscapeSceneArrival.Current != null ? EscapeSceneArrival.Current.FirstPersonArea : null;
        readonly Dictionary<ulong, float> assemblyVisits = new();
        readonly List<ulong> candidates = new();
        readonly EscapeAssemblyState assembly = new();
        ShopChannel channel;
        CampaignRun run;
        float nextSend;
        int generation = -1, day, performance;
        [Serializable] sealed class Snapshot
        {
            public int generation, day, performance, stage, occupants, eligible, required;
        }
        Snapshot snapshot = new();

        void Awake()
        {
            Current = this;
            if (worldLabel != null) worldLabel.gameObject.SetActive(false);
            EscapeSceneTransfer.EnsureExists().SetSource(assemblyArea != null ? assemblyArea.transform : transform);
            channel = new ShopChannel("CurtainCall.Escape.Assembly", (_, _) => Publish(), Receive, _ => { },
                () => { assemblyVisits.Clear(); assembly.Reset(); snapshot = new(); }, () => channel.Request("sync"));
        }
        void Update()
        {
            channel.Update();
            var campaign = CampaignRun.Instance;
            if (run != campaign)
            {
                if (run != null) run.StepChanged -= OnStep;
                run = campaign;
                if (run != null) { run.StepChanged += OnStep; OnStep(run.State); }
            }
            if (run == null) return;
            if (run.HasAuthority && CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsPursuitPhase(run.State.Phase))
            {
                bool doorOpen = IsPassageOpen;
                int occupants = 0, living = 0;
                var allParticipants = new List<ulong>();
                candidates.Clear();
                foreach (var player in NetworkPlayer.All)
                {
                    if (!EscapeSceneTransfer.HasStableAvatar(player) || !channel.IsConnected(player.OwnerClientId)
                        || EscapeSceneTransfer.FindSpawnedParticipant(player.OwnerClientId) != player) continue;
                    allParticipants.Add(player.OwnerClientId);
                    if (player.State != PlayerState.Normal || CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsCaptured(player)) continue;
                    living++;
                    bool inside = Contains(assemblyArea, player.LatestOwnerPosition);
                    var runtime = TelemetryRuntime.Instance;
                    if (runtime != null && runtime.CurrentRunId != null)
                    {
                        ulong id = player.OwnerClientId;
                        if (inside && !assemblyVisits.ContainsKey(id))
                        {
                            assemblyVisits[id] = Time.unscaledTime;
                            runtime.EmitFor(player, "ZONE_ENTERED", new() { ["zoneType"] = "ESCAPE_ASSEMBLY" }, "HOST");
                        }
                        else if (!inside && assemblyVisits.Remove(id, out var since))
                            runtime.EmitFor(player, "ZONE_EXITED", new() { ["zoneType"] = "ESCAPE_ASSEMBLY",
                                ["durationMs"] = (Time.unscaledTime - since) * 1000d, ["reason"] = "LEFT_AREA" }, "HOST");
                    }
                    if (!inside) continue;
                    occupants++;
                    if (player.State == PlayerState.Normal) candidates.Add(player.OwnerClientId);
                }
                assembly.Tick(occupants, doorOpen ? candidates.Count : 0, living);
                if (doorOpen && living > 0 && assembly.CanDepart && RunState.CanStartEscape(run.State))
                {
                    var transfer = EscapeSceneTransfer.EnsureExists();
                    if (transfer.Begin(allParticipants, run.State.Generation))
                    {
                        // Seal the rear exit before StartEscape notifies the scene-transition coordinator.
                        if (returnBarrier != null) returnBarrier.SetActive(true);
                        if (run.StartEscape()) assembly.Depart();
                        else transfer.Cancel();
                    }
                }
                snapshot = new Snapshot { generation = run.State.Generation, day = run.State.Day,
                    performance = run.State.PerformanceIndex, stage = (int)assembly.Status,
                    occupants = assembly.Occupants, eligible = assembly.Eligible, required = living };
                if (Time.unscaledTime >= nextSend || Departed) { Publish(); nextSend = Time.unscaledTime + .25f; }
            }
            RefreshPresentation();
        }
        void OnStep(CampaignSnapshot state)
        {
            if (state.Phase != CampaignPhase.Escape && (!CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsPursuitPhase(state.Phase)
                || state.Generation != generation || state.Day != day || state.PerformanceIndex != performance))
            {
                assemblyVisits.Clear(); assembly.Reset(); snapshot = new();
                generation = state.Generation; day = state.Day; performance = state.PerformanceIndex;
            }
            RefreshPresentation();
        }
        void Publish() { if (channel.IsHost) channel.SendState(JsonUtility.ToJson(snapshot)); }
        void Receive(string json)
        {
            var value = JsonUtility.FromJson<Snapshot>(json);
            if (value == null || run == null || value.generation != run.State.Generation || value.day != run.State.Day
                || value.performance != run.State.PerformanceIndex || value.stage < 0
                || value.stage > (int)EscapeAssemblyState.Stage.Departed) return;
            snapshot = value;
        }
        void RefreshPresentation()
        {
            if (run == null) return;
            bool escaping = run.State.Phase == CampaignPhase.Escape;
            // This wall never opens in W. The matching A room opens toward its own staircase.
            if (forwardBarrier != null) forwardBarrier.SetActive(true);
            if (returnBarrier != null) returnBarrier.SetActive(escaping);
            var transfer = EscapeSceneTransfer.Current;
            string message = escaping ? (string.IsNullOrEmpty(transfer?.Failure) ? "모두 합류했습니다\n탈출로로 이동 중" : "이동을 다시 준비하고 있습니다")
                : $"탈출 준비 {snapshot.eligible}/{snapshot.required}\n플레이 중인 전원이 모이면 출발";
            if (hudLabel != null) hudLabel.text = message;
            // 화면 표시는 대기실의 다른 시스템 안내와 같은 시스템 알림 카드로 띄운다(2026-11-16 버그 리포트: 탈출 준비 UI 통일). 예전 전용 판은 끈다.
            if (hudRoot != null) hudRoot.SetActive(false);
            bool show = CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsPursuitPhase(run.State.Phase) && snapshot.occupants > 0
                && CurtainCall.UI.SceneIntegration.HudUIManager.Current != null;
            string title = escaping ? "탈출" : $"탈출 준비 {snapshot.eligible}/{snapshot.required}";
            string body = escaping ? message.Replace("\n", " · ") : "플레이 중인 전원이 모이면 출발합니다.";
            if (!show) { if (readyCard != null) { readyCard.Close(); readyCard = null; } return; }
            if (readyCard == null || readyCard.Closing)
                readyCard = CurtainCall.WaitingRoom.WaitingRoomHudProfile.Emit(CurtainCall.WaitingRoom.RoomNotice.Notice, transform, title, body, 5f);
            else if (readyText != title + "\n" + body) readyCard.SetText(body, title);
            readyText = title + "\n" + body;
            if (readyCard != null) readyCard.Extend(5f);
        }
        CurtainCall.UI.SceneIntegration.HudRoleCard readyCard;
        string readyText;
        public static bool Contains(BoxCollider area, Vector3 feet)
        {
            if (area == null || !area.enabled || !area.gameObject.activeInHierarchy) return false;
            var local = area.transform.InverseTransformPoint(feet + Vector3.up * .35f) - area.center;
            var half = area.size * .5f;
            return float.IsFinite(local.x) && float.IsFinite(local.y) && float.IsFinite(local.z)
                && Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        internal bool TryDevGatherCrew()
        {
            if (!CurtainCall.Dev.DevMode.Enabled || run == null || !run.HasAuthority
                || !IsPassageOpen || assemblyArea == null || !RunState.CanStartEscape(run.State)) return false;
            var area = assemblyArea.transform;
            var floor = assemblyArea.center - Vector3.up * (assemblyArea.size.y * .5f);
            bool moved = false;
            foreach (var player in NetworkPlayer.All)
            {
                if (!EscapeSceneTransfer.HasStableAvatar(player) || player.State != PlayerState.Normal
                    || CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsCaptured(player)) continue;
                var side = Mathf.Clamp((player.Slot - 1.5f) / 4f, -.4f, .4f) * assemblyArea.size.x;
                var feet = area.TransformPoint(floor + Vector3.right * side) + Vector3.up * .15f;
                if (!Contains(assemblyArea, feet) || !player.ServerDevTeleport(feet, area.rotation)) return false;
                moved = true;
            }
            return moved;
        }
        void OnDestroy()
        {
            if (readyCard != null) readyCard.Close(true);
            channel?.Dispose();
            if (run != null) run.StepChanged -= OnStep;
            if (Current == this) Current = null;
        }
    }
}
