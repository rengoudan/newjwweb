using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace JwwHelper
{
    internal static class JwwFile
    {
        private static readonly byte[] Signature = Encoding.ASCII.GetBytes("JwwData.");

        public static void ReadSignature(Stream s)
        {
            var buf = new byte[Signature.Length];
            int n = s.Read(buf, 0, buf.Length);
            if (n != buf.Length || !buf.AsSpan().SequenceEqual(Signature))
                throw new InvalidDataException("不是 jww 文件（文件头不是 \"JwwData.\"）。");
        }

        public static void WriteSignature(Stream s) => s.Write(Signature, 0, Signature.Length);
    }

    /// <summary>同梱画像の実体。用 <see cref="Create"/> 创建。</summary>
    public sealed class JwwImage : IDisposable
    {
        private byte[] _buffer;

        private JwwImage(string imageName, byte[] buffer)
        {
            ImageName = imageName ?? "";
            _buffer = buffer;
        }

        /// <summary>
        /// 创建同梱画像。数据是压缩过的（[imageName] 的扩展名带 ".gz"），画像本身只能是 Windows Bitmap。
        /// 画像在图面上的位置另用 JwwMoji 表示。
        /// </summary>
        public static JwwImage Create(string imageName, byte[] buffer)
        {
            return new JwwImage(imageName, (byte[])buffer.Clone());
        }

        internal static JwwImage Wrap(string imageName, byte[] buffer) => new JwwImage(imageName, buffer);

        /// <summary>ファイル名</summary>
        public string ImageName { get; set; }

        /// <summary>イメージバッファーのサイズ</summary>
        public int Size => _buffer.Length;

        /// <summary>イメージバッファー（读写都是副本）</summary>
        public byte[] Buffer
        {
            get => (byte[])_buffer.Clone();
            set => _buffer = (byte[])value.Clone();
        }

        internal byte[] RawBuffer => _buffer;

        public void Dispose() { }
    }

    /// <summary>
    /// jww ファイル読み込みクラス。
    /// </summary>
    public class JwwReader : IDisposable
    {
        /// <summary>读取完成时调用的回调。</summary>
        public delegate void CompletedCallback(JwwReader reader);

        /// <summary>
        /// 文件中 ANSI 字符串的编码，默认 Shift-JIS(932)。
        /// （旧版用的是系统 ANSI 代码页，在非日文 Windows 上会把日文读成乱码。）
        /// </summary>
        public Encoding AnsiEncoding { get; set; } = Mfc.ShiftJis;

        /// <summary>jww ファイルのヘッダー</summary>
        public JwwHeader Header { get; protected set; } = new JwwHeader();

        /// <summary>図形のリスト</summary>
        public List<JwwData> DataList { get; } = new List<JwwData>();

        /// <summary>ブロック図形実体のリスト</summary>
        public List<JwwDataList> DataListList { get; } = new List<JwwDataList>();

        /// <summary>同梱画像（压缩数据，Ver.7.00 以降）</summary>
        public JwwImage[] Images { get; protected set; } = Array.Empty<JwwImage>();

        /// <summary>ブロック図形数。</summary>
        public int GetBlockSize() => DataListList.Count;

        /// <summary>读取文件。完成后调用 <paramref name="completed"/>（可为 null）。</summary>
        public void Read(string path, CompletedCallback completed = null)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path), false))
            {
                Read(ms);
            }
            completed?.Invoke(this);
        }

        /// <summary>从流读取（流的当前位置须在文件开头）。</summary>
        public void Read(Stream stream)
        {
            DataList.Clear();
            DataListList.Clear();
            Images = Array.Empty<JwwImage>();

            JwwFile.ReadSignature(stream);
            var r = new MfcReader(stream) { AnsiEncoding = AnsiEncoding };

            var header = new JwwHeader();
            header.Read(r);
            Header = header;

            // 图形：直接放在图面上的图形里不会有块定义，万一有也跳过（旧版同样不返回）
            var shapes = new List<JwwData>();
            r.ObjectList(shapes);
            foreach (var d in shapes)
                if (!(d is JwwDataList)) DataList.Add(d);

            // 块定义
            var defs = new List<JwwData>();
            r.ObjectList(defs);
            foreach (var d in defs)
            {
                if (d is JwwDataList dl) DataListList.Add(dl);
                else throw new InvalidDataException("jww: 块定义列表中出现了非 CDataList 的数据。");
            }

            if (header.m_jwwDataVersion >= 700)
            {
                int n = r.Int();
                var images = new JwwImage[n < 0 ? 0 : n];
                for (int i = 0; i < images.Length; i++)
                {
                    string name = r.String();
                    int size = r.Int();
                    images[i] = JwwImage.Wrap(name, r.Bytes(size));
                }
                Images = images;
            }
        }

        public void Dispose() { GC.SuppressFinalize(this); }
    }

    /// <summary>
    /// jww ファイル保存クラス。总是按 Ver.7.00 的格式写出。
    /// </summary>
    public class JwwWriter : IDisposable
    {
        private readonly List<JwwData> _dataList = new List<JwwData>();
        private readonly List<JwwData> _dataListList = new List<JwwData>();
        private readonly List<JwwImage> _images = new List<JwwImage>();

        /// <summary>ヘッダー。<see cref="InitHeader"/> 之后可以按需修改各项。</summary>
        public JwwHeader Header { get; private set; } = new JwwHeader();

        /// <summary>
        /// false（默认）：字符串写成 UTF-16，与旧 JwwHelper 的输出逐字节相同。
        /// true：写成 Shift-JIS，即 Jw_cad 自己保存时的写法。
        /// </summary>
        public bool WriteAnsiStrings { get; set; }

        /// <summary>ANSI 字符串的编码（读模板、以及 <see cref="WriteAnsiStrings"/> 时写出用），默认 Shift-JIS(932)。</summary>
        public Encoding AnsiEncoding { get; set; } = Mfc.ShiftJis;

        /// <summary>
        /// 用已有的 jww 文件（模板）初始化文件头。文件头的设置项很多，不初始化的话全是 0。
        /// 模板请用 Ver.7.02 以降保存的文件（内部版本 700）。
        /// </summary>
        public void InitHeader(string templatePath)
        {
            using (var fs = new FileStream(templatePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var bs = new BufferedStream(fs))
            {
                JwwFile.ReadSignature(bs);
                var header = new JwwHeader();
                header.Read(new MfcReader(bs) { AnsiEncoding = AnsiEncoding });
                Header = header;
            }
        }

        /// <summary>添加要写出的图形（保存的是副本，之后再改 <paramref name="data"/> 不影响已添加的内容）。</summary>
        public void AddData(JwwData data) => _dataList.Add(data.CloneData());

        /// <summary>添加块定义（ブロック図形の実体）。</summary>
        public void AddDataList(JwwDataList dataList) => _dataListList.Add(dataList.CloneData());

        /// <summary>添加同梱画像。</summary>
        public void AddImage(JwwImage image) => _images.Add(JwwImage.Wrap(image.ImageName, image.Buffer));

        /// <summary>写出文件。</summary>
        public void Write(string path)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bs = new BufferedStream(fs, 1 << 16))
            {
                Write(bs);
            }
        }

        /// <summary>写出到流。</summary>
        public void Write(Stream stream)
        {
            JwwFile.WriteSignature(stream);
            var w = new MfcWriter(stream) { UnicodeStrings = !WriteAnsiStrings, AnsiEncoding = AnsiEncoding };

            Header.Write(w);
            w.ObjectList(_dataList);
            w.ObjectList(_dataListList);

            w.Int(_images.Count);
            foreach (var img in _images)
            {
                w.String(img.ImageName);
                w.Int(img.Size);
                w.Bytes(img.RawBuffer);
            }
            w.Flush();
        }

        public void Dispose() { GC.SuppressFinalize(this); }
    }
}
