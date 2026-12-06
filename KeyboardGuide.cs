using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QiaoZi
{
    internal sealed class KeyStroke
    {
        public readonly Key Key;
        public readonly string Label;
        private readonly bool shifted;
        private readonly bool letterCase;

        public KeyStroke(Key key, string label, bool shifted = false, bool letterCase = false)
        {
            Key = key;
            Label = label;
            this.shifted = shifted;
            this.letterCase = letterCase;
        }

        public bool NeedsShift
        {
            get { return shifted ^ (letterCase && Keyboard.IsKeyToggled(Key.CapsLock)); }
        }
    }

    internal sealed class KeyboardGuide
    {
        private readonly Brush keyFill;
        private readonly Brush keyEdge;
        private readonly Brush keyText;
        private readonly Brush accent;

        private sealed class Cap
        {
            public Border Box;
            public TextBlock Text;
            public string Name;
        }

        private readonly Dictionary<Key, Cap> caps = new Dictionary<Key, Cap>();
        private readonly Dictionary<char, Key> mainKeys = new Dictionary<char, Key>();
        private readonly Dictionary<char, Key> shiftedKeys = new Dictionary<char, Key>();
        private readonly StackPanel rows;
        private readonly TextBlock nextLabel;
        private Grid row;
        private Key nextKey;
        private Key nextModifier;

        public KeyboardGuide(StackPanel rows, TextBlock nextLabel, ResourceDictionary theme)
        {
            this.rows = rows;
            this.nextLabel = nextLabel;
            keyFill = (Brush)theme["Panel"];
            keyEdge = (Brush)theme["Border"];
            keyText = (Brush)theme["Ink"];
            accent = (Brush)theme["Accent"];

            StartRow();
            AddPair(Key.OemTilde, '`', '~');
            const string shiftedDigits = ")!@#$%^&*(";
            for (int digit = 1; digit <= 10; digit++)
            {
                int position = digit % 10;
                AddPair((Key)((int)Key.D0 + position), (char)('0' + position), shiftedDigits[position]);
            }
            AddPair(Key.OemMinus, '-', '_');
            AddPair(Key.OemPlus, '=', '+');
            AddCap(Key.Back, "⌫", "Backspace", 1.65);

            StartRow();
            AddCap(Key.Tab, "Tab", "Tab", 1.40);
            AddLetters("QWERTYUIOP");
            AddPair(Key.OemOpenBrackets, '[', '{');
            AddPair(Key.OemCloseBrackets, ']', '}');
            AddPair(Key.OemPipe, '\\', '|', 1.25);

            StartRow();
            AddCap(Key.CapsLock, "Caps", "Caps Lock", 1.65);
            AddLetters("ASDFGHJKL");
            AddPair(Key.OemSemicolon, ';', ':');
            AddPair(Key.OemQuotes, '\'', '"');
            AddCap(Key.Return, "Enter ↵", "Enter", 2);
            mainKeys.Add('\n', Key.Return);

            StartRow();
            AddCap(Key.LeftShift, "Shift", "左 Shift", 2.15);
            AddLetters("ZXCVBNM");
            AddPair(Key.OemComma, ',', '<');
            AddPair(Key.OemPeriod, '.', '>');
            AddPair(Key.OemQuestion, '/', '?');
            AddCap(Key.RightShift, "Shift", "右 Shift", 2.5);

            StartRow();
            AddCap(Key.LeftCtrl, "Ctrl", "左 Ctrl", 1.6);
            AddCap(Key.LeftAlt, "Alt", "左 Alt", 1.6);
            AddCap(Key.Space, "Space", "空格", 6.8);
            mainKeys.Add(' ', Key.Space);
            AddCap(Key.RightAlt, "Alt", "右 Alt", 1.6);
            AddCap(Key.RightCtrl, "Ctrl", "右 Ctrl", 1.6);
            AddCap(Key.Left, "←", "方向键 ←", 0.9);
            AddCap(Key.Right, "→", "方向键 →", 0.9);
            Paint();
        }

        public KeyStroke[] StrokesFor(string character, PracticeLanguage language)
        {
            if (language == PracticeLanguage.Chinese)
            {
                string[] readings = MandarinPinyin.GetReadings(character);
                if (readings.Length > 0)
                    return ForReading(readings[0]);
            }
            else if (language == PracticeLanguage.Korean && character.Length == 1)
            {
                string reading = KoreanKeys.ForCharacter(character[0]);
                if (reading != null)
                    return ForReading(reading);
            }

            if (character.Length != 1)
                return new KeyStroke[0];

            char keyCharacter = language == PracticeLanguage.Korean && KoreanKeys.IsWordSpace(character)
                ? ' ' : MapPunctuation(character[0], language);
            Key key;
            bool shift = shiftedKeys.TryGetValue(keyCharacter, out key);
            if (!shift && !mainKeys.TryGetValue(keyCharacter, out key))
                return new KeyStroke[0];

            string name = caps[key].Name;
            if (key == Key.Space)
                name = language == PracticeLanguage.English || language == PracticeLanguage.Korean ? "␣" : "Space";
            bool letterCase = key >= Key.A && key <= Key.Z;
            return new[] { new KeyStroke(key, shift ? "⇧" + name : name, shift, letterCase) };
        }

        public KeyStroke[] ForReading(string reading)
        {
            return reading.Select(letter =>
            {
                Key key;
                bool shift = shiftedKeys.TryGetValue(letter, out key);
                if (!shift)
                    key = mainKeys[letter];
                return new KeyStroke(key, shift ? "⇧" + letter : letter.ToString(), shift);
            }).ToArray();
        }

        public bool IsTypingKey(Key key)
        {
            return mainKeys.ContainsValue(key);
        }

        public static Key NormalizeKey(Key key)
        {
            if (key >= Key.NumPad0 && key <= Key.NumPad9)
                return Key.D0 + (key - Key.NumPad0);
            return key == Key.Decimal ? Key.OemPeriod : key;
        }

        public void ShowTarget(KeyStroke stroke, string character, bool paused, bool composing, bool canConfirm)
        {
            nextKey = nextModifier = Key.None;
            if (paused)
                nextLabel.Text = "已暂停";
            else if (composing && stroke != null && stroke.Key == Key.Back)
            {
                nextKey = Key.Back;
                nextLabel.Text = "可按退格修改拼音，或直接选字";
            }
            else if (stroke != null)
            {
                nextKey = stroke.Key;
                bool shift = stroke.NeedsShift;
                if (shift)
                    nextModifier = ShiftFor(nextKey);
                string name = (shift ? "Shift + " : "") + caps[nextKey].Name;
                nextLabel.Text = canConfirm ? "可确认上屏，或按 " + name + " 继续输入"
                    : name + (String.IsNullOrWhiteSpace(character) ? "" : "   ·   " + character);
            }
            else
                nextLabel.Text = composing ? "按输入法的方式确认上屏" : "";
            Paint();
        }

        private void Paint()
        {
            foreach (var item in caps)
            {
                bool target = item.Key == nextKey || item.Key == nextModifier;
                Cap cap = item.Value;
                cap.Box.Background = target ? accent : keyFill;
                cap.Box.BorderBrush = target ? accent : keyEdge;
                cap.Text.Foreground = target ? Brushes.White : keyText;
            }
        }

        private void StartRow()
        {
            row = new Grid { Margin = new Thickness(0, 0, 0, 1) };
            rows.Children.Add(row);
        }

        private void AddLetters(string letters)
        {
            foreach (char letter in letters)
                AddPair((Key)((int)Key.A + letter - 'A'), Char.ToLowerInvariant(letter), letter);
        }

        private void AddPair(Key key, char normal, char shifted, double width = 1)
        {
            mainKeys.Add(normal, key);
            shiftedKeys.Add(shifted, key);
            string name = Char.ToUpperInvariant(normal).ToString();
            AddCap(key, Char.IsLetter(normal) ? name : shifted + " " + name, name, width);
        }

        private void AddCap(Key key, string label, string name, double width)
        {
            var text = new TextBlock
            {
                Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var border = new Border
            {
                Child = text, Height = 22, CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1), Margin = new Thickness(2, 1, 2, 1)
            };
            caps.Add(key, new Cap { Box = border, Text = text, Name = name });
            Grid.SetColumn(border, row.ColumnDefinitions.Count);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            row.Children.Add(border);
        }

        private static Key ShiftFor(Key key)
        {
            bool left = key == Key.OemTilde || (key >= Key.D1 && key <= Key.D6) ||
                (key >= Key.A && key <= Key.Z && "QWERTASDFGZXCVB".IndexOf((char)('A' + (int)key - (int)Key.A)) >= 0);
            return left ? Key.RightShift : Key.LeftShift;
        }

        private static char MapPunctuation(char character, PracticeLanguage language)
        {
            if (character >= '\uFF01' && character <= '\uFF5E')
                return (char)(character - 0xFEE0);
            switch (character)
            {
                case '　': return ' ';
                case '。': return '.';
                case '、': return language == PracticeLanguage.Japanese ? ',' : '\\';
                case '·': return '`';
                case '・': return '/';
                case '…': return '^';
                case '—': return '_';
                case '【': return '[';
                case '】': return ']';
                case '「':
                case '『': return '[';
                case '」':
                case '』': return ']';
                case '“':
                case '”': return '"';
                case '‘':
                case '’': return '\'';
                case '《': return '<';
                case '》': return '>';
                default: return character;
            }
        }

    }

    internal static class MandarinPinyin
    {
        public const int MaxSyllableLength = 6;
        // Data from mozillazg/pinyin-data v0.15.0. The MIT license is embedded alongside the data.
        private static readonly Lazy<Dictionary<int, string[]>> Readings =
            new Lazy<Dictionary<int, string[]>>(LoadReadings);
        private static readonly Lazy<HashSet<string>> SyllablePrefixes = new Lazy<HashSet<string>>(LoadSyllablePrefixes);
        private static readonly string[] NoReadings = new string[0];

        public static string[] GetReadings(string character)
        {
            int codePoint = Char.ConvertToUtf32(character, 0);
            if (codePoint < 0x3000)
                return NoReadings;

            string[] readings;
            return Readings.Value.TryGetValue(codePoint, out readings) ? readings : NoReadings;
        }

        public static bool IsSyllablePrefix(string letters)
        {
            return SyllablePrefixes.Value.Contains(letters);
        }

        private static HashSet<string> LoadSyllablePrefixes()
        {
            var prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string syllable in Readings.Value.Values.SelectMany(values => values).Distinct())
            {
                for (int length = 1; length <= syllable.Length; length++)
                    prefixes.Add(syllable.Substring(0, length));
            }
            return prefixes;
        }

        private static Dictionary<int, string[]> LoadReadings()
        {
            var readings = new Dictionary<int, string[]>();
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pinyin.txt"))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (!line.StartsWith("U+", StringComparison.Ordinal))
                        continue;
                    int colon = line.IndexOf(':');
                    int comment = line.IndexOf('#', colon);
                    int codePoint = Int32.Parse(line.Substring(2, colon - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    string values = line.Substring(colon + 1, (comment < 0 ? line.Length : comment) - colon - 1).Trim();
                    string[] sequences = values.Split(',').Select(ToKeys).Where(keys => keys.Length > 0).Distinct().ToArray();
                    if (sequences.Length > 0)
                        readings[codePoint] = sequences;
                }
            }
            return readings;
        }

        private static string ToKeys(string reading)
        {
            var keys = new StringBuilder();
            foreach (char letter in reading.Trim().Normalize(NormalizationForm.FormD))
            {
                if (letter >= 'a' && letter <= 'z')
                    keys.Append(letter);
                else if (letter == '\u0308' && keys.Length > 0 && keys[keys.Length - 1] == 'u')
                    keys[keys.Length - 1] = 'v';
                else if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
                    return "";
            }
            return keys.ToString();
        }
    }
}
