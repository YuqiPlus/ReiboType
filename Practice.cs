using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("ReiboType")]
[assembly: AssemblyProduct("ReiboType")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]
[assembly: AssemblyInformationalVersion("0.2.0")]

namespace QiaoZi
{
    public sealed class Article
    {
        internal const string DefaultCategory = "日常练习";
        internal const string SubtitleCategory = "其他字幕";
        public string Title { get; set; }
        public string Body { get; set; }
        public string Language { get; set; }
        public string[] Translations { get; set; }
        public int[] TranslationLengths { get; set; }
        public string EpisodeTitle { get; set; }
        public string EpisodeTitleChinese { get; set; }
        public string EpisodeId { get; set; }
        public string SeriesTitle { get; set; }
        public string SourceUrl { get; set; }

        internal string EpisodeKey
        {
            get
            {
                if (String.IsNullOrWhiteSpace(DisplayEpisodeTitle))
                    return null;
                if (!String.IsNullOrWhiteSpace(EpisodeId))
                    return EpisodeId;
                if (!String.IsNullOrWhiteSpace(SourceUrl))
                    return SourceUrl;
                return "title:" + (String.IsNullOrWhiteSpace(EpisodeTitle) ? DisplayEpisodeTitle : EpisodeTitle);
            }
        }

        internal string DisplayEpisodeTitle
        {
            get { return String.IsNullOrWhiteSpace(EpisodeTitleChinese) ? EpisodeTitle : EpisodeTitleChinese; }
        }

        internal string Category
        {
            get { return String.IsNullOrWhiteSpace(SeriesTitle) ? (EpisodeKey == null ? DefaultCategory : SubtitleCategory) : SeriesTitle.Trim(); }
        }
    }

    internal static class SentenceTranslations
    {
        private static readonly HashSet<string> EnglishAbbreviations = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Mr", "Mrs", "Ms", "Dr", "Prof", "St", "Jr", "Sr", "vs", "e.g", "i.e", "a.m", "p.m"
        };

        public static List<int> SentenceEnds(string[] characters, PracticeLanguage language)
        {
            var ends = new List<int>();
            bool hasText = false;
            for (int index = 0; index < characters.Length; index++)
            {
                string character = characters[index];
                hasText |= !String.IsNullOrWhiteSpace(character);
                if (character != "\n")
                {
                    if (!EndsSentence(characters, index, language))
                        continue;

                    while (index + 1 < characters.Length && IsClosingMark(characters[index + 1]))
                        index++;
                    while (index + 1 < characters.Length && String.IsNullOrWhiteSpace(characters[index + 1]))
                    {
                        if (characters[++index] == "\n")
                            break;
                    }
                }

                if (hasText)
                    ends.Add(index);
                hasText = false;
            }
            if (hasText)
                ends.Add(characters.Length - 1);
            return ends;
        }

        public static List<int> EndsByLength(string[] characters, int[] lengths)
        {
            var ends = new List<int>();
            int position = 0;
            foreach (int length in lengths)
            {
                if (length <= 0)
                    break;

                int remaining = length;
                while (position < characters.Length && remaining > 0)
                    remaining -= characters[position++].Length;
                if (remaining != 0)
                    break;
                ends.Add(position - 1);
            }

            if (position != characters.Length || ends.Count != lengths.Length)
                ends.Clear();
            return ends;
        }

        private static bool IsClosingMark(string character)
        {
            return character.Length == 1 && ".!?。！？．…\"'”’」』）)]】》〉｣".IndexOf(character[0]) >= 0;
        }

