using alxnbl.OneNoteMdExporter.Services;
using NUnit.Framework;

namespace alxnbl.OneNoteMdExporter.IntTests
{
    [Category("NoOffice")]
    public class MarkdownPostProcessingTests
    {
        // Synthetic Markdown matching the forms produced by Pandoc's DOCX reader and GFM writer.
        [TestCase("one\u00A0two, **\"bold\"**\u00A0after, Â", TestName = "PreservesSpacingAroundQuotedBoldAndUnicode")]
        [TestCase("\u00A0\u00A0\u00A0\u00A0paragraph\r\n\u00A0\r\nnext", TestName = "PreservesNonbreakingIndentAndSpacerWithoutMakingAnIndentedCodeBlock")]
        [TestCase("| heading |\n| --- |\n| [link\u00A0label](https://example.invalid/a%C2%A0b) |", TestName = "PreservesTableLinkLabelAndDestination")]
        [TestCase("```\ncode\u00A0text\n```\n`inline\u00A0code`", TestName = "PreservesNonbreakingSpacesInFencedAndInlineCode")]
        [TestCase("    indented\u00A0code", TestName = "PreservesNonbreakingSpacesInIndentedCode")]
        public void PreservesNonbreakingWhitespace(string markdown)
        {
            var result = markdown;

            ConverterService.PageMdPostConversion(ref result);

            Assert.That(result, Is.EqualTo(markdown));
        }

        [Test]
        public void KeepsTheDifferenceBetweenQuotedBoldAndHighlight()
        {
            var result = "**\"bold\"** and <span class=\"mark\">highlighted</span>";

            ConverterService.PageMdPostConversion(ref result);

            Assert.That(result, Is.EqualTo("**\"bold\"** and ==highlighted=="));
        }
    }
}
