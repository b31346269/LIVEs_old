using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq; 
using UnityEngine;
using Unity.Jobs;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Collections;

namespace HolePushback
{
    public class PushbackConfig
    {
        public float AngleMatchTolerance { get; set; } = 15.0f;
        public float RatioMatchDeviation { get; set; } = 0.4f;
        public int MaxTryCount { get; set; } = 1500; 
        public float HoleMatchDeviationFactor { get; set; } = 0.2f;
        public float TrackingMaxErrorSq { get; set; } = 25000.0f; 
    }

    // ★★★ One Euro Filter (AR 級別抗抖動濾波器) ★★★
    public class OneEuroFilter
    {
        private float freq;
        private float mincutoff;
        private float beta;
        private float dcutoff;
        private float x_prev;
        private float dx_prev;
        private bool first_time = true;

        public OneEuroFilter(float freq = 30f, float mincutoff = 1.0f, float beta = 0.0f, float dcutoff = 1.0f)
        {
            this.freq = freq;
            this.mincutoff = mincutoff;
            this.beta = beta;
            this.dcutoff = dcutoff;
        }

        public void Reset() { first_time = true; }

        private float Alpha(float dt, float cutoff)
        {
            float r = 2.0f * Mathf.PI * cutoff * dt;
            return r / (r + 1.0f);
        }

        public float Filter(float x, float dt)
        {
            if (first_time)
            {
                first_time = false;
                x_prev = x;
                dx_prev = 0.0f;
                return x;
            }
            if (dt <= 0.0f) dt = 1.0f / freq;

            float dx = (x - x_prev) / dt;
            float dx_hat = dx_prev + Alpha(dt, dcutoff) * (dx - dx_prev);

            float cutoff = mincutoff + beta * Mathf.Abs(dx_hat);
            float x_hat = x_prev + Alpha(dt, cutoff) * (x - x_prev);

            x_prev = x_hat;
            dx_prev = dx_hat;
            return x_hat;
        }
    }

    public static class WorkpieceCalculator
    {
        public static float CalAngle(Vector2 v1, Vector2 v2)
        {
            float dot = v1.x * v2.x + v1.y * v2.y;
            float det = v1.x * v2.y - v1.y * v2.x;
            return Mathf.Atan2(det, dot) * Mathf.Rad2Deg;
        }
        public static float CalLength(Vector2 v) => v.magnitude;
        public static float CalRatio(Vector2 v1, Vector2 v2)
        {
            float len1 = v1.magnitude;
            float len2 = v2.magnitude;
            return (len1 < 1e-6f) ? 0.0f : len2 / len1;
        }
    }

    public class StandWorkpiece
    {
        public class WorkpieceJson
        {
            [JsonProperty("name")] public string Name { get; set; } = "";
            [JsonProperty("hole_detail")] public Dictionary<string, Hole> HoleDetail { get; set; } = new();
            [JsonProperty("length_relationship")] public Dictionary<string, List<RelationshipItem>> LengthRelationship { get; set; } = new();
        }
        public class Coord
        {
            [JsonProperty("middle")] public List<double> Middle { get; set; } = new();
            [JsonProperty("left_top")] public List<double> LeftTop { get; set; } = new();
            [JsonProperty("right_bottom")] public List<double> RightBottom { get; set; } = new();
        }
        public class Hole
        {
            [JsonProperty("tag")] public string Tag { get; set; } = "0";
            [JsonProperty("coordinate")] public Coord Coordinate { get; set; } = new();
            [JsonProperty("width")] public double Width { get; set; }
            [JsonProperty("height")] public double Height { get; set; }
            [JsonProperty("xywh")] public List<double> Xywh { get; set; } = new();
            [JsonProperty("status")] public string Status { get; set; } = "";
        }
        public class RelationshipItem
        {
            [JsonProperty("from")] public string From { get; set; } = "";
            [JsonProperty("angle")] public double Angle { get; set; }
            [JsonProperty("ratio")] public double Ratio { get; set; }
            [JsonProperty("length_1")] public LengthItem Length1 { get; set; } = new();
        }
        public class LengthItem
        {
            [JsonProperty("to")] public string To { get; set; } = "";
            [JsonProperty("vector")] public List<double> Vector { get; set; } = new();
        }

