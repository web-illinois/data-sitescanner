using System.Text.RegularExpressions;

namespace WebsiteArchive.Data.Helper {
    internal static class CssReferences {
        private static readonly Regex _references = new(
            """/\*[\s\S]*?\*/|@import\s+(?<importQuote>["'])(?<import>(?:\\.|(?!\k<importQuote>)[^\\])*)\k<importQuote>|(?<![\w-])url\(\s*(?:(?<quote>["'])(?<quoted>(?:\\.|(?!\k<quote>)[^\\])*)\k<quote>|(?<unquoted>[^\s"'()\\]+))\s*\)|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(2));

        public static string Rewrite(string css, Func<string, string?> resolve) {
            return _references.Replace(css, match => {
                var group = match.Groups["import"].Success ? match.Groups["import"]
                    : match.Groups["quoted"].Success ? match.Groups["quoted"]
                    : match.Groups["unquoted"];
                if (!group.Success || group.Value.Contains('\\')) {
                    return match.Value;
                }

                var replacement = resolve(group.Value);
                if (replacement is null) {
                    return match.Value;
                }

                var offset = group.Index - match.Index;
                return match.Value[..offset] + replacement + match.Value[(offset + group.Length)..];
            });
        }
    }
}
