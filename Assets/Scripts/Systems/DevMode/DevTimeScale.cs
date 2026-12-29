using UnityEngine;
using CurtainCall.Reward;

namespace CurtainCall.Dev
{
    /// <summary>개발용 게임 시계 배율. 결과 화면이 0으로 멈춘 동안은 변경을 예약하고 종료 후 적용한다.</summary>
    public sealed class DevTimeScale : MonoBehaviour
    {
        public static DevTimeScale Instance { get; private set; }
        public float Speed { get; private set; } = 1f;
        public bool IsPaused { get; private set; }
        float originalScale, originalFixedDelta, scaleBeforePause;
        bool resumeAfterPause;
        bool speedSelected;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            originalScale = Time.timeScale;
            originalFixedDelta = Time.fixedDeltaTime;
        }

        public void SetSpeed(float speed)
        {
            if (!DevMode.Enabled || speed != .5f && speed != 1f && speed != 2f && speed != 3f) return;
            Speed = speed;
            speedSelected = true;
            Apply();
        }

        public void SetPaused(bool paused)
        {
            if (!DevMode.Enabled) return;
            if (paused && !IsPaused)
            {
                scaleBeforePause = Time.timeScale;
                resumeAfterPause = scaleBeforePause > 0f;
            }
            IsPaused = paused;
            if (paused) Time.timeScale = 0f;
            Apply();
        }

        void Update() => Apply();

        void Apply()
        {
            if (!DevMode.Enabled) return;
            if (IsPaused) { if (Time.timeScale != 0f) Time.timeScale = 0f; return; }
            if (Time.timeScale <= 0f && resumeAfterPause
                && (PerformanceRewards.Instance == null || !PerformanceRewards.Instance.IsResultWorldFrozen))
                Time.timeScale = speedSelected ? Speed : scaleBeforePause;
            if (Time.timeScale > 0f) resumeAfterPause = false;
            if (Time.timeScale <= 0f || !speedSelected) return;
            if (!Mathf.Approximately(Time.timeScale, Speed)) Time.timeScale = Speed;
            float fixedStep = originalFixedDelta * Speed;
            if (!Mathf.Approximately(Time.fixedDeltaTime, fixedStep)) Time.fixedDeltaTime = fixedStep;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Time.timeScale = originalScale;
            Time.fixedDeltaTime = originalFixedDelta;
            Instance = null;
        }
    }
}
