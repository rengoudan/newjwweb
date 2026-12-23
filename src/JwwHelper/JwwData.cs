using System;
using System.Collections.Generic;
using System.IO;

namespace JwwHelper
{
    /// <summary>
    /// 图形数据的基类（Jw_cad 的 CData）。
    /// </summary>
    public abstract class JwwData : IDisposable
    {
        protected JwwData() { }

        /// <summary>曲線属性番号</summary>
        public int m_lGroup { get; set; }
        /// <summary>線種番号</summary>
        public byte m_nPenStyle { get; set; } = 1;
        /// <summary>線色番号</summary>
        public short m_nPenColor { get; set; } = 1;
        /// <summary>線幅</summary>
        public short m_nPenWidth { get; set; }
        /// <summary>レイヤ番号</summary>
        public short m_nLayer { get; set; }
        /// <summary>レイヤグループ番号</summary>
        public short m_nGLayer { get; set; }
        /// <summary>属性フラグ</summary>
        public short m_sFlg { get; set; }

        public override string ToString()
        {
            return " G:" + m_lGroup + " PS:" + m_nPenStyle + " PC:" + m_nPenColor + " PW:" + m_nPenWidth +
                   " L:" + m_nLayer + " GL:" + m_nGLayer + " F:" + m_sFlg;
        }

        /// <summary>旧版是原生对象的包装，需要释放；现在是纯托管对象，保留只为兼容 using 写法。</summary>
        public void Dispose() { GC.SuppressFinalize(this); }

        /// <summary>文件里的 MFC 类名。</summary>
        internal abstract string ClassName { get; }

        internal virtual void Read(MfcReader r)
        {
            m_lGroup = r.Int();
            m_nPenStyle = r.Byte();
            m_nPenColor = (short)r.Word();
            m_nPenWidth = r.FileVersion >= 351 ? (short)r.Word() : (short)0; // Ver.3.51 以降
            m_nLayer = (short)r.Word();
            m_nGLayer = (short)r.Word();
            m_sFlg = (short)r.Word();
        }

        internal virtual void Write(MfcWriter w)
        {
            w.Int(m_lGroup);
            w.Byte(m_nPenStyle);
            w.Word((ushort)m_nPenColor);
            w.Word((ushort)m_nPenWidth);
            w.Word((ushort)m_nLayer);
            w.Word((ushort)m_nGLayer);
            w.Word((ushort)m_sFlg);
        }

        /// <summary>深拷贝。</summary>
        internal virtual JwwData CloneData() => (JwwData)MemberwiseClone();

        internal static JwwData Create(string className)
        {
            switch (className)
            {
                case "CDataSen": return new JwwSen();
                case "CDataEnko": return new JwwEnko();
                case "CDataTen": return new JwwTen();
                case "CDataMoji": return new JwwMoji();
                case "CDataSunpou": return new JwwSunpou();
                case "CDataSolid": return new JwwSolid();
                case "CDataBlock": return new JwwBlock();
                case "CDataList": return new JwwDataList();
                default: throw new InvalidDataException("jww: 未知的图形类 " + className);
            }
        }
    }

    /// <summary>線。</summary>
    public class JwwSen : JwwData
    {
        public double m_start_x { get; set; }
        public double m_start_y { get; set; }
        public double m_end_x { get; set; }
        public double m_end_y { get; set; }

        internal override string ClassName => "CDataSen";

