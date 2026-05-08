using System;
using UnityEngine;

namespace TensorFlowLite
{
    /// <summary>
    /// EfficientDet Object Detection
    /// </summary>
    public sealed class EfficientDetHelper : BaseVisionTask
    {
        [Serializable]
        public class Options
        {
            [FilePopup("*.tflite")]
            public string modelPath = string.Empty;
            public AspectMode aspectMode = AspectMode.Fit;
            public TfLiteDelegateType delegateType = TfLiteDelegateType.GPU;
        }

        public readonly struct Result
        {
            public readonly int classID;
            public readonly float score;
            public readonly Rect rect;

            public Result(int classID, float score, Rect rect)
            {
                this.classID = classID;
                this.score = score;
                this.rect = rect;
            }
        }

        const int MAX_DETECTION = 25;
        private readonly float[] outputs0 = new float[MAX_DETECTION * 4]; // Boxes [top, left, bottom, right]
        private readonly float[] outputs1 = new float[MAX_DETECTION];     // Classes
        private readonly float[] outputs2 = new float[MAX_DETECTION];     // Scores
        private readonly Result[] results = new Result[MAX_DETECTION];

        public EfficientDetHelper(Options options)
        {
            var interpreterOptions = new InterpreterOptions();
            interpreterOptions.AutoAddDelegate(options.delegateType, typeof(byte));
            Load(FileUtil.LoadFile(options.modelPath), interpreterOptions);
        }

        public EfficientDetHelper(Options options, InterpreterOptions interpreterOptions)
        {
            Load(FileUtil.LoadFile(options.modelPath), interpreterOptions);
        }

        protected override void PostProcess()
        {
            interpreter.GetOutputTensorData(1, outputs0);
            interpreter.GetOutputTensorData(3, outputs1);
            interpreter.GetOutputTensorData(0, outputs2);
        }

        public Result[] GetResults()
        {
            for (int i = 0; i < MAX_DETECTION; i++)
            {
                int current = i * 4;
                
                // 原始模型輸出通常順序為: [ymin, xmin, ymax, xmax]
                float raw_ymin = outputs0[current];
                float raw_xmin = outputs0[current + 1];
                float raw_ymax = outputs0[current + 2];
                float raw_xmax = outputs0[current + 3];

                // --- 修正開始：針對結果旋轉 90 度的修正 ---
                
                // 方案 A: 原始邏輯 (如果畫面正常請保留此區塊，註解掉方案 B)
                
                float top = 1f - raw_ymin;
                float left = raw_xmin;
                float bottom = 1f - raw_ymax;
                float right = raw_xmax;
                

                // 方案 B: 順時針旋轉 90 度校正 (Fix for Rotated Left 90 degrees)
                // 說明：
                // New Left (X) 來自 Old Bottom (1-ymax) -> 這裡直接用 1-ymax
                // New Top (Y)  來自 Old Left (xmin) -> 因為 Unity Y 是倒過來的(1在上面)，所以用 1-xmin
                
                // float top = 1f - raw_xmin;    
                // float left = 1f - raw_ymax;   
                // float bottom = 1f - raw_xmax; 
                // float right = 1f - raw_ymin;  

                // --- 修正結束 ---

                results[i] = new Result(
                    classID: (int)outputs1[i],
                    score: outputs2[i],
                    rect: new Rect(left, top, right - left, top - bottom));
            }
            return results;
        }
    }
}