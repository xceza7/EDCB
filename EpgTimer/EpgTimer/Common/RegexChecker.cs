using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace EpgTimer
{
    /// <summary>
    /// 番組検索の正規表現の誤りを、検索の前に探す。
    /// EpgTimerSrv は、誤りがあっても知らせず、どの番組にも一致しないものとして扱うため。
    /// 使える書き方は、EpgTimerSrv の正規表現(EpgDBManager.cpp の EscapeLooseRegex と、srell.hpp)に合わせる。
    /// .NET の Regex とは使える書き方が違うので、Regex で試すだけでは分からない。
    /// </summary>
    public static class RegexChecker
    {
        static readonly Regex rgxRepeat = new Regex(@"\G\{([0-9]+)(?:(,)([0-9]*))?\}");
        static readonly Regex rgxGroup = new Regex(@"\G\((?:\?(?:(?<look><?[=!])|<(?<name>[^>\\]+)>|(?<flags>[ims-]*)(?<end>[:)])))?");
        static readonly Regex rgxReference = new Regex(@"\G(?:([1-9][0-9]*)|k<([^>\\]+)>|([AbBzZ]))");
        static readonly Regex rgxHex = new Regex(@"\G(?:x([0-9A-Fa-f]{2})|u([0-9A-Fa-f]{4}))");
        static readonly Regex rgxBrace = new Regex(@"\Gu\{0*(?:([0-9]{1,6})|(?<hex>[0-9A-Fa-f]{1,6}))\}");
        // サーバーは、番組の側の文字だけを、半角の英数字・記号と全角のカナにそろえてから比べる(ConvertSearchText)
        static readonly Regex rgxUnmatchable = new Regex("[\uFF01\uFF03-\uFF06\uFF08-\uFF3B\uFF3D-\uFF5E\uFF61-\uFF9F\uFFE5\u2019\u201D]+");

        /// <summary>正規表現の誤り。無ければ null</summary>
        public static string Check(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) { return null; }

            var opened = new Stack<bool>();     // 閉じていない「(」。繰り返せない括弧(先読み・後読み)なら false
            var names = new HashSet<string>();
            var references = new List<string>();
            int groups = 0;
            bool canRepeat = false;             // 直前のものに「*」などを付けられるか
            int i = 0;
            while (i < pattern.Length)
            {
                char c = pattern[i];
                if (c == '\\')
                {
                    i++;
                    Match m = rgxReference.Match(pattern, i);
                    canRepeat = !m.Groups[3].Success;
                    if (m.Success)
                    {
                        if (canRepeat) { references.Add(m.Groups[1].Value + m.Groups[2].Value); }
                        i += m.Length;
                        continue;
                    }
                    int code;
                    string error = ReadEscape(pattern, ref i, false, out code);
                    if (error != null) { return error; }
                }
                else if (c == '[')
                {
                    i++;
                    string error = ReadClass(pattern, ref i);
                    if (error != null) { return error; }
                    canRepeat = true;
                }
                else if (c == '(')
                {
                    Match m = rgxGroup.Match(pattern, i);
                    string flags = m.Groups["flags"].Value;
                    string letters = flags.Replace("-", "");
                    bool isOption = m.Groups["end"].Value == ")";
                    if (m.Length == 1 && string.CompareOrdinal(pattern, i + 1, "?", 0, 1) == 0 ||
                        flags.Length - letters.Length > 1 || letters.Distinct().Count() < letters.Length ||
                        letters == "" && (flags != "" || isOption))
                    {
                        return "「" + pattern.Substring(i, Math.Min(3, pattern.Length - i)) + "」は使えません。";
                    }
                    if (isOption && i > 0) { return "「" + m.Value + "」は、先頭でだけ使えます。"; }
                    if (m.Length == 1 || m.Groups["name"].Success) { groups++; }
                    // 「|」で分けた、別々の側でなら、同じ名前を使える
                    if (m.Groups["name"].Success && !names.Add(m.Groups["name"].Value) && !pattern.Contains("|"))
                    {
                        return "「" + m.Value + "」の名前が、重複しています。";
                    }
                    if (!isOption) { opened.Push(!m.Groups["look"].Success); }
                    i += m.Length;
                    canRepeat = false;
                }
                else if (c == ')')
                {
                    if (opened.Count == 0) { return "「)」に対応する「(」がありません。"; }
                    canRepeat = opened.Pop();
                    i++;
                }
                else if (c == '|' || c == '^' || c == '$')
                {
                    canRepeat = false;
                    i++;
                }
                else
                {
                    // 回数の形になっていない「{」は、ただの文字とみなされる
                    Match m = rgxRepeat.Match(pattern, i);
                    if (!m.Success && c != '*' && c != '+' && c != '?')
                    {
                        i++;
                        canRepeat = true;
                        continue;
                    }
                    string repeat = m.Success ? m.Value : c.ToString();
                    if (!canRepeat) { return "「" + repeat + "」の前に、繰り返せるものがありません。"; }
                    int min = ParseCount(m.Groups[1].Value), max = m.Groups[3].Value == "" ? int.MaxValue : ParseCount(m.Groups[3].Value);
                    if (m.Success && (min == int.MaxValue || max < min)) { return "「" + repeat + "」は、回数の指定が正しくありません。"; }
                    i += repeat.Length;
                    if (string.CompareOrdinal(pattern, i, "?", 0, 1) == 0) { i++; }
                    canRepeat = false;
                }
            }
            if (opened.Count > 0) { return "「(」に対応する「)」がありません。"; }
            foreach (string r in references)
            {
                if (!(names.Contains(r) || Regex.IsMatch(r, "^[0-9]+$") && ParseCount(r) <= groups)) { return "「\\" + r + "」に対応する括弧がありません。"; }
            }
            return null;
        }

        static int ParseCount(string digits)
        {
            digits = digits.TrimStart('0');
            return digits == "" ? 0 : digits.Length > 9 ? int.MaxValue : int.Parse(digits);
        }

        /// <summary>「\」の次から読む。code は文字コードで、「\d」のように1文字に決まらないものは -1</summary>
        static string ReadEscape(string pattern, ref int i, bool inClass, out int code)
        {
            code = -1;
            if (i == pattern.Length) { return "最後の「\\」の後に、文字がありません。"; }
            char c = pattern[i];
            // 記号などの前の「\」は、無くても同じとみなされる
            if (!('0' <= c && c <= '9' || 'A' <= c && c <= 'Z' || 'a' <= c && c <= 'z'))
            {
                code = pattern[i++];
                return null;
            }

            Match m = rgxHex.Match(pattern, i);
            if (m.Success)
            {
                code = Convert.ToInt32(m.Groups[1].Value + m.Groups[2].Value, 16);
                i += m.Length;
                return null;
            }
            // サーバーでは、「[ ]」の外の「{」は、回数の形でなければ文字に変わるので、「\u{30a2}」は「[ ]」の中でだけ使える
            m = rgxBrace.Match(pattern, i);
            if (m.Success && (inClass || m.Groups[1].Success))
            {
                i += m.Length;
                code = Convert.ToInt32(m.Groups[1].Value + m.Groups["hex"].Value, 16);
                return code <= 0x10FFFF ? null : "「\\" + m.Value + "」に当たる文字がありません。";
            }

            i++;
            if ("dDsSwW".IndexOf(c) >= 0) { return null; }
            int control = (inClass ? "btnvfr" : " tnvfr").IndexOf(c);
            if (control >= 0)
            {
                code = 8 + control;
                return null;
            }
            char next = i < pattern.Length ? pattern[i] : ' ';
            if (c == '0' && !('0' <= next && next <= '9'))
            {
                code = 0;
                return null;
            }
            if (c == 'c' && ('A' <= next && next <= 'Z' || 'a' <= next && next <= 'z'))
            {
                code = next & 0x1F;
                i++;
                return null;
            }
            return "「\\" + c + "」の使い方が正しくないか、使えない書き方です。";
        }

        /// <summary>「[」の次から、対応する「]」まで読む</summary>
        static string ReadClass(string pattern, ref int i)
        {
            if (string.CompareOrdinal(pattern, i, "^", 0, 1) == 0) { i++; }
            // 先頭の「]」は、閉じる記号ではなく文字とみなされる
            for (bool isFirst = true; i < pattern.Length; isFirst = false)
            {
                if (pattern[i] == ']' && !isFirst)
                {
                    i++;
                    return null;
                }
                int start = i;
                int from, to;
                string error = ReadClassChar(pattern, ref i, out from);
                if (error != null) { return error; }
                if (from < 0 || i + 1 >= pattern.Length || pattern[i] != '-' || pattern[i + 1] == ']') { continue; }
                i++;
                error = ReadClassChar(pattern, ref i, out to);
                if (error != null) { return error; }
                if (to < from && 0xD800 <= from && from <= 0xDFFF) { return "「[ ]」の中の範囲には、絵文字などを使えません。"; }
                if (to < from) { return "「" + pattern.Substring(start, i - start) + "」は、範囲の指定が正しくありません。"; }
            }
            return "「[」に対応する「]」がありません。";
        }

        static string ReadClassChar(string pattern, ref int i, out int code)
        {
            if (pattern[i] == '\\')
            {
                i++;
                return ReadEscape(pattern, ref i, true, out code);
            }
            code = pattern[i++];
            return null;
        }

        /// <summary>正規表現にあっても、番組名などとは決して一致しない文字(全角の英数字・記号と、半角カナ)。無ければ null</summary>
        public static string FindUnmatchable(string pattern)
        {
            Match m = rgxUnmatchable.Match(pattern ?? "");
            return m.Success ? m.Value : null;
        }

        /// <summary>検索条件のキーワードの問題を、利用者に見せる文にする。問題が無ければ null</summary>
        public static string CheckKeywords(string andKey, string notKey, bool isRegex, string andName = "検索キーワード", string notName = "NOTキーワード")
        {
            string text = string.Join("\r\n",
                CheckKeyword(andName, "どの番組にも一致しません", andKey, isRegex).Concat(CheckKeyword(notName, "番組を除外できません", notKey, isRegex)));
            return text == "" ? null : text;
        }

        static IEnumerable<string> CheckKeyword(string name, string effect, string key, bool isRegex)
        {
            // 正規表現モードでは全体が1つの正規表現。そうでなければ、「::title:」などを付けた語だけが正規表現
            IEnumerable<string> patterns = isRegex ? new[] { key ?? "" } :
                (key ?? "").Split(' ', '　').Where(s => Regex.IsMatch(s, "^::(?:title|event|genre|video|audio):")).Select(s => s.Substring(8));
            foreach (string pattern in patterns)
            {
                string error = Check(pattern);
                string unmatchable = FindUnmatchable(pattern);
                if (error != null)
                {
                    yield return name + "の正規表現に誤りがあるため、" + effect + "。" + error;
                }
                else if (unmatchable != null)
                {
                    yield return name + "の「" + unmatchable + "」は、番組情報と一致しません。正規表現では、英数字と記号は半角、カナは全角で書いてください。";
                }
            }
        }
    }
}