        public override string ToString()
        {
            return string.Format("{0} ({1:F2}, {2:F2})-({3:F2}, {4:F2})",
                base.ToString(), m_start_x, m_start_y, m_end_x, m_end_y);
        }

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_start_x = r.Double(); m_start_y = r.Double();
            m_end_x = r.Double(); m_end_y = r.Double();
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_start_x); w.Double(m_start_y);
            w.Double(m_end_x); w.Double(m_end_y);
        }
    }

    /// <summary>円、円弧、楕円、楕円弧。</summary>
    public class JwwEnko : JwwData
    {
        public double m_start_x { get; set; }
        public double m_start_y { get; set; }
        public double m_dHankei { get; set; }
        public double m_radKaishiKaku { get; set; }
        public double m_radEnkoKaku { get; set; }
        public double m_radKatamukiKaku { get; set; }
        public double m_dHenpeiRitsu { get; set; }
        /// <summary>1 なら円弧でなく全円。</summary>
        public int m_bZenEnFlg { get; set; }

        internal override string ClassName => "CDataEnko";

        public override string ToString()
        {
            return string.Format("{0} ({1:F2}, {2:F2}) R:{3:F2} F:{4:F2} A:{5:F2} SA:{6:F2} SW:{7:F2} CF:{8}",
                base.ToString(), m_start_x, m_start_y,
                m_dHankei, m_dHenpeiRitsu, m_radKatamukiKaku, m_radKaishiKaku, m_radEnkoKaku, m_bZenEnFlg);
        }

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_start_x = r.Double(); m_start_y = r.Double(); m_dHankei = r.Double();
            m_radKaishiKaku = r.Double(); m_radEnkoKaku = r.Double(); m_radKatamukiKaku = r.Double();
            m_dHenpeiRitsu = r.Double();
            m_bZenEnFlg = r.Int();
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_start_x); w.Double(m_start_y); w.Double(m_dHankei);
            w.Double(m_radKaishiKaku); w.Double(m_radEnkoKaku); w.Double(m_radKatamukiKaku);
            w.Double(m_dHenpeiRitsu);
            w.Int(m_bZenEnFlg);
        }
    }

    /// <summary>点。</summary>
    public class JwwTen : JwwData
    {
        public double m_start_x { get; set; }
        public double m_start_y { get; set; }
        public int m_bKariten { get; set; }
        // 以下三项只在 m_nPenStyle == 100 时存进文件
        public int m_nCode { get; set; }
        public double m_radKaitenKaku { get; set; }
        public double m_dBairitsu { get; set; }

        internal override string ClassName => "CDataTen";

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_start_x = r.Double(); m_start_y = r.Double();
            m_bKariten = r.Int();
            if (m_nPenStyle == 100)
            {
                m_nCode = r.Int();
                m_radKaitenKaku = r.Double();
                m_dBairitsu = r.Double();
            }
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_start_x); w.Double(m_start_y);
            w.Int(m_bKariten);
            if (m_nPenStyle == 100)
            {
                w.Int(m_nCode);
                w.Double(m_radKaitenKaku);
                w.Double(m_dBairitsu);
            }
        }
    }

    /// <summary>文字。</summary>
    public class JwwMoji : JwwData
    {
        /// <summary>始点（左下）</summary>
        public double m_start_x { get; set; }
        public double m_start_y { get; set; }
        /// <summary>終点（右下）</summary>
        public double m_end_x { get; set; }
        public double m_end_y { get; set; }
        public int m_nMojiShu { get; set; }
        public double m_dSizeX { get; set; } = 4;
        public double m_dSizeY { get; set; } = 4;
        public double m_dKankaku { get; set; }
        public double m_degKakudo { get; set; }
        public string m_strFontName { get; set; } = "";
        public string m_string { get; set; } = "";

        internal override string ClassName => "CDataMoji";

        public override string ToString()
        {
            return string.Format("{0} ({1:F2}, {2:F2})-({3:F2}, {4:F2}) SX:{5:F1} SY:{6:F1} Font:{7} Text:{8}",
                base.ToString(), m_start_x, m_start_y, m_end_x, m_end_y,
                m_dSizeX, m_dSizeY, m_strFontName, m_string);
        }

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_start_x = r.Double(); m_start_y = r.Double();
            m_end_x = r.Double(); m_end_y = r.Double();
            m_nMojiShu = r.Int();
            m_dSizeX = r.Double(); m_dSizeY = r.Double();
            m_dKankaku = r.Double(); m_degKakudo = r.Double();
            m_strFontName = r.String();
            m_string = r.String();
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_start_x); w.Double(m_start_y);
            w.Double(m_end_x); w.Double(m_end_y);
            w.Int(m_nMojiShu);
            w.Double(m_dSizeX); w.Double(m_dSizeY);
            w.Double(m_dKankaku); w.Double(m_degKakudo);
            w.String(m_strFontName);
            w.String(m_string);
        }
    }

    /// <summary>寸法図形。</summary>
    public class JwwSunpou : JwwData
    {
        public JwwSen m_Sen { get; private set; } = new JwwSen();
        public JwwMoji m_Moji { get; private set; } = new JwwMoji();
        // 以下为 Ver.4.20 以降（SXF 対応）
        public short m_bSxfMode { get; set; }
        public JwwSen m_SenHo1 { get; private set; } = new JwwSen();
        public JwwSen m_SenHo2 { get; private set; } = new JwwSen();
        public JwwTen m_Ten1 { get; private set; } = new JwwTen();
        public JwwTen m_Ten2 { get; private set; } = new JwwTen();
        public JwwTen m_TenHo1 { get; private set; } = new JwwTen();
        public JwwTen m_TenHo2 { get; private set; } = new JwwTen();

        internal override string ClassName => "CDataSunpou";

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_Sen.Read(r);
            m_Moji.Read(r);
            if (r.FileVersion >= 420)
            {
                m_bSxfMode = (short)r.Word();
                m_SenHo1.Read(r);
                m_SenHo2.Read(r);
                m_Ten1.Read(r);
                m_Ten2.Read(r);
                m_TenHo1.Read(r);
                m_TenHo2.Read(r);
            }
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            m_Sen.Write(w);
            m_Moji.Write(w);
            w.Word((ushort)m_bSxfMode);
            m_SenHo1.Write(w);
            m_SenHo2.Write(w);
            m_Ten1.Write(w);
            m_Ten2.Write(w);
            m_TenHo1.Write(w);
            m_TenHo2.Write(w);
        }

        internal override JwwData CloneData()
        {
            var c = (JwwSunpou)MemberwiseClone();
            c.m_Sen = (JwwSen)m_Sen.CloneData();
            c.m_Moji = (JwwMoji)m_Moji.CloneData();
            c.m_SenHo1 = (JwwSen)m_SenHo1.CloneData();
            c.m_SenHo2 = (JwwSen)m_SenHo2.CloneData();
            c.m_Ten1 = (JwwTen)m_Ten1.CloneData();
            c.m_Ten2 = (JwwTen)m_Ten2.CloneData();
            c.m_TenHo1 = (JwwTen)m_TenHo1.CloneData();
            c.m_TenHo2 = (JwwTen)m_TenHo2.CloneData();
            return c;
        }
    }

    /// <summary>ソリッド図形。</summary>
    public class JwwSolid : JwwData
    {
        public double m_start_x { get; set; }
        public double m_start_y { get; set; }
        public double m_end_x { get; set; }
        public double m_end_y { get; set; }
        public double m_DPoint2_x { get; set; }
        public double m_DPoint2_y { get; set; }
        public double m_DPoint3_x { get; set; }
        public double m_DPoint3_y { get; set; }
        /// <summary>RGB。只在 m_nPenColor == 10（任意色）时存进文件。</summary>
        public int m_Color { get; set; }

        internal override string ClassName => "CDataSolid";

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_start_x = r.Double(); m_start_y = r.Double();
            m_end_x = r.Double(); m_end_y = r.Double();
            m_DPoint2_x = r.Double(); m_DPoint2_y = r.Double();
            m_DPoint3_x = r.Double(); m_DPoint3_y = r.Double();
            if (m_nPenColor == 10) m_Color = r.Int();
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_start_x); w.Double(m_start_y);
            w.Double(m_end_x); w.Double(m_end_y);
            w.Double(m_DPoint2_x); w.Double(m_DPoint2_y);
            w.Double(m_DPoint3_x); w.Double(m_DPoint3_y);
            if (m_nPenColor == 10) w.Int(m_Color);
        }
    }

    /// <summary>ブロック図形（对 <see cref="JwwDataList"/> 定义的引用）。</summary>
    public class JwwBlock : JwwData
    {
        public double m_DPKijunTen_x { get; set; }
        public double m_DPKijunTen_y { get; set; }
        public double m_dBairitsuX { get; set; }
        public double m_dBairitsuY { get; set; }
        public double m_radKaitenKaku { get; set; }
        /// <summary>引用的定义的通し番号（<see cref="JwwDataList.m_nNumber"/>）。</summary>
        public int m_nNumber { get; set; }

        internal override string ClassName => "CDataBlock";

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_DPKijunTen_x = r.Double(); m_DPKijunTen_y = r.Double();
            m_dBairitsuX = r.Double();
            m_dBairitsuY = r.Double();
            m_radKaitenKaku = r.Double();
            m_nNumber = r.Int();
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Double(m_DPKijunTen_x); w.Double(m_DPKijunTen_y);
            w.Double(m_dBairitsuX);
            w.Double(m_dBairitsuY);
            w.Double(m_radKaitenKaku);
            w.Int(m_nNumber);
        }
    }

    /// <summary>ブロック図形の実体（定义部分）。</summary>
    public class JwwDataList : JwwData
    {
        /// <summary>枚举块内图形用的回调，返回 false 中止枚举。</summary>
        public delegate bool EnumerateShapeCallback(JwwData data);

        private int _referred;   // 文件里是 BOOL(4 字节)，原样保留
        private long _time;      // CTime（Unix 秒）

        // MFC 的 CTime 序列化：先写一个 DWORD 标记 0x8000000A，再写 64 位时间；
        // 没有这个标记的是旧格式（只有一个 32 位时间）。
        private const uint Time64Mark = 0x8000000A;
        private List<JwwData> _items = new List<JwwData>();

        /// <summary>定義データの通し番号</summary>
        public int m_nNumber { get; set; }

        /// <summary>参照されているかのフラグ</summary>
        public bool m_bReffered
        {
            get => _referred != 0;
            set => _referred = value ? 1 : 0;
        }

        /// <summary>定義された時間（本地时间）</summary>
        public DateTime m_time
        {
            get => DateTimeOffset.FromUnixTimeSeconds(_time).LocalDateTime;
            set => _time = new DateTimeOffset(value).ToUnixTimeSeconds();
        }

        /// <summary>定義データの名前</summary>
        public string m_strName { get; set; } = "";

        internal override string ClassName => "CDataList";

        /// <summary>块内的图形数。</summary>
        public int GetSize() => _items.Count;

        /// <summary>
        /// 枚举块内的图形（传给回调的是副本）。回调返回 false 时中止并返回 false。
        /// </summary>
        public bool EnumerateDataList(EnumerateShapeCallback callback)
        {
            foreach (var d in _items)
            {
                if (d is JwwDataList) continue; // 与旧版一致：只枚举图形
                if (!callback(d.CloneData())) return false;
            }
            return true;
        }

        /// <summary>添加图形（保存副本）。与旧版一致，插在列表开头。</summary>
        public void Add(JwwData data)
        {
            _items.Insert(0, data.CloneData());
        }

        internal override void Read(MfcReader r)
        {
            base.Read(r);
            m_nNumber = r.Int();
            _referred = r.Int();
            uint t = r.DWord();
            _time = t == Time64Mark ? r.Int64() : t;
            m_strName = r.String();
            r.ObjectList(_items);
        }

        internal override void Write(MfcWriter w)
        {
            base.Write(w);
            w.Int(m_nNumber);
            w.Int(_referred);
            w.DWord(Time64Mark);
            w.Int64(_time);
            w.String(m_strName);
            w.ObjectList(_items);
        }

        internal override JwwData CloneData()
        {
            var c = (JwwDataList)MemberwiseClone();
            c._items = new List<JwwData>(_items.Count);
            foreach (var d in _items) c._items.Add(d.CloneData());
            return c;
        }
    }
}