        private string _name = "";
        private Dictionary<string, Hole> _holeDetail = new();
        private Dictionary<string, List<RelationshipItem>> _lengthRelationship = new();
        private Dictionary<string, string> _holeIdTagConvertDict = new();

        public StandWorkpiece() { }
        public StandWorkpiece(WorkpieceJson json) => LoadFromJson(json);

        public StandWorkpiece(JObject rawJson)
        {
             if (rawJson.ContainsKey("hole_detail"))
             {
                 LoadFromJson(rawJson.ToObject<WorkpieceJson>());
             }
             else
             {
                 LoadFromSimpleJson(rawJson);
             }
        }
        
        public void LoadFromJson(WorkpieceJson json)
        {
            _name = json.Name ?? "";
            _holeDetail = json.HoleDetail ?? new Dictionary<string, Hole>();
            _lengthRelationship = json.LengthRelationship ?? new Dictionary<string, List<RelationshipItem>>();
            GenerateConvert();
        }

        private void LoadFromSimpleJson(JObject rawJson)
        {
            _name = "AutoGenerated";
            _holeDetail = new Dictionary<string, Hole>();
            _lengthRelationship = new Dictionary<string, List<RelationshipItem>>();

            foreach (var prop in rawJson.Properties())
            {
                string tag = prop.Name;
                try 
                {
                    var values = prop.Value.ToObject<double[]>();
                    if (values == null || values.Length < 4) continue;

                    double x = values[0];
                    double y = values[1];
                    double w = values[2];
                    double h = values[3];

                    var hole = new Hole
                    {
                        Tag = tag,
                        Width = w,
                        Height = h,
                        Status = "hole",
                        Xywh = new List<double> { x, y, w, h },
                        Coordinate = new Coord
                        {
                            Middle = new List<double> { x, y },
                            LeftTop = new List<double> { x - w / 2, y - h / 2 },
                            RightBottom = new List<double> { x + w / 2, y + h / 2 }
                        }
                    };
                    _holeDetail[tag] = hole;
                }
                catch { continue; } 
            }
            
            GenerateConvert();
            GenerateAutoRelationships();
        }

        private void GenerateAutoRelationships()
        {
            var keys = _holeDetail.Keys.ToList();

            foreach (var keyFrom in keys)
            {
                var relList = new List<RelationshipItem>();
                Vector2 vFrom = GetVec(keyFrom);

                foreach (var keyTo1 in keys)
                {
                    if (keyTo1 == keyFrom) continue;
                    Vector2 vTo1 = GetVec(keyTo1);
                    Vector2 vec1 = vTo1 - vFrom;

                    foreach (var keyTo2 in keys)
                    {
                        if (keyTo2 == keyFrom || keyTo2 == keyTo1) continue;
                        Vector2 vTo2 = GetVec(keyTo2);
                        Vector2 vec2 = vTo2 - vFrom;

                        float angle = WorkpieceCalculator.CalAngle(vec1, vec2);
                        float ratio = WorkpieceCalculator.CalRatio(vec1, vec2);

                        var item = new RelationshipItem
                        {
                            From = keyFrom,
                            Angle = angle,
                            Ratio = ratio,
                            Length1 = new LengthItem { To = keyTo1, Vector = new List<double> { vec1.x, vec1.y } }
                        };
                        relList.Add(item);
                    }
                }
                if (relList.Count > 0) _lengthRelationship[keyFrom] = relList;
            }
        }

        private Vector2 GetVec(string key)
        {
            var m = _holeDetail[key].Coordinate.Middle;
            return new Vector2((float)m[0], (float)m[1]); 
        }

