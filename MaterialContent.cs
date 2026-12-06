using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace QiaoZi
{
    internal sealed class MaterialContent
    {
        private sealed class Caption
        {
            public string Text;
            public string Translation;
        }

        private readonly Article[] sources;
        private Article whole;
        private Article[] segments;
        private int characterCount = -1;
        public readonly PracticeLanguage Language;
        public readonly string Category;
        public Article First { get { return sources[0]; } }
        public bool IsEpisode { get { return First.EpisodeKey != null; } }
        public string Title { get { return IsEpisode ? First.DisplayEpisodeTitle : First.Title; } }

        private MaterialContent(PracticeLanguage language, string category, Article[] articles)
        {
            Language = language;
            Category = category;
            sources = articles;
            if (sources.Length > 1)
            {
                int[] numbers = sources.Select(part => PartNumber(part.Title)).ToArray();
                if (numbers.All(number => number > 0) && numbers.Distinct().Count() == numbers.Length)
                    Array.Sort(numbers, sources);
            }
        }

        public static List<MaterialContent> Group(IEnumerable<Article> articles)
        {
            return articles.GroupBy(article => new
            {
                Language = Languages.ForArticle(article), Category = article.Category,
                Episode = article.EpisodeKey, Single = article.EpisodeKey == null ? article : null
            }).Select(group => new MaterialContent(group.Key.Language, group.Key.Category, group.ToArray())).ToList();
        }

        private static int PartNumber(string title)
        {
            if (String.IsNullOrEmpty(title) || title[0] != '第')
                return 0;
            int end = title.IndexOf('段');
            int number;
            return end > 1 && Int32.TryParse(title.Substring(1, end - 1), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out number) ? number : 0;
        }

        private bool NeedsSpace(int part)
        {
            return part > 0 && Languages.NeedsWordSpace(Language, sources[part - 1].Body, sources[part].Body);
        }

        public int CharacterCount
        {
            get
            {
                if (characterCount < 0)
                {
                    int total = 0;
                    for (int i = 0; i < sources.Length; i++)
                        total += PracticeSession.Elements(sources[i].Body).Length + (NeedsSpace(i) ? 1 : 0);
                    characterCount = total;
                }
                return characterCount;
            }
        }

        public Article Whole
        {
            get
            {
                if (sources.Length == 1)
                    return First;
                if (whole == null)
                {
                    var body = new StringBuilder();
                    var translations = new List<string>();
                    var lengths = new List<int>();
                    for (int i = 0; i < sources.Length; i++)
                    {
                        if (NeedsSpace(i))
                        {
                            // These subtitle parts were stored separately; keep the original word boundary.
                            body.Append(' ');
                            lengths[lengths.Count - 1]++;
                        }
                        foreach (Caption caption in Captions(sources[i]))
                        {
                            body.Append(caption.Text);
                            lengths.Add(caption.Text.Length);
                            translations.Add(caption.Translation);
                        }
                    }
                    whole = Exercise(Title, body.ToString(), lengths.ToArray(),
                        translations.Any(value => !String.IsNullOrWhiteSpace(value)) ? translations.ToArray() : null);
                }
                return whole;
            }
        }

        public Article[] Segments
        {
            get
            {
                if (sources.Length > 1)
                    return sources;
                if (segments == null)
                {
                    Caption[] captions = Captions(First).ToArray();
                    segments = captions.Length < 2 ? sources : captions.Select((caption, index) =>
                        Exercise("第 " + (index + 1).ToString("00") + " 段", caption.Text,
                            new[] { caption.Text.Length }, caption.Translation == null ? null : new[] { caption.Translation })).ToArray();
                }
                return segments;
            }
        }

        private IEnumerable<Caption> Captions(Article article)
        {
            string[] text = PracticeSession.Elements(article.Body);
            List<int> ends = article.TranslationLengths == null ? new List<int>()
                : SentenceTranslations.EndsByLength(text, article.TranslationLengths);
            if (ends.Count == 0)
                ends = SentenceTranslations.SentenceEnds(text, Language);
            if (ends.Count == 0)
                ends.Add(text.Length - 1);
            else
                ends[ends.Count - 1] = text.Length - 1;
            bool aligned = article.Translations != null && article.Translations.Length == ends.Count;
            int start = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                int end = ends[i] + 1;
                yield return new Caption
                {
                    Text = String.Join("", text, start, end - start),
                    Translation = aligned ? article.Translations[i] : null
                };
                start = end;
            }
        }

        private Article Exercise(string title, string body, int[] lengths, string[] translations)
        {
            return new Article
            {
                Title = title, Body = body, Language = Languages.Code(Language), SeriesTitle = Category,
                EpisodeId = First.EpisodeId, EpisodeTitle = First.EpisodeTitle, EpisodeTitleChinese = First.EpisodeTitleChinese,
                SourceUrl = First.SourceUrl, TranslationLengths = lengths, Translations = translations
            };
        }
    }
}