        private static bool EndsSentence(string[] characters, int index, PracticeLanguage language)
        {
            string mark = characters[index];
            if (mark.Length != 1 || ".!?。！？．".IndexOf(mark[0]) < 0)
                return false;
            if (mark != "." || language != PracticeLanguage.English)
                return true;

            if (index + 1 < characters.Length && Char.IsLetterOrDigit(characters[index + 1], 0))
                return false;

            int start = index;
            while (start > 0 && index - start < 5 &&
                (characters[start - 1] == "." || Char.IsLetter(characters[start - 1], 0)))
                start--;
            string word = String.Join("", characters, start, index - start);
            return !EnglishAbbreviations.Contains(word);
        }
    }

    internal static class ArticleLibrary
    {
        public const int MaxBodyLength = 40000;
        private static readonly string LibraryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiaoZi", "articles.json");
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer
        {
            MaxJsonLength = int.MaxValue
        };

        public static List<Article> Load()
        {
            if (!File.Exists(LibraryPath))
                return new List<Article>();

            return Serializer.Deserialize<List<Article>>(File.ReadAllText(LibraryPath, Encoding.UTF8))
                .Where(article => article != null && !String.IsNullOrWhiteSpace(article.Title) &&
                    !String.IsNullOrWhiteSpace(article.Body) && article.Body.Length <= MaxBodyLength)
                .ToList();
        }

        public static List<Article[]> Save(IList<Article[]> imported)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
            // Load the latest library inside the lock so a second running window cannot erase a new import.
            using (var mutex = new System.Threading.Mutex(false, @"Local\QiaoZi.ArticleLibrary"))
            {
                try
                {
                    try { mutex.WaitOne(); }
                    catch (System.Threading.AbandonedMutexException) { }

                    var articles = Load();
                    var known = articles.Where(article => article.EpisodeId != null).GroupBy(article => new
                    {
                        article.EpisodeId, article.Category, Language = Languages.ForArticle(article)
                    }).ToDictionary(group => group.Key, group => group.ToArray());
                    var saved = new List<Article[]>(imported.Count);
                    int previousCount = articles.Count;
                    foreach (Article[] item in imported)
                    {
                        Article first = item[0];
                        var key = new { first.EpisodeId, first.Category, Language = Languages.ForArticle(first) };
                        Article[] existing;
                        if (first.EpisodeId != null && known.TryGetValue(key, out existing))
                            saved.Add(existing);
                        else
                        {
                            saved.Add(item);
                            articles.AddRange(item);
                            if (first.EpisodeId != null)
                                known.Add(key, item);
                        }
                    }
                    if (previousCount == articles.Count)
                        return saved;
                    string temporary = LibraryPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllText(temporary, Serializer.Serialize(articles), new UTF8Encoding(false));
                        if (File.Exists(LibraryPath))
                            File.Replace(temporary, LibraryPath, null);
                        else
                            File.Move(temporary, LibraryPath);
                    }
                    finally
                    {
                        File.Delete(temporary);
                    }
                    return saved;
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        public static string ReadPlainText(string path, PracticeLanguage language)
        {
            if (new FileInfo(path).Length > 512 * 1024)
                throw new InvalidDataException("TXT 文件过大，请选择 512 KB 以内的文件。");

            byte[] bytes = File.ReadAllBytes(path);
            Encoding[] encodingsWithPreambles =
            {
                new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
                new UTF8Encoding(true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true)
            };
            foreach (Encoding encoding in encodingsWithPreambles)
            {
                byte[] preamble = encoding.GetPreamble();
                if (preamble.SequenceEqual(bytes.Take(preamble.Length)))
                    return encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                int codePage = language == PracticeLanguage.Japanese ? 932 : language == PracticeLanguage.Korean ? 949
                    : language == PracticeLanguage.English ? 1252 : 54936;
                return Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback,
                    DecoderFallback.ExceptionFallback).GetString(bytes);
            }
        }
    }

    internal enum PracticePhase { Ready, Running, Paused, Finished }

    internal sealed class PracticeSession
    {
        private readonly Stopwatch stopwatch = new Stopwatch();
        private readonly bool hasNativeText;
        private readonly PracticeLanguage language;
        public readonly string[] Original;
        public readonly TimeSpan Limit;
        public string[] Typed { get; private set; }
        public PracticePhase Phase { get; private set; }
        public int Correct { get; private set; }
        public int ExtraPunctuation { get; private set; }
        public int Errors { get { return Typed.Length - Correct + ExtraPunctuation; } }
        public bool TimeExpired { get; private set; }

        public PracticeSession(string body, TimeSpan limit, PracticeLanguage practiceLanguage = PracticeLanguage.Chinese)
        {
            Original = Elements(body);
            language = practiceLanguage;
            hasNativeText = Original.Any(IsNativeCharacter);
            Limit = limit;
            Typed = new string[0];
        }

        public TimeSpan Elapsed
        {
            get
            {
                TimeSpan elapsed = stopwatch.Elapsed;
                return Limit > TimeSpan.Zero && elapsed > Limit ? Limit : elapsed;
            }
        }

        public static string[] Elements(string text)
        {
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n').Normalize(NormalizationForm.FormC);
            var indexes = StringInfo.ParseCombiningCharacters(normalized);
            var elements = new string[indexes.Length];
            for (int index = 0; index < indexes.Length; index++)
            {
                int start = indexes[index];
                int end = index + 1 < indexes.Length ? indexes[index + 1] : normalized.Length;
                elements[index] = normalized.Substring(start, end - start);
            }
            return elements;
        }

        public void ApplyInput(string text)
        {
            CheckTime();
            if (Phase == PracticePhase.Finished || Phase == PracticePhase.Paused)
                return;

            bool endsWithLiteralPinyin;
            int extraPunctuation;
            string[] characters = CommittedElements(text, out endsWithLiteralPinyin, out extraPunctuation);
            if (Phase == PracticePhase.Ready)
            {
                if (characters.Length == 0 && extraPunctuation == 0)
                    return;
                Begin();
            }

            Typed = characters;
            ExtraPunctuation = extraPunctuation;
            Correct = 0;
            for (int i = 0; i < Math.Min(Typed.Length, Original.Length); i++)
            {
                if (language == PracticeLanguage.Korean && Typed[i] != Original[i] &&
                    KoreanKeys.IsWordSpace(Original[i]) && KoreanKeys.IsWordSpace(Typed[i]))
                    Typed[i] = Original[i];
                if (Typed[i] == Original[i])
                    Correct++;
            }

            if (Typed.Length >= Original.Length && !endsWithLiteralPinyin)
                Finish(false);
        }

        private string[] CommittedElements(string text, out bool endsWithLiteralPinyin, out int extraPunctuation)
        {
            string[] characters = Elements(text);
            endsWithLiteralPinyin = false;
            extraPunctuation = 0;
            if (!hasNativeText)
                return characters;

            var units = new List<string>(characters.Length);
            int offset = 0;
            int latinRunEnd = 0;
            while (offset < characters.Length)
            {
                int position = units.Count;
                if (position < Original.Length && Char.IsPunctuation(characters[offset], 0) && IsNativeCharacter(Original[position]))
                {
                    extraPunctuation++;
                    offset++;
                    endsWithLiteralPinyin = false;
                    continue;
                }

                if (position + 1 < Original.Length && Char.IsPunctuation(Original[position], 0) &&
                    IsNativeCharacter(Original[position + 1]) && characters[offset] == Original[position + 1])
                {
                    units.Add(null);
                    position++;
                }

                int end = offset + 1;
                bool literalPinyin = IsAsciiLetter(characters[offset]) && IsNativePosition(position);
                if (literalPinyin)
                {
                    if (offset >= latinRunEnd)
                    {
                        latinRunEnd = end;
                        while (latinRunEnd < characters.Length && IsAsciiLetter(characters[latinRunEnd]))
                            latinRunEnd++;
                    }
                    end = language == PracticeLanguage.Chinese
                        ? LiteralPinyinEnd(characters, offset, latinRunEnd, position) : latinRunEnd;
                    if (end == latinRunEnd && end + 1 < characters.Length &&
                        (characters[end] == "'" || characters[end] == "’") && IsAsciiLetter(characters[end + 1]))
                        end++;
                }
                units.Add(end == offset + 1 ? characters[offset] : String.Join("", characters, offset, end - offset));
                endsWithLiteralPinyin = literalPinyin;
                offset = end;
            }
            return units.ToArray();
        }

        private int LiteralPinyinEnd(string[] characters, int start, int end, int position)
        {
            int length = end - start;
            if (length <= MandarinPinyin.MaxSyllableLength &&
                MandarinPinyin.IsSyllablePrefix(String.Join("", characters, start, length)))
                return end;

            // A joined spelling such as "jiejia" can follow the article's syllable boundaries.
            int matched = 0;
            foreach (string reading in MandarinPinyin.GetReadings(Original[position]))
            {
                if (reading.Length >= length || reading.Length <= matched)
                    continue;
                string prefix = String.Join("", characters, start, reading.Length);
                if (String.Equals(reading, prefix, StringComparison.OrdinalIgnoreCase) &&
                    StartsNextReading(characters, start + reading.Length, end, position + 1))
                    matched = reading.Length;
            }
            return matched == 0 ? end : start + matched;
        }

        private bool StartsNextReading(string[] characters, int start, int end, int position)
        {
            if (position >= Original.Length)
                return false;
            string expected = Original[position];
            if (IsAsciiLetter(expected))
                return characters[start] == expected;

            foreach (string reading in MandarinPinyin.GetReadings(expected))
            {
                int length = Math.Min(end - start, reading.Length);
                if (length < 2 && length < reading.Length)
                    continue;
                string prefix = String.Join("", characters, start, length);
                if (reading.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private bool IsNativePosition(int position)
        {
            if (position >= Original.Length)
                return false;
            string expected = Original[position];
            if (IsNativeCharacter(expected))
                return true;
            return (Char.IsPunctuation(expected, 0) || Char.IsWhiteSpace(expected, 0)) &&
                ((position > 0 && IsNativeCharacter(Original[position - 1])) ||
                (position + 1 < Original.Length && IsNativeCharacter(Original[position + 1])));
        }

        private static bool IsAsciiLetter(string character)
        {
            if (character.Length != 1)
                return false;
            char value = Char.ToLowerInvariant(character[0]);
            return value >= 'a' && value <= 'z';
        }

        private static bool IsHan(string character)
        {
            int number = Char.ConvertToUtf32(character, 0);
            return number == 0x3007 || (number >= 0x3400 && number <= 0x4DBF) ||
                (number >= 0x4E00 && number <= 0x9FFF) || (number >= 0xF900 && number <= 0xFAFF) ||
                (number >= 0x20000 && number <= 0x2FA1F) || (number >= 0x30000 && number <= 0x323AF);
        }

        private bool IsNativeCharacter(string character)
        {
            switch (language)
            {
                case PracticeLanguage.Chinese: return IsHan(character);
                case PracticeLanguage.Japanese: return JapaneseReading.IsKana(character[0]) || IsHan(character);
                case PracticeLanguage.Korean: return KoreanKeys.IsHangul(character[0]);
                default: return false;
            }
        }

        public void Begin()
        {
            if (Phase == PracticePhase.Ready)
            {
                Phase = PracticePhase.Running;
                stopwatch.Start();
            }
        }

        public void Complete()
        {
            Finish(false);
        }

        public void CheckTime()
        {
            if (Phase == PracticePhase.Running && Limit > TimeSpan.Zero && stopwatch.Elapsed >= Limit)
                Finish(true);
        }

        public void TogglePause()
        {
            CheckTime();
            if (Phase == PracticePhase.Running)
            {
                stopwatch.Stop();
                Phase = PracticePhase.Paused;
            }
            else if (Phase == PracticePhase.Paused)
            {
                stopwatch.Start();
                Phase = PracticePhase.Running;
            }
        }

        private void Finish(bool expired)
        {
            stopwatch.Stop();
            TimeExpired = expired;
            Phase = PracticePhase.Finished;
        }
    }

    internal sealed class PracticeWindow
    {
        private sealed class MaterialItem
        {
            public Article Segment { get; private set; }
            public MaterialContent Content { get; private set; }
            public OnlineMaterial Online { get; private set; }
            public string Category { get; private set; }
            public string Title { get; private set; }
            public string OriginalTitle { get; private set; }
            public string Preview { get; private set; }
            public string SizeLabel { get; private set; }
            public string Action { get; private set; }

            public MaterialItem(Article segment, bool canContinue)
            {
                Segment = segment;
                Title = segment.Title;
                string[] characters = PracticeSession.Elements(segment.Body);
                Preview = PreviewText(characters);
                SizeLabel = characters.Length.ToString("N0") + " 字符";
                Action = canContinue ? "继续练习" : "开始跟打";
            }

            public MaterialItem(IGrouping<string, MaterialContent> category)
                : this(category.Key, category.Count())
            {
            }

            public MaterialItem(string category, int count)
            {
                Category = Title = category;
                SizeLabel = count + " 项内容";
            }

            public MaterialItem(OnlineMaterial entry, bool downloaded)
            {
                Online = entry;
                Title = entry.Title;
                SizeLabel = Action = downloaded ? "已下载" : "下载并练习";
            }

            public MaterialItem(MaterialContent content, bool segmented, bool canContinue)
            {
                Content = content;
                Title = content.Title;
                if (!String.IsNullOrWhiteSpace(content.First.EpisodeTitle) && content.First.EpisodeTitle != Title)
                    OriginalTitle = content.First.EpisodeTitle;
                int parts = segmented ? content.Segments.Length : 0;
                SizeLabel = (parts > 1 ? parts + " 段 · " : "") + content.CharacterCount.ToString("N0") + " 字符";
                Action = parts > 1 ? "选择分段" : canContinue ? "继续练习" : "开始练习";
            }

            private static string PreviewText(string[] characters)
            {
                const int previewLength = 64;
                return String.Join("", characters, 0, Math.Min(characters.Length, previewLength)).Replace('\n', ' ').Trim()
                    + (characters.Length > previewLength ? "…" : "");
            }
        }

        private const string OnlineProxyPreference = "online-proxy.txt";
        private static readonly string PreferenceDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiaoZi");
        private readonly Window window;
        private readonly ListBox languagePicker;
        private readonly Grid libraryView;
        private readonly Grid practiceView;
        private readonly ItemsControl materials;
        private readonly ScrollViewer materialScroll;
        private readonly Button libraryBackButton;
        private readonly Button onlineLibraryButton;
        private readonly Button onlineRefreshButton;
        private readonly Button onlineProxyButton;
        private readonly TextBlock onlineStatus;
        private readonly CheckBox splitPractice;
        private readonly TextBlock libraryTitle;
        private readonly TextBlock materialCount;
        private readonly TextBlock practiceTitle;
        private readonly TextBlock practiceEpisode;
        private readonly ComboBox practiceMode;
        private readonly ComboBox duration;
        private readonly TextBox input;
        private readonly AnnotatedPassage sourceText;
        private readonly ScrollViewer sourceScroll;
        private readonly Border inputFrame;
        private readonly Button pauseButton;
        private readonly Button restartButton;
        private readonly ProgressBar progress;
        private readonly TextBlock placeholder;
        private readonly StackPanel outcome;
        private readonly TextBlock outcomeTitle;
        private readonly TextBlock outcomeDetail;
        private readonly TextBlock stateLabel;
        private readonly TextBlock inputLabel;
        private readonly TextBlock sourceHeading;
        private readonly TextBlock timeLabel;
        private readonly Run speed;
        private readonly TextBlock accuracy;
        private readonly TextBlock clock;
        private readonly TextBlock percent;
        private readonly TextBlock count;
        private readonly KeyboardGuide keyboardGuide;
        private readonly Border keyboardPanel;
        private readonly CheckBox showKeyboard;
        private readonly List<MaterialContent> contents;
        private readonly OnlineMaterialLibrary onlineLibrary = new OnlineMaterialLibrary(
            Path.Combine(PreferenceDirectory, "OnlineMaterials"));
        private OnlineMaterial[] onlineEntries = new OnlineMaterial[0];
        private OnlineMaterial onlinePracticeEntry;
        private MaterialContent onlinePracticeContent;
        private bool showingOnline;
        private bool onlineCatalogRequested;
        private bool onlineBusy;
        private string onlineNotice;
        private int libraryViewVersion;
        private readonly int[] minutes = { 0, 1, 3, 5 };
        private Article selectedArticle;
        private MaterialContent practiceContent;
        private string selectedCategory;
        private MaterialContent segmentContent;
        private double categoryListOffset;
        private double contentListOffset;
        private double segmentListOffset;
        private PracticeSession session;
        private KeystrokePractice keys;
        private bool reconfiguring;
        private bool resetting;
        private bool composing;
        private string compositionText = "";
        private string committedInput = "";
        private int compositionVersion;
        private bool prefixCheckQueued;
        private bool scrollQueued;

        public PracticeWindow()
        {
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Practice.xaml"))
                window = (Window)XamlReader.Load(resource);

            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Reibo.png"))
            {
                // Display the wordmark and its shadow without the square artwork's outer margins.
                var logo = new BitmapImage();
                logo.BeginInit();
                logo.CacheOption = BitmapCacheOption.OnLoad;
                logo.StreamSource = resource;
                logo.SourceRect = new Int32Rect(72, 364, 1104, 500);
                logo.EndInit();
                logo.Freeze();
                Find<Image>("ReiboWordmark").Source = logo;
            }

            languagePicker = Find<ListBox>("Language");
            libraryView = Find<Grid>("LibraryView");
            practiceView = Find<Grid>("PracticeView");
            materials = Find<ItemsControl>("Materials");
            materialScroll = Find<ScrollViewer>("MaterialScroll");
            libraryBackButton = Find<Button>("LibraryBackButton");
            onlineLibraryButton = Find<Button>("OnlineLibraryButton");
            onlineRefreshButton = Find<Button>("OnlineRefreshButton");
            onlineProxyButton = Find<Button>("OnlineProxyButton");
            onlineStatus = Find<TextBlock>("OnlineStatus");
            string savedProxy = ReadPreference(OnlineProxyPreference);
            if (savedProxy != null)
            {
                try { onlineLibrary.ProxyPrefix = savedProxy; }
                catch (ArgumentException) { onlineNotice = "已恢复默认备用地址，原设置格式无效。"; }
            }
            splitPractice = Find<CheckBox>("SplitPractice");
            splitPractice.IsChecked = ReadPreference("library-mode.txt") == "segments";
            libraryTitle = Find<TextBlock>("LibraryTitle");
            materialCount = Find<TextBlock>("MaterialCount");
            practiceTitle = Find<TextBlock>("PracticeTitle");
            practiceEpisode = Find<TextBlock>("PracticeEpisode");
            practiceMode = Find<ComboBox>("PracticeMode");
            duration = Find<ComboBox>("Duration");
            input = Find<TextBox>("Input");
            sourceScroll = Find<ScrollViewer>("SourceScroll");
            sourceText = new AnnotatedPassage(window.Resources);
            sourceScroll.Content = sourceText;
            inputFrame = Find<Border>("InputFrame");
            pauseButton = Find<Button>("PauseButton");
            restartButton = Find<Button>("RestartButton");
            progress = Find<ProgressBar>("Progress");
            placeholder = Find<TextBlock>("Placeholder");
            outcome = Find<StackPanel>("Outcome");
            outcomeTitle = Find<TextBlock>("OutcomeTitle");
            outcomeDetail = Find<TextBlock>("OutcomeDetail");
            stateLabel = Find<TextBlock>("StateLabel");
            inputLabel = Find<TextBlock>("InputLabel");
            sourceHeading = Find<TextBlock>("SourceHeading");
            timeLabel = Find<TextBlock>("TimeLabel");
            speed = Find<Run>("Speed");
            accuracy = Find<TextBlock>("Accuracy");
            clock = Find<TextBlock>("Clock");
            percent = Find<TextBlock>("Percent");
            count = Find<TextBlock>("Count");
            keyboardGuide = new KeyboardGuide(Find<StackPanel>("KeyRows"), Find<TextBlock>("NextKey"), window.Resources);
            keyboardPanel = Find<Border>("KeyboardPanel");
            showKeyboard = Find<CheckBox>("ShowKeyboard");
            showKeyboard.IsChecked = ReadPreference("keyboard.txt") != "hidden";
            SetKeyboardVisibility();
            showKeyboard.Checked += OnKeyboardPreferenceChanged;
            showKeyboard.Unchecked += OnKeyboardPreferenceChanged;

            var library = new List<Article>();
            library.Add(new Article { Language = "zh", Title = "清晨的街道", Body =
                "清晨，街角的面包店刚刚开门。店员把一篮新烤的面包放在窗边，香味顺着半开的门飘进小巷。送报的人停下自行车，和隔壁的花店老板打了个招呼。\n" +
                "远处传来第一班公交车的声音，几只麻雀从屋檐飞到电线上。风把树叶吹得轻轻摇晃，路上的人不慌不忙，各自走向今天的目的地。" });
            library.Add(new Article { Language = "en", Title = "An early train", Body =
                "The station was quiet when the first train arrived. A few travelers stepped onto the platform, carrying coffee and small bags. Beyond the tracks, the morning light slowly spread across the fields.",
                Translations = new[] { "首班列车进站时，车站里很安静。", "几位旅客拿着咖啡、提着小包走上站台。", "铁轨的另一边，晨光慢慢洒满田野。" } });
            library.Add(new Article { Language = "ja", Title = "駅までの道", Body =
                "朝、駅まで歩きます。通りに小さな本屋があります。店の前には白い花が咲いています。帰りに本を買います。",
                Translations = new[] { "早上，我步行去车站。", "街上有一家小书店。", "店门前开着白色的花。", "回去的路上我会买书。" } });
            library.Add(new Article { Language = "ko", Title = "조용한 아침", Body =
                "오늘은 하늘이 맑습니다. 아침에 책을 읽고 커피를 마십니다. 창문을 열면 시원한 바람이 들어옵니다.",
                Translations = new[] { "今天天空晴朗。", "早上，我读书、喝咖啡。", "打开窗户，凉爽的风就吹了进来。" } });
            library.AddRange(new[]
            {
                new Article { Language = "zh", Title = "问路", Body =
                    "“请问，从这里到图书馆怎么走？”\n“沿着这条路直走，过了路口就能看见。门口有一棵大树。”\n“谢谢，我找到路了。”" },
                new Article { Language = "zh", Title = "雨后的公园", Body =
                    "雨刚停，石板路上还有几个小水坑。有人沿着湖边跑步，有人收起伞，在长椅上坐了一会儿。远处的树叶被雨水洗得发亮。" },
                new Article { Language = "en", Title = "A quick note", Body =
                    "Please leave the blue folder on my desk. I will read it after lunch and bring it to the meeting at three. Thanks for your help!",
                    Translations = new[] { "请把蓝色文件夹放在我的桌上。", "我午饭后会看一下，然后带去参加三点的会议。", "谢谢你的帮忙！" } },
                new Article { Language = "en", Title = "Weekend plans", Body =
                    "\"Do you have plans for Saturday?\"\n\"I am going to the market in the morning. Would you like to meet for coffee afterward?\"\n\"That sounds good.\"",
                    Translations = new[] { "周六你有安排吗？", "我上午要去市场。", "之后要不要一起喝杯咖啡？", "好啊。" } },
                new Article { Language = "ja", Title = "買い物", Body =
                    "「このりんごを二つください。」\n「はい、ありがとうございます。」\n帰りにパン屋へ寄って、明日の朝ごはんも買いました。",
                    Translations = new[] { "请给我两个这种苹果。", "好的，谢谢您。", "回去的路上，我顺道去了面包店，也买了明天的早餐。" } },
                new Article { Language = "ja", Title = "雨上がり", Body =
                    "雨が上がりました。道に小さな水たまりができています。公園を歩くと、木の葉から水が落ちる音が聞こえます。",
                    Translations = new[] { "雨停了。", "路上积起了小水洼。", "在公园里散步时，可以听见水珠从树叶上滴落的声音。" } },
                new Article { Language = "ko", Title = "도서관", Body =
                    "도서관에서 책을 빌렸습니다. 조용한 자리에 앉아 첫 장을 읽었습니다. 이 책은 다음 주에 돌려줄 예정입니다.",
                    Translations = new[] { "我在图书馆借了一本书。", "我找了个安静的座位坐下，读了开头。", "我打算下周还这本书。" } },
                new Article { Language = "ko", Title = "주말 약속", Body =
                    "토요일에 만날까요?\n좋아요. 역 앞에서 열 시에 만나요.\n시간이 있으면 함께 점심도 먹어요.",
                    Translations = new[] { "我们周六见面好吗？", "好啊。", "十点在车站前见。", "有时间的话，我们也一起吃午饭吧。" } }
            });

            try
            {
                library.AddRange(ArticleLibrary.Load());
            }
            catch (Exception error)
            {
                window.ContentRendered += delegate
                {
                    ShowMessage(window, "读取本地文章失败。\n" + error.Message);
                };
            }

            contents = MaterialContent.Group(library);
            languagePicker.ItemsSource = Languages.Names;
            languagePicker.SelectedIndex = 0;
            duration.ItemsSource = new[] { "不限时", "1 分钟", "3 分钟", "5 分钟" };
            duration.SelectedIndex = 0;
            languagePicker.SelectionChanged += delegate
            {
                if (!reconfiguring && languagePicker.SelectedIndex >= 0)
                {
                    ShowLanguageLibrary();
                }
            };
            languagePicker.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs args)
            {
                var source = args.OriginalSource as DependencyObject;
                if ((IsPracticing || selectedCategory != null) && source != null &&
                    ItemsControl.ContainerFromElement(languagePicker, source) is ListBoxItem)
                {
                    ShowLanguageLibrary();
                }
            };
            languagePicker.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Enter && languagePicker.SelectedIndex >= 0)
                {
                    ShowLanguageLibrary();
                    args.Handled = true;
                }
            };
            materials.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnMaterialSelected));
            onlineLibraryButton.Click += async delegate
            {
                showingOnline = !showingOnline;
                if (showingOnline && !onlineCatalogRequested)
                {
                    onlineEntries = onlineLibrary.ReadCatalog();
                    onlineCatalogRequested = onlineEntries.Length != 0;
                }
                ShowLanguageLibrary();
                if (showingOnline && !onlineCatalogRequested)
                    await RefreshOnlineCatalog();
            };
            onlineRefreshButton.Click += async delegate { await RefreshOnlineCatalog(); };
            onlineProxyButton.Click += delegate { ConfigureOnlineProxy(); };
            splitPractice.Checked += OnLibraryModeChanged;
            splitPractice.Unchecked += OnLibraryModeChanged;
            libraryBackButton.Click += delegate
            {
                if (segmentContent != null)
                {
                    segmentContent = null;
                    ShowLibrary(contentListOffset);
                }
                else
                {
                    selectedCategory = null;
                    ShowLibrary(categoryListOffset);
                }
            };
            practiceMode.SelectionChanged += delegate { ResetPractice(false); };
            duration.SelectionChanged += delegate { ResetPractice(false); };
            practiceMode.DropDownClosed += delegate { FocusInput(); };
            duration.DropDownClosed += delegate { FocusInput(); };
            Find<Button>("ImportButton").Click += delegate { ImportArticle(); };
            Find<Button>("BackButton").Click += delegate
            {
                ShowLibrary(segmentContent == null ? contentListOffset : segmentListOffset);
                if (selectedCategory != null)
                    libraryBackButton.Focus();
                else
                    languagePicker.Focus();
            };
            pauseButton.Click += delegate { TogglePause(); };
            restartButton.Click += delegate { ResetPractice(true); };
            window.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnPracticeKey), true);
            window.PreviewKeyDown += OnShortcut;

            input.TextChanged += delegate { ReadInput(); };
            input.AddHandler(TextCompositionManager.PreviewTextInputStartEvent,
                new TextCompositionEventHandler(OnComposition), true);
            input.AddHandler(TextCompositionManager.PreviewTextInputUpdateEvent,
                new TextCompositionEventHandler(OnComposition), true);
            input.AddHandler(TextCompositionManager.PreviewTextInputEvent,
                new TextCompositionEventHandler(OnCompositionFinished), true);
            DataObject.AddPastingHandler(input, delegate(object sender, DataObjectPastingEventArgs args)
            {
                args.CancelCommand();
            });
            sourceScroll.SizeChanged += delegate { QueueCursorScroll(); };
            sourceScroll.ScrollChanged += delegate
            {
                sourceText.SetViewport(sourceScroll.VerticalOffset, sourceScroll.ViewportHeight);
            };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                if (session == null || session.Phase != PracticePhase.Running)
                    return;
                session.CheckTime();
                RefreshMetrics();
                if (session.Phase == PracticePhase.Finished)
                    ShowPhase();
            };
            window.Closed += delegate { timer.Stop(); };
            ShowLibrary();
            timer.Start();
        }

        [STAThread]
        public static void Main()
        {
            var application = new Application();
            application.Run(new PracticeWindow().window);
        }

        private T Find<T>(string name) where T : class
        {
            return (T)window.FindName(name);
        }

        private static string ReadPreference(string file)
        {
            try { return File.ReadAllText(Path.Combine(PreferenceDirectory, file)).Trim(); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private void SetKeyboardVisibility()
        {
            keyboardPanel.Visibility = showKeyboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnKeyboardPreferenceChanged(object sender, RoutedEventArgs args)
        {
            SetKeyboardVisibility();
            WritePreference("keyboard.txt", showKeyboard.IsChecked == true ? "visible" : "hidden");
            FocusInput();
        }

        private static bool WritePreference(string file, string value)
        {
            try
            {
                Directory.CreateDirectory(PreferenceDirectory);
                File.WriteAllText(Path.Combine(PreferenceDirectory, file), value);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void OnLibraryModeChanged(object sender, RoutedEventArgs args)
        {
            bool segmented = splitPractice.IsChecked == true;
            WritePreference("library-mode.txt", segmented ? "segments" : "whole");
            double offset = materialScroll.VerticalOffset;
            if (!segmented && segmentContent != null)
            {
                segmentContent = null;
                offset = contentListOffset;
            }
            if (!IsPracticing)
                ShowLibrary(offset);
        }

        private PracticeLanguage SelectedLanguage { get { return (PracticeLanguage)languagePicker.SelectedIndex; } }
        private bool IsPracticing { get { return practiceView.Visibility == Visibility.Visible; } }

        private void ShowLanguageLibrary()
        {
            selectedCategory = null;
            segmentContent = null;
            categoryListOffset = contentListOffset = segmentListOffset = 0;
            ShowLibrary();
        }

        private void ShowLibrary(double offset = 0)
        {
            libraryViewVersion++;
            if (IsPracticing && session != null && session.Phase == PracticePhase.Running)
                TogglePause();

            practiceView.Visibility = Visibility.Collapsed;
            libraryView.Visibility = Visibility.Visible;
            ShowOnlineStatus();
            PracticeLanguage language = SelectedLanguage;
            string languageName = Languages.Names[(int)language];
            var available = contents.Where(content => content.Language == language);
            materials.ItemTemplate = (DataTemplate)window.FindResource(selectedCategory == null ? "LibraryCategoryRow" : "LibraryEntryRow");
            libraryBackButton.Visibility = selectedCategory == null ? Visibility.Collapsed : Visibility.Visible;
            string backLabel = segmentContent == null ? "返回分类" : "返回内容";
            libraryBackButton.Content = "‹ " + backLabel;
            System.Windows.Automation.AutomationProperties.SetName(libraryBackButton, backLabel);
            if (segmentContent != null)
            {
                libraryTitle.Text = segmentContent.Title;
                Article[] parts = segmentContent.Segments;
                materialCount.Text = languageName + " / " + selectedCategory + "  ·  " + parts.Length + " 段";
                materials.ItemsSource = parts.Select(part => new MaterialItem(part, CanResume(part))).ToArray();
            }
            else if (showingOnline)
            {
                var entries = onlineEntries.Where(entry => entry.Language == language);
                if (selectedCategory == null)
                {
                    var categories = entries.GroupBy(entry => entry.Category).ToArray();
                    libraryTitle.Text = languageName + " 在线素材库";
                    materialCount.Text = categories.Length + " 个分类";
                    materials.ItemsSource = categories.Select(category => new MaterialItem(category.Key, category.Count())).ToArray();
                }
                else
                {
                    var category = entries.Where(entry => entry.Category == selectedCategory).ToArray();
                    libraryTitle.Text = selectedCategory;
                    materialCount.Text = languageName + " / 在线素材库  ·  " + category.Length + " 项内容";
                    materials.ItemsSource = category.Select(entry => new MaterialItem(entry, onlineLibrary.HasDownload(entry))).ToArray();
                }
            }
            else if (selectedCategory != null)
            {
                libraryTitle.Text = selectedCategory;
                var entries = available.Where(content => content.Category == selectedCategory).ToArray();
                materialCount.Text = languageName + "  ·  " + entries.Length + " 项内容";
                materials.ItemsSource = entries.Select(content => new MaterialItem(content, splitPractice.IsChecked == true,
                    content == practiceContent && CanResume(content.Whole))).ToArray();
            }
            else
            {
                var categories = available.GroupBy(content => content.Category)
                    .OrderBy(group => group.Key == Article.DefaultCategory).ToArray();
                libraryTitle.Text = languageName + " 素材库";
                materialCount.Text = categories.Length + " 个分类";
                materials.ItemsSource = categories.Select(category => new MaterialItem(category)).ToArray();
            }
            materialScroll.ScrollToVerticalOffset(offset);
        }

        private bool CanResume(Article article)
        {
            return ReferenceEquals(article, selectedArticle) && session != null && session.Phase == PracticePhase.Paused;
        }

        private void ShowOnlineStatus()
        {
            onlineLibraryButton.Content = showingOnline ? "本地素材库" : "在线素材库";
            onlineRefreshButton.Visibility = showingOnline && segmentContent == null ? Visibility.Visible : Visibility.Collapsed;
            onlineProxyButton.Visibility = onlineRefreshButton.Visibility;
            onlineRefreshButton.IsEnabled = !onlineBusy;
            onlineProxyButton.IsEnabled = !onlineBusy;
            onlineStatus.Text = showingOnline ? onlineNotice : null;
            onlineStatus.Visibility = String.IsNullOrEmpty(onlineStatus.Text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ConfigureOnlineProxy()
        {
            var dialog = new Window
            {
                Owner = window, Title = "在线素材备用地址", Width = 490,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Height, ShowInTaskbar = false, Background = window.Background,
                Foreground = window.Foreground, FontFamily = window.FontFamily, FontSize = 14
            };
            var panel = new StackPanel { Margin = new Thickness(22) };
            dialog.Content = panel;
            var address = new TextBox
            {
                Text = onlineLibrary.ProxyPrefix, MaxLength = 1024, MinHeight = 34, Padding = new Thickness(8, 5, 8, 5),
                Style = (Style)window.FindResource("ThemedTextEntry")
            };
            panel.Children.Add(new Label { Content = "备用前缀", Target = address, Padding = new Thickness(0, 0, 0, 6) });
            panel.Children.Add(address);
            System.Windows.Automation.AutomationProperties.SetName(address, "备用前缀");
            panel.Children.Add(new TextBlock
            {
                Text = "GitHub 直连失败时使用。例如 " + OnlineMaterialLibrary.DefaultProxyPrefix + "。留空可关闭。",
                Style = (Style)window.FindResource("FieldLabel"), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0)
            });
            var error = new TextBlock
            {
                Foreground = (Brush)window.FindResource("Danger"), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0), Visibility = Visibility.Collapsed
            };
            panel.Children.Add(error);
            var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            panel.Children.Add(footer);
            var restore = new Button { Content = "恢复默认", Style = (Style)window.FindResource("ButtonBase") };
            DockPanel.SetDock(restore, Dock.Left);
            footer.Children.Add(restore);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            footer.Children.Add(actions);
            actions.Children.Add(new Button { Content = "取消", IsCancel = true, Style = (Style)window.FindResource("ButtonBase") });
            var save = new Button { Content = "保存", IsDefault = true, Style = (Style)window.FindResource("PrimaryButton"),
                Margin = new Thickness(8, 0, 0, 0) };
            actions.Children.Add(save);
            restore.Click += delegate { address.Text = OnlineMaterialLibrary.DefaultProxyPrefix; };
            address.TextChanged += delegate { error.Visibility = Visibility.Collapsed; };
            save.Click += delegate
            {
                try
                {
                    string prefix = OnlineMaterialLibrary.NormalizeProxyPrefix(address.Text);
                    if (!WritePreference(OnlineProxyPreference, prefix))
                    {
                        error.Text = "无法保存设置，请检查本地设置目录的写入权限。";
                        error.Visibility = Visibility.Visible;
                        return;
                    }
                    onlineLibrary.ProxyPrefix = prefix;
                    onlineNotice = prefix.Length == 0 ? "备用地址已关闭。" : "备用地址已保存。";
                    dialog.DialogResult = true;
                }
                catch (ArgumentException ex)
                {
                    error.Text = ex.Message;
                    error.Visibility = Visibility.Visible;
                    address.Focus();
                }
            };
            dialog.Loaded += delegate { address.Focus(); address.SelectAll(); };
            if (dialog.ShowDialog() == true)
                ShowOnlineStatus();
        }

        private async Task RefreshOnlineCatalog()
        {
            if (onlineBusy)
                return;
            onlineBusy = true;
            onlineCatalogRequested = true;
            onlineNotice = "正在读取 GitHub 素材目录…";
            ShowOnlineStatus();
            try
            {
                onlineEntries = await Task.Run(() => onlineLibrary.RefreshCatalog());
                onlineNotice = onlineLibrary.LastFetchUsedProxy ? "目录已通过备用地址更新。" : null;
                if (showingOnline && selectedCategory != null &&
                    !onlineEntries.Any(entry => entry.Language == SelectedLanguage && entry.Category == selectedCategory))
                    selectedCategory = null;
            }
            catch (WebException)
            {
                onlineNotice = onlineEntries.Length > 0 ? "在线目录连接失败，已下载的素材可以离线练习。"
                    : "在线目录连接失败，请检查网络或备用地址。";
            }
            catch (InvalidDataException error) { onlineNotice = error.Message; }
            catch (IOException) { onlineNotice = "无法保存在线目录，请重试。"; }
            catch (UnauthorizedAccessException) { onlineNotice = "无法写入本地在线素材文件夹。"; }
            finally
            {
                onlineBusy = false;
                if (showingOnline && !IsPracticing)
                    ShowLibrary(materialScroll.VerticalOffset);
            }
        }

        private async Task OpenOnlineMaterial(OnlineMaterial entry)
        {
            if (onlineBusy)
                return;
            if (onlinePracticeEntry != null && entry.Key == onlinePracticeEntry.Key &&
                entry.Digest == onlinePracticeEntry.Digest && practiceContent == onlinePracticeContent &&
                session != null && session.Phase == PracticePhase.Paused)
            {
                ChooseContent(onlinePracticeContent, false);
                return;
            }

            int viewVersion = libraryViewVersion;
            onlineBusy = true;
            onlineNotice = onlineLibrary.HasDownload(entry)
                ? "正在打开「" + entry.Title + "」…" : "正在下载「" + entry.Title + "」…";
            ShowOnlineStatus();
            MaterialContent content = null;
            try
            {
                content = await Task.Run(() => onlineLibrary.GetMaterial(entry));
                onlineNotice = null;
            }
            catch (WebException) { onlineNotice = "这篇素材下载失败，请检查网络或备用地址。"; }
            catch (InvalidDataException error) { onlineNotice = error.Message; }
            catch (IOException) { onlineNotice = "无法读取或保存这篇素材，请重试。"; }
            catch (UnauthorizedAccessException) { onlineNotice = "无法写入本地在线素材文件夹。"; }
            finally
            {
                onlineBusy = false;
                ShowOnlineStatus();
            }
            if (content == null || !showingOnline || IsPracticing)
                return;
            if (viewVersion != libraryViewVersion)
            {
                ShowLibrary(materialScroll.VerticalOffset);
                return;
            }
            onlinePracticeEntry = entry;
            onlinePracticeContent = content;
            ChooseContent(content, false);
        }

        private async void OnMaterialSelected(object sender, RoutedEventArgs args)
        {
            var button = args.OriginalSource as Button;
            var item = button == null ? null : button.DataContext as MaterialItem;
            if (item == null)
                return;
            if (item.Category != null)
            {
                categoryListOffset = materialScroll.VerticalOffset;
                selectedCategory = item.Category;
                ShowLibrary();
            }
            else if (item.Content != null)
            {
                contentListOffset = materialScroll.VerticalOffset;
                ChooseContent(item.Content, false);
            }
            else if (item.Online != null)
            {
                contentListOffset = materialScroll.VerticalOffset;
                await OpenOnlineMaterial(item.Online);
            }
            else
            {
                segmentListOffset = materialScroll.VerticalOffset;
                OpenArticle(segmentContent, item.Segment);
            }
        }

        private void ChooseContent(MaterialContent content, bool startFirstSegment)
        {
            if (!showingOnline)
                selectedCategory = content.Category;
            segmentContent = splitPractice.IsChecked == true && content.Segments.Length > 1 ? content : null;
            segmentListOffset = 0;
            if (segmentContent == null)
                OpenArticle(content, content.Whole);
            else if (startFirstSegment)
                OpenArticle(content, content.Segments[0]);
            else
                ShowLibrary();
        }

        private void OpenArticle(MaterialContent content, Article article)
        {
            reconfiguring = true;
            PracticeLanguage language = Languages.ForArticle(article);
            languagePicker.SelectedIndex = (int)language;
            int mode = Math.Max(0, practiceMode.SelectedIndex);
            string[] keyModeNames = { "拼音键位", "英文键位", "罗马字键位", "两套式键位" };
            practiceMode.ItemsSource = new[] { "输入法跟打", keyModeNames[(int)language] };
            practiceMode.SelectedIndex = mode;
            reconfiguring = false;
            practiceContent = content;
            practiceTitle.Text = segmentContent == null ? content.Title : article.Title;
            practiceEpisode.Text = Languages.Names[(int)language] + " / " + content.Category +
                (segmentContent == null ? "" : " / " + content.Title);
            practiceEpisode.Visibility = Visibility.Visible;
            libraryView.Visibility = Visibility.Collapsed;
            practiceView.Visibility = Visibility.Visible;
            if (CanResume(article))
            {
                TogglePause();
                return;
            }

            selectedArticle = article;
            ResetPractice(true);
        }

        private void ConfigureInput(bool textMode, PracticeLanguage language)
        {
            InputMethod.SetIsInputMethodEnabled(input, textMode);
            input.FontFamily = language == PracticeLanguage.Japanese ? AnnotatedPassage.JapaneseFontFamily
                : new FontFamily(language == PracticeLanguage.Korean ? "Malgun Gothic" : "Georgia, Microsoft YaHei");
            input.FontWeight = language == PracticeLanguage.Japanese ? AnnotatedPassage.JapaneseTextWeight : FontWeights.Normal;
        }

        private void ResetPractice(bool focusInput)
        {
            if (reconfiguring || !IsPracticing || selectedArticle == null || duration.SelectedIndex < 0)
                return;
            PracticeLanguage language = Languages.ForArticle(selectedArticle);
            session = new PracticeSession(selectedArticle.Body, TimeSpan.FromMinutes(minutes[duration.SelectedIndex]), language);
            resetting = true;
            composing = false;
            compositionText = "";
            committedInput = "";
            compositionVersion++;
            bool textMode = practiceMode.SelectedIndex == 0;
            KeyStroke[][] plan = sourceText.SetArticle(session.Original, keyboardGuide, language,
                selectedArticle.Translations, selectedArticle.TranslationLengths);
            keys = textMode ? null : new KeystrokePractice(plan, sourceText.GroupLengths);
            ConfigureInput(textMode, language);
            input.Clear();
            sourceHeading.Text = language == PracticeLanguage.Japanese || language == PracticeLanguage.Korean
                ? "原文与读音" : "原文";
            inputLabel.Text = textMode ? "输入区" : "已跟打";
            placeholder.Text = textMode ? "用当前输入法在这里跟打…" : "按原文下方的键位开始…";
            resetting = false;
            sourceScroll.ScrollToTop();
            RefreshMetrics();
            ShowPhase();
            if (focusInput)
                FocusInput();
        }

        private void ReadInput()
        {
            if (session == null || keys != null)
                return;
            placeholder.Visibility = input.Text.Length == 0 && session.Phase == PracticePhase.Ready
                ? Visibility.Visible : Visibility.Collapsed;
            if (resetting || composing || session.Phase == PracticePhase.Paused || session.Phase == PracticePhase.Finished)
                return;

            ApplyCommittedInput(input.Text);
        }

        private void ApplyCommittedInput(string text)
        {
            committedInput = text;
            PracticePhase previousPhase = session.Phase;
            session.ApplyInput(text);
            RefreshAfterInput(previousPhase);
        }

        private int Position
        {
            get
            {
                if (keys == null)
                    return Math.Min(session.Typed.Length, session.Original.Length);
                return keys.Done && keys.Correct == 0 ? 0 : keys.Position;
            }
        }

        private void RefreshAfterInput(PracticePhase previousPhase)
        {
            RefreshMetrics();
            if (previousPhase != session.Phase)
                ShowPhase();
            else
            {
                RefreshGuides();
                RefreshInputStatus();
            }
            QueueCursorScroll();
        }

        private void QueueCursorScroll()
        {
            if (scrollQueued || session == null || Position >= session.Original.Length)
                return;

            scrollQueued = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                scrollQueued = false;
                if (!sourceText.IsLoaded || Position >= session.Original.Length)
                    return;

                var row = sourceText.RowBoundsFor(Math.Max(Position, sourceText.PreviewPosition));
                double top = row.Top;
                double bottom = row.Bottom;
                if (top < sourceScroll.VerticalOffset)
                    sourceScroll.ScrollToVerticalOffset(Math.Max(0, top - 8));
                else if (bottom + 12 > sourceScroll.VerticalOffset + sourceScroll.ViewportHeight)
                    sourceScroll.ScrollToVerticalOffset(Math.Min(top, bottom + 12 - sourceScroll.ViewportHeight));
            }));
        }

        private void RefreshMetrics()
        {
            int correct = keys == null ? session.Correct : keys.Correct;
            int typed = keys == null ? session.Correct + session.Errors : keys.Correct + keys.Errors;
            int correctGlyphs = keys == null ? session.Correct : keys.CompletedGlyphs;
            int position = Position;
            int percentage = 100 * position / session.Original.Length;
            bool timed = session.Limit > TimeSpan.Zero;
            TimeSpan elapsed = session.Elapsed;
            int seconds = timed ? (int)Math.Ceiling((session.Limit - elapsed).TotalSeconds)
                : (int)elapsed.TotalSeconds;
            timeLabel.Text = timed ? "剩余时间" : "用时";
            clock.Text = String.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
            speed.Text = typed == 0 ? "—" : Math.Round(correctGlyphs * 60 / Math.Max(1, elapsed.TotalSeconds)).ToString();
            accuracy.Text = typed == 0 ? "—" : String.Format("{0:0}%", correct * 100.0 / typed);
            percent.Text = percentage + "%";
            progress.Value = percentage;
            count.Text = String.Format("{0} / {1} 字符", position, session.Original.Length);
        }

        private void ShowPhase()
        {
            bool finished = session.Phase == PracticePhase.Finished;
            bool paused = session.Phase == PracticePhase.Paused;
            if (finished)
            {
                composing = false;
                compositionText = "";
                compositionVersion++;
            }
            RefreshGuides();
            input.IsReadOnly = keys != null || paused || finished;
            inputFrame.Visibility = finished ? Visibility.Collapsed : Visibility.Visible;
            outcome.Visibility = finished ? Visibility.Visible : Visibility.Collapsed;
            placeholder.Visibility = session.Phase == PracticePhase.Ready && input.Text.Length == 0
                ? Visibility.Visible : Visibility.Collapsed;
            pauseButton.IsEnabled = paused || session.Phase == PracticePhase.Running;
            pauseButton.Content = paused ? "继续  Esc" : "暂停  Esc";
            restartButton.Content = finished ? "再练一次  F2" : "重新开始  F2";
            practiceMode.IsEnabled = duration.IsEnabled = !paused && session.Phase != PracticePhase.Running;
            RefreshInputStatus();

            if (finished)
            {
                outcomeTitle.Text = session.TimeExpired ? "时间到" : "练习完成";
                outcomeDetail.Text = String.Format("正确 {0} {2}    错误 {1} {2}    用时 {3:00}:{4:00}",
                    keys == null ? session.Correct : keys.Correct,
                    keys == null ? session.Errors : keys.Errors, keys == null ? "字符" : "键",
                    (int)session.Elapsed.TotalMinutes, session.Elapsed.Seconds);
                restartButton.Focus();
            }
        }

        private void RefreshInputStatus()
        {
            switch (session.Phase)
            {
                case PracticePhase.Ready:
                    stateLabel.Text = keys == null ? "确认上屏后核对"
                        : keys.Done ? "这篇文章请使用输入法跟打" : "输入即开始计时";
                    break;
                case PracticePhase.Running:
                    if (keys != null)
                        stateLabel.Text = "错键可直接重试";
                    else if (composing)
                        stateLabel.Text = "正在输入，确认上屏后核对";
                    else if (session.ExtraPunctuation > 0)
                        stateLabel.Text = String.Format("多输入 {0} 个标点，退格可修正", session.ExtraPunctuation);
                    else
                        stateLabel.Text = "上屏后核对，退格可修正";
                    break;
                case PracticePhase.Paused: stateLabel.Text = "已暂停 · Esc 继续"; break;
                case PracticePhase.Finished: stateLabel.Text = "本次成绩"; break;
            }
        }

        private void FocusInput()
        {
            if (!IsPracticing || session == null || session.Phase == PracticePhase.Paused || session.Phase == PracticePhase.Finished)
                return;
            input.Focus();
        }

        private void TogglePause()
        {
            session.TogglePause();
            if (keys == null && session.Phase == PracticePhase.Running && !composing)
                ReadInput();
            RefreshMetrics();
            ShowPhase();
            FocusInput();
        }

        private void OnPracticeKey(object sender, KeyEventArgs args)
        {
            if (!input.IsKeyboardFocused ||
                (session.Phase != PracticePhase.Ready && session.Phase != PracticePhase.Running))
                return;

            Key pressed = args.Key;
            if (pressed == Key.ImeProcessed)
                pressed = args.ImeProcessedKey;
            else if (pressed == Key.System)
                pressed = args.SystemKey;

            if (keys == null)
            {
                if (pressed == Key.CapsLock)
                    RefreshGuides();
                return;
            }

            Key normalized = KeyboardGuide.NormalizeKey(pressed);
            ModifierKeys modifiers = Keyboard.Modifiers;
            if (!keys.Done && keyboardGuide.IsTypingKey(normalized) &&
                (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
            {
                args.Handled = true;
                PressPracticeKey(normalized, (modifiers & ModifierKeys.Shift) != 0);
            }
            else if (pressed == Key.CapsLock)
                RefreshGuides();
        }

        private void PressPracticeKey(Key key, bool shift)
        {
            PracticePhase previousPhase = session.Phase;
            session.CheckTime();
            if (session.Phase != PracticePhase.Finished)
            {
                int previousPosition = keys.Position;
                session.Begin();
                keys.Press(key, shift);
                if (keys.Position > previousPosition)
                {
                    input.AppendText(String.Join("", session.Original, previousPosition, keys.Position - previousPosition));
                    input.CaretIndex = input.Text.Length;
                    input.ScrollToEnd();
                }
                if (keys.Done)
                    session.Complete();
            }
            RefreshAfterInput(previousPhase);
        }

        private void OnComposition(object sender, TextCompositionEventArgs args)
        {
            if (keys != null || resetting || session.Phase == PracticePhase.Paused || session.Phase == PracticePhase.Finished)
                return;

            composing = true;
            compositionText = args.TextComposition.CompositionText;
            compositionVersion++;
            if (session.Phase == PracticePhase.Ready && !String.IsNullOrEmpty(compositionText))
            {
                session.Begin();
                ShowPhase();
            }
            else
            {
                RefreshInputStatus();
                RefreshGuides();
            }
            QueueConfirmedPrefixCheck();
            QueueCursorScroll();
        }

        private void QueueConfirmedPrefixCheck()
        {
            if (prefixCheckQueued || String.IsNullOrEmpty(compositionText))
                return;
            prefixCheckQueued = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                prefixCheckQueued = false;
                if (!composing || String.IsNullOrEmpty(compositionText) || session.Phase != PracticePhase.Running)
                    return;

                string text = input.Text;
                int endOfPrefix = text.Length - compositionText.Length;
                // For an appended composition, only an exact preedit suffix can be excluded safely.
                if (endOfPrefix > committedInput.Length && input.CaretIndex >= endOfPrefix &&
                    text.StartsWith(committedInput, StringComparison.Ordinal) &&
                    text.EndsWith(compositionText, StringComparison.Ordinal))
                    ApplyCommittedInput(text.Substring(0, endOfPrefix));
            }));
        }

        private void OnCompositionFinished(object sender, TextCompositionEventArgs args)
        {
            if (!composing)
                return;

            int version = compositionVersion;
            // The text box can raise TextChanged while replacing the IME's composition with the committed text.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (!composing || version != compositionVersion)
                    return;

                composing = false;
                compositionText = "";
                ReadInput();
                RefreshInputStatus();
            }));
        }

        private void RefreshGuides()
        {
            string[] original = session.Original;
            int position = Position;
            bool active = session.Phase != PracticePhase.Finished;
            bool paused = session.Phase == PracticePhase.Paused;
            bool pending = active && !paused && composing && !String.IsNullOrEmpty(compositionText);
            sourceText.ShowFeedback(session.Typed, keys, active, pending ? compositionText : "");
            string target = null;
            bool canConfirm = false;
            KeyStroke next = null;
            if (active && keys != null)
            {
                target = position < original.Length ? original[position] : null;
                next = keys.Current;
            }
            else if (active)
                next = sourceText.InputMethodHint(out target, out canConfirm);
            keyboardGuide.ShowTarget(next, target, paused, pending, canConfirm);
        }

        private void OnShortcut(object sender, KeyEventArgs args)
        {
            if (!IsPracticing || composing || args.Key == Key.ImeProcessed ||
                practiceMode.IsDropDownOpen || duration.IsDropDownOpen)
                return;

            if (args.Key == Key.F2)
            {
                args.Handled = true;
                ResetPractice(true);
            }
            else if (args.Key == Key.Escape && pauseButton.IsEnabled)
            {
                args.Handled = true;
                TogglePause();
            }
        }

        private void ImportArticle()
        {
            libraryViewVersion++;
            bool resume = IsPracticing && session != null && session.Phase == PracticePhase.Running;
            if (resume)
                TogglePause();

            List<Article[]> imported = ImportWindow.Show(window, SelectedLanguage, contents, showingOnline ? null : selectedCategory);
            if (imported != null)
            {
                try
                {
                    SaveImported(imported);
                    return;
                }
                catch (Exception error)
                {
                    ShowMessage(window, "保存素材失败。\n" + error.Message);
                }
            }

            if (resume && session.Phase == PracticePhase.Paused)
                TogglePause();
            FocusInput();
        }

        private void SaveImported(List<Article[]> imported)
        {
            var saved = ArticleLibrary.Save(imported);
            showingOnline = false;
            MaterialContent firstContent = null;
            foreach (Article[] entry in saved)
            {
                Article first = entry[0];
                MaterialContent content = first.EpisodeKey == null ? null : contents.FirstOrDefault(item =>
                    item.Language == Languages.ForArticle(first) && item.Category == first.Category && item.First.EpisodeKey == first.EpisodeKey);
                if (content == null)
                {
                    content = MaterialContent.Group(entry).Single();
                    contents.Add(content);
                }
                if (firstContent == null)
                    firstContent = content;
            }
            categoryListOffset = contentListOffset = segmentListOffset = 0;
            if (saved.Count == 1)
            {
                ChooseContent(firstContent, true);
                return;
            }
            reconfiguring = true;
            languagePicker.SelectedIndex = (int)firstContent.Language;
            reconfiguring = false;
            selectedCategory = firstContent.Category;
            segmentContent = null;
            ShowLibrary();
        }

        internal static void ShowMessage(Window owner, string message)
        {
            MessageBox.Show(owner, message, "ReiboType", MessageBoxButton.OK, MessageBoxImage.Information);
        }

    }

    internal static class ImportWindow
    {
        public static List<Article[]> Show(Window owner, PracticeLanguage currentLanguage, IList<MaterialContent> contents, string initialCategory)
        {
            var dialog = new Window
            {
                Title = "导入素材",
                Owner = owner,
                Width = 550,
                Height = 590,
                MinWidth = 450,
                MinHeight = 460,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = owner.Background,
                Foreground = owner.Foreground,
                FontFamily = owner.FontFamily,
                FontSize = 14,
                ShowInTaskbar = false
            };
            dialog.Resources[typeof(TextBox)] = owner.FindResource("ThemedTextEntry");
            dialog.Resources[SystemColors.HighlightBrushKey] = owner.FindResource("AccentSelected");
            dialog.Resources[SystemColors.HighlightTextBrushKey] = owner.FindResource("Ink");
            dialog.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = owner.FindResource("AccentPale");
            var outer = new DockPanel { Margin = new Thickness(22) };
            dialog.Content = outer;
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            outer.Children.Add(footer);
            var choose = new Button { Content = "打开文件…", Style = (Style)owner.FindResource("ButtonBase"), ToolTip = "TXT 原文或 JSON 素材包" };
            var template = new Button { Content = "保存模板…", Style = (Style)owner.FindResource("ButtonBase"), Margin = new Thickness(6, 0, 0, 0) };
            footer.Children.Add(choose);
            footer.Children.Add(template);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            footer.Children.Add(actions);
            var cancel = new Button { Content = "取消", IsCancel = true, Style = (Style)owner.FindResource("ButtonBase") };
            var save = new Button { Content = "保存并练习", Style = (Style)owner.FindResource("PrimaryButton"), Margin = new Thickness(8, 0, 0, 0) };
            actions.Children.Add(cancel);
            actions.Children.Add(save);

            var panels = new Grid();
            outer.Children.Add(panels);
            var layout = new DockPanel();
            panels.Children.Add(layout);
            var preview = new DockPanel { Visibility = Visibility.Collapsed };
            panels.Children.Add(preview);
            var previewTop = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(previewTop, Dock.Top);
            preview.Children.Add(previewTop);
            var edit = new Button { Content = "返回填写", Style = (Style)owner.FindResource("ButtonBase") };
            DockPanel.SetDock(edit, Dock.Right);
            previewTop.Children.Add(edit);
            var summary = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
            previewTop.Children.Add(summary);
            var titles = new ListBox();
            AutomationName(titles, "待导入的内容");
            preview.Children.Add(titles);
            var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = true };
            DockPanel.SetDock(heading, Dock.Top);
            layout.Children.Add(heading);
            var title = new TextBox { Padding = new Thickness(8, 5, 8, 5), MaxLength = 80, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationName(title, "素材标题");
            heading.Children.Add(new Label { Content = "标题", Target = title, Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            heading.Children.Add(title);

            var languageRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(languageRow, Dock.Top);
            layout.Children.Add(languageRow);
            var language = new ComboBox { ItemsSource = Languages.Names, SelectedIndex = (int)currentLanguage,
                Width = 126, Style = (Style)owner.FindResource("Picker") };
            AutomationName(language, "素材语言");
            languageRow.Children.Add(new Label { Content = "语言", Target = language,
                Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            languageRow.Children.Add(language);
            var subtitle = new CheckBox { Content = "每行一句", Style = (Style)owner.FindResource("KeyboardSwitch"), Margin = new Thickness(15, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center };
            languageRow.Children.Add(subtitle);

            var categoryRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(categoryRow, Dock.Top);
            layout.Children.Add(categoryRow);
            var category = new ComboBox { IsEditable = true, IsTextSearchEnabled = false,
                Style = (Style)owner.FindResource("Picker"), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "选择已有分类，也可以直接输入新的分类名称" };
            AutomationName(category, "素材分类");
            categoryRow.Children.Add(new Label { Content = "分类", Target = category, Padding = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center });
            categoryRow.Children.Add(category);

            var translationPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(translationPanel, Dock.Bottom);
            layout.Children.Add(translationPanel);
            var translation = new TextBox
            {
                AcceptsReturn = true,
                Height = 85,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(9)
            };
            var translationLabel = new Label { Target = translation, Padding = new Thickness(0, 0, 0, 6) };
            translationPanel.Children.Add(translationLabel);
            translationPanel.Children.Add(translation);
            AutomationName(translation, "中文译文，每行对应正文一句");
            var body = new TextBox
            {
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(9)
            };
            var label = new Label { Target = body, Padding = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(label, Dock.Top);
            layout.Children.Add(label);
            layout.Children.Add(body);
            AutomationName(body, "素材原文");

            Action updateFields = delegate
            {
                label.Content = subtitle.IsChecked == true ? "原文（每行一句）" : "原文";
                translationLabel.Content = subtitle.IsChecked == true ? "中文译文（可选，逐行对应，缺译可留空）" : "中文译文（可选，每行对应原文一句）";
            };
            Action updateCategories = delegate
            {
                var selected = (PracticeLanguage)language.SelectedIndex;
                category.ItemsSource = contents.Where(item => item.Language == selected)
                    .Select(item => item.Category).Distinct().ToArray();
                category.Text = selected == currentLanguage && initialCategory != null ? initialCategory : Article.DefaultCategory;
                updateFields();
            };
            language.SelectionChanged += delegate { updateCategories(); };
            subtitle.Checked += delegate { updateFields(); };
            subtitle.Unchecked += delegate { updateFields(); };
            updateCategories();

            List<Article[]> imported = null;
            List<Article[]> pending = null;
            Action showEditor = delegate
            {
                pending = null;
                preview.Visibility = Visibility.Collapsed;
                layout.Visibility = Visibility.Visible;
                save.Content = "保存并练习";
                body.Focus();
            };
            edit.Click += delegate { showEditor(); };
            save.Click += delegate
            {
                if (pending != null)
                {
                    imported = pending;
                    dialog.DialogResult = true;
                    return;
                }
                var selectedLanguage = (PracticeLanguage)language.SelectedIndex;
                string itemTitle = String.IsNullOrWhiteSpace(title.Text) ? "自定义素材" : title.Text.Trim();
                string itemCategory = String.IsNullOrWhiteSpace(category.Text) ? Article.DefaultCategory : category.Text.Trim();
                if (subtitle.IsChecked == true)
                {
                    try
                    {
                        imported = new List<Article[]> { MaterialImport.ReadSubtitles(selectedLanguage, itemCategory, itemTitle, body.Text, translation.Text) };
                        dialog.DialogResult = true;
                    }
                    catch (ArgumentException error) { PracticeWindow.ShowMessage(dialog, error.Message); }
                    catch (InvalidDataException error) { PracticeWindow.ShowMessage(dialog, error.Message); }
                    return;
                }

                string value = body.Text.Replace("\t", "    ");
                if (selectedLanguage != PracticeLanguage.Korean)
                    value = value.Trim();
                if (String.IsNullOrWhiteSpace(value) || value.Length > ArticleLibrary.MaxBodyLength || value.Contains("\0"))
                {
                    PracticeWindow.ShowMessage(dialog, "请输入纯文本正文，长度须在 1 至 40,000 字符之间。");
                    body.Focus();
                    return;
                }

                string[] translations = null;
                if (!String.IsNullOrWhiteSpace(translation.Text))
                {
                    if (translation.Text.Length > ArticleLibrary.MaxBodyLength || translation.Text.Contains("\0"))
                    {
                        PracticeWindow.ShowMessage(dialog, "请输入 40,000 字符以内的纯文本译文。");
                        translation.Focus();
                        return;
                    }

                    int sentenceCount = SentenceTranslations.SentenceEnds(PracticeSession.Elements(value), selectedLanguage).Count;
                    try { translations = MaterialImport.ReadTranslations(translation.Text, sentenceCount); }
                    catch (InvalidDataException error)
                    {
                        PracticeWindow.ShowMessage(dialog, error.Message);
                        translation.Focus();
                        return;
                    }
                }

                imported = new List<Article[]> { new[] { new Article { Title = itemTitle, Body = value,
                    Language = Languages.Code(selectedLanguage), SeriesTitle = itemCategory, Translations = translations } } };
                dialog.DialogResult = true;
            };
            choose.Click += delegate
            {
                var file = new OpenFileDialog { Filter = "练习素材 (*.json;*.txt)|*.json;*.txt|素材包 (*.json)|*.json|纯文本 (*.txt)|*.txt", CheckFileExists = true };
                if (file.ShowDialog(dialog) != true)
                    return;
                try
                {
                    if (String.Equals(Path.GetExtension(file.FileName), ".json", StringComparison.OrdinalIgnoreCase))
                    {
                        var entries = MaterialImport.ReadPack(file.FileName);
                        Article first = entries[0][0];
                        summary.Text = Languages.Names[(int)Languages.ForArticle(first)] + " / " + first.Category + "  ·  " + entries.Count + " 项内容";
                        titles.ItemsSource = entries.Select(item => item[0].DisplayEpisodeTitle).ToArray();
                        pending = entries;
                        layout.Visibility = Visibility.Collapsed;
                        preview.Visibility = Visibility.Visible;
                        save.Content = entries.Count == 1 ? "保存并练习" : "导入素材";
                        save.Focus();
                        return;
                    }
                    string value = ArticleLibrary.ReadPlainText(file.FileName, (PracticeLanguage)language.SelectedIndex);
                    if ((subtitle.IsChecked != true && value.Trim().Length > ArticleLibrary.MaxBodyLength) || value.Contains("\0"))
                    {
                        PracticeWindow.ShowMessage(dialog, subtitle.IsChecked == true ? "请选择纯文本字幕。" : "请选择 40,000 字符以内的纯文本，或用「每行一句」导入长字幕。");
                        return;
                    }
                    string name = Path.GetFileNameWithoutExtension(file.FileName);
                    title.Text = name.Substring(0, Math.Min(name.Length, title.MaxLength));
                    body.Text = value;
                    showEditor();
                }
                catch (Exception error)
                {
                    PracticeWindow.ShowMessage(dialog, "读取素材失败。\n" + error.Message);
                }
            };
            template.Click += delegate
            {
                var file = new SaveFileDialog { FileName = "素材模板.json", DefaultExt = ".json", Filter = "素材包 (*.json)|*.json" };
                if (file.ShowDialog(dialog) != true)
                    return;
                try
                {
                    using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("material-template.json"))
                    using (Stream destination = file.OpenFile())
                        resource.CopyTo(destination);
                }
                catch (Exception error) { PracticeWindow.ShowMessage(dialog, "保存模板失败。\n" + error.Message); }
            };
            dialog.ContentRendered += delegate { body.Focus(); };
            return dialog.ShowDialog() == true ? imported : null;
        }

        private static void AutomationName(UIElement element, string name)
        {
            System.Windows.Automation.AutomationProperties.SetName(element, name);
        }
    }
}
