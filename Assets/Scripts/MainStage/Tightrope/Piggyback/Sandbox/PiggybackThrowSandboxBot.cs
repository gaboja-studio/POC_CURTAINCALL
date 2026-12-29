using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Settings;
using Unity.Netcode;
using UnityEngine;
using Keys = CurtainCall.Tightrope.Sandbox.PiggybackThrowSandboxKeys;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 목마 던지기 테스트 씬의 AI 동료(호스트 전용, 테스트 전용). 사람 한 명이 역할을 골라 혼자 시험할 수 있다.
    /// 8 = AI가 던진다(나는 날아가며 공중 조작) · 9 = AI가 날아간다(내가 던진다) · 7 = AI 동료 없음. 키는 <see cref="PiggybackThrowSandboxKeys"/>.
    /// AI는 실제 플레이어 프리팹을 가짜 소유자로 띄우고 호스트가 직접 움직인다. 다른 접속 화면에는 움직임이 보이지 않으므로 혼자 시험할 때만 쓴다.
    /// AI는 소유자 화면이 없어 낙하 부상을 받지 않는다.
    /// </summary>
    public sealed class PiggybackThrowSandboxBot : MonoBehaviour
    {
        public enum Role { None, BotThrows, BotIsThrown }

        const ulong BotClientId = 9001;
        const float FollowDistance = 1.3f, TeleportDistance = 12f, AutoMountStill = 1f, ReturnAfterLanding = 4f;

        Role role;
        NetworkPlayer bot;
        PlayerMover botMover;
        float stillSince = -1f, landedAt = -1f, farSince = -1f, chargeStartedAt = -1f;
        Vector3 lastLocalFeet;
        bool flying;
        PiggybackThrowSandboxSwitch walkTarget;

        public Role Current => role;

        void Update()
        {
            var session = NetworkSessionManager.Instance;
            if (session == null || !session.IsHost || NetworkPlayer.Local == null) { if (bot != null) Despawn(); return; }
            if (Keys.Pressed(Keys.RoleNone)) SetRole(Role.None);
            if (Keys.Pressed(Keys.RoleBotThrows)) SetRole(Role.BotThrows);
            if (Keys.Pressed(Keys.RoleBotIsThrown)) SetRole(Role.BotIsThrown);
            string none = Keys.Label(Keys.RoleNone), throws = Keys.Label(Keys.RoleBotThrows), thrown = Keys.Label(Keys.RoleBotIsThrown);
            PiggybackThrowSandbox.ReportScore(role switch
            {
                Role.BotThrows => $"AI 동료[{throws} AI가 던짐]: AI에게 F로 타기 → 방향키 AI 이동 · {Keys.Label(Keys.BotJump)} AI 점프"
                    + $" · {Keys.Label(Keys.BotThrow)} 짧게 = 나를 앞에 내려놓기, 길게 누르고 있다가 떼기 = 던지기(힘 오르내림, 화면 가운데, 외줄은 A/D 쪽 줄) · 날아가는 중 WASD 조작 · {none} 끄기",
                Role.BotIsThrown => $"AI 동료[{thrown} AI가 날아감]: 1초 멈춰 서면 AI가 머리에 올라탐 → F 짧게 = 앞에 내려놓기, 길게 누르고 있다가 떼기 = 던지기. AI는 착지 후 가까운 발판 스위치로 걸어가고 4초 뒤 돌아온다 · {none} 끄기",
                _ => $"AI 동료: 없음 ({throws} = AI가 던짐 / {thrown} = AI가 날아감 / {none} = 끄기)",
            });
            if (role == Role.None) return;
            if (bot == null || !bot.IsSpawned) { Spawn(); return; }
            Drive();
        }

        void OnDisable() => Despawn();

        void SetRole(Role next)
        {
            if (next == role) return;
            role = next;
            if (bot != null) PiggybackSystem.Current?.ServerReleaseForInspection(BotClientId);
            if (role == Role.None) Despawn();
            stillSince = landedAt = farSince = -1f;
            flying = false;
            walkTarget = null;
            if (bot != null) PlaceBeside(NetworkPlayer.Local);
        }

        void Spawn()
        {
            var session = NetworkSessionManager.Instance;
            var prefab = session.NetworkManager != null ? session.NetworkManager.NetworkConfig.PlayerPrefab : null;
            if (prefab == null) return;
            var local = NetworkPlayer.Local;
            var go = Instantiate(prefab, local.transform.position + local.transform.right * 1.2f, local.transform.rotation);
            go.name = "AI 동료 (테스트)";
            go.GetComponent<NetworkObject>().SpawnWithOwnership(BotClientId, true);
            // 소유자 화면이 없으므로 호스트가 위치를 직접 정한다. 위치 동기화 부품은 끈다(혼자 시험 전용).
            foreach (var sync in go.GetComponentsInChildren<Unity.Netcode.Components.NetworkTransform>()) sync.enabled = false;
            go.AddComponent<Receiver>().Owner = this;
            bot = go.GetComponent<NetworkPlayer>();
            botMover = go.GetComponent<PlayerMover>();
            botMover.FreeMovement = true;
            botMover.SetControlEnabled(true);
            PlaceBeside(local);
        }

        void Despawn()
        {
            if (bot != null)
            {
                PiggybackSystem.Current?.ServerReleaseForInspection(BotClientId);
                var network = bot.GetComponent<NetworkObject>();
                if (network != null && network.IsSpawned) network.Despawn(true);
                else Destroy(bot.gameObject);
            }
            bot = null;
            botMover = null;
        }

        void Drive()
        {
            var stack = PiggybackSystem.Current;
            var local = NetworkPlayer.Local;
            if (stack == null || botMover == null) return;
            bool carried = stack.GetSupportingPlayer(bot) != null;
            // 위에 실려 있으면 목마 추종이 위치를 맡고, 아니면 호스트가 이동을 계산한다.
            botMover.Simulated = !carried;
            botMover.FreeMovement = true;
            // 이동 입력은 매 프레임 새로 넣어야 한다. 넣지 않으면 마지막 입력으로 계속 걸어가 낭떠러지로 떨어진다.
            botMover.SetMoveInput(0f, 0f);
            if (bot.transform.position.y < GameSettings.Base.BodyDamage.WorldDeathY + 2f) { stack.ServerReleaseForInspection(BotClientId); PlaceBeside(local); }
            if (flying && !botMover.IsAirborne) { flying = false; landedAt = Time.time; walkTarget = NearestSwitch(); }

            if (role == Role.BotThrows) DriveThrower(stack, local);
            else DriveThrown(stack, local, carried);
        }

        // ── 8: AI가 아래에서 던진다 ──

        void DriveThrower(PiggybackSystem stack, NetworkPlayer local)
        {
            bool carrying = stack.GetAbove(bot) != null;
            if (carrying)
            {
                farSince = -1f;
                Vector2 arrows = new(
                    (Keys.Held(Keys.BotRight) ? 1 : 0) - (Keys.Held(Keys.BotLeft) ? 1 : 0),
                    (Keys.Held(Keys.BotForward) ? 1 : 0) - (Keys.Held(Keys.BotBack) ? 1 : 0));
                if (arrows.sqrMagnitude > .01f)
                {
                    var camera = Camera.main;
                    Vector3 forward = camera != null ? Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized : bot.transform.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    Walk(forward * arrows.y + right * arrows.x);
                }
                if (Keys.Pressed(Keys.BotJump)) botMover.RequestJump();
                UpdateBotThrowCharge(stack, local);
                return;
            }
            chargeStartedAt = -1f;
            // 내가 내려와 있으면 따라와서 다시 태울 수 있게 옆에 선다.
            Follow(local);
        }

        /// <summary>
        /// 실제 F와 같은 규칙: G를 짧게 누르면 나를 앞에 내려놓고, 공통 길게 누르기 기준을 넘겨 누르고 있으면 차징·예상 궤적을 보여 주다가
        /// 떼는 순간의 힘으로 나를 던진다. <see cref="chargeStartedAt"/>은 G를 누른 시각이다.
        /// </summary>
        void UpdateBotThrowCharge(PiggybackSystem stack, NetworkPlayer local)
        {
            var rules = GameSettings.Tightrope.Piggyback;
            float tap = GameSettings.Base.Input.LongPressTime;
            if (!stack.CanThrow(bot)) { chargeStartedAt = -1f; return; }
            if (Keys.Pressed(Keys.BotThrow)) chargeStartedAt = Time.time;
            if (chargeStartedAt < 0f) return;
            float held = Time.time - chargeStartedAt;
            if (Keys.Held(Keys.BotThrow))
            {
                if (held < tap) return;
                float charging = rules.ThrowCharge(held - tap);
                stack.ShowThrowPreview(stack.GetAbove(bot), BotThrowVelocity(local, charging));
                PiggybackThrowSandbox.ReportScore($"AI 던지기 힘: {Mathf.RoundToInt(charging * 100f)}%");
                return;
            }
            bool released = Keys.Released(Keys.BotThrow);
            chargeStartedAt = -1f;
            if (!released) return;
            string result = held < tap ? stack.ServerTryPutDown(BotClientId)
                : stack.ServerTryThrow(BotClientId, BotThrowVelocity(local, rules.ThrowCharge(held - tap)));
            Debug.Log("[PiggybackThrowSandbox] AI 동료: " + result);
        }

        Vector3 BotThrowVelocity(NetworkPlayer local, float charge)
        {
            var camera = Camera.main;
            var rules = GameSettings.Tightrope.Piggyback;
            Vector3 velocity = rules.ThrowVelocity(camera != null ? camera.transform.forward : bot.transform.forward, charge);
            var course = TightropeCourse.Current;
            if (course != null && course.TryGetRopePoint(bot.transform.position, out int lane, out float distance) && course.IsLaneUsable(lane, distance)
                && Vector3.ProjectOnPlane(bot.transform.position - course.GetLanePosition(lane, distance), Vector3.up).sqrMagnitude < .64f
                && local.TryGetComponent(out PlayerInputReader reader))
            {
                int side = System.Math.Sign(reader.Current.Posture);
                if (local.TryGetComponent(out PlayerMover mover)) side *= TightropeControlScheme.LocalViewSign(mover);
                velocity = PiggybackSystem.AimAtRope(course, bot, botMover, velocity, side);
            }
            return velocity;
        }

        // ── 9: AI가 위에 타고 날아간다 ──

        void DriveThrown(PiggybackSystem stack, NetworkPlayer local, bool carried)
        {
            if (carried || flying) return;
            if (walkTarget != null && !walkTarget.Pressed)
            {
                Vector3 to = Vector3.ProjectOnPlane(walkTarget.transform.position - bot.transform.position, Vector3.up);
                if (to.magnitude > .3f && Time.time - landedAt < 8f) { Walk(to); return; }
            }
            if (landedAt >= 0f && Time.time - landedAt < ReturnAfterLanding) return;
            // 내가 1초 멈춰 서 있으면(목마 아님) 옆으로 와서 머리 위에 올라탄다.
            Vector3 feet = local.transform.position;
            bool still = (feet - lastLocalFeet).sqrMagnitude < .0004f && local.State == PlayerState.Normal && !stack.IsInStack(local)
                && local.TryGetComponent(out PlayerMover mover) && !mover.IsAirborne;
            lastLocalFeet = feet;
            if (!still) { stillSince = -1f; return; }
            if (stillSince < 0f) { stillSince = Time.time; return; }
            if (Time.time - stillSince < AutoMountStill) return;
            stillSince = -1f;
            landedAt = -1f;
            walkTarget = null;
            PlaceBeside(local);
            Physics.SyncTransforms();
            var result = typeof(PiggybackSystem).GetMethod("ServerTryLink",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(stack, new object[] { BotClientId });
            Debug.Log("[PiggybackThrowSandbox] AI 동료 올라타기: " + result);
        }

        internal bool OnThrown(Vector3 velocity)
        {
            if (botMover == null) return false;
            botMover.Simulated = true;
            botMover.FreeMovement = true;
            var body = botMover.Body;
            if (body != null) { body.enabled = false; body.enabled = true; }
            botMover.LaunchThrow(velocity, 0f, PiggybackFollow.RopeThrowTarget(bot, botMover, velocity));
            flying = true;
            landedAt = -1f;
            return true;
        }

        /// <summary>내가 F를 짧게 눌러 AI를 앞에 내려놓았다. 호스트가 정한 자리에 세우고, 다시 올라타기 전에 잠시 기다린다.</summary>
        internal void OnPutDown(Vector3 feet)
        {
            if (botMover == null || bot == null) return;
            botMover.Simulated = true;
            botMover.FreeMovement = true;
            botMover.SetStartPose(feet, bot.transform.rotation, true);
            flying = false;
            landedAt = Time.time;
            walkTarget = null;
        }

        // ── 이동 도우미 ──

        void Walk(Vector3 direction)
        {
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (direction.sqrMagnitude < .0001f) return;
            botMover.CourseForwardOverride = direction.normalized;
            botMover.SetMoveInput(0f, Mathf.Clamp01(direction.magnitude));
        }

        void Follow(NetworkPlayer local)
        {
            Vector3 to = local.transform.position - bot.transform.position;
            bool far = to.magnitude > TeleportDistance || Mathf.Abs(to.y) > 1.5f;
            if (far)
            {
                if (farSince < 0f) farSince = Time.time;
                if (Time.time - farSince > 3f && local.TryGetComponent(out PlayerMover mover) && !mover.IsAirborne) { PlaceBeside(local); farSince = -1f; }
                return;
            }
            farSince = -1f;
            if (Vector3.ProjectOnPlane(to, Vector3.up).magnitude > FollowDistance) Walk(to);
        }

        void PlaceBeside(NetworkPlayer local)
        {
            if (local == null || botMover == null) return;
            Vector3 feet = local.transform.position;
            foreach (var offset in new[] { local.transform.right, -local.transform.right, -local.transform.forward, local.transform.forward })
            {
                Vector3 candidate = feet + offset * 1.0f;
                if (!Physics.Raycast(candidate + Vector3.up * 1.2f, Vector3.down, out var hit, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || hit.collider.GetComponentInParent<NetworkPlayer>() != null) continue;
                botMover.SetStartPose(hit.point + Vector3.up * .05f, local.transform.rotation, true);
                return;
            }
            botMover.SetStartPose(feet + local.transform.right, local.transform.rotation, true);
        }

        PiggybackThrowSandboxSwitch NearestSwitch()
        {
            PiggybackThrowSandboxSwitch best = null;
            float nearest = 10f * 10f;
            foreach (var candidate in FindObjectsByType<PiggybackThrowSandboxSwitch>(FindObjectsSortMode.None))
            {
                if (candidate.Pressed || Mathf.Abs(candidate.transform.position.y - bot.transform.position.y) > 1f) continue;
                float distance = (candidate.transform.position - bot.transform.position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; best = candidate; }
            }
            return best;
        }

        sealed class Receiver : MonoBehaviour, IThrowLaunchReceiver
        {
            public PiggybackThrowSandboxBot Owner;
            public bool ReceiveThrow(ulong throwerId, Vector3 velocity) => Owner != null && Owner.OnThrown(velocity);
            public void ReceivePutDown(Vector3 feet) => Owner?.OnPutDown(feet);
        }
    }
}
