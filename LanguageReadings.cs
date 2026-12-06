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

        public static bool TryFromCode(string code, out PracticeLanguage language)
        {
            int index = String.IsNullOrWhiteSpace(code) ? -1 : Array.IndexOf(Codes, code.Trim().ToLowerInvariant());
            language = (PracticeLanguage)index;
            return index >= 0;
        }

        public static bool NeedsWordSpace(PracticeLanguage language, string previous, string next)
        {
            return (language == PracticeLanguage.Korean || language == PracticeLanguage.English) &&
                !Char.IsWhiteSpace(previous[previous.Length - 1]) && !Char.IsWhiteSpace(next[0]);
        }

        public static PracticeLanguage ForArticle(Article article)
        {
            PracticeLanguage language;
            if (TryFromCode(article.Language, out language))
                return language;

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

        public static bool IsWordSpace(string character)
        {
            return character != null && character.Length == 1 && Char.GetUnicodeCategory(character, 0) == UnicodeCategory.SpaceSeparator;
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
            Onset.Silent, Onset.G, Onset.Kk, Onset.Ss, Onset.N, Onset.J, Onset.N, Onset.D, Onset.R, Onset.G,
            Onset.M, Onset.B, Onset.Ss, Onset.T, Onset.P, Onset.R, Onset.M, Onset.B, Onset.Ss, Onset.S,
            Onset.Ss, Onset.Silent, Onset.J, Onset.Ch, Onset.K, Onset.T, Onset.P, Onset.Silent
        };

        public static string[] ForPassage(string[] characters, IList<int> captionEnds = null)
        {
            var readings = new string[characters.Length];
            var syllables = new Syllable[characters.Length];
            int previous = -1, caption = 0;
            for (int i = 0; i < characters.Length; i++)
            {
                if (IsSyllable(characters[i]))
                {
                    int value = characters[i][0] - '\uAC00';
                    syllables[i] = new Syllable
                    {
                        First = (Onset)(value / 588), Vowel = value / 28 % 21, Last = (Coda)(value % 28)
                    };
                    if (previous >= 0)
                        Link(ref syllables[previous], ref syllables[i], characters[previous][0], characters[i][0], i > previous + 1);
                    previous = i;
                }
                else if (!KoreanKeys.IsWordSpace(characters[i]))
                    previous = -1;
                if (captionEnds != null && caption < captionEnds.Count && i == captionEnds[caption])
                {
                    previous = -1;
                    caption++;
                }
            }
            for (int i = 0; i < characters.Length; i++)
            {
                if (!IsSyllable(characters[i]))
                    continue;
                Syllable syllable = syllables[i];
                string first = syllable.Lateral ? "l" : OnsetLetters[(int)syllable.First];
                readings[i] = first + VowelLetters[syllable.Vowel] + Ending(FinalSound(syllable.Last, characters[i][0]));
            }
            return readings;
        }

        private static bool IsSyllable(string character)
        {
            return character.Length == 1 && character[0] >= '\uAC00' && character[0] <= '\uD7A3';
        }

        private static void Link(ref Syllable left, ref Syllable right, char writtenLeft, char writtenRight, bool wordBreak)
        {
            if (left.Last == Coda.None)
                return;

            if (right.First == Onset.Silent)
            {
                if (InsertsN(writtenLeft, writtenRight, right.Vowel, wordBreak))
                    right.First = Onset.N;
                else
                {
                    bool lexical = wordBreak || writtenRight == '옷' || writtenRight == '없' ||
                        (writtenRight == '있' && writtenLeft != '맛' && writtenLeft != '멋');
                    LinkToVowel(ref left, ref right, writtenLeft, lexical);
                    return;
                }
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
                    else
                        right.First = Onset.Ss;
                    left.Last = left.Last == Coda.Nh ? Coda.N : left.Last == Coda.Lh ? Coda.L : Coda.None;
                    return;
                }
            }

            if (!wordBreak && left.Last == Coda.Lg && right.First == Onset.G)
            {
                left.Last = Coda.L;
                right.First = Onset.Kk;
                return;
            }

            Coda ending = FinalSound(left.Last, writtenLeft);
            if (right.First == Onset.H && Aspirate(ref left, ref right, ending, wordBreak))
                return;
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
                else if (ending == Coda.K || ending == Coda.T || ending == Coda.P)
                {
                    switch (right.First)
                    {
                        case Onset.G: right.First = Onset.Kk; break;
                        case Onset.D: right.First = Onset.Tt; break;
                        case Onset.B: right.First = Onset.Pp; break;
                        case Onset.S: right.First = Onset.Ss; break;
                        case Onset.J: right.First = Onset.Jj; break;
                    }
                }
            }
            left.Last = ending;
        }

        private static Coda FinalSound(Coda ending, char written)
        {
            return written == '밟' && ending == Coda.Lb ? Coda.P : WordFinal[(int)ending];
        }

        private static void LinkToVowel(ref Syllable left, ref Syllable right, char writtenLeft, bool lexical)
        {
            if (left.Last == Coda.Ng)
                return;
            // A following particle takes the released coda. A separate lexical word takes
            // its neutralized sound (꽃이 [꼬치], 꽃 위 [꼬뒤]).
            if (lexical)
            {
                Coda final = FinalSound(left.Last, writtenLeft);
                switch (final)
                {
                    case Coda.K: right.First = Onset.G; break;
                    case Coda.T: right.First = Onset.D; break;
                    case Coda.P: right.First = Onset.B; break;
                    default: right.First = Liaison[(int)final]; break;
                }
                left.Last = Coda.None;
                return;
            }
            right.First = Liaison[(int)left.Last];
            if (right.Vowel == 20 && (left.Last == Coda.D || left.Last == Coda.T || left.Last == Coda.Lt))
                right.First = left.Last == Coda.D ? Onset.J : Onset.Ch;
            left.Last = RetainedCoda(left.Last);
        }

        private static bool InsertsN(char left, char right, int vowel, bool wordBreak)
        {
            // Common lexical compounds with an internal word boundary, e.g. 깻잎, 색연필, 담요.
            if (right == '잎' || (left == '색' && right == '연') || (left == '담' && right == '요'))
                return true;
            // In connected speech two words may form a single phrase: 한 일, 옷 입다, 할 일.
            // 있다 uses ordinary liaison, including after a written space.
            return wordBreak && right != '있' && (vowel == 20 || vowel == 2 || vowel == 6 || vowel == 12 || vowel == 17);
        }

        private static bool Aspirate(ref Syllable left, ref Syllable right, Coda ending, bool wordBreak)
        {
            Coda retained = Coda.None;
            if (!wordBreak && right.Vowel == 20)
            {
                switch (left.Last)
                {
                    case Coda.Nj: retained = Coda.N; ending = Coda.T; break;
                    case Coda.Lg: retained = Coda.L; ending = Coda.K; break;
                    case Coda.Lb:
                    case Coda.Lp: retained = Coda.L; ending = Coda.P; break;
                }
            }
            if (ending == Coda.K)
                right.First = Onset.K;
            else if (ending == Coda.P)
                right.First = Onset.P;
            else if (ending == Coda.T)
                right.First = !wordBreak && right.Vowel == 20 &&
                    (left.Last == Coda.D || left.Last == Coda.T || left.Last == Coda.J || left.Last == Coda.Ch || left.Last == Coda.Nj)
                    ? Onset.Ch : Onset.T;
            else
                return false;
            left.Last = retained;
            return true;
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
        public struct RomajiBoundary
        {
            public readonly int KanaEnd;
            public readonly int KeyEnd;

            public RomajiBoundary(int kanaEnd, int keyEnd)
            {
                KanaEnd = kanaEnd;
                KeyEnd = keyEnd;
            }
        }

        private static readonly Lazy<Dictionary<string, string>> Dictionary =
            new Lazy<Dictionary<string, string>>(LoadDictionary);
        private static readonly Dictionary<string, string> Kana = CreateKanaTable();

        public static bool IsKana(char letter)
        {
            return (letter >= '\u3041' && letter <= '\u30FF') ||
                (letter >= '\uFF66' && letter <= '\uFF9F');
        }

        public static int Segment(string[] characters, int start, int limit, out string reading, out ReadingSpan[] ruby)
        {
            ruby = new ReadingSpan[0];
            string first = characters[start];
            char letter = first[0];
            if (letter >= '\u3400' && letter <= '\u9fff')
            {
                int longest = Math.Min(14, limit - start);
                for (int length = longest; length > 0; length--)
                {
                    string wordReading;
                    if (Dictionary.Value.TryGetValue(String.Join("", characters, start, length), out wordReading))
                    {
                        reading = ToHiragana(wordReading);
                        ruby = AlignRuby(characters, start, length, reading);
                        return length;
                    }
                }
                reading = null;
                return 1;
            }

            int count = 1;
            if (!IsKana(letter))
            {
                reading = null;
                return count;
            }

            string kana = ToHiragana(first);
            if (kana == "っ" && start + count < limit && IsKana(characters[start + count][0]))
            {
                kana += ToHiragana(characters[start + count]);
                count++;
            }
            if (start + count < limit && IsKana(characters[start + count][0]))
            {
                string next = ToHiragana(characters[start + count]);
                string last = kana.Substring(kana.Length - 1);
                if (Kana.ContainsKey(last + next))
                {
                    kana += next;
                    count++;
                }
            }
            reading = kana;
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

        // Split the printed word only where both a written base and a complete key group end.
        // A shared kanji reading, a digraph, or a doubled consonant stays together.
        public static int[] AlignKeyEnds(string[] characters, int start, int length, ReadingSpan[] ruby,
            List<RomajiBoundary> boundaries)
        {
            var ends = new int[length];
            int writtenEnd = 0, kanaEnd = 0;
            int label = 0, group = 0;
            while (writtenEnd < length && group < boundaries.Count)
            {
                if (label < ruby.Length && ruby[label].Start == writtenEnd)
                {
                    kanaEnd += ruby[label].Text.Length;
                    writtenEnd += ruby[label].Length;
                    label++;
                }
                else if (IsKana(characters[start + writtenEnd][0]))
                {
                    kanaEnd += ToHiragana(characters[start + writtenEnd]).Length;
                    writtenEnd++;
                }
                else
                    break;

                while (group < boundaries.Count && boundaries[group].KanaEnd < kanaEnd)
                    group++;
                if (group < boundaries.Count && boundaries[group].KanaEnd == kanaEnd)
                {
                    ends[writtenEnd - 1] = boundaries[group].KeyEnd;
                    group++;
                }
            }
            return ends;
        }

        public static string Romaji(string value, bool allowLatin, List<RomajiBoundary> boundaries = null)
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
                    {
                        keys.Append(next[0]);
                        continue;
                    }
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
                if (boundaries != null)
                    boundaries.Add(new RomajiBoundary(i + 1, keys.Length));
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
