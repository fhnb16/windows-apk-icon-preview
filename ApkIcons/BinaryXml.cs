using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ApkIcons
{
    /// <summary>Типизированное значение ресурса Android (Res_value).</summary>
    struct ResValue
    {
        public const byte Reference = 1, Attribute = 2, String = 3, Float = 4, Dimension = 5, Fraction = 6, DynamicReference = 7;

        public byte Type;
        public uint Data;
        public string Text;

        public bool IsReference => Type == Reference || Type == DynamicReference;
        public bool IsColor => Type >= 0x1c && Type <= 0x1f;

        public float ToFloat()
        {
            switch (Type)
            {
                case Float:
                    return BitConverter.ToSingle(BitConverter.GetBytes(Data), 0);
                case Dimension:
                case Fraction:
                    int[] shift = { 0, 7, 15, 23 };
                    return ((int)Data >> 8) / (float)(1L << shift[(Data >> 4) & 3]);
                case String:
                    return float.Parse(Text, CultureInfo.InvariantCulture);
                default:
                    return (int)Data;
            }
        }
    }

    /// <summary>Пул строк, общий для бинарного XML и resources.arsc.</summary>
    sealed class StringPool
    {
        readonly byte[] _b;
        readonly int _start, _count, _strings;
        readonly bool _utf8;

        public StringPool(byte[] b, int start)
        {
            _b = b;
            _start = start;
            _count = BitConverter.ToInt32(b, start + 8);
            _utf8 = (BitConverter.ToInt32(b, start + 16) & 0x100) != 0;
            _strings = start + BitConverter.ToInt32(b, start + 20);
        }

        public string this[uint index]
        {
            get
            {
                if (index >= _count) return null;
                int p = _strings + BitConverter.ToInt32(_b, _start + BitConverter.ToUInt16(_b, _start + 2) + (int)index * 4);
                if (_utf8)
                {
                    Length8(ref p);                 // длина в символах UTF-16, не нужна
                    int bytes = Length8(ref p);
                    return Encoding.UTF8.GetString(_b, p, bytes);
                }
                int chars = BitConverter.ToUInt16(_b, p);
                p += 2;
                if ((chars & 0x8000) != 0)
                {
                    chars = ((chars & 0x7fff) << 16) | BitConverter.ToUInt16(_b, p);
                    p += 2;
                }
                return Encoding.Unicode.GetString(_b, p, chars * 2);
            }
        }

        int Length8(ref int p)
        {
            int n = _b[p++];
            return (n & 0x80) != 0 ? ((n & 0x7f) << 8) | _b[p++] : n;
        }
    }

    /// <summary>Элемент скомпилированного (бинарного) XML.</summary>
    sealed class XmlNode
    {
        public string Name;
        public readonly Dictionary<string, ResValue> Attributes = new Dictionary<string, ResValue>();
        public readonly List<XmlNode> Children = new List<XmlNode>();

        // Обфускаторы часто вырезают имена атрибутов, но числовые id остаются.
        static readonly Dictionary<uint, string> KnownAttributes = (
            "0001 label 0002 icon 0003 name 0119 src 0121 tint 0155 height 0159 width 0199 drawable 019a shape " +
            "019d startColor 019e endColor 01a0 angle 01a1 type 01a2 centerX 01a3 centerY 01a4 gradientRadius 01a5 color " +
            "01a8 radius 01ad left 01ae top 01af right 01b0 bottom 01b5 pivotX 01b6 pivotY 01b7 insetLeft 01b8 insetRight " +
            "01b9 insetTop 01ba insetBottom 020b centerColor 021b versionCode 021c versionName 031f alpha 0324 scaleX " +
            "0325 scaleY 0326 rotation 0402 viewportWidth 0403 viewportHeight 0404 fillColor 0405 pathData 0406 strokeColor " +
            "0407 strokeWidth 040b strokeLineCap 040c strokeLineJoin 045a translateX 045b translateY 04b5 inset " +
            "04cb strokeAlpha 04cc fillAlpha 0510 startX 0511 startY 0512 endX 0513 endY 0514 offset 051e fillType 052c roundIcon")
            .Split(' ').Select((s, i) => new { s, i }).GroupBy(x => x.i / 2, x => x.s)
            .ToDictionary(g => 0x01010000u | Convert.ToUInt32(g.First(), 16), g => g.Last());

        public bool Has(string name) => Attributes.ContainsKey(name);

        public float Number(string name, float fallback) =>
            Attributes.TryGetValue(name, out var v) ? v.ToFloat() : fallback;

        public XmlNode Child(string name) => Children.FirstOrDefault(c => c.Name == name);

        public static XmlNode Parse(byte[] b)
        {
            if (b.Length < 8 || BitConverter.ToUInt16(b, 0) != 3) throw new InvalidDataException("Не бинарный XML");

            StringPool strings = null;
            var ids = new uint[0];
            XmlNode root = null;
            var stack = new Stack<XmlNode>();

            for (int p = BitConverter.ToUInt16(b, 2); p + 8 <= b.Length;)
            {
                int type = BitConverter.ToUInt16(b, p), header = BitConverter.ToUInt16(b, p + 2), size = BitConverter.ToInt32(b, p + 4);
                if (size < 8) break;

                if (type == 0x0001 && strings == null)
                {
                    strings = new StringPool(b, p);
                }
                else if (type == 0x0180)
                {
                    ids = new uint[(size - header) / 4];
                    Buffer.BlockCopy(b, p + header, ids, 0, ids.Length * 4);
                }
                else if (type == 0x0102)
                {
                    int e = p + header;
                    var node = new XmlNode { Name = strings[BitConverter.ToUInt32(b, e + 4)] };
                    int a = e + BitConverter.ToUInt16(b, e + 8);
                    int step = BitConverter.ToUInt16(b, e + 10), count = BitConverter.ToUInt16(b, e + 12);
                    for (int i = 0; i < count; i++, a += step)
                    {
                        uint nameIndex = BitConverter.ToUInt32(b, a + 4);
                        string name = strings[nameIndex];
                        if (nameIndex < ids.Length && KnownAttributes.TryGetValue(ids[nameIndex], out var known)) name = known;

                        var v = new ResValue { Type = b[a + 15], Data = BitConverter.ToUInt32(b, a + 16) };
                        if (v.Type == ResValue.String) v.Text = strings[v.Data];
                        if (!string.IsNullOrEmpty(name)) node.Attributes[name] = v;
                    }
                    if (stack.Count > 0) stack.Peek().Children.Add(node);
                    else if (root == null) root = node;
                    stack.Push(node);
                }
                else if (type == 0x0103 && stack.Count > 0)
                {
                    stack.Pop();
                }
                p += size;
            }
            return root ?? throw new InvalidDataException("Пустой XML");
        }
    }
}
