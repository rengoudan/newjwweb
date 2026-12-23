using System;

namespace JwwHelper
{
    /// <summary>
    /// jww 文件头。成员名与 Jw_cad 的文件格式说明（JwwHeader）一致。
    /// DWORD 标量按旧 API 以 int 暴露，DWORD 数组为 uint[]。
    /// </summary>
    public sealed class JwwHeader
    {
        internal const int WriteVersion = 700;

        internal JwwHeader()
        {
            for (int i = 0; i < 16; i++)
            {
                m_aStrLayName[i] = NewStrings(16);
                m_aanLay[i] = new uint[16];
                m_aanLayProtect[i] = new uint[16];
            }
            for (int i = 0; i < 33; i++) m_aadUDLTypePitch_SXF[i] = new double[10];
        }

        private static string[] NewStrings(int n)
        {
            var a = new string[n];
            Array.Fill(a, "");
            return a;
        }

        /// <summary>バージョン No（7.02 的内部值是 700）。写出时固定为 700。</summary>
        public int m_jwwDataVersion { get; private set; } = WriteVersion;

        /// <summary>ファイルメモ</summary>
        public string m_strMemo = "";

        /// <summary>図面サイズ（0〜4：A0〜A4、8：2A、9：3A、10：4A、11：5A、12：10m、13：50m、14：100m）</summary>
        public int m_nZumen;

        // ---- レイヤグループ・レイヤ状態 ----
        /// <summary>書込レイヤグループ</summary>
        public int m_nWriteGLay;
        /// <summary>レイヤグループ状態（0：非表示、1：表示のみ、2：編集可能、3：書込）</summary>
        public readonly uint[] m_anGLay = new uint[16];
        /// <summary>レイヤグループの書込レイヤ</summary>
        public readonly uint[] m_anWriteLay = new uint[16];
        /// <summary>レイヤグループの縮尺（の分母）</summary>
        public readonly double[] m_adScale = new double[16];
        /// <summary>レイヤグループのプロテクト指定</summary>
        public readonly uint[] m_anGLayProtect = new uint[16];
        /// <summary>レイヤ状態 [グループ][レイヤ]</summary>
        public readonly uint[][] m_aanLay = new uint[16][];
        /// <summary>レイヤのプロテクト指定 [グループ][レイヤ]</summary>
        public readonly uint[][] m_aanLayProtect = new uint[16][];

        // ---- 寸法関係の設定 ----
        public int m_lnSunpou1;
        public int m_lnSunpou2;
        public int m_lnSunpou3;
        public int m_lnSunpou4;
        public int m_lnSunpou5;

        /// <summary>線描画の最大幅</summary>
        public int nWid;

        /// <summary>プリンタ出力範囲の原点</summary>
        public double m_DPPrtGenten_x;
        public double m_DPPrtGenten_y;
        /// <summary>プリンタ出力倍率</summary>
        public double m_dPrtBairitsu;
        /// <summary>プリンタ 90°回転出力、プリンタ出力基準点位置</summary>
        public int m_nPrtSet;

        // ---- 目盛 ----
        public int m_nMemoriMode;
        public double m_dMemoriHyoujiMin;
        public double m_dMemoriX;
        public double m_dMemoriY;
        public double m_DpMemoriKijunTen_x;
        public double m_DpMemoriKijunTen_y;

        /// <summary>レイヤ名 [グループ][レイヤ]</summary>
        public readonly string[][] m_aStrLayName = new string[16][];
        /// <summary>レイヤグループ名</summary>
        public readonly string[] m_aStrGLayName = NewStrings(16);

        // ---- 日影・天空図 ----
        public double m_dKageLevel;
        public double m_dKageIdo;
        public int m_nKage9_15JiFlg;
        public double m_dKabeKageLevel;
        public double m_dTenkuuZuLevel;
        public double m_dTenkuuZuEnkoR;

        /// <summary>2.5D の計算単位（0 以外は mm 単位で計算）</summary>
        public int m_nMMTani3D;

        /// <summary>保存時の画面倍率</summary>
        public double m_dBairitsu;
        public double m_DPGenten_x;
        public double m_DPGenten_y;

        /// <summary>範囲記憶倍率と基準点</summary>
        public double m_dHanniBairitsu;
        public double m_DPHanniGenten_x;
        public double m_DPHanniGenten_y;

