using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace QiaoZi
{
    internal sealed class KeystrokePractice
    {
        private readonly KeyStroke[][] plan;
        private readonly int[] groupLengths;
        public int Position { get; private set; }
        public int Letter { get; private set; }
        public int CompletedGlyphs { get; private set; }
        public int Correct { get; private set; }
        public int Errors { get; private set; }
        public bool Wrong { get; private set; }

        public KeystrokePractice(KeyStroke[][] plan, int[] groupLengths = null)
        {
            this.plan = plan;
            this.groupLengths = groupLengths;
            SkipUnsupported();
        }

        public bool Done { get { return Position == plan.Length; } }
        public KeyStroke Current { get { return Done ? null : plan[Position][Letter]; } }

        public bool Press(Key key, bool shift)
        {
            KeyStroke expected = Current;
            if (expected == null)
                return false;

            Wrong = expected.Key != key || expected.NeedsShift != shift;
            if (Wrong)
            {
                Errors++;
                return false;
            }

            Correct++;
            Letter++;
            if (Letter == plan[Position].Length)
            {
                CompletedGlyphs += groupLengths == null ? 1 : groupLengths[Position];
                Letter = 0;
                Position++;
                SkipUnsupported();
            }
            return true;
        }

        private void SkipUnsupported()
        {
            while (Position < plan.Length && plan[Position].Length == 0)
                Position++;
        }
    }

    internal sealed class AnnotatedPassage : FrameworkElement
    {
        internal static readonly FontFamily JapaneseFontFamily = new FontFamily("Noto Sans JP, Yu Gothic, Meiryo");
        internal static readonly FontWeight JapaneseTextWeight = FontWeights.Medium;
        private static readonly Typeface JapaneseGlyphFace = new Typeface(JapaneseFontFamily,
            FontStyles.Normal, JapaneseTextWeight, FontStretches.Normal);
        private static readonly Typeface JapaneseReadingFace = new Typeface(JapaneseFontFamily,
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private const double BaseLineHeight = 65;
        private const double ReadingHeight = 18;
        private const double TopInset = 3;
        private const double KeyBandOffset = 33;
        private const double KeyBandHeight = 23;
        private const double TranslationIndent = 39;
        private const double KeyGroupGap = 3;
        private const double ReadingGap = 1.5;
        private const double KoreanWordSpace = 12;
        private static readonly Typeface KeyFace = new Typeface(new FontFamily("Consolas, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Brush Ink = Color("#0F1115");
        private static readonly Brush HintInk = Color("#61666B");
        private static readonly Typeface TranslationFace = new Typeface("Microsoft YaHei UI, Microsoft YaHei");
        private static readonly Brush TranslationInk = Color("#81858C");
        private static readonly Brush ReadingInk = Color("#61666B");
        private static readonly KeyStroke EditPinyin = new KeyStroke(Key.Back, "⌫");
        private readonly Brush keyBandFill;
        private readonly Brush correctInk;
        private readonly Brush correctFill;
        private readonly Brush accent;
        private readonly Brush accentPale;
        private readonly Brush accentSelected;
        private readonly Pen cursorOutline;
        private readonly Brush errorInk;
        private readonly Brush errorFill;

        public AnnotatedPassage(ResourceDictionary theme)
        {
            keyBandFill = (Brush)theme["Hover"];
            correctInk = (Brush)theme["Success"];
            correctFill = (Brush)theme["SuccessPale"];
            accent = (Brush)theme["Accent"];
            accentPale = (Brush)theme["AccentPale"];
            accentSelected = (Brush)theme["AccentSelected"];
            cursorOutline = new Pen((Brush)theme["AccentOutline"], 1);
            cursorOutline.Freeze();
            errorInk = (Brush)theme["Danger"];
            errorFill = (Brush)theme["DangerPale"];
        }

        private sealed class Cell
        {
            public int Start;
            public int Length;
            public string Character;
            public string Glyph;
            public KeyStroke[] Keys;
            public double[] KeyOffsets;
            public ReadingSpan[] Readings;
            public double[] ReadingOffsets;
            public DisplaySpan[] Spans;
            public int Row;
            public string Translation;
            public bool EndsLine;
            public bool IsSentenceSeparator;
        }

        private sealed class DisplaySpan
        {
            public int Start, Length;
            public int FirstKey, EndKey;
            public int FirstReading, EndReading;
            public string Glyph;
            public double Left, Width, GlyphWidth, HintWidth;
            public double RubyLeft = Double.PositiveInfinity;
            public double RubyRight = Double.NegativeInfinity;
            public double GlyphLeft { get { return Left + (Width - GlyphWidth) / 2; } }
            public double HintLeft { get { return Left + (Width - HintWidth) / 2; } }
        }

        // Each row can use the spare space in one annotation line independently of the other.
        private struct RowEdges
        {
            public double Text, Keys, Ruby;
            public double Width { get { return Math.Max(Text, Math.Max(Keys, Ruby)); } }
        }

        private sealed class PassageRow
        {
            public int Start;
            public int End;
            public double Top;
            public double Height;
            public FormattedText Translation;
        }

        private readonly Dictionary<string, double> glyphWidths = new Dictionary<string, double>();
        private readonly Dictionary<string, double> keyWidths = new Dictionary<string, double>();
        private readonly List<PassageRow> rows = new List<PassageRow>();
        private readonly List<int> previewCounts = new List<int>();
        private Cell[] cells = new Cell[0];
        private int[] cellByPosition = new int[0];
        private string[] original = new string[0];
        private Typeface glyphFace = new Typeface("Georgia, Microsoft YaHei");
        private Typeface readingFace = new Typeface("Segoe UI");
        private PracticeLanguage language;
        private string article = "";
        private string translationHelp = "";
        private string[] typed = new string[0];
        private KeystrokePractice strokes;
        private bool showCursor;
        private bool previewMatches;
        private bool suggestPinyinEdit;
        private int previewCell = -1;
        private int previewStart = -1;
        private int nextInputCell = -1;
        private int nextInputLetter;
        private bool canConfirmInput;
        private double viewportTop;
        private double viewportHeight;
        private double layoutWidth = -1;
        private double layoutHeight;

        public int[] GroupLengths { get; private set; }
        private double ReadingLane
        {
            get { return language == PracticeLanguage.Japanese || language == PracticeLanguage.Korean ? ReadingHeight : 0; }
        }

        public KeyStroke[][] SetArticle(string[] characters, KeyboardGuide guide,
            PracticeLanguage practiceLanguage, string[] translations, int[] translationLengths)
        {
            original = characters;
            language = practiceLanguage;
            glyphFace = language == PracticeLanguage.Japanese ? JapaneseGlyphFace
                : new Typeface(language == PracticeLanguage.Korean ? "Malgun Gothic" : "Georgia, Microsoft YaHei");
            readingFace = language == PracticeLanguage.Japanese ? JapaneseReadingFace : new Typeface("Segoe UI");
            glyphWidths.Clear();
            var prepared = new List<Cell>();
            cellByPosition = new int[characters.Length];
            GroupLengths = new int[characters.Length];
            var plan = new KeyStroke[characters.Length][];
            var known = new Dictionary<string, KeyStroke[]>();
            var noKeys = new KeyStroke[0];
            var noReadings = new ReadingSpan[0];
            var boundaries = new List<JapaneseReading.RomajiBoundary>();
            var translationsByEnd = new Dictionary<int, string>();
            var sentenceSeparators = new HashSet<int>();
            List<int> lineEnds = translationLengths == null ? new List<int>()
                : SentenceTranslations.EndsByLength(characters, translationLengths);
            translationHelp = "";
            if (translations != null && translations.Length != 0)
            {
                List<int> ends = translationLengths == null ? SentenceTranslations.SentenceEnds(characters, language)
                    : lineEnds;
                if (ends.Count == translations.Length)
                {
                    for (int index = 0; index < ends.Count; index++)
                    {
                        if (String.IsNullOrWhiteSpace(translations[index]))
                            continue;

                        int end = ends[index];
                        translationsByEnd.Add(end, translations[index]);
                        for (int tail = end; tail >= 0 && String.IsNullOrWhiteSpace(characters[tail]); tail--)
                            sentenceSeparators.Add(tail);
                    }
                    translationHelp = String.Join("\n", translations);
                }
            }
            string[] koreanReadings = language == PracticeLanguage.Korean ? KoreanReading.ForPassage(characters, lineEnds) : null;
            int line = 0;
            int lineLimit = lineEnds.Count == 0 ? characters.Length : lineEnds[0] + 1;
            for (int i = 0; i < characters.Length;)
            {
                int length = 1;
                string reading = null;
                ReadingSpan[] labels = noReadings;
                boundaries.Clear();
                if (language == PracticeLanguage.Japanese)
                    length = JapaneseReading.Segment(characters, i, lineLimit, out reading, out labels);
                else if (koreanReadings != null && koreanReadings[i] != null)
                    labels = new[] { new ReadingSpan(0, 1, koreanReadings[i]) };

                string character = length == 1 ? characters[i] : String.Join("", characters, i, length);
                KeyStroke[] keys;
                string romaji = reading == null ? null : JapaneseReading.Romaji(reading, false, boundaries);
                if (romaji == null)
                    boundaries.Clear();
                if (romaji != null)
                    keys = guide.ForReading(romaji);
                else if (!known.TryGetValue(character, out keys))
                {
                    keys = guide.StrokesFor(character, language);
                    known.Add(character, keys);
                }
                plan[i] = keys;
                GroupLengths[i] = length;
                for (int j = i; j < i + length; j++)
                {
                    cellByPosition[j] = prepared.Count;
                    if (j != i)
                        plan[j] = noKeys;
                }

                string translation;
                translationsByEnd.TryGetValue(i + length - 1, out translation);
                var cell = new Cell
                {
                    Start = i,
                    Length = length,
                    Character = character,
                    Glyph = character == "\n" ? "↵" : character,
                    Keys = keys,
                    KeyOffsets = new double[keys.Length],
                    Readings = labels,
                    ReadingOffsets = labels.Length == 0 ? null : new double[labels.Length],
                    Translation = translation,
                    EndsLine = character == "\n" || translation != null || i + length == lineLimit,
                    IsSentenceSeparator = sentenceSeparators.Contains(i)
                };
                cell.Spans = MeasureSpans(cell, boundaries);
                prepared.Add(cell);
                i += length;
                if (i == lineLimit && line + 1 < lineEnds.Count)
                    lineLimit = lineEnds[++line] + 1;
            }
            cells = prepared.ToArray();
            article = String.Concat(characters);
            layoutWidth = -1;
            InvalidateMeasure();
            InvalidateVisual();
            return plan;
        }

        private DisplaySpan[] MeasureSpans(Cell cell, List<JapaneseReading.RomajiBoundary> boundaries)
        {
            int[] keyEnds = cell.Length > 1 && boundaries.Count > 1
                ? JapaneseReading.AlignKeyEnds(original, cell.Start, cell.Length, cell.Readings, boundaries) : null;
            var spans = new List<DisplaySpan>();
            int first = 0, firstKey = 0;
            int reading = 0, boundary = 0;
            for (int end = 1; end <= cell.Length; end++)
            {
                if (end < cell.Length && (keyEnds == null || keyEnds[end - 1] == 0))
                    continue;

                var span = new DisplaySpan
                {
                    Start = cell.Start + first, Length = end - first,
                    FirstKey = firstKey, EndKey = end == cell.Length ? cell.Keys.Length : keyEnds[end - 1],
                    FirstReading = reading,
                    Glyph = end - first == cell.Length ? cell.Glyph : String.Join("", original, cell.Start + first, end - first)
                };
                span.GlyphWidth = MeasureGlyph(span.Glyph);
                for (int key = firstKey; key < span.EndKey; key++)
                {
                    if (boundary < boundaries.Count && key == boundaries[boundary].KeyEnd)
                    {
                        if (key > firstKey)
                            span.HintWidth += KeyGroupGap;
                        boundary++;
                    }
                    cell.KeyOffsets[key] = span.HintWidth;
                    span.HintWidth += MeasureKey(cell.Keys[key].Label);
                }
                span.Width = span.GlyphWidth;
                if (language == PracticeLanguage.Korean && KoreanKeys.IsWordSpace(cell.Character))
                    span.Width = Math.Max(span.Width, KoreanWordSpace);

                MeasureReadings(cell, span);
                spans.Add(span);
                first = end;
                firstKey = span.EndKey;
                reading = span.EndReading;
            }
            return spans.ToArray();
        }

        private void MeasureReadings(Cell cell, DisplaySpan span)
        {
            int index = span.FirstReading;
            while (index < cell.Readings.Length)
            {
                ReadingSpan label = cell.Readings[index];
                int start = cell.Start + label.Start;
                if (start >= span.Start + span.Length)
                    break;
                double before = start == span.Start ? 0 : MeasureGlyph(String.Join("", original, span.Start, start - span.Start));
                double center = before + MeasureGlyph(String.Join("", original, start, label.Length)) / 2;
                double width = Format(label.Text, readingFace, 13, ReadingInk).WidthIncludingTrailingWhitespace;
                cell.ReadingOffsets[index] = center - width / 2;
                span.RubyLeft = Math.Min(span.RubyLeft, center - width / 2);
                span.RubyRight = Math.Max(span.RubyRight, center + width / 2);
                index++;
            }
            span.EndReading = index;
        }

        public int PreviewPosition { get; private set; }

        public void ShowFeedback(string[] input, KeystrokePractice keystrokes, bool cursor, string composition)
        {
            typed = input;
            strokes = keystrokes;
            showCursor = cursor;
            UpdatePreview(cursor && keystrokes == null ? composition : "");
            nextInputCell = -1;
            canConfirmInput = false;
            if (cursor && keystrokes == null)
                FindNextInputKey(!String.IsNullOrEmpty(composition));
            InvalidateVisual();
        }

        private void UpdatePreview(string composition)
        {
            previewCounts.Clear();
            PreviewPosition = -1;
            previewCell = -1;
            previewMatches = false;
            suggestPinyinEdit = false;
            if (String.IsNullOrEmpty(composition) || typed.Length >= original.Length)
                return;

            previewStart = cellByPosition[typed.Length];
            if (cells[previewStart].Start != typed.Length)
                return;
            composition = Languages.CompositionKeys(composition, language);
            var letters = new StringBuilder(composition.Length);
            bool onlyLetters = true;
            foreach (char character in composition)
            {
                if (character == '\'' || character == '’' || Char.IsWhiteSpace(character))
                    continue;
                if (!((character >= 'a' && character <= 'z') || (character >= 'A' && character <= 'Z')) &&
                    !(language == PracticeLanguage.Japanese && character == '-'))
                {
                    onlyLetters = false;
                    break;
                }
                letters.Append(character);
            }

            int offset = 0;
            for (int i = previewStart; i < cells.Length && offset < letters.Length; i++)
            {
                Cell cell = cells[i];
                if (language != PracticeLanguage.Korean &&
                    (Char.IsPunctuation(cell.Character, 0) || Char.IsWhiteSpace(cell.Character, 0)))
                {
                    previewCounts.Add(0);
                    continue;
                }

                int matched = 0;
                foreach (KeyStroke stroke in cell.Keys)
                {
                    if (offset == letters.Length || !MatchesPreviewKey(letters[offset], stroke))
                        break;
                    matched++;
                    offset++;
                }
                previewCounts.Add(matched);
                if (matched > 0)
                {
                    previewCell = i;
                    PreviewPosition = cell.Start;
                }
                if (matched == 0 || matched < cell.Keys.Length)
                {
                    // An IME can still resolve abbreviated pinyin. Suggest editing without scoring it.
                    suggestPinyinEdit = language == PracticeLanguage.Chinese && onlyLetters &&
                        offset < letters.Length && MandarinPinyin.GetReadings(cell.Character).Length > 0;
                    break;
                }
            }
            previewMatches = onlyLetters && letters.Length > 0 && offset == letters.Length;
        }

        private bool MatchesPreviewKey(char letter, KeyStroke stroke)
        {
            if (letter == '-')
                return stroke.Key == Key.OemMinus;
            if (stroke.Key < Key.A || stroke.Key > Key.Z)
                return false;
            char expected = (char)('a' + (int)stroke.Key - (int)Key.A);
            if (Char.ToLowerInvariant(letter) != expected)
                return false;
            return language != PracticeLanguage.Korean || Char.IsUpper(letter) == stroke.NeedsShift;
        }

        private void FindNextInputKey(bool composing)
        {
            if (typed.Length >= original.Length)
                return;
            int index = cellByPosition[typed.Length];
            if (cells[index].Start != typed.Length)
                return;
            int letter = 0;
            if (composing)
            {
                if (!previewMatches || previewCell < index)
                    return;

                index = previewCell;
                letter = previewCounts[index - previewStart];
                if (letter == cells[index].Keys.Length)
                {
                    // A space or punctuation key can finish a Hangul syllable and type the separator at once.
                    canConfirmInput = language != PracticeLanguage.Korean;
                    index++;
                    letter = 0;
                }
            }

            if (index >= cells.Length || letter >= cells[index].Keys.Length)
                return;
            KeyStroke stroke = cells[index].Keys[letter];
            bool continuesRomaji = language == PracticeLanguage.Japanese && stroke.Key == Key.OemMinus;
            if (canConfirmInput && !continuesRomaji && (stroke.Key < Key.A || stroke.Key > Key.Z))
                return;

            nextInputCell = index;
            nextInputLetter = letter;
        }

        public KeyStroke InputMethodHint(out string character, out bool canConfirm)
        {
            canConfirm = canConfirmInput;
            character = null;
            if (suggestPinyinEdit)
                return EditPinyin;
            if (nextInputCell < 0)
                return null;

            Cell cell = cells[nextInputCell];
            character = cell.Glyph;
            return cell.Keys[nextInputLetter];
        }

        public void SetViewport(double top, double height)
        {
            viewportTop = top;
            viewportHeight = height;
            InvalidateVisual();
        }

        public Rect RowBoundsFor(int position)
        {
            if (position < 0 || position >= cellByPosition.Length || rows.Count == 0 || layoutWidth <= 0)
                return new Rect();
            PassageRow row = rows[cells[cellByPosition[position]].Row];
            return new Rect(0, row.Top, layoutWidth, row.Height);
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? 720 : Math.Max(1, available.Width);
            if (layoutWidth != width)
                ArrangeCells(width);
            return new Size(width, layoutHeight);
        }

        private void ArrangeCells(double width)
        {
            rows.Clear();
            double top = TopInset;
            double lineHeight = BaseLineHeight + ReadingLane;
            int start = 0;
            while (start < cells.Length)
            {
                int end = start;
                var edges = new RowEdges { Keys = -KeyGroupGap, Ruby = -ReadingGap };
                while (end < cells.Length)
                {
                    Cell cell = cells[end];
                    RowEdges placed = PlaceSpans(cell, edges);
                    if (end > start && placed.Width > width)
                        break;
                    edges = placed;
                    end++;
                    if (cell.EndsLine)
                        break;
                }
                if (end < cells.Length && end > start + 1 && !cells[end - 1].EndsLine)
                {
                    int boundary = end;
                    // Keep a separator's key with the text it follows whenever both fit.
                    if (IsWrapSeparator(cells[boundary]))
                    {
                        while (boundary > start && (IsWrapSeparator(cells[boundary - 1]) ||
                            Char.IsPunctuation(cells[boundary - 1].Character, 0)))
                            boundary--;
                        if (boundary > start)
                            boundary--;
                    }
                    while (boundary > start && IsWordLetter(boundary - 1) && IsWordLetter(boundary))
                        boundary--;
                    int firstText = start;
                    if (language == PracticeLanguage.Korean)
                        while (firstText < boundary && KoreanKeys.IsWordSpace(cells[firstText].Character))
                            firstText++;
                    if (boundary > firstText)
                        end = boundary;
                }

                for (int index = start; index < end; index++)
                    cells[index].Row = rows.Count;
                var row = new PassageRow { Start = start, End = end, Top = top, Height = lineHeight };
                string translation = cells[end - 1].Translation;
                if (translation != null)
                {
                    row.Translation = Format(translation, TranslationFace, 15, TranslationInk);
                    row.Translation.MaxTextWidth = Math.Max(1, width - TranslationIndent - 7);
                    row.Height += row.Translation.Height + 5;
                }
                rows.Add(row);
                top += row.Height;
                start = end;
            }
            layoutWidth = width;
            layoutHeight = top;
        }

        private RowEdges PlaceSpans(Cell cell, RowEdges edges)
        {
            foreach (DisplaySpan span in cell.Spans)
            {
                span.Left = edges.Text;
                if (language != PracticeLanguage.English)
                {
                    // Anchor both annotations to the base. Widen this join only for an actual collision.
                    if (span.FirstKey < span.EndKey)
                        span.Left = Math.Max(span.Left, edges.Keys + KeyGroupGap - (span.Width - span.HintWidth) / 2);
                    if (span.FirstReading < span.EndReading)
                        span.Left = Math.Max(span.Left, edges.Ruby + ReadingGap - span.RubyLeft);
                    if (span.FirstKey < span.EndKey)
                        edges.Keys = span.HintLeft + span.HintWidth;
                    if (span.FirstReading < span.EndReading)
                        edges.Ruby = span.Left + span.RubyRight;
                }
                edges.Text = span.Left + span.Width;
            }
            return edges;
        }

        private bool IsWordLetter(int index)
        {
            Cell cell = cells[index];
            if (language == PracticeLanguage.English)
            {
                if (Char.IsLetterOrDigit(cell.Character, 0))
                    return true;
                // Keep contractions such as "we'll" together when a row wraps.
                return (cell.Character == "'" || cell.Character == "’") && index > 0 && index + 1 < cells.Length &&
                    !cells[index - 1].EndsLine && !cell.EndsLine &&
                    Char.IsLetterOrDigit(cells[index - 1].Character, 0) && Char.IsLetterOrDigit(cells[index + 1].Character, 0);
            }
            if (language == PracticeLanguage.Korean)
                return Char.IsLetterOrDigit(cell.Character, 0);
            if (cell.Glyph.Length != 1)
                return false;
            char letter = cell.Glyph[0];
            return (letter >= 'a' && letter <= 'z') || (letter >= 'A' && letter <= 'Z');
        }

        private bool IsWrapSeparator(Cell cell)
        {
            return cell.IsSentenceSeparator || (language == PracticeLanguage.English && cell.Character == " ") ||
                (language == PracticeLanguage.Korean && KoreanKeys.IsWordSpace(cell.Character));
        }

        protected override void OnRender(DrawingContext drawing)
        {
            int firstRow = Math.Max(0, RowAtOffset(viewportTop) - 1);
            double visibleBottom = viewportTop + Math.Max(100, viewportHeight) + BaseLineHeight;
            double width = Math.Max(1, Math.Min(ActualWidth, layoutWidth));
            int position = strokes == null ? typed.Length : strokes.Position;

            for (int index = firstRow; index < rows.Count && rows[index].Top < visibleBottom; index++)
            {
                PassageRow row = rows[index];
                double glyphTop = language == PracticeLanguage.Japanese ? row.Top + ReadingHeight : row.Top;
                double keyBandTop = row.Top + ReadingLane + KeyBandOffset;
                double readingTop = language == PracticeLanguage.Korean ? keyBandTop - ReadingHeight : row.Top;
                drawing.DrawRoundedRectangle(keyBandFill, null,
                    new Rect(0, keyBandTop, width, KeyBandHeight), 5, 5);
                for (int cellIndex = row.Start; cellIndex < row.End; cellIndex++)
                    DrawCell(drawing, cellIndex, position, readingTop, glyphTop, keyBandTop + 3);

                if (row.Translation != null)
                {
                    double translationTop = keyBandTop + KeyBandHeight + 5;
                    drawing.DrawText(Format("译文", TranslationFace, 12, HintInk), new Point(5, translationTop + 2));
                    drawing.DrawText(row.Translation, new Point(TranslationIndent, translationTop));
                }
            }
        }

        private int RowAtOffset(double offset)
        {
            int first = 0;
            int end = rows.Count;
            while (first < end)
            {
                int middle = first + (end - first) / 2;
                PassageRow row = rows[middle];
                if (row.Top + row.Height <= offset)
                    first = middle + 1;
                else
                    end = middle;
            }
            return first;
        }

        private void DrawCell(DrawingContext drawing, int index, int position, double readingTop, double y, double keyTop)
        {
            Cell cell = cells[index];
            bool isCurrent = showCursor && position >= cell.Start && position < cell.Start + cell.Length;
            bool entered = cell.Start + cell.Length <= position && (strokes == null || cell.Keys.Length > 0);
            if (isCurrent)
            {
                double left = cell.Spans[0].Left;
                DisplaySpan last = cell.Spans[cell.Spans.Length - 1];
                double inset = language == PracticeLanguage.English ? 0 : 1;
                drawing.DrawRoundedRectangle(accentPale, cursorOutline,
                    new Rect(left + inset, y, Math.Max(1, last.Left + last.Width - left - 2 * inset), 28), 4, 4);
            }

            bool wrong = false;
            foreach (DisplaySpan span in cell.Spans)
            {
                wrong |= DrawGlyphs(drawing, span, position, y, isCurrent, entered);
                for (int label = span.FirstReading; label < span.EndReading; label++)
                {
                    FormattedText reading = Format(cell.Readings[label].Text, readingFace, 13, ReadingInk);
                    drawing.DrawText(reading, new Point(span.GlyphLeft + cell.ReadingOffsets[label], readingTop));
                }
            }
            int previewOffset = index - previewStart;
            int previewed = previewOffset >= 0 && previewOffset < previewCounts.Count
                ? previewCounts[previewOffset] : 0;
            int spanIndex = 0;
            for (int key = 0; key < cell.Keys.Length; key++)
            {
                if (key == cell.Spans[spanIndex].EndKey)
                    spanIndex++;
                bool directTarget = isCurrent && strokes != null && key == strokes.Letter;
                bool pending = directTarget || (index == nextInputCell && key == nextInputLetter);
                bool retry = directTarget && strokes.Wrong;
                bool correct = (entered && !wrong) || (isCurrent && strokes != null && key < strokes.Letter);
                bool preview = key < previewed;
                bool latest = preview && index == previewCell && key == previewed - 1;
                Brush fill = null;
                Brush ink = HintInk;
                if (retry || wrong)
                {
                    fill = errorFill;
                    ink = errorInk;
                }
                else if (correct)
                {
                    fill = correctFill;
                    ink = correctInk;
                }
                else if (preview)
                {
                    fill = latest ? accent : accentPale;
                    ink = latest ? Brushes.White : accent;
                }
                else if (pending)
                {
                    fill = accentSelected;
                    ink = accent;
                }
                DrawKeyHint(drawing, cell.Spans[spanIndex], cell.Keys[key], cell.KeyOffsets[key], keyTop, ink, fill);
            }
        }

        private void DrawKeyHint(DrawingContext drawing, DisplaySpan span, KeyStroke key, double offset,
            double top, Brush ink, Brush fill)
        {
            if (language == PracticeLanguage.English)
            {
                // Each English key belongs to one glyph. Fit the hint inside its natural advance.
                if (fill != null)
                    drawing.DrawRoundedRectangle(fill, null, new Rect(span.Left, top - 2, span.Width, 21), 2, 2);
                string label = key.Key == Key.Return ? "↵" : key.Label;
                if (label.StartsWith("⇧", StringComparison.Ordinal))
                {
                    DrawCenteredHint(drawing, span, "⇧", 8, top - 3, ink);
                    label = label.Substring(1);
                }
                DrawCenteredHint(drawing, span, label, 12, top + 3, ink);
                return;
            }

            double x = span.HintLeft + offset;
            if (fill != null)
                drawing.DrawRoundedRectangle(fill, null, new Rect(x, top, MeasureKey(key.Label), 17), 2, 2);
            drawing.DrawText(Format(key.Label, KeyFace, 13, ink), new Point(x, top));
        }

        private void DrawCenteredHint(DrawingContext drawing, DisplaySpan span, string label, double size, double top, Brush ink)
        {
            FormattedText hint = Format(label, KeyFace, size, ink);
            double width = hint.WidthIncludingTrailingWhitespace;
            double center = span.Left + span.Width / 2;
            if (width > span.Width)
                drawing.PushTransform(new ScaleTransform(span.Width / width, 1, center, top));
            drawing.DrawText(hint, new Point(center - width / 2, top));
            if (width > span.Width)
                drawing.Pop();
        }

        private bool DrawGlyphs(DrawingContext drawing, DisplaySpan span, int position, double y, bool isCurrent, bool entered)
        {
            Brush color = entered && strokes != null ? correctInk : isCurrent ? accent : Ink;
            FormattedText glyph = Format(span.Glyph, glyphFace, 22, color);
            double left = span.GlyphLeft;
            bool wrong = false;
            if (strokes == null && position > span.Start)
            {
                int textOffset = 0;
                double glyphOffset = 0;
                for (int i = span.Start; i < Math.Min(position, span.Start + span.Length); i++)
                {
                    string value = original[i] == "\n" ? "↵" : original[i];
                    bool mismatch = typed[i] != original[i];
                    glyph.SetForegroundBrush(mismatch ? errorInk : correctInk, textOffset, value.Length);
                    double width = MeasureGlyph(value);
                    if (mismatch)
                        drawing.DrawRoundedRectangle(errorFill, null,
                            new Rect(left + glyphOffset, y, language == PracticeLanguage.English ? width : Math.Max(width, 6), 28), 3, 3);
                    wrong |= mismatch;
                    textOffset += value.Length;
                    glyphOffset += width;
                }
            }
            drawing.DrawText(glyph, new Point(left, y));
            return wrong;
        }

        private double MeasureGlyph(string glyph)
        {
            double width;
            if (!glyphWidths.TryGetValue(glyph, out width))
            {
                width = Format(glyph, glyphFace, 22, Ink).WidthIncludingTrailingWhitespace;
                glyphWidths[glyph] = width;
            }
            return width;
        }

        private double MeasureKey(string label)
        {
            double width;
            if (!keyWidths.TryGetValue(label, out width))
            {
                width = Format(label, KeyFace, 13, HintInk).WidthIncludingTrailingWhitespace;
                keyWidths[label] = width;
            }
            return width;
        }

        private FormattedText Format(string value, Typeface typeface, double size, Brush brush)
        {
            return new FormattedText(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private static Brush Color(string value)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new PassagePeer(this);
        }

        private sealed class PassagePeer : FrameworkElementAutomationPeer
        {
            public PassagePeer(AnnotatedPassage owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Text; }
            protected override string GetClassNameCore() { return "AnnotatedPassage"; }
            protected override string GetNameCore() { return ((AnnotatedPassage)Owner).article; }
            protected override string GetHelpTextCore() { return ((AnnotatedPassage)Owner).translationHelp; }
        }
    }
}
