using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace VectorLogistics.Infrastructure
{
    [Serializable]
    public sealed class PublicArticle
    {
        public string Kind;
        public string Key;
        public string Locale;
        public string Title;
        public string Summary;
        public string Category;
        public string PublishedAt;
        public long Revision;
        public string[] Synonyms;
        public string[] Rulesets;
        public ContentBlock[] Blocks;

        public bool IsValid(string kind, string key = null)
        {
            if (Kind != kind || !ContentBlock.IsKey(Key) || (key != null && Key != key) ||
                (Locale != "ru" && Locale != "en") || !HasText(Title, 120) || !HasText(Summary, 350) ||
                !ContentBlock.IsKey(Category) || Revision < 0 || !ContentBlock.AreValid(Blocks, 0))
                return false;

            return Synonyms == null || (Synonyms.Length <= 80 && Synonyms.All(value => HasText(value, 120)));
        }

        internal static bool HasText(string value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max;
    }

    [Serializable]
    public sealed class ContentBlock
    {
        public string Type;
        public string Text;
        public string Kind;
        public string Key;
        public string Anchor;
        public string Url;
        public string Host;
        public string Alt;
        public string MediaId;
        public int Level;
        public bool Header;
        public ContentBlock[] Children;

        private static readonly HashSet<string> Containers = new HashSet<string>(StringComparer.Ordinal)
        {
            "paragraph", "heading", "span", "quote", "list", "orderedList", "item",
            "strong", "emphasis", "table", "tableSection", "tableRow", "tableCell"
        };

        public string PlainText()
        {
            return Text ?? string.Concat((Children ?? Array.Empty<ContentBlock>()).Select(child => child.PlainText()));
        }

        public Uri ExternalUri()
        {
            if (string.IsNullOrEmpty(Url) || !Uri.TryCreate(Url, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 ||
                !string.Equals(uri.IdnHost, Host, StringComparison.OrdinalIgnoreCase))
                return null;
            return uri;
        }

        public static bool IsKey(string value) =>
            !string.IsNullOrEmpty(value) && value.Length <= 100 &&
            value.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-');

        internal static bool AreValid(ContentBlock[] nodes, int depth) =>
            nodes != null && depth <= 16 && nodes.Length <= 1000 && nodes.All(node => node != null && node.Valid(depth));

        private bool Valid(int depth)
        {
            switch (Type)
            {
                case "text":
                case "code":
                    return Text != null && Text.Length <= 30000;
                case "image":
                    return Guid.TryParseExact(MediaId, "D", out _) && PublicArticle.HasText(Alt, 500);
                case "link":
                    bool validTarget = Url == null
                        ? (Kind == "help" || Kind == "news") && IsKey(Key) && (Anchor == null || IsKey(Anchor))
                        : ExternalUri() != null;
                    return validTarget && AreValid(Children, depth + 1);
                case "heading":
                    return Level >= 1 && Level <= 6 && IsKey(Anchor) && AreValid(Children, depth + 1);
                default:
                    return Type != null && Containers.Contains(Type) && AreValid(Children, depth + 1);
            }
        }
    }

    public sealed class ContentEdition
    {
        public int Schema;
        public long Version;
        public string Locale;
        public PublicArticle[] Articles;

        public static ContentEdition Read(string json, string locale)
        {
            var edition = JsonConvert.DeserializeObject<ContentEdition>(json, PublicContentClient.Json);
            if (edition == null || edition.Schema != 1 || edition.Version < 1 || edition.Locale != locale ||
                edition.Articles == null || edition.Articles.Length > 1000 ||
                edition.Articles.Any(article => article == null || article.Locale != locale || !article.IsValid("help")) ||
                edition.Articles.Select(article => article.Key).Distinct().Count() != edition.Articles.Length)
                throw new InvalidDataException("Invalid help edition.");
            return edition;
        }

        public IEnumerable<PublicArticle> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return Articles;
            string term = Normalize(query.Trim());
            if (term.Length < 2)
                return Array.Empty<PublicArticle>();

            return Articles.Select(article => (article, score: Score(article, term)))
                .Where(item => item.score != 0)
                .OrderByDescending(item => item.score)
                .ThenBy(item => item.article.Key, StringComparer.Ordinal)
                .Select(item => item.article);
        }

        private static string Normalize(string value) => value.ToLowerInvariant().Replace('ё', 'е');

        private static int Score(PublicArticle article, string term)
        {
            string title = Normalize(article.Title);
            if (Normalize(article.Key) == term || title == term)
                return 4;
            if (article.Synonyms?.Any(word => Normalize(word) == term) == true)
                return 3;
            if (title.Contains(term) || article.Synonyms?.Any(word => Normalize(word).Contains(term)) == true)
                return 2;
            string corpus = Normalize(article.Summary + " " + string.Join(" ", article.Blocks.Select(block => block.PlainText())));
            if (corpus.Contains(term))
                return 1;
            var terms = Words(term);
            if (terms.Length == 0)
                return 0;
            var aliases = Words(title + " " + string.Join(" ", article.Synonyms ?? Array.Empty<string>()));
            if (terms.All(word => aliases.Any(alias => Near(word, alias))))
                return 2;
            var body = Words(corpus);
            return terms.All(word => body.Any(alias => Stem(word) == Stem(alias))) ? 1 : 0;
        }

        private static string[] Words(string value) =>
            System.Text.RegularExpressions.Regex.Split(value, @"[^p{L}d]+").Where(word => word.Length >= 2).ToArray();

        private static string Stem(string word)
        {
            if (word.Length < 5) return word;
            foreach (string ending in new[] { "иями", "ами", "ями", "ого", "ему", "ыми", "ими", "ах", "ях",
                "ой", "ей", "ом", "ем", "ов", "ев", "ing", "ed", "es", "s", "а", "я", "ы", "и", "о", "у", "е" })
                if (word.Length - ending.Length >= 4 && word.EndsWith(ending, StringComparison.Ordinal))
                    return word.Substring(0, word.Length - ending.Length);
            return word;
        }

        private static bool Near(string left, string right)
        {
            if (Stem(left) == Stem(right)) return true;
            if (Math.Min(left.Length, right.Length) < 4 || Math.Abs(left.Length - right.Length) > 1) return false;
            if (left.Length > right.Length) (left, right) = (right, left);
            int i = 0;
            while (i < left.Length && left[i] == right[i]) i++;
            if (i == left.Length) return true;
            if (left.Length == right.Length)
                return string.CompareOrdinal(left, i + 1, right, i + 1, left.Length - i - 1) == 0 ||
                    (i + 1 < left.Length && left[i] == right[i + 1] && left[i + 1] == right[i] &&
                    string.CompareOrdinal(left, i + 2, right, i + 2, left.Length - i - 2) == 0);
            return string.CompareOrdinal(left, i, right, i + 1, left.Length - i) == 0;
        }
    }

    public sealed class ContentList
    {
        public ContentSummary[] Items;
        public string NextCursor;
    }

    public class ContentSummary
    {
        public string Kind;
        public string Key;
        public string Title;
        public string Summary;
        public string Category;
        public string Locale;
        public string PublishedAt;
        public long Revision;

        public bool IsValid(string expectedKind) =>
            Kind == expectedKind && ContentBlock.IsKey(Key) && ContentBlock.IsKey(Category) &&
            (Locale == "ru" || Locale == "en") && Revision > 0 &&
            PublicArticle.HasText(Title, 120) && PublicArticle.HasText(Summary, 350) &&
            DateTimeOffset.TryParse(PublishedAt, out _);
    }
}