        // ---- マークジャンプ ----
        public readonly double[] m_dZoomJumpBairitsu = new double[8];
        public readonly double[] m_DPZoomJumpGenten_x = new double[8];
        public readonly double[] m_DPZoomJumpGenten_y = new double[8];
        public readonly uint[] m_nZoomJumpGLay = new uint[8];

        /// <summary>文字列範囲を背景色で描画するときの範囲増寸法</summary>
        public double m_dMojiBG;
        public int m_nMojiBG;

        /// <summary>複線間隔</summary>
        public readonly double[] m_adFukusenSuuchi = new double[10];
        /// <summary>両側複線の留線出の寸法</summary>
        public double m_dRyoygawaFukusenTomeDe;

        // ---- 色番号ごとの画面表示色・線幅、プリンタ出力色・線幅・実点半径 ----
        public readonly uint[] m_aPenColor = new uint[10];
        public readonly uint[] m_anPenWidth = new uint[10];
        public readonly uint[] m_aPrtPenColor = new uint[10];
        public readonly uint[] m_anPrtPenWidth = new uint[10];
        public readonly double[] m_adPrtTenHankei = new double[10];

        // ---- 線種番号 2〜9 ----
        public readonly uint[] m_alLType = new uint[8];
        public readonly uint[] m_anTokushuSenUintDot = new uint[8];
        public readonly uint[] m_anTokushuSenPich = new uint[8];
        public readonly uint[] m_anPrtTokushuSenPich = new uint[8];

        // ---- ランダム線 1〜5 ----
        public readonly uint[] m_alLType_Rnd = new uint[5];
        public readonly uint[] m_anRandSenWide_Rnd = new uint[5];
        public readonly uint[] m_anTokushuSenPich_Rnd = new uint[5];
        public readonly uint[] m_anPrtRandSenWide_Rnd = new uint[5];
        public readonly uint[] m_anPrtTokushuSenPich_Rnd = new uint[5];

        // ---- 倍長線種番号 6〜9 ----
        public readonly uint[] m_alLType_Double = new uint[4];
        public readonly uint[] m_anTokushuSenUintDot_Double = new uint[4];
        public readonly uint[] m_anTokushuSenPich_Double = new uint[4];
        public readonly uint[] m_anPrtTokushuSenPich_Double = new uint[4];

        public int m_nDrawGamenTen;
        public int m_nDrawPrtTen;
        public int m_nBitMapFirstDraw;
        public int m_nGyakuDraw;
        public int m_nGyakuSearch;
        public int m_nColorPrint;
        public int m_nLayJunPrint;
        public int m_nColJunPrint;
        public int m_nPrtRenzoku;
        public int m_nPrtKyoutsuuGray;
        public int m_nPrtDispOnlyNonDraw;
        /// <summary>作図時間</summary>
        public int m_lnDrawTime;

        // ---- 2.5D 視点 ----
        public int nEyeInit;
        /// <summary>視点水平角。文件里的原始 DWORD 值（角度×100），读写时不做换算。</summary>
        public int m_dEye_H_Ichi_1;
        public int m_dEye_H_Ichi_2;
        public int m_dEye_H_Ichi_3;
        public double m_dEye_Z_Ichi_1;
        public double m_dEye_Y_Ichi_1;
        public double m_dEye_Z_Ichi_2;
        public double m_dEye_Y_Ichi_2;
        public double m_dEye_V_Ichi_3;

        public double m_dSenNagasaSnpou;
        public double m_dBoxSunpouX;
        public double m_dBoxSunpouY;
        public double m_dEnHankeiSnpou;

        /// <summary>ソリッドを任意色で書くフラグ、任意色の既定値(RGB)</summary>
        public int m_nSolidNinniColor;
        public int m_SolidColor;

        // ---- SXF 対応拡張線色定義（Ver.4.20 以降）----
        public readonly uint[] m_aPenColor_SXF = new uint[257];
        public readonly uint[] m_anPenWidth_SXF = new uint[257];
        public readonly string[] m_astrUDColorName_SXF = NewStrings(257);
        public readonly uint[] m_aPrtPenColor_SXF = new uint[257];
        public readonly uint[] m_anPrtPenWidth_SXF = new uint[257];
        public readonly double[] m_adPrtTenHankei_SXF = new double[257];