        private void GenerateConvert()
        {
            _holeIdTagConvertDict.Clear();
            foreach (var kv in _holeDetail)
            {
                if (!string.IsNullOrEmpty(kv.Value?.Tag)) _holeIdTagConvertDict[kv.Value.Tag] = kv.Key;
            }
        }
        public Dictionary<string, Hole> GetHoleDetail() => _holeDetail;
        public Dictionary<string, List<RelationshipItem>> GetLengthRelationship() => _lengthRelationship;
        public Dictionary<string, string> GetHoleIdTagConvertDict() => _holeIdTagConvertDict;
    }

    public class HolePushback : IDisposable
    {
        private PushbackConfig _config;
        private StandWorkpiece _standWorkpiece;
        
        public bool IsTracking { get; private set; } = false;

        private float _smoothedMag = 1.0f;
        private float _smoothedRot = 0.0f;
        private Vector2 _smoothedTranslation = Vector2.zero; 

        // 獨立宣告五個濾波器來處理 剛體變化參數
        // mincutoff = 低速震動容忍度(越小越不震)，beta = 高速延遲修正(越大越跟手)
        private OneEuroFilter fTransX = new OneEuroFilter(30f, 0.5f, 0.05f, 1.0f);
        private OneEuroFilter fTransY = new OneEuroFilter(30f, 0.5f, 0.05f, 1.0f);
        private OneEuroFilter fRotCos = new OneEuroFilter(30f, 0.5f, 0.05f, 1.0f);
        private OneEuroFilter fRotSin = new OneEuroFilter(30f, 0.5f, 0.05f, 1.0f);
        private OneEuroFilter fMag = new OneEuroFilter(30f, 0.2f, 0.02f, 1.0f);
        
        public void ResetTracking() 
        { 
            IsTracking = false; 
            fTransX.Reset(); fTransY.Reset(); fRotCos.Reset(); fRotSin.Reset(); fMag.Reset();
        }
        
        private NativeArray<float2> _nativeStandPoints;
        private string[] _nativeStandKeys; 
        private bool _isDisposed = false;
        
        private List<CandidateParams> _candidateBuffer = new List<CandidateParams>(2000);
        private System.Random _sysRandom = new System.Random();

        public HolePushback(PushbackConfig config, StandWorkpiece standWorkpiece = null)
        {
            _config = config ?? new PushbackConfig();
            _standWorkpiece = standWorkpiece;
            InitializeNativeData();
        }

        private void InitializeNativeData()
        {
            if (_standWorkpiece != null)
            {
                var holes = _standWorkpiece.GetHoleDetail();
                if(_nativeStandPoints.IsCreated) _nativeStandPoints.Dispose();

                _nativeStandPoints = new NativeArray<float2>(holes.Count, Allocator.Persistent);
                _nativeStandKeys = new string[holes.Count];
                int i = 0;
                foreach (var kv in holes)
                {
                    _nativeStandPoints[i] = new float2((float)kv.Value.Coordinate.Middle[0], (float)kv.Value.Coordinate.Middle[1]);
                    _nativeStandKeys[i] = kv.Key;
                    i++;
                }
            }
            else
            {
                _nativeStandPoints = new NativeArray<float2>(0, Allocator.Persistent);
                _nativeStandKeys = new string[0];
            }
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                if (_nativeStandPoints.IsCreated) _nativeStandPoints.Dispose();
                _isDisposed = true;
            }
        }

        private float2 ToMathSpace(List<double> p) => new float2((float)p[0], -(float)p[1]);

