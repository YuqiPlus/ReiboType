using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace QiaoZi
{
    internal static class MaterialImport
    {
        private static readonly char[] LineBreaks = { '\0', '\r', '\n' };

        public static List<Article[]> ReadPack(string path)
        {
            return ParsePack(File.ReadAllText(path, new UTF8Encoding(false, true)));
        }

        internal static List<Article[]> ParsePack(string json)
        {
            object root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }.DeserializeObject(json);
            }
            catch (ArgumentException error) { throw new InvalidDataException("素材文件的 JSON 格式有误。", error); }
            catch (InvalidOperationException error) { throw new InvalidDataException("素材文件的 JSON 格式有误。", error); }
            var pack = root as Dictionary<string, object>;
            if (pack == null)
                throw new InvalidDataException("请选择含有 language、category 和 items 的素材文件。");
            PracticeLanguage language;
            if (!Languages.TryFromCode(TextField(pack, "language", "素材包"), out language))
                throw new InvalidDataException("language 请填写 zh、en、ja 或 ko。");
            string category = TextField(pack, "category", "素材包").Trim();
            object[] items = ArrayField(pack, "items", "素材包");
            var result = new List<Article[]>(items.Length);
            for (int index = 0; index < items.Length; index++)
            {
                string where = "第 " + (index + 1) + " 项";
                var item = items[index] as Dictionary<string, object>;
                string title = TextField(item, "title", where).Trim();
                where += "「" + title + "」";
                object[] lines = ArrayField(item, "lines", where);
                var originals = new string[lines.Length];
                var translations = new string[lines.Length];
                for (int i = 0; i < lines.Length; i++)
                {
                    string row = where + "第 " + (i + 1) + " 行";
                    var line = lines[i] as Dictionary<string, object>;
                    originals[i] = TextField(line, "text", row);
                    object value;
                    if (line.TryGetValue("translation", out value) && value != null)
                    {
                        translations[i] = value as string;
                        if (translations[i] == null)
                            throw new InvalidDataException(row + "的 translation 须为文本。");
                    }
                }
                try { result.Add(BuildContent(language, category, title, originals, translations)); }
                catch (InvalidDataException error) { throw new InvalidDataException(where + "：" + error.Message, error); }
            }
            return result;
        }

        private static string TextField(Dictionary<string, object> record, string key, string where)
        {
            object value;
            string text = record != null && record.TryGetValue(key, out value) ? value as string : null;
            if (String.IsNullOrWhiteSpace(text) || text.IndexOfAny(LineBreaks) >= 0)
                throw new InvalidDataException(where + "的 " + key + " 须为一行非空文本。");
            return text;
        }

        private static object[] ArrayField(Dictionary<string, object> record, string key, string where)
        {
            object value;
            var entries = record.TryGetValue(key, out value) ? value as object[] : null;
            if (entries == null || entries.Length == 0)
                throw new InvalidDataException(where + "的 " + key + " 至少需要一项。");
            return entries;
        }

        public static Article[] ReadSubtitles(PracticeLanguage language, string category, string title, string original, string translation)
        {
            string[] lines = SplitLines(original).Where(line => !String.IsNullOrWhiteSpace(line)).ToArray();
            if (lines.Length == 0)
                throw new InvalidDataException("请填写原文，每行一句。");
            return BuildContent(language, category, title, lines, ReadTranslations(translation, lines.Length));
        }

        public static string[] ReadTranslations(string text, int count)
        {
            if (String.IsNullOrWhiteSpace(text))
                return null;
            string[] lines = SplitLines(text);
            if (lines.Length > count && lines.Skip(count).All(String.IsNullOrWhiteSpace))
                lines = lines.Take(count).ToArray();
            // Earlier TXT imports allowed blank separator lines in both text boxes.
            if (lines.Length > count)
                lines = lines.Where(line => !String.IsNullOrWhiteSpace(line)).ToArray();
            if (lines.Length != count)
                throw new InvalidDataException("原文共 " + count + " 句，请为每句保留对应的译文行。缺译的一行可以留空。");
            return lines.Select((line, index) => CleanLine(line, index).Trim()).ToArray();
        }

        private static string[] SplitLines(string text)
        {
            return text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static Article[] BuildContent(PracticeLanguage language, string category, string title, string[] lines, string[] translations)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = CleanLine(lines[i], i);
                if (language == PracticeLanguage.Japanese || language == PracticeLanguage.Chinese)
                    lines[i] = lines[i].Trim();
                if (translations != null)
                    translations[i] = CleanLine(translations[i] ?? "", i).Trim();
            }
            if (translations != null && translations.All(String.IsNullOrEmpty))
                translations = null;

            string id;
            using (var hash = SHA256.Create())
            {
                // Keep the same identity as existing Japanese TXT imports.
                string input = title + "\0" + String.Join("\n", lines) + "\0" +
                    (translations == null ? "" : String.Join("\n", translations));
                id = "subtitle:" + Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(input)));
            }

            const int linesPerPart = 12;
            const int targetLength = 300;
            var parts = new List<Article>();
            for (int start = 0; start < lines.Length;)
            {
                var body = new StringBuilder();
                var lengths = new List<int>();
                int end = start;
                while (end < lines.Length && lengths.Count < linesPerPart)
                {
                    bool space = end > start && Languages.NeedsWordSpace(language, lines[end - 1], lines[end]);
                    if (end > start && body.Length + lines[end].Length + (space ? 1 : 0) > targetLength)
                        break;
                    if (space)
                    {
                        body.Append(' ');
                        lengths[lengths.Count - 1]++;
                    }
                    body.Append(lines[end]);
                    lengths.Add(lines[end++].Length);
                }
                string text = body.ToString();
                int[] boundaries = lengths.ToArray();
                if (text.Length > ArticleLibrary.MaxBodyLength ||
                    SentenceTranslations.EndsByLength(PracticeSession.Elements(text), boundaries).Count != boundaries.Length)
                    throw new InvalidDataException("第 " + (start + 1) + " 行附近有过长或无法分行的文本。");
                parts.Add(new Article
                {
                    Title = "第 " + (parts.Count + 1).ToString("00") + " 段", Body = text, Language = Languages.Code(language),
                    SeriesTitle = category, EpisodeId = id, EpisodeTitle = title, TranslationLengths = boundaries,
                    Translations = translations == null ? null : translations.Skip(start).Take(end - start).ToArray()
                });
                start = end;
            }
            return parts.ToArray();
        }

        private static string CleanLine(string value, int index)
        {
            if (value.IndexOfAny(LineBreaks) >= 0)
                throw new InvalidDataException("第 " + (index + 1) + " 行含有换行或空字符。请将每句原文和译文放在各自的一行。");
            try { return value.Replace('\t', ' ').Normalize(NormalizationForm.FormC); }
            catch (ArgumentException error) { throw new InvalidDataException("第 " + (index + 1) + " 行的字符编码无效。", error); }
        }
    }
}