        // ---- SXF 対応拡張線種定義（Ver.4.20 以降）----
        public readonly uint[] m_alLType_SXF = new uint[33];
        public readonly uint[] m_anTokushuSenUintDot_SXF = new uint[33];
        public readonly uint[] m_anTokushuSenPich_SXF = new uint[33];
        public readonly uint[] m_anPrtTokushuSenPich_SXF = new uint[33];
        public readonly string[] m_astrUDLTypeName_SXF = NewStrings(33);
        public readonly uint[] m_anUDLTypeSegment_SXF = new uint[33];
        public readonly double[][] m_aadUDLTypePitch_SXF = new double[33][];

        // ---- 文字種 1〜10 ----
        public readonly double[] m_adMojiX = new double[10];
        public readonly double[] m_adMojiY = new double[10];
        public readonly double[] m_adMojiD = new double[10];
        public readonly uint[] m_anMojiCol = new uint[10];

        // ---- 書込み文字 ----
        public double m_dMojiSizeX;
        public double m_dMojiSizeY;
        public double m_dMojiKankaku;
        public int m_nMojiColor;
        public int m_nMojiShu;

        public double m_dMojiSeiriGyouKan;
        public double m_dMojiSeiriSuu;
        public int m_nMojiKijunZureOn;
        public readonly double[] m_adMojiKijunZureX = new double[3];
        public readonly double[] m_adMojiKijunZureY = new double[3];

        internal void Read(MfcReader r)
        {
            m_jwwDataVersion = r.Int();
            r.FileVersion = m_jwwDataVersion;
            Serialize(new Ar(r, null, m_jwwDataVersion));
        }

        internal void Write(MfcWriter w)
        {
            w.Int(WriteVersion);
            Serialize(new Ar(null, w, WriteVersion));
        }

