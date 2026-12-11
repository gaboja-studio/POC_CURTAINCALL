using System.Collections.Generic;
using CurtainCall.Player;
using CurtainCall.WaitingRoom;
using UnityEngine;

namespace CurtainCall.ItemArt
{
    public static class ItemVisualAssets
    {
        public static readonly string[] Ids = { "rescue-gloves", "sticky-gloves", "balloon-pants", "spring-shoes", "magician-hairpin", "stake-puller", "uv-lamp", "route-key" };
        public static readonly string[] Motions = { "ItemStrike", "ItemManipulate", "ItemPull", "ItemAim", "ItemHold", "ItemEquip", "ItemStow", "ItemCrawl" };
        static readonly Dictionary<string, Sprite> icons = new();
        static readonly Dictionary<string, GameObject> prefabs = new();
        public static Material CreateFallbackMaterial(Color tint)
        {
            // The built-in primitive material uses Standard, which is unsupported in URP.
            return new Material(Resources.Load<Material>("ItemArt/Materials/Kit_Steel")) { color = tint };
        }

        public static bool IsTool(string id) => ItemCatalog.Get(id)?.kind == ItemKind.Tool;
        public static string State(string motion, int stage) => motion + (stage > 0 ? "_Cut" + stage : "");
        // 낡은 비디오 테이프1·2는 비디오 테이프 모델·아이콘을 같이 쓴다.
        static string ArtId(string id) => ExplorationKeys.IsKey(id) ? ExplorationKeys.VisualId : ItemUses.IsVideoTape(id) ? ItemUses.VideoTape : id;
        public static Sprite Icon(string id, bool shop = false)
        {
            id = ArtId(id);
            string key = id + (shop ? "-shop" : "-slot");
            if (!icons.TryGetValue(key, out var icon)) icons[key] = icon = Resources.Load<Sprite>("ItemArt/Icons/" + key);
            return icon;
        }
        /// <summary>바닥·배송구·선반·첫 열쇠처럼 세상에 놓인 기물의 표시 배율(2026-11-02 사용자: 위화감 없는 선에서 키우기). 손에 든 기물은 1배.</summary>
        public const float WorldDisplayScale = 1.35f;
        /// <summary>세상에 놓는 기물 모델(<see cref="WorldDisplayScale"/>배).</summary>
        public static GameObject CreateWorld(string id, Transform parent = null)
        {
            var visual = Create(id, parent);
            if (visual != null) visual.transform.localScale *= WorldDisplayScale;
            return visual;
        }
        public static GameObject Create(string id, Transform parent = null)
        {
            if (string.IsNullOrEmpty(id)) return null;
            id = ArtId(id);
            if (!prefabs.TryGetValue(id, out var prefab)) prefabs[id] = prefab = Resources.Load<GameObject>("ItemArt/Prefabs/" + id);
            return prefab != null ? Object.Instantiate(prefab, parent) : null;
        }
        public static Vector3 Grip(string id) => id == "uv-lamp" ? new Vector3(-.125f,.14f,0) : id == "magician-hairpin" || ExplorationKeys.IsKey(id) ? new Vector3(0,.05f,0) : Vector3.zero;
        public static string DisplayName(string id) => ItemCatalog.Get(id)?.displayName??id;
        public static void AimLamp(Animator a,Vector3 forward,bool crawling)
        {
            forward=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.1f)forward=a.transform.forward;
            if(!crawling)
            {
                var chest=a.GetBoneTransform(HumanBodyBones.Chest);
                var right=Vector3.Cross(Vector3.up,forward);
                HumanoidPlayerPresentation.AlignArm(a,false,chest.position+forward*.45f+right*.18f-Vector3.up*.035f);
            }
            var hand=a.GetBoneTransform(HumanBodyBones.RightHand);
            var fingers=(a.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position-hand.position).normalized;
            var across=(a.GetBoneTransform(HumanBodyBones.RightIndexProximal).position-a.GetBoneTransform(HumanBodyBones.RightLittleProximal).position).normalized;
            var frame=Quaternion.LookRotation(Vector3.Cross(across,fingers),across);
            var desired=Quaternion.LookRotation(Vector3.Cross(Vector3.up,forward),Vector3.up);
            hand.rotation=desired*Quaternion.Inverse(frame)*hand.rotation;
        }
        // The frame is derived from the actual retargeted hand, so all four avatars share a grip.
        public static void Attach(GameObject prop, Animator animator, string id, bool left = false)
        {
            if (ExplorationKeys.IsKey(id)) id = ExplorationKeys.VisualId;
            if (prop == null || animator == null || !animator.isHuman) return;
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (hand == null || middle == null || index == null || little == null) return;
            Vector3 fingers = (middle.position - hand.position).normalized;
            Vector3 cross = (index.position - little.position).normalized;
            Vector3 normal = Vector3.Cross(cross, fingers).normalized * (left ? -1f : 1f);
            var rotation = Quaternion.LookRotation(normal, cross);
            // The lamp housing must sit ahead of the palm, not between hand and torso.
            if(id=="uv-lamp")rotation*=Quaternion.AngleAxis(180,Vector3.up);
            // Bone origins lie inside the palm. Place the shaft in the curled-finger
            // pocket, on the palmar side of the knuckles, never at the palm origin.
            float radius = id == "uv-lamp" ? .017f : id == "magician-hairpin" || id=="route-key" ? .009f : .020f;
            float width = Vector3.Distance(index.position, little.position);
            float palmPadding = .024f + Mathf.Clamp((width-.075f)*.5f,0,.007f);
            Vector3 gripCenter = middle.position - fingers * .028f - normal * (radius + palmPadding);
            ItemHandGrip.Apply(animator, id, gripCenter, fingers, normal, radius, left);
            prop.transform.SetPositionAndRotation(gripCenter - rotation * Grip(id), rotation);
            prop.transform.localScale = Vector3.one;
        }
        public static void Bend(Animator animator, Vector3 target, float weight)
        {
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null || weight <= 0) return;
            Vector3 delta = animator.transform.InverseTransformDirection(target - chest.position);
            float pitch = -Mathf.Clamp(Mathf.Atan2(delta.y, Mathf.Max(.15f, new Vector2(delta.x,delta.z).magnitude)) * Mathf.Rad2Deg, -24, 24);
            chest.rotation = Quaternion.AngleAxis(pitch * weight, animator.transform.right) * chest.rotation;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { icons.Clear(); prefabs.Clear(); }
    }
}