        public (Dictionary<string, StandWorkpiece.Hole>, bool) Pushback(Dictionary<string, StandWorkpiece.Hole> detectedHoles, float deltaTime)
        {
            if (_standWorkpiece == null || detectedHoles == null) return (new Dictionary<string, StandWorkpiece.Hole>(), false);
            if (!IsTracking) return (new Dictionary<string, StandWorkpiece.Hole>(), false);

            var detectedPoints = new NativeArray<float2>(detectedHoles.Count, Allocator.TempJob);

            try
            {
                int idx = 0;
                foreach (var kv in detectedHoles)
                {
                    detectedPoints[idx] = ToMathSpace(kv.Value.Coordinate.Middle);
                    idx++;
                }
                
                var currentCP = new CandidateParams { Mag = _smoothedMag, Rot = _smoothedRot, AnchorS = Vector2.zero, AnchorD = _smoothedTranslation };
                var refined = RefineAlignment(currentCP, detectedPoints, true); 

                float distJumpSq = (refined.Trans - _smoothedTranslation).sqrMagnitude;
                float maxJumpLimit = Mathf.Max(5000.0f, (800.0f * refined.Mag) * (800.0f * refined.Mag));

                bool isTrusted = refined.Count >= 3;
                if (!isTrusted) isTrusted = (refined.Count >= 2 && distJumpSq < maxJumpLimit);

                if (isTrusted) 
                {
                    ApplyOneEuroFilter(refined.Mag, refined.Rot, refined.Trans, deltaTime);
                    return (GenerateResultFromSmoothedParams(detectedHoles), true);
                }
                else
                {
                    ResetTracking();
                    return (new Dictionary<string, StandWorkpiece.Hole>(), false);
                }
            }
            finally
            {
                if (detectedPoints.IsCreated) detectedPoints.Dispose();
            }
        }

        // 徹底取代舊的 SmoothStateAdaptive
        private void ApplyOneEuroFilter(float targetMag, float targetRot, Vector2 targetTrans, float dt)
        {
            _smoothedTranslation.x = fTransX.Filter(targetTrans.x, dt);
            _smoothedTranslation.y = fTransY.Filter(targetTrans.y, dt);

            // 旋轉部分拆解成 Cos 和 Sin 個別過濾，避免 360 度跨越邊界的問題
            float rad = targetRot * Mathf.Deg2Rad;
            float fCos = fRotCos.Filter(Mathf.Cos(rad), dt);
            float fSin = fRotSin.Filter(Mathf.Sin(rad), dt);
            _smoothedRot = Mathf.Atan2(fSin, fCos) * Mathf.Rad2Deg;

            _smoothedMag = fMag.Filter(targetMag, dt);
        }

        public (Dictionary<string, StandWorkpiece.Hole> pushedBackDict, bool pushbackSuccess) ForceGlobalSearch(Dictionary<string, StandWorkpiece.Hole> detectedHoles)
        {
             if (_standWorkpiece == null || detectedHoles == null || detectedHoles.Count < 3)
                return (new Dictionary<string, StandWorkpiece.Hole>(), false);

             var detectedPoints = new NativeArray<float2>(detectedHoles.Count, Allocator.TempJob);
             try
             {
                 int idx = 0;
                 foreach (var kv in detectedHoles)
                 {
                     detectedPoints[idx] = ToMathSpace(kv.Value.Coordinate.Middle);
                     idx++;
                 }

                 var (bestCP, success, matchedIndices) = RunGlobalSearch(detectedHoles, detectedPoints);
                 if (success)
                 {
                    var refined = RefineAlignment(bestCP, detectedPoints, false);
                    
                    // 重置濾波器並初始化
                    fTransX.Reset(); fTransY.Reset(); fRotCos.Reset(); fRotSin.Reset(); fMag.Reset();

                    _smoothedMag = refined.Mag;
                    _smoothedRot = refined.Rot;
                    _smoothedTranslation = refined.Trans;

                    // 餵入初始狀態
                    fTransX.Filter(_smoothedTranslation.x, 0.033f);
                    fTransY.Filter(_smoothedTranslation.y, 0.033f);
                    fRotCos.Filter(Mathf.Cos(_smoothedRot * Mathf.Deg2Rad), 0.033f);
                    fRotSin.Filter(Mathf.Sin(_smoothedRot * Mathf.Deg2Rad), 0.033f);
                    fMag.Filter(_smoothedMag, 0.033f);
                    
                    IsTracking = true;
                    return (GenerateResultFromSmoothedParams(detectedHoles), true);
                 }
                 return (new Dictionary<string, StandWorkpiece.Hole>(), false);
             }
             finally
             {
                 if (detectedPoints.IsCreated) detectedPoints.Dispose();
             }
        }
        
