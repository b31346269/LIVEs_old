using System.Collections.Generic;
using UnityEngine;
using TensorFlowLite;
using System.Linq; 
using Unity.Mathematics;

namespace StreamDetect
{
    public static class StabilizerMath
    {
        public static float GetIoU(float4 r1, float4 r2)
        {
            float xA = math.max(r1.x, r2.x);
            float yA = math.max(r1.y, r2.y);
            float xB = math.min(r1.x + r1.z, r2.x + r2.z);
            float yB = math.min(r1.y + r1.w, r2.y + r2.w);

            float interWidth = math.max(0, xB - xA);
            float interHeight = math.max(0, yB - yA);
            float interArea = interWidth * interHeight;

            if (interArea <= 0) return 0;
            float area1 = r1.z * r1.w;
            float area2 = r2.z * r2.w;
            float unionArea = area1 + area2 - interArea;
            return interArea / unionArea;
        }
    }

    public class ResultStabilizer
    {
        public class StabilizedResult
        {
            public int ID;
            public EfficientDetHelper.Result RawResult;
            public int MissingFrames;
            public Vector2 SmoothedPosition;
            public Vector2 SmoothedSize;
            public float SmoothedScore;
        }

        private List<StabilizedResult> activeResults = new List<StabilizedResult>(50);
        private int nextID = 0;
        private const int MAX_MISSING_FRAMES = 10; 
        private const bool FORCE_SQUARE_SHAPE = false;
        
        private const float IOU_THRESHOLD = 0.15f;
        private const float DIST_MATCH_THRESHOLD = 0.3f;
        private bool[] _matchedBuffer = new bool[100];

        public void UpdateResults(List<EfficientDetHelper.Result> rawResults, out List<EfficientDetHelper.Result> outputResults)
        {
            for (int i = 0; i < activeResults.Count; i++)
            {
                activeResults[i].MissingFrames++;
            }

            int rawCount = rawResults.Count;
            if (_matchedBuffer.Length < rawCount) _matchedBuffer = new bool[rawCount * 2];
            for (int i = 0; i < rawCount; i++) _matchedBuffer[i] = false;

            for (int i = 0; i < activeResults.Count; i++)
            {
                var oldRes = activeResults[i];
                int bestMatchIndex = -1;
                float bestIoU = 0;
                float minDist = float.MaxValue;

                float4 oldRect = new float4(oldRes.SmoothedPosition.x, oldRes.SmoothedPosition.y, oldRes.SmoothedSize.x, oldRes.SmoothedSize.y);
                Vector2 oldCenter = oldRes.SmoothedPosition + oldRes.SmoothedSize * 0.5f;

                for (int j = 0; j < rawCount; j++)
                {
                    if (_matchedBuffer[j]) continue;
                    var newRes = rawResults[j];
                    float4 newRect = new float4(newRes.rect.x, newRes.rect.y, newRes.rect.width, newRes.rect.height);
                    float iou = StabilizerMath.GetIoU(oldRect, newRect);
                    if (iou > IOU_THRESHOLD && iou > bestIoU)
                    {
                        bestIoU = iou;
                        bestMatchIndex = j;
                    }
                }

                if (bestMatchIndex == -1)
                {
                    for (int j = 0; j < rawCount; j++)
                    {
                        if (_matchedBuffer[j]) continue;
                        var newRes = rawResults[j];
                        Vector2 newCenter = newRes.rect.position + newRes.rect.size * 0.5f;
                        float dist = Vector2.Distance(oldCenter, newCenter);
                        if (dist < DIST_MATCH_THRESHOLD && dist < minDist)
                        {
                            minDist = dist;
                            bestMatchIndex = j;
                        }
                    }
                }

                if (bestMatchIndex != -1)
                {
                    var match = rawResults[bestMatchIndex];
                    _matchedBuffer[bestMatchIndex] = true;
                    
                    oldRes.MissingFrames = 0;
                    oldRes.RawResult = match;

                    Vector2 targetPos = match.rect.position;
                    Vector2 targetSize = match.rect.size;

                    if (FORCE_SQUARE_SHAPE)
                    {
                        float avgSide = (targetSize.x + targetSize.y) * 0.5f;
                        Vector2 center = targetPos + targetSize * 0.5f;
                        targetSize = new Vector2(avgSide, avgSide);
                        targetPos = center - targetSize * 0.5f;
                    }

                    // ★★★ 核心修改：徹底拔除個別點的 Lerp 平滑 ★★★
                    // 將這裡當作純粹的「防閃爍快取 (Anti-flicker buffer)」。
                    // 直接賦予 AI 的最新座標，讓 PushBackLib 能拿到不變形的真實剛體幾何。
                    oldRes.SmoothedPosition = targetPos;
                    oldRes.SmoothedSize = targetSize;
                    oldRes.SmoothedScore = match.score;
                }
            }

            for (int i = 0; i < rawCount; i++)
            {
                if (!_matchedBuffer[i])
                {
                    var newRes = rawResults[i];
                    Vector2 initPos = newRes.rect.position;
                    Vector2 initSize = newRes.rect.size;

                    if (FORCE_SQUARE_SHAPE)
                    {
                        float avgSide = (initSize.x + initSize.y) * 0.5f;
                        Vector2 center = initPos + initSize * 0.5f;
                        initSize = new Vector2(avgSide, avgSide);
                        initPos = center - initSize * 0.5f;
                    }

                    activeResults.Add(new StabilizedResult
                    {
                        ID = nextID++,
                        RawResult = newRes,
                        MissingFrames = 0,
                        SmoothedPosition = initPos,
                        SmoothedSize = initSize,
                        SmoothedScore = newRes.score
                    });
                }
            }

            for (int i = activeResults.Count - 1; i >= 0; i--)
            {
                if (activeResults[i].MissingFrames > MAX_MISSING_FRAMES)
                {
                    activeResults.RemoveAt(i);
                }
            }
            
            if (activeResults.Count > 0)
            {
                outputResults = new List<EfficientDetHelper.Result>(activeResults.Count);

                for (int i = 0; i < activeResults.Count; i++)
                {
                    var r = activeResults[i];
                    outputResults.Add(new EfficientDetHelper.Result(
                        r.RawResult.classID,
                        r.SmoothedScore,
                        new Rect(r.SmoothedPosition, r.SmoothedSize)
                    ));
                }
            }
            else
            {
                outputResults = new List<EfficientDetHelper.Result>();
            }
        }
    }
}