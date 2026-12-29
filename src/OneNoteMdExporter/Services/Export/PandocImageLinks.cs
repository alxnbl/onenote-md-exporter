using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace alxnbl.OneNoteMdExporter.Services.Export
{
    internal static class PandocImageLinks
    {
        // Scan individual tags and Pandoc's inline Markdown images, not whole cells.
        // Pandoc can emit unescaped spaces and balanced parentheses in a local destination.
        private static readonly Regex Markup = new(
            """
            ^[ ]{0,3}(?<fence>`{3,}|~{3,})(?![`~])[^\r\n]*\r?\n[\s\S]*?(?:^[ ]{0,3}\k<fence>[`~]*[ \t]*\r?$|\z)
            | (?<!`)(?<ticks>`+)(?!`)[\s\S]*?(?<!`)\k<ticks>(?!`)
            | <!--[\s\S]*?(?:-->|\z)
            | (?<cellEnd></t[dh]\s*>)
            | (?<cellStart><t[dh](?=[\s/>])(?:[^"'<>]|"[^"<]*"|'[^'<]*')*>)
            | (?<htmlImage><img(?=[\s/>])(?:[^"'<>]|"[^"<]*"|'[^'<]*')*>)
            | </?[a-z][\w:-]*(?=[\s/>])(?:[^"'<>]|"[^"<]*"|'[^'<]*')*>
            | (?<!\\)!\[(?:\\[\[\]]|[^\[\]\r\n]|\[(?<bracket>)|\](?<-bracket>))*(?(bracket)(?!))\]\([ \t]*
                (?:<(?<target>[^<>\r\n]+)>|(?<target>(?:[^()\r\n]|(?<paren>\()|(?<-paren>\)))*?)(?(paren)(?!)))
                (?:[ \t]+(?:"(?:\\.|[^"\\\r\n])*"|'(?:\\.|[^'\\\r\n])*'|\([^()\r\n]*\)))?[ \t]*\)
            """,
            RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.Multiline | RegexOptions.CultureInvariant);

        private static readonly Regex Attributes = new(
            """\s+(?<name>[^\s=/>]+)(?:\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\s"'=<>`]+)))?""");

        internal static string Rewrite(string markdown, bool useMarkdownImages, Func<string, string> exportImage)
        {
            var cellDepth = 0;
            return Markup.Replace(markdown, match =>
            {
                if (match.Groups["cellStart"].Success)
                    cellDepth++;
                else if (match.Groups["cellEnd"].Success)
                    cellDepth = Math.Max(0, cellDepth - 1);
                else if (match.Groups["htmlImage"].Success)
                    return RewriteHtmlImage(match.Value, useMarkdownImages && cellDepth == 0, exportImage);
                else if (match.Groups["target"] is { Success: true } target)
                {
                    var reference = exportImage(target.Value);
                    if (reference != null)
                        return ReplaceTarget(match.Value, target.Index - match.Index, target.Length, EscapeReference(reference));
                }

                return match.Value;
            });
        }

        private static string RewriteHtmlImage(string tag, bool convertToMarkdown, Func<string, string> exportImage)
        {
            var attributes = Attributes.Matches(tag);
            Group FindAttribute(string name) =>
                attributes.FirstOrDefault(attribute => attribute.Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase))?.Groups["value"];

            var source = FindAttribute("src");
            if (source is not { Success: true })
                return tag;

            var path = WebUtility.HtmlDecode(source.Value);
            var reference = exportImage(path);
            if (reference == null)
                return tag;

            reference = EscapeReference(reference);
            if (!convertToMarkdown)
                return ReplaceTarget(tag, source.Index, source.Length, reference);

            var alt = FindAttribute("alt");
            var label = alt is { Success: true } ? WebUtility.HtmlDecode(alt.Value) : Path.GetFileNameWithoutExtension(path);
            label = Regex.Replace(label, @"\r\n?|\n", " ");
            label = Regex.Replace(label, @"[\\\[\]`*_~<>]", @"\$0");
            return $"![{label}]({reference})";
        }

        private static string ReplaceTarget(string markup, int start, int length, string reference)
            => markup[..start] + reference + markup[(start + length)..];

        private static string EscapeReference(string reference)
            => reference.StartsWith(":/", StringComparison.Ordinal) ? reference : string.Join("/", reference.Split('/').Select(Uri.EscapeDataString));
    }
}
