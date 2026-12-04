using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace QiaoZi
{
    internal enum PracticeLanguage { Chinese, English, Japanese, Korean }

    internal static class Languages
    {
        public static readonly string[] Names = { "简体中文", "English", "日本語", "한국어" };
        private static readonly string[] Codes = { "zh", "en", "ja", "ko" };

        public static string Code(PracticeLanguage language) { return Codes[(int)language]; }

        public static PracticeLanguage ForArticle(Article article)
        {
            int index = Array.IndexOf(Codes, article.Language);
            if (index >= 0)
                return (PracticeLanguage)index;

            bool han = false;
            foreach (char character in article.Body)
            {
                if (KoreanKeys.IsHangul(character))
                    return PracticeLanguage.Korean;
                if (JapaneseReading.IsKana(character))
                    return PracticeLanguage.Japanese;
                han |= character >= '\u3400' && character <= '\u9fff';
            }
            return han ? PracticeLanguage.Chinese : PracticeLanguage.English;
        }

        public static string CompositionKeys(string composition, PracticeLanguage language)
        {
            if (String.IsNullOrEmpty(composition))
                return "";
            if (language == PracticeLanguage.Japanese)
                return JapaneseReading.Romaji(composition, true);
            if (language == PracticeLanguage.Korean)
            {
                var keys = new StringBuilder();
                foreach (char character in composition)
                    keys.Append(KoreanKeys.ForCharacter(character) ?? character.ToString());
                return keys.ToString();
            }
            return composition.ToLowerInvariant();
        }
    }

    internal static class KoreanKeys
    {
        private static readonly string[] Initial =
            { "r", "R", "s", "e", "E", "f", "a", "q", "Q", "t", "T", "d", "w", "W", "c", "z", "x", "v", "g" };
        private static readonly string[] Vowel =
            { "k", "o", "i", "O", "j", "p", "u", "P", "h", "hk", "ho", "hl", "y", "n", "nj", "np", "nl", "b", "m", "ml", "l" };
        private static readonly string[] Final =
            { "", "r", "R", "rt", "s", "sw", "sg", "e", "f", "fr", "fa", "fq", "ft", "fx", "fv", "fg",
                "a", "q", "qt", "t", "T", "d", "w", "c", "z", "x", "v", "g" };
        private static readonly string[] CompatConsonant =
            { "r", "R", "rt", "s", "sw", "sg", "e", "E", "f", "fr", "fa", "fq", "ft", "fx", "fv", "fg",
                "a", "q", "Q", "qt", "t", "T", "d", "w", "W", "c", "z", "x", "v", "g" };

        public static bool IsHangul(char value)
        {
            return (value >= '\uAC00' && value <= '\uD7A3') ||
                (value >= '\u1100' && value <= '\u11FF') || (value >= '\u3131' && value <= '\u318E');
        }

        public static string ForCharacter(char value)
        {
            int syllable = value - '\uAC00';
            if (syllable >= 0 && syllable < 11172)
                return Initial[syllable / 588] + Vowel[syllable / 28 % 21] + Final[syllable % 28];
            if (value >= '\u3131' && value <= '\u314E')
                return CompatConsonant[value - '\u3131'];
            if (value >= '\u314F' && value <= '\u3163')
                return Vowel[value - '\u314F'];
            if (value >= '\u1100' && value <= '\u1112')
                return Initial[value - '\u1100'];
            if (value >= '\u1161' && value <= '\u1175')
                return Vowel[value - '\u1161'];
            if (value >= '\u11A8' && value <= '\u11C2')
                return Final[value - '\u11A7'];
            return null;
        }
    }

    internal struct ReadingSpan
    {
        public readonly int Start;
        public readonly int Length;
        public readonly string Text;

        public ReadingSpan(int start, int length, string text)
        {
            Start = start;
            Length = length;
            Text = text;
        }
    }

    internal static class KoreanReading
    {
        private enum Onset { G, Kk, N, D, Tt, R, M, B, Pp, S, Ss, Silent, J, Jj, Ch, K, T, P, H }
        private enum Coda { None, G, Kk, Gs, N, Nj, Nh, D, L, Lg, Lm, Lb, Ls, Lt, Lp, Lh, M, B, Bs, S, Ss, Ng, J, Ch, K, T, P, H }

        private struct Syllable
        {
            public Onset First;
            public int Vowel;
            public Coda Last;
            public bool Lateral;
        }

        private static readonly string[] OnsetLetters =
            { "g", "kk", "n", "d", "tt", "r", "m", "b", "pp", "s", "ss", "", "j", "jj", "ch", "k", "t", "p", "h" };
        private static readonly string[] VowelLetters =
            { "a", "ae", "ya", "yae", "eo", "e", "yeo", "ye", "o", "wa", "wae", "oe", "yo", "u", "wo", "we", "wi", "yu", "eu", "ui", "i" };
        private static readonly Coda[] WordFinal =
        {
            Coda.None, Coda.K, Coda.K, Coda.K, Coda.N, Coda.N, Coda.N, Coda.T, Coda.L, Coda.K, Coda.M,
            Coda.L, Coda.L, Coda.L, Coda.P, Coda.L, Coda.M, Coda.P, Coda.P, Coda.T, Coda.T, Coda.Ng,
            Coda.T, Coda.T, Coda.K, Coda.T, Coda.P, Coda.T
        };
        private static readonly Onset[] Liaison =
        {
            Onset.Silent, Onset.G, Onset.Kk, Onset.S, Onset.N, Onset.J, Onset.N, Onset.D, Onset.R, Onset.G,
            Onset.M, Onset.B, Onset.S, Onset.T, Onset.P, Onset.R, Onset.M, Onset.B, Onset.S, Onset.S,
            Onset.Ss, Onset.Silent, Onset.J, Onset.Ch, Onset.K, Onset.T, Onset.P, Onset.Silent
        };

        public static string[] ForPassage(string[] characters)
        {
            var readings = new string[characters.Length];
            int start = 0;
            while (start < characters.Length)
            {
                if (!IsSyllable(characters[start]))
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < characters.Length && IsSyllable(characters[end]))
                    end++;
                var syllables = new Syllable[end - start];
                for (int i = start; i < end; i++)
                {
                    int value = characters[i][0] - '\uAC00';
                    syllables[i - start] = new Syllable
                    {
                        First = (Onset)(value / 588), Vowel = value / 28 % 21, Last = (Coda)(value % 28)
                    };
                }
                for (int i = 0; i + 1 < syllables.Length; i++)
                    Link(ref syllables[i], ref syllables[i + 1]);
                for (int i = 0; i < syllables.Length; i++)
                {
                    Syllable syllable = syllables[i];
                    string first = syllable.Lateral ? "l" : OnsetLetters[(int)syllable.First];
                    readings[start + i] = first + VowelLetters[syllable.Vowel] + Ending(WordFinal[(int)syllable.Last]);
                }
                start = end;
            }
            return readings;
        }

        private static bool IsSyllable(string character)
        {
            return character.Length == 1 && character[0] >= '\uAC00' && character[0] <= '\uD7A3';
        }

        private static void Link(ref Syllable left, ref Syllable right)
        {
            if (left.Last == Coda.None)
                return;

            if (right.First == Onset.Silent)
            {
                if (left.Last == Coda.Ng)
                    return;
                right.First = Liaison[(int)left.Last];
                if (right.Vowel == 20 && (left.Last == Coda.D || left.Last == Coda.T))
                    right.First = left.Last == Coda.D ? Onset.J : Onset.Ch;
                left.Last = RetainedCoda(left.Last);
                return;
            }

            if (left.Last == Coda.H || left.Last == Coda.Nh || left.Last == Coda.Lh)
            {
                if (right.First == Onset.G || right.First == Onset.D || right.First == Onset.J || right.First == Onset.S)
                {
                    if (right.First == Onset.G)
                        right.First = Onset.K;
                    else if (right.First == Onset.D)
                        right.First = Onset.T;
                    else if (right.First == Onset.J)
                        right.First = Onset.Ch;
                    left.Last = left.Last == Coda.Nh ? Coda.N : left.Last == Coda.Lh ? Coda.L : Coda.None;
                }
            }

            if (left.Last == Coda.D && right.First == Onset.H && right.Vowel == 20)
            {
                left.Last = Coda.None;
                right.First = Onset.Ch;
            }

            Coda ending = left.Last == Coda.Lg && right.First == Onset.G ? Coda.L : WordFinal[(int)left.Last];
            if ((ending == Coda.L && (right.First == Onset.R || right.First == Onset.N)) ||
                (ending == Coda.N && right.First == Onset.R))
            {
                ending = Coda.L;
                right.Lateral = true;
            }
            else
            {
                if (right.First == Onset.R)
                    right.First = Onset.N;
                if (right.First == Onset.N || right.First == Onset.M)
                {
                    if (ending == Coda.K)
                        ending = Coda.Ng;
                    else if (ending == Coda.P)
                        ending = Coda.M;
                    else if (ending == Coda.T)
                        ending = Coda.N;
                }
            }
            left.Last = ending;
        }

        private static Coda RetainedCoda(Coda ending)
        {
            switch (ending)
            {
                case Coda.Gs: return Coda.G;
                case Coda.Nj: return Coda.N;
                case Coda.Lg:
                case Coda.Lm:
                case Coda.Lb:
                case Coda.Ls:
                case Coda.Lt:
                case Coda.Lp: return Coda.L;
                case Coda.Bs: return Coda.B;
                default: return Coda.None;
            }
        }

        private static string Ending(Coda coda)
        {
            switch (coda)
            {
                case Coda.K: return "k";
                case Coda.T: return "t";
                case Coda.P: return "p";
                case Coda.N: return "n";
                case Coda.L: return "l";
                case Coda.M: return "m";
                case Coda.Ng: return "ng";
                default: return "";
            }
        }
    }

    internal static class JapaneseReading
    {
        private static readonly Lazy<Dictionary<string, string>> Dictionary =
            new Lazy<Dictionary<string, string>>(LoadDictionary);
        private static readonly Dictionary<string, string> Kana = CreateKanaTable();

        public static bool IsKana(char letter)
        {
            return (letter >= '\u3041' && letter <= '\u30FF') ||
                (letter >= '\uFF66' && letter <= '\uFF9F');
        }

        public static int Segment(string[] characters, int start, out string keys, out ReadingSpan[] ruby)
        {
            ruby = new ReadingSpan[0];
            string first = characters[start];
            char letter = first[0];
            if (letter >= '\u3400' && letter <= '\u9fff')
            {
                int longest = Math.Min(14, characters.Length - start);
                for (int length = longest; length > 0; length--)
                {
                    string reading;
                    if (Dictionary.Value.TryGetValue(String.Join("", characters, start, length), out reading))
                    {
                        keys = Romaji(reading, false);
                        ruby = AlignRuby(characters, start, length, ToHiragana(reading));
                        return length;
                    }
                }
                keys = null;
                return 1;
            }

            int count = 1;
            if (!IsKana(letter))
            {
                keys = null;
                return count;
            }

            string kana = ToHiragana(first);
            if (kana == "っ" && start + count < characters.Length && IsKana(characters[start + count][0]))
            {
                kana += ToHiragana(characters[start + count]);
                count++;
            }
            if (start + count < characters.Length && IsKana(characters[start + count][0]))
            {
                string next = ToHiragana(characters[start + count]);
                string last = kana.Substring(kana.Length - 1);
                if (Kana.ContainsKey(last + next))
                {
                    kana += next;
                    count++;
                }
            }
            keys = Romaji(kana, false);
            return count;
        }

        private static ReadingSpan[] AlignRuby(string[] characters, int start, int length, string reading)
        {
            var labels = new List<ReadingSpan>();
            int position = 0;
            int read = 0;
            while (position < length)
            {
                int kanjiStart = position;
                while (position < length && !IsKana(characters[start + position][0]))
                    position++;
                int kanji = position - kanjiStart;
                int kanaStart = position;
                while (position < length && IsKana(characters[start + position][0]))
                    position++;

                string anchor = ToHiragana(String.Join("", characters, start + kanaStart, position - kanaStart));
                int boundary = reading.Length;
                if (anchor.Length > 0)
                {
                    boundary = position == length && reading.EndsWith(anchor, StringComparison.Ordinal)
                        ? reading.Length - anchor.Length
                        : reading.IndexOf(anchor, Math.Min(reading.Length, read + (kanji > 0 ? 1 : 0)), StringComparison.Ordinal);
                }
                if (boundary < read || (kanji > 0 && boundary == read) || (kanji == 0 && boundary != read))
                    return new ReadingSpan[0];
                if (kanji > 0)
                    labels.Add(new ReadingSpan(kanjiStart, kanji, reading.Substring(read, boundary - read)));
                read = boundary + anchor.Length;
            }
            return read == reading.Length ? labels.ToArray() : new ReadingSpan[0];
        }

        public static string Romaji(string value, bool allowLatin)
        {
            string kana = ToHiragana(value);
            var keys = new StringBuilder();
            for (int i = 0; i < kana.Length; i++)
            {
                string unit = kana[i].ToString();
                string reading;
                if (kana[i] == 'っ')
                {
                    string next;
                    if (i + 1 < kana.Length && Kana.TryGetValue(kana[i + 1].ToString(), out next) &&
                        "aeioun".IndexOf(next[0]) < 0)
                        keys.Append(next[0]);
                    else
                        keys.Append("xtu");
                }
                else if (i + 1 < kana.Length && Kana.TryGetValue(kana.Substring(i, 2), out reading))
                {
                    keys.Append(reading);
                    i++;
                }
                else if (Kana.TryGetValue(unit, out reading))
                {
                    keys.Append(reading);
                }
                else if (allowLatin)
                    keys.Append(Char.ToLowerInvariant(kana[i]));
                else
                    return null;
            }
            return keys.ToString();
        }

        private static string ToHiragana(string text)
        {
            var result = new StringBuilder();
            foreach (char letter in text.Normalize(NormalizationForm.FormKC))
                result.Append(letter >= '\u30A1' && letter <= '\u30F6' ? (char)(letter - 0x60) : letter);
            return result.ToString();
        }

        private static Dictionary<string, string> CreateKanaTable()
        {
            const string singles = "あa いi うu えe おo かka きki くku けke こko さsa しshi すsu せse そso " +
                "たta ちchi つtsu てte とto なna にni ぬnu ねne のno はha ひhi ふfu へhe ほho " +
                "まma みmi むmu めme もmo やya ゆyu よyo らra りri るru れre ろro わwa をwo んnn " +
                "がga ぎgi ぐgu げge ごgo ざza じji ずzu ぜze ぞzo だda ぢdi づdu でde どdo " +
                "ばba びbi ぶbu べbe ぼbo ぱpa ぴpi ぷpu ぺpe ぽpo ゔvu " +
                "ぁxa ぃxi ぅxu ぇxe ぉxo ゃxya ゅxyu ょxyo ゎxwa ゐwi ゑwe ー-";
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string item in singles.Split(' '))
                table.Add(item.Substring(0, 1), item.Substring(1));

            const string stems = "きky ぎgy しsh じj ちch ぢdy にny ひhy びby ぴpy みmy りry";
            foreach (string item in stems.Split(' '))
            {
                string stem = item.Substring(0, 1);
                string roman = item.Substring(1);
                table.Add(stem + "ゃ", roman + "a");
                table.Add(stem + "ゅ", roman + "u");
                table.Add(stem + "ょ", roman + "o");
            }
            const string loans = "いぇye うぃwi うぇwe うぉwho しぇshe じぇje ちぇche てぃthi てゅthu でぃdhi でゅdhu " +
                "とぅtwu どぅdwu つぁtsa つぃtsi つぇtse つぉtso ふぁfa ふぃfi ふぇfe ふぉfo " +
                "ふゅfyu ゔぁva ゔぃvi ゔぇve ゔぉvo ゔゅvyu くぁkwa くぃkwi くぇkwe くぉkwo";
            foreach (string item in loans.Split(' '))
                table.Add(item.Substring(0, 2), item.Substring(2));
            return table;
        }

        private static Dictionary<string, string> LoadDictionary()
        {
            var readings = new Dictionary<string, string>(StringComparer.Ordinal);
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("JapaneseReadings.tsv.gz"))
            using (var unpacked = new GZipStream(resource, CompressionMode.Decompress))
            using (var reader = new StreamReader(unpacked, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int separator = line.IndexOf('\t');
                    readings.Add(line.Substring(0, separator), line.Substring(separator + 1));
                }
            }
            return readings;
        }
    }
}
