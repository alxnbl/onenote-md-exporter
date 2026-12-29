using alxnbl.OneNoteMdExporter.Infrastructure;
using alxnbl.OneNoteMdExporter.Services;
using alxnbl.OneNoteMdExporter.Services.Export;
using NUnit.Framework;
using System;
using System.Linq;
using System.Xml.Linq;

namespace alxnbl.OneNoteMdExporter.IntTests
{
    [TestFixture]
    [NonParallelizable]
    public class TodoTagExportTests
    {
        [Test]
        public void TodoTagsUseInlineSymbolsOnlyInTableCells()
        {
            // Synthetic OneNote XML; no notebook or Office process is used.
            var page = XElement.Parse("""
                <Page xmlns="http://schemas.microsoft.com/office/onenote/2013/onenote">
                  <TagDef index="0" symbol="3" />
                  <TagDef index="1" symbol="13" />
                  <Outline><OEChildren>
                    <OE><Tag index="0" completed="false" /><T><![CDATA[Outside open]]></T></OE>
                    <OE><Tag index="0" completed="true" /><T><![CDATA[Outside done]]></T></OE>
                    <OE><Table><Row><Cell><OEChildren>
                      <OE><Tag index="0" completed="false" /><T><![CDATA[Inside open]]></T></OE>
                      <OE><Tag index="0" completed="true" /><T><![CDATA[Inside done]]></T></OE>
                      <OE><Tag index="0" completed="false" /></OE>
                      <OE><Tag index="1" /><T><![CDATA[Star]]></T></OE>
                      <OE><T><![CDATA[Typed ☐ and ☑]]></T></OE>
                    </OEChildren></Cell></Row></Table></OE>
                  </OEChildren></Outline>
                </Page>
                """);
            var ns = page.Name.Namespace;

            ExportServiceBase.ConvertOnenoteTags(page, ns);

            Assert.That(page.Descendants(ns + "T").Select(text => text.Value), Is.EqualTo(new[]
            {
                "«☐» Outside open\n&nbsp;\n",
                "«☑» Outside done\n&nbsp;\n",
                "☐ Inside open\n&nbsp;\n",
                "☑ Inside done\n&nbsp;\n",
                "★ Star\n&nbsp;\n",
                "Typed ☐ and ☑"
            }));
        }

        [Test]
        public void PipeTableCheckboxesStayInlineAndOutsideTagsBecomeTasks()
        {
            var table = string.Join(Environment.NewLine, "", "", "| Status |", "| --- |", "| ☐ Open, ☑ Done |");
            var markdown = $"«☐» Outside open{Environment.NewLine}«☑» Outside done{table}";
            var expected = $"- [ ]  Outside open{Environment.NewLine}- [x]  Outside done{table}";

            var deduplicate = AppSettings.DeduplicateLinebreaks;
            try
            {
                AppSettings.DeduplicateLinebreaks = false;
                ConverterService.PageMdPostConversion(ref markdown);
            }
            finally
            {
                AppSettings.DeduplicateLinebreaks = deduplicate;
            }

            Assert.That(markdown, Is.EqualTo(expected));
        }

        [TestCase("\n")]
        [TestCase("\r\n")]
        public void HtmlTableRestoresMultilineSpansWithoutChangingContent(string lineBreak)
        {
            var markdown = string.Join(lineBreak,
                "Unpaired «span style='color:red'» marker.",
                "<table>",
                "<tr><td><p>«span style='color:#000000;font-family:Calibri'»☐ Open<br />",
                "«/span»</p>",
                "<p>«span style='color:#008800'»☑ Done«/span»</p></td></tr>",
                "</table>",
                "A «quoted phrase» and a literal <span>kept</span>.");
            var expected = string.Join(lineBreak,
                "Unpaired «span style='color:red'» marker.",
                "<table>",
                "<tr><td><p><span style='color:#000000;font-family:Calibri'>☐ Open<br />",
                "</span></p>",
                "<p><span style='color:#008800'>☑ Done</span></p></td></tr>",
                "</table>",
                "A «quoted phrase» and a literal <span>kept</span>.");

            var useHtmlStyling = AppSettings.UseHtmlStyling;
            try
            {
                AppSettings.UseHtmlStyling = true;
                ConverterService.PageMdPostConversion(ref markdown);
            }
            finally
            {
                AppSettings.UseHtmlStyling = useHtmlStyling;
            }

            Assert.That(markdown, Is.EqualTo(expected));
        }
    }
}
