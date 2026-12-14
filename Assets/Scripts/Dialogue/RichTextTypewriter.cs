using System;
using System.Collections.Generic;
using System.Text;

namespace Combat.Dialogue
{
    /// <summary>
    /// Разбирает строку с Unity RichText-тегами (&lt;color&gt;, &lt;b&gt;, &lt;i&gt;, &lt;size&gt;)
    /// в пошаговые кадры для эффекта печатной машинки без мерцания незакрытых тегов.
    /// </summary>
    public static class RichTextTypewriter
    {
        public readonly struct Frame
        {
            public readonly string Text;
            public readonly char Character;

            public Frame(string text, char character)
            {
                Text = text;
                Character = character;
            }
        }

        public static List<Frame> BuildFrames(string fullText)
        {
            var frames = new List<Frame>();
            if (string.IsNullOrEmpty(fullText)) return frames;

            var openTags = new Stack<string>();
            var visibleBuffer = new StringBuilder(fullText.Length);
            var resultBuilder = new StringBuilder(fullText.Length + 32);

            int i = 0;
            while (i < fullText.Length)
            {
                if (fullText[i] == '<')
                {
                    int closeIdx = fullText.IndexOf('>', i + 1);
                    if (closeIdx > i && TryParseRichTag(fullText.Substring(i, closeIdx - i + 1), out string closingTag, out bool isClosing))
                    {
                        string rawTag = fullText.Substring(i, closeIdx - i + 1);
                        visibleBuffer.Append(rawTag);

                        if (isClosing)
                        {
                            if (openTags.Count > 0) openTags.Pop();
                        }
                        else if (!string.IsNullOrEmpty(closingTag))
                        {
                            openTags.Push(closingTag);
                        }

                        i = closeIdx + 1;
                        continue;
                    }
                }

                char ch = fullText[i];
                visibleBuffer.Append(ch);
                i++;

                resultBuilder.Clear();
                resultBuilder.Append(visibleBuffer);
                foreach (var close in openTags)
                {
                    resultBuilder.Append(close);
                }

                frames.Add(new Frame(resultBuilder.ToString(), ch));
            }

            return frames;
        }

        private static bool TryParseRichTag(string tag, out string closingTag, out bool isClosing)
        {
            closingTag = null;
            isClosing = false;

            if (string.IsNullOrEmpty(tag) || tag.Length < 3) return false;
            string inner = tag.Substring(1, tag.Length - 2).Trim();

            if (inner.StartsWith("/", StringComparison.Ordinal))
            {
                string name = inner.Substring(1).Trim().ToLowerInvariant();
                if (name == "b" || name == "i" || name == "color" || name == "size" || name == "material")
                {
                    isClosing = true;
                    return true;
                }
                return false;
            }

            string lower = inner.ToLowerInvariant();
            if (lower == "b") { closingTag = "</b>"; return true; }
            if (lower == "i") { closingTag = "</i>"; return true; }
            if (lower.StartsWith("color=", StringComparison.Ordinal)) { closingTag = "</color>"; return true; }
            if (lower.StartsWith("size=", StringComparison.Ordinal)) { closingTag = "</size>"; return true; }
            if (lower.StartsWith("material=", StringComparison.Ordinal)) { closingTag = "</material>"; return true; }

            return false;
        }
    }
}
