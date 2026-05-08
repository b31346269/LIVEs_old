using UnityEngine;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LIVEs.HoleDataModels
{
    /// <summary>
    /// 對應 JSON 中的 "coordinate" 物件
    /// </summary>
    public class Coordinate
    {
        [JsonProperty("left_top")]
        public List<double> LeftTop { get; set; }

        [JsonProperty("right_bottom")]
        public List<double> RightBottom { get; set; }

        [JsonProperty("middle")]
        public List<double> Middle { get; set; }

        public static Coordinate GetCornerCoordinates(Vector2 pos, Vector2 size)
        {
            List<double> topLeft = new List<double>();
            List<double> bottomRight = new List<double>();

            // 計算寬度和高度的一半
            double halfWidth = size.x / 2;
            double halfHeight = size.y / 2;

            // 計算左上角座標
            double topLeftX = pos.x - halfWidth;
            double topLeftY = pos.y - halfHeight;

            // 計算右下角座標
            double bottomRightX = pos.x + halfWidth;
            double bottomRightY = pos.y + halfHeight;

            topLeft.Add(topLeftX);
            topLeft.Add(topLeftY);
            bottomRight.Add(bottomRightX);
            bottomRight.Add(bottomRightY);

            Coordinate coordinate = new Coordinate
            {
                LeftTop = topLeft,
                RightBottom = bottomRight,
                Middle = new List<double> { pos.x, pos.y }
            };

            return coordinate;
        }
    }

    /// <summary>
    /// 對應 JSON 中單一孔位的詳細資料
    /// </summary>
    public class HoleDataDetail
    {
        [JsonProperty("tag")]
        public string Tag { get; set; }

        [JsonProperty("coordinate")]
        public Coordinate Coordinate { get; set; }

        [JsonProperty("width")]
        public double Width { get; set; }

        [JsonProperty("height")]
        public double Height { get; set; }

        [JsonProperty("xywh")]
        public List<double> Xywh { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        //[JsonProperty("score")]
        //public float Score { get; set; }
    }
}