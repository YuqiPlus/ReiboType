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
        private const double BaseLineHeight = 65;
        private const double ReadingHeight = 18;
        private const double TopInset = 3;
        private const double KeyBandOffset = 33;
        private const double KeyBandHeight = 23;
        private const double TranslationOffset = KeyBandOffset + KeyBandHeight + 5;
        private const double TranslationIndent = 39;
        private const double LetterGap = 1;
        private static readonly Typeface KeyFace = new Typeface(new FontFamily("Consolas, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Brush Ink = Color("#0F1115");
        private static readonly Brush HintInk = Color("#61666B");
        private static readonly Brush KeyBandFill = Color("#F5F7FA");
        private static readonly Typeface TranslationFace = new Typeface("Microsoft YaHei UI, Microsoft YaHei");
        private static readonly Brush TranslationInk = Color("#81858C");
        private static readonly Brush ReadingInk = Color("#61666B");
        private static readonly Brush Correct = Color("#22C55E");
        private static readonly Brush CorrectFill = Color("#E6FAED");
        private static readonly Brush Active = Color("#4176E6");
        private static readonly Brush ActiveFill = Color("#E4EDFD");
        private static readonly Brush CursorFill = Color("#EDF3FE");
        private static readonly Pen CursorOutline = new Pen(Color("#5686FE"), 1);
        private static readonly Brush Error = Color("#EC1313");
        private static readonly Brush ErrorFill = Color("#FEE2E2");
        private static readonly Brush PreviewInk = Color("#5686FE");
        private static readonly Brush PreviewFill = Color("#EDF3FE");
        private static readonly Brush LatestKeyFill = Color("#4176E6");

        private sealed class Cell
        {
            public int Start;
            public int Length;
            public string Character;
            public string Glyph;
            public KeyStroke[] Keys;
            public ReadingSpan[] Readings;
            public double Width;
            public double HintWidth;
            public int Row;
            public double Left;
            public string Translation;
            public bool IsSentenceSeparator;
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
            glyphFace = new Typeface(language == PracticeLanguage.Japanese ? "Yu Gothic UI, Meiryo"
                : language == PracticeLanguage.Korean ? "Malgun Gothic" : "Georgia, Microsoft YaHei");
            readingFace = language == PracticeLanguage.Japanese ? glyphFace : new Typeface("Segoe UI");
            glyphWidths.Clear();
            var prepared = new List<Cell>();
            cellByPosition = new int[characters.Length];
            GroupLengths = new int[characters.Length];
            var plan = new KeyStroke[characters.Length][];
            var known = new Dictionary<string, KeyStroke[]>();
            var noKeys = new KeyStroke[0];
            var noReadings = new ReadingSpan[0];
            var translationsByEnd = new Dictionary<int, string>();
            var sentenceSeparators = new HashSet<int>();
            translationHelp = "";
            if (language != PracticeLanguage.Chinese && translations != null && translations.Length != 0)
            {
                List<int> ends = translationLengths == null ? SentenceTranslations.SentenceEnds(characters, language)
                    : SentenceTranslations.EndsByLength(characters, translationLengths);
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
            string[] koreanReadings = language == PracticeLanguage.Korean ? KoreanReading.ForPassage(characters) : null;
            for (int i = 0; i < characters.Length;)
            {
                int length = 1;
                string reading = null;
                ReadingSpan[] labels = noReadings;
                if (language == PracticeLanguage.Japanese)
                    length = JapaneseReading.Segment(characters, i, out reading, out labels);
                else if (koreanReadings != null && koreanReadings[i] != null)
                    labels = new[] { new ReadingSpan(0, 1, koreanReadings[i]) };

                string character = length == 1 ? characters[i] : String.Join("", characters, i, length);
                KeyStroke[] keys;
                if (reading != null)
                    keys = guide.ForReading(reading);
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

                string glyph = character == "\n" ? "↵" : character;
                double hintWidth = 0;
                foreach (KeyStroke key in keys)
                    hintWidth += MeasureKey(key.Label) + LetterGap;
                hintWidth = Math.Max(0, hintWidth - LetterGap);
                double width = language == PracticeLanguage.English
                    ? Math.Max(14, Math.Max(MeasureGlyph(glyph) + 2, hintWidth + 3))
                    : Math.Max(17, Math.Max(MeasureGlyph(glyph) + 7, hintWidth + 9));
                foreach (ReadingSpan label in labels)
                {
                    double center = ReadingCenter(i, label) - MeasureGlyph(glyph) / 2;
                    double labelWidth = Format(label.Text, readingFace, 13, ReadingInk).WidthIncludingTrailingWhitespace;
                    width = Math.Max(width, 2 * Math.Abs(center) + labelWidth + 6);
                }

                string translation;
                translationsByEnd.TryGetValue(i + length - 1, out translation);
                prepared.Add(new Cell
                {
                    Start = i,
                    Length = length,
                    Character = character,
                    Glyph = glyph,
                    Keys = keys,
                    Readings = labels,
                    HintWidth = hintWidth,
                    Width = width,
                    Translation = translation,
                    IsSentenceSeparator = sentenceSeparators.Contains(i)
                });
                i += length;
            }
            cells = prepared.ToArray();
            article = String.Concat(characters);
            layoutWidth = -1;
            InvalidateMeasure();
            InvalidateVisual();
            return plan;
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
                    break;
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
                double used = 0;
                while (end < cells.Length && (end == start || used + cells[end].Width <= width))
                {
                    Cell cell = cells[end++];
                    used += cell.Width;
                    if (cell.Character == "\n" || cell.Translation != null)
                        break;
                }
                if (end < cells.Length && end > start + 1 &&
                    cells[end - 1].Character != "\n" && cells[end - 1].Translation == null)
                {
                    int boundary = end;
                    // Keep a sentence-ending space or Enter key beside some of its source text.
                    if (cells[boundary].IsSentenceSeparator)
                    {
                        while (boundary > start && (cells[boundary - 1].IsSentenceSeparator ||
                            Char.IsPunctuation(cells[boundary - 1].Character, 0)))
                            boundary--;
                        if (boundary > start)
                            boundary--;
                    }
                    while (boundary > start && IsLatinLetter(cells[boundary - 1]) && IsLatinLetter(cells[boundary]))
                        boundary--;
                    if (boundary > start)
                        end = boundary;
                }

                double x = 0;
                for (int index = start; index < end; index++)
                {
                    cells[index].Row = rows.Count;
                    cells[index].Left = x;
                    x += cells[index].Width;
                }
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

        private static bool IsLatinLetter(Cell cell)
        {
            if (cell.Glyph.Length != 1)
                return false;
            char letter = cell.Glyph[0];
            return (letter >= 'a' && letter <= 'z') || (letter >= 'A' && letter <= 'Z');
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
                double glyphTop = row.Top + ReadingLane;
                drawing.DrawRoundedRectangle(KeyBandFill, null,
                    new Rect(0, glyphTop + KeyBandOffset, width, KeyBandHeight), 5, 5);
                for (int cellIndex = row.Start; cellIndex < row.End; cellIndex++)
                    DrawCell(drawing, cellIndex, position, row.Top, glyphTop);

                if (row.Translation != null)
                {
                    double translationTop = glyphTop + TranslationOffset;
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

        private void DrawCell(DrawingContext drawing, int index, int position, double top, double y)
        {
            Cell cell = cells[index];
            bool isCurrent = showCursor && position >= cell.Start && position < cell.Start + cell.Length;
            bool entered = cell.Start + cell.Length <= position && (strokes == null || cell.Keys.Length > 0);
            bool wrong = DrawGlyphs(drawing, cell, position, y, isCurrent, entered);
            DrawReadings(drawing, cell, top);

            double x = cell.Left + (cell.Width - cell.HintWidth) / 2;
            double keyTop = y + KeyBandOffset + 3;
            int previewOffset = index - previewStart;
            int previewed = previewOffset >= 0 && previewOffset < previewCounts.Count
                ? previewCounts[previewOffset] : 0;
            for (int key = 0; key < cell.Keys.Length; key++)
            {
                string label = cell.Keys[key].Label;
                double width = MeasureKey(label);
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
                    fill = ErrorFill;
                    ink = Error;
                }
                else if (correct)
                {
                    fill = CorrectFill;
                    ink = Correct;
                }
                else if (preview)
                {
                    fill = latest ? LatestKeyFill : PreviewFill;
                    ink = latest ? Brushes.White : PreviewInk;
                }
                else if (pending)
                {
                    fill = ActiveFill;
                    ink = Active;
                }
                if (fill != null)
                    drawing.DrawRoundedRectangle(fill, null, new Rect(x, keyTop, width, 17), 3, 3);
                drawing.DrawText(Format(label, KeyFace, 13, ink), new Point(x + 2, keyTop));
                x += width + LetterGap;
            }
        }

        private double ReadingCenter(int cellStart, ReadingSpan label)
        {
            double before = label.Start == 0 ? 0 : MeasureGlyph(String.Join("", original, cellStart, label.Start));
            string written = String.Join("", original, cellStart + label.Start, label.Length);
            return before + MeasureGlyph(written) / 2;
        }

        private void DrawReadings(DrawingContext drawing, Cell cell, double top)
        {
            if (cell.Readings.Length == 0)
                return;

            double left = cell.Left + (cell.Width - MeasureGlyph(cell.Glyph)) / 2;
            foreach (ReadingSpan label in cell.Readings)
            {
                FormattedText reading = Format(label.Text, readingFace, 13, ReadingInk);
                double center = left + ReadingCenter(cell.Start, label);
                drawing.DrawText(reading, new Point(center - reading.WidthIncludingTrailingWhitespace / 2, top));
            }
        }

        private bool DrawGlyphs(DrawingContext drawing, Cell cell, int position, double y, bool isCurrent, bool entered)
        {
            if (isCurrent)
                drawing.DrawRoundedRectangle(CursorFill, CursorOutline, new Rect(cell.Left + 1, y, cell.Width - 2, 28), 4, 4);

            Brush color = entered && strokes != null ? Correct : isCurrent ? Active : Ink;
            FormattedText glyph = Format(cell.Glyph, glyphFace, 22, color);
            double left = cell.Left + (cell.Width - glyph.WidthIncludingTrailingWhitespace) / 2;
            bool wrong = false;
            if (strokes == null && position > cell.Start)
            {
                int textOffset = 0;
                double glyphOffset = 0;
                for (int i = cell.Start; i < Math.Min(position, cell.Start + cell.Length); i++)
                {
                    string value = original[i] == "\n" ? "↵" : original[i];
                    bool mismatch = typed[i] != original[i];
                    glyph.SetForegroundBrush(mismatch ? Error : Correct, textOffset, value.Length);
                    double width = MeasureGlyph(value);
                    if (mismatch)
                        drawing.DrawRoundedRectangle(ErrorFill, null,
                            new Rect(left + glyphOffset, y, Math.Max(width, 6), 28), 3, 3);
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
                width = Format(label, KeyFace, 13, HintInk).WidthIncludingTrailingWhitespace + 4;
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