        private (float Mag, float Rot, Vector2 Trans, int Count) RefineAlignment(
            CandidateParams cp, 
            NativeArray<float2> detectedPoints,
            bool useExistingTransform) 
        {
            float mag = useExistingTransform ? _smoothedMag : cp.Mag;
            float rot = useExistingTransform ? _smoothedRot : cp.Rot;
            
            float rad = rot * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            
            float tx, ty;
            if (useExistingTransform)
            {
                tx = _smoothedTranslation.x;
                ty = _smoothedTranslation.y;
            }
            else
            {
                tx = cp.AnchorD.x - (cp.AnchorS.x * cos - cp.AnchorS.y * sin) * cp.Mag;
                ty = cp.AnchorD.y - (cp.AnchorS.x * sin + cp.AnchorS.y * cos) * cp.Mag;
            }

            Vector2 sumS = Vector2.zero;
            Vector2 sumD = Vector2.zero;
            int count = 0;
            
            List<Vector2> matchS = new List<Vector2>(10);
            List<Vector2> matchD = new List<Vector2>(10);

            float basePixelRadius = 120.0f; 
            float allowDistSq = Mathf.Max(basePixelRadius, 150.0f * mag);
            allowDistSq *= allowDistSq;

            for(int s=0; s<_nativeStandPoints.Length; s++)
            {
                float2 sPos = _nativeStandPoints[s];
                float px = (sPos.x * cos - sPos.y * sin) * mag + tx;
                float py = (sPos.x * sin + sPos.y * cos) * mag + ty;
                
                float minDist = float.MaxValue;
                int bestIdx = -1;

                for(int d=0; d<detectedPoints.Length; d++)
                {
                    float2 dPos = detectedPoints[d];
                    float dx = dPos.x - px;
                    float dy = dPos.y - py;
                    float distSq = dx*dx + dy*dy;

                    if(distSq < minDist)
                    {
                        minDist = distSq;
                        bestIdx = d;
                    }
                }
                
                if(bestIdx != -1 && minDist < allowDistSq)
                {
                    Vector2 sv = new Vector2(sPos.x, sPos.y);
                    Vector2 dv = new Vector2(detectedPoints[bestIdx].x, detectedPoints[bestIdx].y);
                    sumS += sv;
                    sumD += dv;
                    matchS.Add(sv);
                    matchD.Add(dv);
                    count++;
                }
            }

            if(count < 2) return (mag, rot, new Vector2(tx, ty), count);

            Vector2 centerS = sumS / count;
            Vector2 centerD = sumD / count;

            float sumDistS = 0f;
            float sumDistD = 0f;

            for (int i = 0; i < count; i++)
            {
                sumDistS += Vector2.Distance(matchS[i], centerS);
                sumDistD += Vector2.Distance(matchD[i], centerD);
            }
            
            float calculatedMag = (sumDistS > 1e-4f) ? (sumDistD / sumDistS) : mag;

            float angleSum = 0;
            float totalWeight = 0;
            
            for(int i=0; i<count; i++)
            {
                Vector2 vs = matchS[i] - centerS;
                Vector2 vd = matchD[i] - centerD;
                if(vs.sqrMagnitude > 1e-6 && vd.sqrMagnitude > 1e-6)
                {
                    float angS = Mathf.Atan2(vs.y, vs.x) * Mathf.Rad2Deg;
                    float angD = Mathf.Atan2(vd.y, vd.x) * Mathf.Rad2Deg;
                    float diff = NormalizeAngle(angD - angS);
                    float weight = vs.sqrMagnitude;
                    angleSum += diff * weight;
                    totalWeight += weight;
                }
            }
            
            float avgRot = (totalWeight > 0) ? (angleSum / totalWeight) : rot;
            if (useExistingTransform)
            {
                float diff = Mathf.DeltaAngle(rot, avgRot);
                avgRot = rot + diff; 
            }

            float finalRad = avgRot * Mathf.Deg2Rad;
            float finalCos = Mathf.Cos(finalRad);
            float finalSin = Mathf.Sin(finalRad);

            float rotSX = (centerS.x * finalCos - centerS.y * finalSin) * calculatedMag;
            float rotSY = (centerS.x * finalSin + centerS.y * finalCos) * calculatedMag;

            Vector2 finalTrans = new Vector2(centerD.x - rotSX, centerD.y - rotSY);

            return (calculatedMag, avgRot, finalTrans, count);
        }