        // 读写共用一份字段顺序，避免两边写岔。
        private void Serialize(Ar a)
        {
            int ver = a.Version;

            a.S(ref m_strMemo);
            a.DW(ref m_nZumen);
            a.DW(ref m_nWriteGLay);
            for (int g = 0; g < 16; g++)
            {
                a.DW(ref m_anGLay[g]);
                a.DW(ref m_anWriteLay[g]);
                a.D(ref m_adScale[g]);
                a.DW(ref m_anGLayProtect[g]);
                for (int l = 0; l < 16; l++)
                {
                    a.DW(ref m_aanLay[g][l]);
                    a.DW(ref m_aanLayProtect[g][l]);
                }
            }
            for (int i = 0; i < 14; i++) a.DummyDW();

            a.DW(ref m_lnSunpou1);
            a.DW(ref m_lnSunpou2);
            a.DW(ref m_lnSunpou3);
            a.DW(ref m_lnSunpou4);
            a.DW(ref m_lnSunpou5);

            a.DummyDW();
            a.DW(ref nWid);
            a.D(ref m_DPPrtGenten_x);
            a.D(ref m_DPPrtGenten_y);
            a.D(ref m_dPrtBairitsu);
            a.DW(ref m_nPrtSet);
            a.DW(ref m_nMemoriMode);
            a.D(ref m_dMemoriHyoujiMin);
            a.D(ref m_dMemoriX);
            a.D(ref m_dMemoriY);
            a.D(ref m_DpMemoriKijunTen_x);
            a.D(ref m_DpMemoriKijunTen_y);

            for (int g = 0; g < 16; g++)
                for (int l = 0; l < 16; l++)
                    a.S(ref m_aStrLayName[g][l]);
            for (int g = 0; g < 16; g++) a.S(ref m_aStrGLayName[g]);

            a.D(ref m_dKageLevel);
            a.D(ref m_dKageIdo);
            a.DW(ref m_nKage9_15JiFlg);
            a.D(ref m_dKabeKageLevel);

            if (ver >= 300) // 天空図の条件（Ver.3.00 以降）
            {
                a.D(ref m_dTenkuuZuLevel);
                a.D(ref m_dTenkuuZuEnkoR);
            }
            else
            {
                m_dTenkuuZuLevel = 0.0;
                m_dTenkuuZuEnkoR = 50.0;
            }

            a.DW(ref m_nMMTani3D);

            a.D(ref m_dBairitsu);
            a.D(ref m_DPGenten_x);
            a.D(ref m_DPGenten_y);
            a.D(ref m_dHanniBairitsu);
            a.D(ref m_DPHanniGenten_x);
            a.D(ref m_DPHanniGenten_y);

            if (ver >= 300)
            {
                for (int n = 0; n < 8; n++)
                {
                    a.D(ref m_dZoomJumpBairitsu[n]);
                    a.D(ref m_DPZoomJumpGenten_x[n]);
                    a.D(ref m_DPZoomJumpGenten_y[n]);
                    a.DW(ref m_nZoomJumpGLay[n]);
                }
            }
            else
            {
                for (int n = 0; n < 4; n++)
                {
                    a.D(ref m_dZoomJumpBairitsu[n]);
                    a.D(ref m_DPZoomJumpGenten_x[n]);
                    a.D(ref m_DPZoomJumpGenten_y[n]);
                }
                for (int n = 4; n < 8; n++)
                {
                    m_dZoomJumpBairitsu[n] = 1.0;
                    m_DPZoomJumpGenten_x[n] = 0.0;
                    m_DPZoomJumpGenten_y[n] = 0.0;
                }
            }

            if (ver >= 300)
            {
                a.DummyD();
                a.DummyD();
                a.DummyD();
                a.DummyDW();
                a.DummyD();
                a.DummyD();
                a.D(ref m_dMojiBG); // Ver.4.04 以前はダミー
                a.DW(ref m_nMojiBG);
            }
            else
            {
                m_dMojiBG = 0;
                m_nMojiBG = 0;
            }

            for (int n = 0; n < 10; n++) a.D(ref m_adFukusenSuuchi[n]);
            a.D(ref m_dRyoygawaFukusenTomeDe);

            for (int n = 0; n < 10; n++)
            {
                a.DW(ref m_aPenColor[n]);
                a.DW(ref m_anPenWidth[n]);
            }
            for (int n = 0; n < 10; n++)
            {
                a.DW(ref m_aPrtPenColor[n]);
                a.DW(ref m_anPrtPenWidth[n]);
                a.D(ref m_adPrtTenHankei[n]);
            }

            for (int n = 0; n < 8; n++)
            {
                a.DW(ref m_alLType[n]);
                a.DW(ref m_anTokushuSenUintDot[n]);
                a.DW(ref m_anTokushuSenPich[n]);
                a.DW(ref m_anPrtTokushuSenPich[n]);
            }
            for (int n = 0; n < 5; n++)
            {
                a.DW(ref m_alLType_Rnd[n]);
                a.DW(ref m_anRandSenWide_Rnd[n]);
                a.DW(ref m_anTokushuSenPich_Rnd[n]);
                a.DW(ref m_anPrtRandSenWide_Rnd[n]);
                a.DW(ref m_anPrtTokushuSenPich_Rnd[n]);
            }
            for (int n = 0; n < 4; n++)
            {
                a.DW(ref m_alLType_Double[n]);
                a.DW(ref m_anTokushuSenUintDot_Double[n]);
                a.DW(ref m_anTokushuSenPich_Double[n]);
                a.DW(ref m_anPrtTokushuSenPich_Double[n]);
            }

            a.DW(ref m_nDrawGamenTen);
            a.DW(ref m_nDrawPrtTen);
            a.DW(ref m_nBitMapFirstDraw);
            a.DW(ref m_nGyakuDraw);
            a.DW(ref m_nGyakuSearch);
            a.DW(ref m_nColorPrint);
            a.DW(ref m_nLayJunPrint);
            a.DW(ref m_nColJunPrint);
            a.DW(ref m_nPrtRenzoku);
            a.DW(ref m_nPrtKyoutsuuGray);
            a.DW(ref m_nPrtDispOnlyNonDraw);
            a.DW(ref m_lnDrawTime);

            a.DW(ref nEyeInit);
            a.DW(ref m_dEye_H_Ichi_1);
            a.DW(ref m_dEye_H_Ichi_2);
            a.DW(ref m_dEye_H_Ichi_3);
            a.D(ref m_dEye_Z_Ichi_1);
            a.D(ref m_dEye_Y_Ichi_1);
            a.D(ref m_dEye_Z_Ichi_2);
            a.D(ref m_dEye_Y_Ichi_2);
            a.D(ref m_dEye_V_Ichi_3);
            a.D(ref m_dSenNagasaSnpou);
            a.D(ref m_dBoxSunpouX);
            a.D(ref m_dBoxSunpouY);
            a.D(ref m_dEnHankeiSnpou);

            a.DW(ref m_nSolidNinniColor);
            a.DW(ref m_SolidColor);

            if (ver >= 420) // SXF 対応拡張（Ver.4.20 以降）
            {
                for (int n = 0; n <= 256; n++)
                {
                    a.DW(ref m_aPenColor_SXF[n]);
                    a.DW(ref m_anPenWidth_SXF[n]);
                }
                for (int n = 0; n <= 256; n++)
                {
                    a.S(ref m_astrUDColorName_SXF[n]);
                    a.DW(ref m_aPrtPenColor_SXF[n]);
                    a.DW(ref m_anPrtPenWidth_SXF[n]);
                    a.D(ref m_adPrtTenHankei_SXF[n]);
                }
                for (int n = 0; n <= 32; n++)
                {
                    a.DW(ref m_alLType_SXF[n]);
                    a.DW(ref m_anTokushuSenUintDot_SXF[n]);
                    a.DW(ref m_anTokushuSenPich_SXF[n]);
                    a.DW(ref m_anPrtTokushuSenPich_SXF[n]);
                }
                for (int n = 0; n <= 32; n++)
                {
                    a.S(ref m_astrUDLTypeName_SXF[n]);
                    a.DW(ref m_anUDLTypeSegment_SXF[n]);
                    for (int j = 0; j < 10; j++) a.D(ref m_aadUDLTypePitch_SXF[n][j]);
                }
            }
            else
            {
                for (int n = 0; n <= 256; n++)
                {
                    m_aPenColor_SXF[n] = 0;
                    m_anPenWidth_SXF[n] = 0;
                    m_astrUDColorName_SXF[n] = "";
                    m_aPrtPenColor_SXF[n] = 0;
                    m_anPrtPenWidth_SXF[n] = 0;
                    m_adPrtTenHankei_SXF[n] = 1.0;
                }
                for (int n = 0; n <= 32; n++)
                {
                    m_alLType_SXF[n] = 0xFFFFFFFF;
                    m_anTokushuSenUintDot_SXF[n] = 16;
                    m_anTokushuSenPich_SXF[n] = 1;
                    m_anPrtTokushuSenPich_SXF[n] = 10;
                    m_astrUDLTypeName_SXF[n] = "";
                    m_anUDLTypeSegment_SXF[n] = 0;
                    Array.Clear(m_aadUDLTypePitch_SXF[n], 0, 10);
                }
            }

            for (int i = 0; i < 10; i++)
            {
                a.D(ref m_adMojiX[i]);
                a.D(ref m_adMojiY[i]);
                a.D(ref m_adMojiD[i]);
                a.DW(ref m_anMojiCol[i]);
            }
            a.D(ref m_dMojiSizeX);
            a.D(ref m_dMojiSizeY);
            a.D(ref m_dMojiKankaku);
            a.DW(ref m_nMojiColor);
            a.DW(ref m_nMojiShu);
            a.D(ref m_dMojiSeiriGyouKan);
            a.D(ref m_dMojiSeiriSuu);
            a.DW(ref m_nMojiKijunZureOn);
            for (int i = 0; i < 3; i++) a.D(ref m_adMojiKijunZureX[i]);
            for (int i = 0; i < 3; i++) a.D(ref m_adMojiKijunZureY[i]);
        }

        /// <summary>读写两用的小包装：有 reader 就读进字段，否则把字段写出去。</summary>
        private readonly struct Ar
        {
            private readonly MfcReader _r;
            private readonly MfcWriter _w;
            public readonly int Version;

            public Ar(MfcReader r, MfcWriter w, int version) { _r = r; _w = w; Version = version; }

            public void DW(ref int v) { if (_r != null) v = _r.Int(); else _w.Int(v); }
            public void DW(ref uint v) { if (_r != null) v = _r.DWord(); else _w.DWord(v); }
            public void D(ref double v) { if (_r != null) v = _r.Double(); else _w.Double(v); }
            public void S(ref string v) { if (_r != null) v = _r.String(); else _w.String(v); }
            // 占位项：读时丢弃，写时写 0
            public void DummyDW() { if (_r != null) _r.DWord(); else _w.DWord(0); }
            public void DummyD() { if (_r != null) _r.Double(); else _w.Double(0); }
        }
    }
}
