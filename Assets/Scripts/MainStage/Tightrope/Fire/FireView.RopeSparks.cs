using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.Tightrope.Fire
{
    public sealed partial class FireView
    {
        [SerializeField] ParticleSystem ropeAnchorSparks, ropeFuseEmbers;
        bool HasRopeSparks => ropeAnchorSparks && ropeFuseEmbers;

        sealed class RopeSparks
        {
            public ParticleSystem near, far, fuse;
            public Light glow;
        }

        readonly List<RopeSparks> ropeSparks = new();
        int sparkSegment = -1;

        // 첫 예고 프레임에 세 파티클과 줄 소각 머티리얼을 한꺼번에 생성하지 않는다.
        void Start()
        {
            if (gameObject.scene.path != "Assets/Scenes/InGame/MainStage/Tightrope.unity") return;
            if (HasRopeSparks) StopSparks(CreateRopeSparks(), true);

            var current = TightropeCourse.Current;
            if (!segmentRopeBurn || !current || current.gameObject.scene != gameObject.scene) return;
            var root = current.HangTargetRoot(0);
            if (!root) return;
            // 같은 줄 모듈이 공유하는 원본만 준비한다. 실제 재질 교체는 경고가 시작될 때 한다.
            root.GetComponentsInChildren(false, ropeRenderers);
            foreach (var renderer in ropeRenderers)
            {
                if (!renderer.enabled || !renderer.sharedMaterial) continue;
                BurnMaterial(renderer.sharedMaterial);
            }
            ropeRenderers.Clear();
        }

        RopeSparks CreateRopeSparks()
        {
            var spark = new RopeSparks
            {
                near = Instantiate(ropeAnchorSparks, transform),
                far = Instantiate(ropeAnchorSparks, transform),
                fuse = Instantiate(ropeFuseEmbers, transform)
            };
            spark.glow = spark.fuse.GetComponent<Light>();
            ropeSparks.Add(spark);
            return spark;
        }

        void PresentRopeSparks()
        {
            int index = fire.PendingSegment;
            if (SegmentIntensity(index) < 0f)
            {
                HideRopeSparks(false);
                return;
            }
            if (sparkSegment != index)
            {
                HideRopeSparks(true);
                sparkSegment = index;
            }

            int lane = fire.Settings.segments[index].lane - 1;
            fire.GetSegmentSpans(index, segmentSpans);
            if (lane < 0 || lane >= course.LaneCount) { HideRopeSparks(true); return; }
            float fuseSeconds = Mathf.Min(RopeDissolve.WindowSeconds, fire.Settings.warningSeconds);
            float remaining = fire.WarningRemaining(index);
            bool burning = remaining <= fuseSeconds;
            float progress = fuseSeconds > 0f ? Mathf.Clamp01(1f - remaining / fuseSeconds) : 1f;
            while (ropeSparks.Count < segmentSpans.Count) CreateRopeSparks();

            for (int piece = 0; piece < ropeSparks.Count; piece++)
            {
                var spark = ropeSparks[piece];
                if (piece >= segmentSpans.Count) { StopSparks(spark, true); continue; }
                var span = segmentSpans[piece];
                var near = course.GetLanePosition(lane, span.x) + Vector3.up * .02f;
                var far = course.GetLanePosition(lane, span.y) + Vector3.up * .02f;
                spark.near.transform.position = near;
                spark.far.transform.position = far;
                spark.fuse.transform.position = Vector3.Lerp(near, far, progress);
                SetSparks(spark.near, !burning);
                SetSparks(spark.far, !burning);
                SetSparks(spark.fuse, burning);
                if (spark.glow) spark.glow.enabled = burning;
            }
        }

        void HideRopeSparks(bool clear)
        {
            if (sparkSegment == -1 && !clear) return;
            foreach (var spark in ropeSparks) StopSparks(spark, clear);
            sparkSegment = -1;
        }

        static void StopSparks(RopeSparks spark, bool clear)
        {
            if (spark.glow) spark.glow.enabled = false;
            StopSpray(spark.near, clear);
            StopSpray(spark.far, clear);
            StopSpray(spark.fuse, clear);
        }

        static void StopSpray(ParticleSystem spray, bool clear)
        {
            if (clear) spray.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            else SetSparks(spray, false);
        }

        static void SetSparks(ParticleSystem spray, bool emit)
        {
            if (emit && !spray.isEmitting) spray.Play(false);
            else if (!emit && spray.isEmitting) spray.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
