using System;
using System.Collections.Generic;
using System.Linq;
using CurtainCall.Campaign;
using CurtainCall.ItemArt;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Reward;
using CurtainCall.Settings;
using CurtainCall.UI.EscapeResultsKit;
using CurtainCall.WaitingRoom;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace CurtainCall.EscapeRoute
{
    /// <summary>Host freezes final player records; clients receive the same roster, including disconnected participants.</summary>
    public sealed class EscapeEndingResults : MonoBehaviour
    {
        [Serializable] public sealed class Person
        {
            public ulong client;
            public int slot, model, outfit;
            public bool escaped;
            public string[] items = Array.Empty<string>();
        }
        [Serializable] sealed class Snapshot { public int generation, day; public bool success; public Person[] people; }
        [SerializeField] bool failureMode;
        [SerializeField] GameObject prefab;
        [Tooltip("Appearance catalog model order: rabbit, bear, pierrot, girl")]
        [SerializeField] Sprite[] portraits;
        readonly Dictionary<ulong, Person> observed = new();
        readonly HashSet<ulong> arrivals = new();
        Snapshot snapshot;
        ShopChannel channel;
        EscapeResultsView view;
        EventSystem resultEvents, lastResultEvents;
        EscapeEndingPresentation owner;
        FailureEndingPresentation failureOwner;
        int observedGeneration;
        bool populated;
        long shownRevision = -1;
        double nextEndingSync;
        public bool HasSnapshot => snapshot != null;
        public IReadOnlyCollection<ulong> Arrivals => arrivals;
        public EscapeResultsView View => view;
        public IReadOnlyList<Person> People => snapshot?.people ?? Array.Empty<Person>();

        void Awake()
        {
            owner = GetComponent<EscapeEndingPresentation>();
            failureOwner = GetComponent<FailureEndingPresentation>();
            channel = new ShopChannel(failureMode ? "CurtainCall.Failure.Results" : "CurtainCall.Escape.Results", (_, _) => Publish(), Receive, _ => { }, Reset, () => channel.Request("sync"));
        }
        void Update()
        {
            channel.Update();
            var run = CampaignRun.Instance;
            if (run == null) return;
            if (observedGeneration != run.State.Generation || run.State.Phase == CampaignPhase.None)
            { Reset(); observedGeneration = run.State.Generation; }
            double now = Time.unscaledTimeAsDouble;
            if (ShouldRefreeze(run.State, run.HasAuthority)) Freeze();
            if (ShouldRequestEndingSnapshot(run.State, channel.IsClient, now))
            {
                nextEndingSync = now + .5;
                channel.Request("sync");
            }
            if (!run.State.IsRunning || run.State.Phase == CampaignPhase.Ending || snapshot != null
                || !failureMode && run.State.Phase != CampaignPhase.Escape) return;
            ObserveCrew();
        }

        bool ShouldRequestEndingSnapshot(CampaignSnapshot state, bool client, double now) =>
            client && snapshot == null && now >= nextEndingSync
            && IsExpectedEnding(state);

        bool ShouldRefreeze(CampaignSnapshot state, bool authority) => authority && snapshot == null && IsExpectedEnding(state);

        bool IsExpectedEnding(CampaignSnapshot state) =>
            failureMode ? FailureEndingPresentation.IsFailureEnding(state) : EscapeEndingPresentation.IsSuccessfulEnding(state);

        static bool IsResultSlot(int slot) => slot is >= 0 and <= 63;

        void ObserveCrew()
        {
            foreach (var actor in NetworkPlayer.All)
            {
                // A temporary avatar cannot overwrite its owner's last valid result row.
                if (actor == null || !actor.IsSpawned || !IsResultSlot(actor.Slot)) continue;
                if (actor.State == PlayerState.Arrived) arrivals.Add(actor.OwnerClientId);
                Observe(actor);
            }
        }
        Person Capture(NetworkPlayer actor)
        {
            var held = PropCarry.Instance?.Held(actor.OwnerClientId);
            return new Person { client = actor.OwnerClientId, slot = actor.Slot, model = actor.AppearanceModel,
                outfit = actor.AppearanceOutfit, escaped = !failureMode && (arrivals.Contains(actor.OwnerClientId) || actor.State == PlayerState.Arrived),
                items = held == null ? Array.Empty<string>() : held.Take(2).Select(item => item.ItemId).ToArray() };
        }
        void Observe(NetworkPlayer actor)
        {
            // Death may discard inventory in another system. Keep the last live inventory for this row.
            if (actor.State is PlayerState.Fallen or PlayerState.Retired && observed.TryGetValue(actor.OwnerClientId, out var previous))
            { previous.escaped = !failureMode && arrivals.Contains(actor.OwnerClientId); return; }
            observed[actor.OwnerClientId] = Capture(actor);
        }
        public void Freeze()
        {
            channel.Update();
            if (snapshot != null || CampaignRun.Instance == null || !CampaignRun.Instance.HasAuthority) return;
            ObserveCrew();
            // The exit authority may observe arrival before this observer sees the avatar's final state.
            // Keep that arrival even if the avatar disconnects before results are frozen.
            if (!failureMode && owner != null)
                foreach (var person in observed.Values)
                    if (owner.HasArrived(person.client))
                    {
                        person.escaped = true;
                        arrivals.Add(person.client);
                    }
            observedGeneration = CampaignRun.Instance.State.Generation;
            snapshot = new Snapshot { generation = observedGeneration, day = CampaignRun.Instance.State.Day,
                success = CampaignRun.Instance.State.LastEnd == RunEndReason.EscapeSucceeded,
                people = observed.Values.OrderBy(p => p.slot).Take(4).ToArray() };
            Publish();
        }
        void Publish() { if (snapshot != null) channel.SendState(JsonUtility.ToJson(snapshot)); }
        void Receive(string json)
        {
            var run = CampaignRun.Instance;
            if (run == null || !IsExpectedEnding(run.State)) return;
            var state = run.State;
            var incoming = JsonUtility.FromJson<Snapshot>(json);
            if (incoming == null || incoming.day != state.Day || incoming.generation != state.Generation
                || incoming.success == failureMode || incoming.people == null || incoming.people.Length > 4) return;
            var ids = new HashSet<ulong>();
            foreach (var p in incoming.people)
                if (p == null || !IsResultSlot(p.slot) || p.items == null || p.items.Length > 2 || !ids.Add(p.client)) return;
            // The roster is immutable for this ending. Periodic sync must not reset the selected tab or button guard.
            if (snapshot != null && snapshot.generation == incoming.generation) return;
            snapshot = incoming;
            observedGeneration = incoming.generation;
            arrivals.Clear();
            foreach (var p in snapshot.people) if (p.escaped) arrivals.Add(p.client);
            populated = false;
        }
        public void Show(bool authority)
        {
            if (snapshot == null) return;
            if (view == null)
            {
                var canvas = Instantiate(prefab, transform);
                view = canvas.GetComponentInChildren<EscapeResultsView>(true);
                // Gameplay HUD < ending result < the shared transition curtain (2000).
                canvas.GetComponent<Canvas>().sortingOrder = 600;
                view.ReturnRequested.AddListener(RequestReturn);
            }
            EnsureResultEvents();
            if (!populated)
            {
                view.SetPlayers(snapshot.people.Select(p => new EscapePlayerData {
                    Name = $"단원 {p.slot + 1}", Portrait = Portrait(p.model),
                    SlotColor = GameSettings.Base.Character.GetPlayerColor(p.outfit >= 0 ? p.outfit : p.slot),
                    Escaped = p.escaped, Items = p.items.Select(id => ItemVisualAssets.Icon(id)).ToArray()
                }).ToArray());
                bool missedQuota = CampaignRun.Instance?.State.LastEnd == RunEndReason.PerformanceQuotaMissed;
                view.SetEnding(snapshot.success, missedQuota ? snapshot.day - 1 : snapshot.day,
                    missedQuota ? "생존 목표 미달" : null);
                view.SetReturnAllowed(authority); view.ShowPlayers(); view.SetVisible(true);
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                EventSystem.current?.SetSelectedGameObject(view.PlayersTab.gameObject);
                populated = true;
            }
            var rewards = PerformanceRewards.Instance;
            long revision = rewards?.State?.Revision ?? 0;
            if (revision != shownRevision)
            {
                shownRevision = revision;
                var stats = rewards?.RunStatistics;
                var rows = new List<EscapeStatisticData>();
                foreach (string trick in new[] { CampaignSnapshot.TightropeId, CampaignSnapshot.HumanCannonId })
                    for (int level = 1; level <= 3; level++)
                    {
                        var row = stats?.rows.Find(r => r.trick == trick && r.difficulty == level);
                        rows.Add(new EscapeStatisticData { Performance = trick == CampaignSnapshot.TightropeId ? "외줄타기" : "인간 대포",
                            Difficulty = $"{level}단계", ClearRate = row == null ? "—" : $"{100d * row.clears / row.attempts:0}%",
                            AverageCheer = row == null ? "—" : $"{(double)row.cheer / row.attempts:N0}" });
                    }
                view.SetStatistics(rows.ToArray(), stats != null && stats.rows.Count > 0 ? stats.teamBest.ToString("N0") : "—",
                    stats?.hasPersonal == true ? stats.personalBest.ToString("N0") : "—",
                    Portrait(stats?.personalModel ?? -1), (stats?.earned ?? 0).ToString("N0"), (stats?.spent ?? 0).ToString("N0"));
            }
        }
        void EnsureResultEvents()
        {
            var current = EventSystem.current;
            if (current == null || !current.isActiveAndEnabled || !current.TryGetComponent<BaseInputModule>(out var module)
                || !module.isActiveAndEnabled)
            {
                if (resultEvents == null)
                {
                    var input = new GameObject("Escape result events", typeof(EventSystem), typeof(InputSystemUIInputModule));
                    input.transform.SetParent(view.transform, false);
                    resultEvents = input.GetComponent<EventSystem>();
                }
                resultEvents.gameObject.SetActive(true);
                current = resultEvents;
                if (EventSystem.current != null && EventSystem.current != current) EventSystem.current = current;
            }
            if (lastResultEvents == current) return;
            lastResultEvents = current;
            if (populated && view.Visible)
                current.SetSelectedGameObject((view.StatisticsSelected ? view.StatisticsTab : view.PlayersTab).gameObject);
        }

        Sprite Portrait(int model) => portraits != null && model >= 0 && model < portraits.Length ? portraits[model] : null;
        void RequestReturn()
        {
            if (failureOwner != null && failureOwner.StartNextRun()) return;
            if (owner != null && owner.ReturnToLobby()) return;
            view.SetReturnAllowed(CampaignRun.Instance != null && CampaignRun.Instance.HasAuthority);
        }
        public void Reset()
        {
            snapshot = null; populated = false; lastResultEvents = null; shownRevision = -1; nextEndingSync = 0; observed.Clear(); arrivals.Clear();
            HideResultView();
        }
        void HideResultView()
        {
            if (view != null) view.SetVisible(false);
            if (resultEvents != null) resultEvents.gameObject.SetActive(false);
        }
        void OnDisable() => HideResultView();
        void OnDestroy() => channel?.Dispose();
    }
}