        private Dictionary<string, StandWorkpiece.Hole> GenerateResultFromSmoothedParams(Dictionary<string, StandWorkpiece.Hole> detected)
        {
            var result = new Dictionary<string, StandWorkpiece.Hole>(_nativeStandPoints.Length);

            float rad = _smoothedRot * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float2[] dPoints = new float2[detected.Count];
            string[] dKeys = new string[detected.Count];
            int idx = 0;
            foreach(var kv in detected)
            {
                dPoints[idx] = ToMathSpace(kv.Value.Coordinate.Middle);
                dKeys[idx] = kv.Key;
                idx++;
            }

            var standHoles = _standWorkpiece.GetHoleDetail();

            float allowDist = Mathf.Max(25.0f, 100.0f * _smoothedMag);
            float allowDistSq = allowDist * allowDist;

            foreach(var kv in standHoles)
            {
                float sx = (float)kv.Value.Coordinate.Middle[0];
                float sy = (float)kv.Value.Coordinate.Middle[1];
                float rx = (sx * cos - sy * sin) * _smoothedMag + _smoothedTranslation.x;
                float ry = (sx * sin + sy * cos) * _smoothedMag + _smoothedTranslation.y;

                string matchedKey = null;
                float minDist = float.MaxValue;
                
                for(int i=0; i<dPoints.Length; i++)
                {
                    float dx = dPoints[i].x - rx;
                    float dy = dPoints[i].y - ry;
                    float dist = dx*dx + dy*dy;

                    if(dist < minDist)
                    {
                        minDist = dist;
                        matchedKey = dKeys[i];
                    }
                }

                var newHole = new StandWorkpiece.Hole
                {
                    Tag = kv.Value.Tag ?? kv.Key,
                    Width = kv.Value.Width * _smoothedMag,
                    Height = kv.Value.Height * _smoothedMag,
                    Coordinate = new StandWorkpiece.Coord()
                };

                double finalX = rx;
                double finalY = -ry; 

                if(minDist < allowDistSq && matchedKey != null)
                {
                    newHole.Status = "detected";
                }
                else
                {
                    newHole.Status = "projected";
                }

                newHole.Coordinate.Middle = new List<double>{finalX, finalY};
                double w = newHole.Width;
                double h = newHole.Height;
                newHole.Coordinate.LeftTop = new List<double>{finalX-w/2, finalY-h/2};
                newHole.Coordinate.RightBottom = new List<double>{finalX+w/2, finalY+h/2};

                newHole.Xywh = new List<double>{finalX, finalY, w, h};
                
                result[kv.Key] = newHole;
            }
            return result;
        }

