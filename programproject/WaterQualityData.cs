using System.Text.Json.Serialization;

namespace programproject
{
    public class WaterQualityData
    {
        public string siteid { get; set; } = string.Empty;
        public string sitename { get; set; } = string.Empty;
        public string damname { get; set; } = string.Empty;
        public string county { get; set; } = string.Empty;
        public string township { get; set; } = string.Empty;
        public string twd97lon { get; set; } = string.Empty;
        public string twd97lat { get; set; } = string.Empty;
        public string twd97tm2x { get; set; } = string.Empty;
        public string twd97tm2y { get; set; } = string.Empty;
        public string sampledate { get; set; } = string.Empty;
        public string samplelayer { get; set; } = string.Empty;
        public string sampledepth { get; set; } = string.Empty;

        // 截圖中的實際測項欄位
        public string itemname { get; set; } = string.Empty;
        public string itemengabbreviation { get; set; } = string.Empty;
        public string itemvalue { get; set; } = string.Empty;
        public string itemunit { get; set; } = string.Empty;
        public string note { get; set; } = string.Empty;

        [JsonIgnore]
        public string DisplayLabel => string.IsNullOrWhiteSpace(samplelayer)
            ? sitename
            : $"{sitename}({samplelayer})";

        /// <summary>
        /// 安全解析 itemvalue（處理 "<0.01"、"-" 或空白）
        /// </summary>
        public double GetNumericValue()
        {
            if (string.IsNullOrWhiteSpace(itemvalue) || itemvalue.Trim() == "-")
                return 0;

            string cleaned = itemvalue.Replace("<", "").Replace(">", "").Trim();
            return double.TryParse(cleaned, out double value) ? value : 0;
        }
    }
}