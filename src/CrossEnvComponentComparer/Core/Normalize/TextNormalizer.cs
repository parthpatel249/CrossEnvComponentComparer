using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CrossEnvComponentComparer.Core.Normalize
{
    public static class TextNormalizer
    {
        private static readonly Regex WhitespaceRun = new Regex(@"\s+", RegexOptions.Compiled);

        public static string NormalizeNewlines(string text)
        {
            return (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        }

        /// <summary>Line endings normalized and trailing whitespace on each line removed; no trailing blank lines.</summary>
        public static string Tidy(string text)
        {
            var lines = NormalizeNewlines(StripBom(text)).Split('\n').Select(l => l.TrimEnd());
            return string.Join("\n", lines).TrimEnd('\n');
        }

        /// <summary>One line → its whitespace-insensitive key (trimmed, runs collapsed).</summary>
        public static string WhitespaceKey(string line)
        {
            return WhitespaceRun.Replace((line ?? string.Empty).Trim(), " ");
        }

        /// <summary>Whole text with whitespace-only differences removed (blank lines dropped).</summary>
        public static string CollapseWhitespace(string text)
        {
            var lines = NormalizeNewlines(StripBom(text)).Split('\n').Select(WhitespaceKey).Where(l => l.Length > 0);
            return string.Join("\n", lines);
        }

        public static string StripBom(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.TrimStart('﻿');
        }

        /// <summary>Decodes web resource content (base64) into text, honouring BOMs; falls back to UTF-8.</summary>
        public static string DecodeBase64Text(string base64)
        {
            if (string.IsNullOrEmpty(base64))
            {
                return string.Empty;
            }

            var bytes = Convert.FromBase64String(base64);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            return StripBom(new UTF8Encoding(false).GetString(bytes));
        }
    }
}