        private (CandidateParams, bool, int) RunGlobalSearch(
            Dictionary<string, StandWorkpiece.Hole> detectedHoles,
            NativeArray<float2> detectedPoints)
        {
            var detectedLengths = LengthCreate(detectedHoles);
            if (detectedLengths.Count < 2) return (default, false, 0);

            _candidateBuffer.Clear();
            var keys = detectedHoles.Keys.ToList();
            
            keys.Sort((a, b) => {
                float areaA = (float)(detectedHoles[a].Width * detectedHoles[a].Height);
                float areaB = (float)(detectedHoles[b].Width * detectedHoles[b].Height);
                return areaB.CompareTo(areaA);
            });
            if (keys.Count > 6) keys = keys.Take(6).ToList();

            int attempts = 0;
            int maxAttempts = _config.MaxTryCount;

            foreach (var keyA in keys)
            {
                if (attempts >= maxAttempts) break;
                var listA = detectedLengths.GetValueOrDefault(keyA);
                if (listA == null) continue;

                listA.Sort((a, b) => b.Length.CompareTo(a.Length));

                int subTry = 0;

                foreach (var edge1 in listA)
                {
                    if (subTry > 4) break;
                    subTry++;
                    
                    foreach(var edge2 in listA)
                    {
                        if(edge1.To == edge2.To) continue;
                        var triples = FindLengthMatch(edge1, edge2);
                        
                        foreach(var match in triples)
                        {
                            var holeIdMap = _standWorkpiece.GetHoleIdTagConvertDict();

                            if (!holeIdMap.TryGetValue(match.Match12.From, out var idStart)) continue;
                            if (!holeIdMap.TryGetValue(match.Match12.Length1.To, out var idMid)) continue;

                            var rawP0 = detectedHoles[keyA].Coordinate.Middle;
                            var rawP1 = detectedHoles[edge1.To].Coordinate.Middle;

                            var p0 = new float2((float)rawP0[0], -(float)rawP0[1]); 
                            var p1 = new float2((float)rawP1[0], -(float)rawP1[1]);

                            int idxS0 = GetStandIndex(idStart);
                            int idxS1 = GetStandIndex(idMid);
                            if (idxS0 == -1 || idxS1 == -1) continue;

                            float2 s0 = _nativeStandPoints[idxS0];
                            float2 s1 = _nativeStandPoints[idxS1];

                            float mag = math.distance(p0, p1) / math.distance(s0, s1);

                            if (mag < 0.1f || mag > 5.0f) continue;

                            float angD = math.atan2(p1.y - p0.y, p1.x - p0.x) * Mathf.Rad2Deg;
                            float angS = math.atan2(s1.y - s0.y, s1.x - s0.x) * Mathf.Rad2Deg;

                            _candidateBuffer.Add(new CandidateParams 
                            { 
                                Mag = mag, 
                                Rot = angD - angS, 
                                AnchorD = p0, 
                                AnchorS = s0 
                            });
                            attempts++;
                            if (attempts >= maxAttempts) break;
                        }
                        if (attempts >= maxAttempts) break;
                    }
                    if (attempts >= maxAttempts) break;
                }
            }

            if (_candidateBuffer.Count == 0) return (default, false, 0);

            NativeArray<CandidateParams> jobCandidates = new NativeArray<CandidateParams>(_candidateBuffer.ToArray(), Allocator.TempJob);
            NativeArray<float> jobScores = new NativeArray<float>(_candidateBuffer.Count, Allocator.TempJob);

            var verifyJob = new VerifyTransformationJob
            {
                Candidates = jobCandidates,
                DetectedPoints = detectedPoints,
                StandPoints = _nativeStandPoints,
                Scores = jobScores,
                AllowDistBase = 30.0f 
            };

            verifyJob.Schedule(_candidateBuffer.Count, 8).Complete();

            float bestScore = -float.MaxValue;
            int bestIdx = -1;

            for(int i=0; i<jobCandidates.Length; i++)
            {
                if (jobScores[i] > bestScore)
                {
                    bestScore = jobScores[i];
                    bestIdx = i;
                }
            }

            CandidateParams bestCP = (bestIdx != -1) ? jobCandidates[bestIdx] : default;
            float finalScore = bestScore;
            
            jobCandidates.Dispose();
            jobScores.Dispose();

            if (bestIdx != -1)
            {
                float approximateHits = (finalScore + 500) / 1000.0f;

                if (approximateHits < 4.0f)
                {
                    if (finalScore > 2500) return (bestCP, true, 0);
                }
                else
                {
                    if (finalScore > 1500) return (bestCP, true, 0);
                }
            }

            return (default, false, 0);
        }

        private int GetStandIndex(string key)
        {
            for(int i=0; i<_nativeStandKeys.Length; i++) if (_nativeStandKeys[i] == key) return i;
            return -1;
        }

        struct CandidateParams
        {
            public float Mag;
            public float Rot;
            public float2 AnchorD;
            public float2 AnchorS;
        }

