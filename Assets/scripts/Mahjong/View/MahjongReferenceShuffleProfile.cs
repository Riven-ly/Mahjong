using System;
using UnityEngine;

namespace MahjongGame.View
{
    public sealed class MahjongReferenceShuffleProfile : ScriptableObject
    {
        [SerializeField] private MahjongReferenceShuffleAnimation[] shuffleAnimations;

        public MahjongReferenceShuffleAnimation SelectAnimation(ref int previousIndex)
        {
            if (shuffleAnimations == null || shuffleAnimations.Length == 0)
                return null;

            int index = UnityEngine.Random.Range(0, shuffleAnimations.Length);
            if (shuffleAnimations.Length > 1 && index == previousIndex)
                index = (index + 1) % shuffleAnimations.Length;

            previousIndex = index;
            return shuffleAnimations[index];
        }
    }

    [Serializable]
    public sealed class MahjongReferenceShuffleAnimation
    {
        public string sourceName;
        public float disPercent;
        public float resetStayTime;
        public float resetTimeStep1;
        public float resetTimeStep2;
        public float resetTimeStep3;
        public float resetTimeStep4;
        public AnimationCurve resetCurveStep1;
        public AnimationCurve resetCurveStep2;
        public AnimationCurve resetCurveStep3;
        public AnimationCurve resetCurveStep4;
        public Vector2 delayTimeRange;
        public float delayTimeLayer;
        public bool frontToBack;
        public float delayTimeCircle;

        public float GatherEnd => resetTimeStep1 + resetTimeStep2;
        public float Duration => GatherEnd + resetStayTime + resetTimeStep3 + resetTimeStep4;
        public float ShadowRevealTime => GatherEnd + resetStayTime + 0.2f;

        public float GetDelay(Vector2 position, Vector2 center, int layer, int layerCount)
        {
            Vector2 delta = position - center;
            float angle = Mathf.Repeat(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, 360f);
            int layerIndex = frontToBack ? layerCount - 1 - layer : layer;
            float delay = angle * delayTimeCircle / 360f + layerIndex * delayTimeLayer / layerCount;
            delay += UnityEngine.Random.Range(delayTimeRange.x, delayTimeRange.y);
            return Mathf.Clamp(delay, 0f, GatherEnd);
        }

        public Vector2 Sample(Vector2 position, Vector2 center, float delay, float time)
        {
            Vector2 outside = position + (position - center) * disPercent;
            float first = resetTimeStep1;
            float second = resetTimeStep2 - delay;
            if (second < 0f)
            {
                first += second;
                second = 0f;
            }

            float local = time - delay;
            if (local <= 0f) return position;
            if (local < first) return Vector2.LerpUnclamped(position, outside, resetCurveStep1.Evaluate(local / first));
            local -= first;
            if (local < second) return Vector2.LerpUnclamped(outside, center, resetCurveStep2.Evaluate(local / second));
            local -= second;
            if (local < resetStayTime) return center;
            local -= resetStayTime;
            float third = Mathf.Max(0f, resetTimeStep3 - delay);
            float fourth = resetTimeStep4 + Mathf.Min(0f, resetTimeStep3 - delay);
            if (local < third) return Vector2.LerpUnclamped(center, outside, resetCurveStep3.Evaluate(local / third));
            local -= third;
            float progress = fourth > 0f ? Mathf.Clamp01(local / fourth) : 1f;
            return Vector2.LerpUnclamped(outside, position, resetCurveStep4.Evaluate(progress));
        }
    }
}
