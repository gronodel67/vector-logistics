using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace VectorLogistics.Runtime
{
    internal sealed class EmojiText : ITextPreprocessor
    {
        private static EmojiText instance;
        private static TMP_FontAsset fallback;
        private readonly Dictionary<char, KeyValuePair<string, string>[]> sequences;

        private EmojiText(Dictionary<string, string> mapping)
        {
            sequences = mapping.GroupBy(pair => pair.Key[0]).ToDictionary(group => group.Key,
                group => group.OrderByDescending(pair => pair.Key.Length).ToArray());
        }

        internal static ITextPreprocessor Configure(TMP_FontAsset font)
        {
            if (fallback == null)
            {
                var source = Resources.Load<Font>("VectorEmoji");
                var data = Resources.Load<TextAsset>("VectorEmojiSequences");
                if (source == null || data == null) return null;
                fallback = TMP_FontAsset.CreateFontAsset(source, 64, 6, GlyphRenderMode.SDFAA, 1024, 1024,
                    AtlasPopulationMode.Dynamic, true);
                fallback.name = "Vector Emoji Fallback";
                instance = new EmojiText(JsonConvert.DeserializeObject<Dictionary<string, string>>(data.text));
            }
            if (font != null)
            {
                if (font.fallbackFontAssetTable == null) font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                if (!font.fallbackFontAssetTable.Contains(fallback)) font.fallbackFontAssetTable.Add(fallback);
            }
            return instance;
        }

        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder output = null;
            int keep = 0;
            for (int start = 0; start < text.Length; start++)
            {
                if (text[start] == '\ufe0f')
                {
                    if (output == null) output = new StringBuilder(text.Length);
                    output.Append(text, keep, start - keep);
                    keep = start + 1;
                    continue;
                }
                if (!sequences.TryGetValue(text[start], out var candidates)) continue;
                foreach (var candidate in candidates)
                {
                    int end = Match(text, start, candidate.Key);
                    if (end < 0) continue;
                    if (output == null) output = new StringBuilder(text.Length);
                    output.Append(text, keep, start - keep).Append(candidate.Value);
                    keep = end;
                    start = end - 1;
                    break;
                }
            }
            return output == null ? text : output.Append(text, keep, text.Length - keep).ToString();
        }

        private static int Match(string text, int start, string sequence)
        {
            int cursor = start;
            foreach (char part in sequence)
            {
                if (cursor >= text.Length || text[cursor++] != part) return -1;
                if (cursor < text.Length && text[cursor] == '\ufe0f') cursor++;
            }
            return cursor;
        }
    }
}