        [BurstCompile]
        struct VerifyTransformationJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CandidateParams> Candidates;
            [ReadOnly] public NativeArray<float2> DetectedPoints;
            [ReadOnly] public NativeArray<float2> StandPoints;
            [WriteOnly] public NativeArray<float> Scores;
            public float AllowDistBase;

            public void Execute(int index)
            {
                CandidateParams cp = Candidates[index];

                float rad = math.radians(cp.Rot);
                float cos = math.cos(rad);
                float sin = math.sin(rad);
                
                int hitCount = 0;
                float errorSum = 0;

                float distThres = math.max(25.0f, AllowDistBase * cp.Mag);
                float allowDistSq = distThres * distThres;

                for (int s = 0; s < StandPoints.Length; s++)
                {
                    float2 sPos = StandPoints[s];

                    float sx = sPos.x - cp.AnchorS.x;
                    float sy = sPos.y - cp.AnchorS.y;

                    float rx = (sx * cos - sy * sin) * cp.Mag + cp.AnchorD.x;
                    float ry = (sx * sin + sy * cos) * cp.Mag + cp.AnchorD.y;

                    float minDistSq = float.MaxValue;

                    for (int d = 0; d < DetectedPoints.Length; d++)
                    {
                        float dx = DetectedPoints[d].x - rx;
                        float dy = DetectedPoints[d].y - ry;
                        float distSq = dx * dx + dy * dy;

                        if (distSq < minDistSq) minDistSq = distSq;
                    }

                    if (minDistSq < allowDistSq)
                    {
                        hitCount++;
                        errorSum += math.sqrt(minDistSq);
                    }
                }
                Scores[index] = hitCount * 1000 - errorSum;
            }
        }

        private float NormalizeAngle(float angle)
        {
            while (angle > 180) angle -= 360;
            while (angle < -180) angle += 360;
            return angle;
        }

        private class LengthNode { public string To;
            public Vector2 Vector; public float Length; }
        private class MatchTriple { public StandWorkpiece.RelationshipItem Match12;
        }
        
        private Dictionary<string, List<LengthNode>> LengthCreate(Dictionary<string, StandWorkpiece.Hole> holes)
        {
            var lengthDict = new Dictionary<string, List<LengthNode>>();
            var holeKeys = holes.Keys.ToList();
            foreach (var key1 in holeKeys)
            {
                var m1 = holes[key1].Coordinate.Middle;
                Vector2 v1 = new Vector2((float)m1[0], (float)m1[1]);
                var list = new List<LengthNode>();
                foreach (var key2 in holeKeys)
                {
                    if (key1 == key2) continue;
                    var m2 = holes[key2].Coordinate.Middle;
                    Vector2 v2 = new Vector2((float)m2[0], (float)m2[1]);
                    Vector2 diff = v2 - v1;
                    list.Add(new LengthNode { To = key2, Vector = diff, Length = diff.magnitude });
                }
                lengthDict[key1] = list;
            }
            return lengthDict;
        }

        private List<MatchTriple> FindLengthMatch(LengthNode l1, LengthNode l2)
        {
            Vector2 v1 = new Vector2(l1.Vector.x, -l1.Vector.y);
            Vector2 v2 = new Vector2(l2.Vector.x, -l2.Vector.y);

            float angle12 = WorkpieceCalculator.CalAngle(v1, v2);
            float ratio12 = WorkpieceCalculator.CalRatio(v1, v2);

            var verifyList = new List<MatchTriple>();
            foreach(var kv in _standWorkpiece.GetLengthRelationship())
            {
                foreach(var rel in kv.Value)
                {
                    if(IsAngleMatched(angle12, (float)rel.Angle) && IsRatioMatched(ratio12, (float)rel.Ratio))
                    {
                        verifyList.Add(new MatchTriple { Match12 = rel });
                    }
                }
            }
            return verifyList;
        }
        private bool IsAngleMatched(float a, float b) => Mathf.Abs(NormalizeAngle(a)-NormalizeAngle(b)) <= _config.AngleMatchTolerance;
        private bool IsRatioMatched(float a, float b) => Mathf.Abs(a-b) <= _config.RatioMatchDeviation;
    }
}