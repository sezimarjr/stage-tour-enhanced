using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StageTourEnhanced.Charts
{
    /// Rock Band's .dta script format: nested ( ) lists of symbols, "strings" and numbers.
    /// Kept to plain C# so the launcher can use it too.
    public sealed class DtaNode
    {
        public readonly List<object> Items = new List<object>(); // string atoms or DtaNode children

        public string Atom(int i) { return i < Items.Count ? Items[i] as string : null; }
        public string Key { get { return Atom(0); } }

        /// The first child list whose first item is key, e.g. Find("song") for ('song' ...).
        public DtaNode Find(string key)
        {
            foreach (var o in Items)
            {
                var n = o as DtaNode;
                if (n != null && string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase)) return n;
            }
            return null;
        }

        /// The value after the key: ('name' "Foo") gives "Foo".
        public string Value(string key)
        {
            var n = Find(key);
            return n == null ? null : n.Atom(1);
        }

        public int Int(string key, int fallback)
        {
            double d;
            var v = Value(key);
            return v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (int)d : fallback;
        }

        /// Every number in the node after the key, looking into one level of nested list:
        /// both ('pans' (-1 1 0)) and ('crowd_channels' 6 7) work.
        public List<double> Numbers(string key)
        {
            var n = Find(key);
            return n == null ? new List<double>() : n.Numbers();
        }

        /// The numbers in this node after its key (and in its nested lists, one level down).
        public List<double> Numbers()
        {
            var list = new List<double>();
            for (int i = 1; i < Items.Count; i++)
            {
                var sub = Items[i] as DtaNode;
                if (sub != null) { foreach (var o in sub.Items) AddNumber(list, o as string); }
                else AddNumber(list, Items[i] as string);
            }
            return list;
        }

        private static void AddNumber(List<double> list, string s)
        {
            double d;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) list.Add(d);
        }

        public static DtaNode Parse(byte[] bytes)
        {
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.GetEncoding(28591).GetString(bytes); } // Latin-1
            return Parse(text);
        }

        public static DtaNode Parse(string text)
        {
            var root = new DtaNode();
            var stack = new Stack<DtaNode>();
            stack.Push(root);
            int i = 0, n = text.Length;
            while (i < n)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == '﻿') { i++; continue; }
                if (c == ';') { while (i < n && text[i] != '\n') i++; continue; }
                if (c == '#') { while (i < n && text[i] != '\n') i++; continue; } // #ifdef / #endif / #include lines
                if (c == '/' && i + 1 < n && text[i + 1] == '*')
                {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? n : end + 2; continue;
                }
                if (c == '(' || c == '{' || c == '[')
                {
                    var child = new DtaNode();
                    stack.Peek().Items.Add(child);
                    stack.Push(child);
                    i++; continue;
                }
                if (c == ')' || c == '}' || c == ']')
                {
                    if (stack.Count > 1) stack.Pop();
                    i++; continue;
                }
                if (c == '"' || c == '\'')
                {
                    int end = text.IndexOf(c, i + 1);
                    if (end < 0) end = n;
                    var s = text.Substring(i + 1, end - i - 1);
                    if (c == '"') s = s.Replace("\\q", "\"").Replace("\\n", "\n");
                    stack.Peek().Items.Add(s);
                    i = end + 1; continue;
                }
                int start = i;
                while (i < n && !char.IsWhiteSpace(text[i]) && "()[]{};\"'".IndexOf(text[i]) < 0) i++;
                if (i == start) { i++; continue; }
                stack.Peek().Items.Add(text.Substring(start, i - start));
            }
            return root;
        }
    }
}
