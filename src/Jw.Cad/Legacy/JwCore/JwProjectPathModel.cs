
namespace JwCore
{
    public class JwProjectPathModel
    {
        public string Path { get; set; }

        public JwProjectMainData MainData { get; set; }

        public string FloorName { get; set; }

        public JwMaterialData MaterialData { get; set; }

        /// <summary>
        /// 2026年12月10日 この工事の土台梁符号（解析で梁符号を作るとき、重なれば顺延する）。null / 空 = 顺延なし。
        /// </summary>
        public List<string>? DodaiBeamCodes { get; set; }
    }
}
