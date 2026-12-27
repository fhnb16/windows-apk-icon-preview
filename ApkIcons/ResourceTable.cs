using System;
using System.Collections.Generic;
using System.Linq;

namespace ApkIcons
{
    /// <summary>Чтение resources.arsc: по id ресурса отдаёт его значения для всех конфигураций.</summary>
    sealed class ResourceTable
    {
        public struct Candidate
        {
            public ResValue Value;
            public int Density, Sdk;
            public string Language;
            public bool Night;
        }

        readonly byte[] _b;
        readonly StringPool _strings;
        // (package << 8 | type) -> смещения чанков ResTable_type
        readonly Dictionary<uint, List<int>> _types = new Dictionary<uint, List<int>>();

        public ResourceTable(byte[] b)
        {
            _b = b;
            foreach (var chunk in Chunks(U16(2), b.Length))
            {
                if (U16(chunk) == 0x0001 && _strings == null) _strings = new StringPool(b, chunk);
                if (U16(chunk) != 0x0200) continue;

                uint package = U32(chunk + 8);
                foreach (var c in Chunks(chunk + U16(chunk + 2), chunk + (int)U32(chunk + 4)))
                {
                    if (U16(c) != 0x0201) continue;
                    uint key = package << 8 | b[c + 8];
                    if (!_types.TryGetValue(key, out var list)) _types[key] = list = new List<int>();
                    list.Add(c);
                }
            }
        }

        public IEnumerable<Candidate> Find(uint id)
        {
            if (!_types.TryGetValue(id >> 16, out var chunks)) yield break;
            foreach (int c in chunks)
            {
                int entry = FindEntry(c, (int)(id & 0xffff));
                if (entry < 0) continue;

                int flags = U16(entry + 2);
                ResValue v;
                if ((flags & 8) != 0)           // компактная запись (Android 14+)
                {
                    v = new ResValue { Type = (byte)(flags >> 8), Data = U32(entry + 4) };
                }
                else
                {
                    if ((flags & 1) != 0) continue;     // стили, массивы и т.п.
                    int p = entry + U16(entry);
                    v = new ResValue { Type = _b[p + 3], Data = U32(p + 4) };
                }
                if (v.Type == ResValue.String) v.Text = _strings[v.Data];

                int cfg = c + 20, cfgSize = (int)U32(cfg);
                string language = _b[cfg + 8] == 0 ? "" : new string(new[] { (char)_b[cfg + 8], (char)_b[cfg + 9] });
                yield return new Candidate
                {
                    Value = v,
                    Language = language == "in" ? "id" : language,      // Android хранит индонезийский под старым кодом
                    Density = U16(cfg + 14),
                    Sdk = U16(cfg + 24),
                    Night = cfgSize > 29 && (_b[cfg + 29] & 0x30) == 0x20
                };
            }
        }

        /// <summary>Строка на нужном языке, с раскрытием ссылок.</summary>
        public string FindString(ResValue v, string language)
        {
            for (int i = 0; i < 10 && v.IsReference; i++)
            {
                var all = Find(v.Data).OrderBy(c => c.Language == language ? 0 : c.Language == "" ? 1 : 2).ToList();
                if (all.Count == 0) return null;
                v = all[0].Value;
            }
            return v.Type == ResValue.String ? v.Text : null;
        }

        int FindEntry(int chunk, int index)
        {
            int flags = _b[chunk + 9], count = (int)U32(chunk + 12);
            int offsets = chunk + U16(chunk + 2), entries = chunk + (int)U32(chunk + 16);

            if ((flags & 1) != 0)               // разреженная таблица: пары (индекс, смещение / 4)
            {
                for (int i = 0; i < count; i++)
                    if (U16(offsets + i * 4) == index) return entries + U16(offsets + i * 4 + 2) * 4;
                return -1;
            }
            if (index >= count) return -1;
            if ((flags & 2) != 0)               // 16-битные смещения
            {
                int o = U16(offsets + index * 2);
                return o == 0xffff ? -1 : entries + o * 4;
            }
            uint offset = U32(offsets + index * 4);
            return offset == 0xffffffff ? -1 : entries + (int)offset;
        }

        IEnumerable<int> Chunks(int from, int to)
        {
            for (int p = from; p + 8 <= to;)
            {
                yield return p;
                int size = (int)U32(p + 4);
                if (size < 8) yield break;
                p += size;
            }
        }

        int U16(int p) => BitConverter.ToUInt16(_b, p);
        uint U32(int p) => BitConverter.ToUInt32(_b, p);
    }
}
