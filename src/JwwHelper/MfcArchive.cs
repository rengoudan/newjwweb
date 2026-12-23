using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace JwwHelper
{
    // jww 文件是 MFC CArchive 序列化的结果。这里只实现 jww 用到的那部分 CArchive 格式：
    //   - 基本类型：小端
    //   - CString ：长度前缀（1/3/7 字节），0xFF 0xFFFE 开头表示 UTF-16，否则为 ANSI（Jw_cad 写的是 Shift-JIS）
    //   - CObList ：WriteCount + 逐个 WriteObject
    //   - 对象    ：类标签（新类 0xFFFF + schema + 类名 / 已出现的类 0x8000|索引）+ 对象数据
    //               类和对象共用同一张编号表（从 1 开始），整个文件连续编号。

    internal static class Mfc
    {
        public const ushort NullTag = 0;
        public const ushort NewClassTag = 0xFFFF;
        public const ushort ClassTag = 0x8000;
        public const ushort BigObjectTag = 0x7FFF;
        public const uint BigClassTag = 0x80000000;

        public static readonly Encoding ShiftJis = CreateShiftJis();

        private static Encoding CreateShiftJis()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932);
        }
    }

    internal sealed class MfcReader
    {
        private readonly BinaryReader _br;
        // 0 号是 null；之后类（存类名字符串）和对象（存 JwwData）按出现顺序编号
        private readonly List<object> _loaded = new List<object> { null };

        public Encoding AnsiEncoding = Mfc.ShiftJis;
        /// <summary>文件头里的版本号。图形的读取分支依赖它（不是类的 schema）。</summary>
        public int FileVersion = 700;

        public MfcReader(Stream s) { _br = new BinaryReader(s); }

        public byte Byte() => _br.ReadByte();
        public ushort Word() => _br.ReadUInt16();
        public uint DWord() => _br.ReadUInt32();
        public int Int() => _br.ReadInt32();
        public long Int64() => _br.ReadInt64();
        public double Double() => _br.ReadDouble();

        public byte[] Bytes(long count)
        {
            if (count < 0 || count > int.MaxValue) throw new InvalidDataException("jww: 数据长度不正确。");
            var buf = _br.ReadBytes((int)count);
            if (buf.Length != count) throw new EndOfStreamException("jww: 文件在数据中途结束。");
            return buf;
        }

        public string String()
        {
            bool unicode = false;
            ulong len = Byte();
            if (len == 0xFF)
            {
                ushort w = Word();
                if (w == 0xFFFE)
                {
                    unicode = true;
                    len = Byte();
                    if (len < 0xFF) goto done;
                    w = Word();
                }
                len = w;
                if (w == 0xFFFF)
                {
                    uint d = DWord();
                    len = d;
                    if (d == 0xFFFFFFFF) len = _br.ReadUInt64();
                }
            }
        done:
            if (len == 0) return "";
            return unicode
                ? Encoding.Unicode.GetString(Bytes(checked((long)len * 2)))
                : AnsiEncoding.GetString(Bytes((long)len));
        }

        public long Count()
        {
            ushort w = Word();
            if (w != 0xFFFF) return w;
            uint d = DWord();
            if (d != 0xFFFFFFFF) return d;
            return _br.ReadInt64();
        }

        public void ObjectList(List<JwwData> list)
        {
            long n = Count();
            for (long i = 0; i < n; i++)
            {
                var d = Object();
                if (d != null) list.Add(d);
            }
        }

        public JwwData Object()
        {
            ushort wTag = Word();
            uint obTag = wTag == Mfc.BigObjectTag
                ? DWord()
                : ((uint)(wTag & Mfc.ClassTag) << 16) | (uint)(wTag & ~Mfc.ClassTag);

            if ((obTag & Mfc.BigClassTag) == 0)
            {
                // 引用已读过的对象（0 = null）
                if (obTag >= _loaded.Count) throw new InvalidDataException("jww: 对象索引不正确。");
                return _loaded[(int)obTag] as JwwData;
            }

            string className;
            if (wTag == Mfc.NewClassTag)
            {
                Word(); // schema：Jw_cad 的类是 VERSIONABLE_SCHEMA，任何值都接受
                int nameLen = Word();
                className = Encoding.ASCII.GetString(Bytes(nameLen));
                _loaded.Add(className);
            }
            else
            {
                uint idx = obTag & ~Mfc.BigClassTag;
                if (idx == 0 || idx >= _loaded.Count || !(_loaded[(int)idx] is string name))
                    throw new InvalidDataException("jww: 类索引不正确。");
                className = name;
            }

            var ob = JwwData.Create(className);
            _loaded.Add(ob); // 先登记再读内容（与 MFC 相同，保证嵌套列表里的编号一致）
            ob.Read(this);
            return ob;
        }
    }

    internal sealed class MfcWriter
    {
        private readonly BinaryWriter _bw;
        private readonly Dictionary<string, uint> _classIndex = new Dictionary<string, uint>();
        private uint _mapCount = 1;

        /// <summary>true：字符串写成 UTF-16（旧 JwwHelper x64 版的行为）；false：写成 ANSI（Jw_cad 自身的写法）。</summary>
        public bool UnicodeStrings = true;
        public Encoding AnsiEncoding = Mfc.ShiftJis;
        public const ushort Schema = 700;

        public MfcWriter(Stream s) { _bw = new BinaryWriter(s); }

        public void Byte(byte v) => _bw.Write(v);
        public void Word(ushort v) => _bw.Write(v);
        public void DWord(uint v) => _bw.Write(v);
        public void Int(int v) => _bw.Write(v);
        public void Int64(long v) => _bw.Write(v);
        public void Double(double v) => _bw.Write(v);
        public void Bytes(byte[] v) => _bw.Write(v);
        public void Flush() => _bw.Flush();

        public void String(string s)
        {
            s ??= "";
            byte[] data;
            long len;
            if (UnicodeStrings)
            {
                Byte(0xFF);
                Word(0xFFFE);
                data = Encoding.Unicode.GetBytes(s);
                len = s.Length;
            }
            else
            {
                data = AnsiEncoding.GetBytes(s);
                len = data.Length;
            }

            if (len < 255) Byte((byte)len);
            else if (len < 0xFFFE) { Byte(0xFF); Word((ushort)len); }
            else { Byte(0xFF); Word(0xFFFF); DWord((uint)len); }
            Bytes(data);
        }

        public void Count(int count)
        {
            if (count < 0xFFFF) Word((ushort)count);
            else { Word(0xFFFF); DWord((uint)count); }
        }

        public void ObjectList(List<JwwData> list)
        {
            Count(list.Count);
            foreach (var d in list) Object(d);
        }

        public void Object(JwwData ob)
        {
            if (ob == null) { Word(Mfc.NullTag); return; }

            string name = ob.ClassName;
            if (_classIndex.TryGetValue(name, out uint idx))
            {
                if (idx < Mfc.BigObjectTag) Word((ushort)(Mfc.ClassTag | idx));
                else { Word(Mfc.BigObjectTag); DWord(Mfc.BigClassTag | idx); }
            }
            else
            {
                Word(Mfc.NewClassTag);
                Word(Schema);
                Word((ushort)name.Length);
                Bytes(Encoding.ASCII.GetBytes(name));
                _classIndex[name] = _mapCount++;
            }

            _mapCount++; // 对象自身也占一个编号
            ob.Write(this);
        }
    }
}
