using alxnbl.OneNoteMdExporter.Models;
using alxnbl.OneNoteMdExporter.Services.Export;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace alxnbl.OneNoteMdExporter.IntTests
{
    /// <summary>
    /// Copy of a page to the temporary notebook, and reporting of the pages that cannot be copied. Synthetic data, OneNote is not started.
    /// </summary>
    [Category("NoOffice")]
    [NonParallelizable]
    public class PageCloneTests
    {
        private static readonly XNamespace Ns = "http://schemas.microsoft.com/office/onenote/2013/onenote";

        /// <summary>Structure returned by OneNote for a page with a file printout, a folded paragraph and a tag</summary>
        private const string PrintoutPage = """
            <one:Page xmlns:one="http://schemas.microsoft.com/office/onenote/2013/onenote" ID="{P}" name="Scan" isUnread="true">
              <one:TagDef index="0" type="0" symbol="3" name="To Do"/>
              <one:XPSFile xpsFileIndex="0"><one:CallbackID callbackID="{X}"/></one:XPSFile>
              <one:Title><one:OE objectID="{1}"><one:T><![CDATA[Scan]]></one:T></one:OE></one:Title>
              <one:Outline objectID="{2}"><one:OEChildren>
                <one:OE objectID="{3}" collapsed="1"><one:Tag index="0" completed="false"/><one:T><![CDATA[folded]]></one:T></one:OE>
                <one:OE objectID="{4}"><one:InsertedFile pathCache="C:\cache\1.bin" preferredName="scan.pdf"/></one:OE>
                <one:OE objectID="{5}"><one:Image xpsFileIndex="0" originalPageNumber="0" isPrintOut="true"><one:Data>AAAA</one:Data></one:Image></one:OE>
              </one:OEChildren></one:Outline>
            </one:Page>
            """;

        [Test]
        public void RemoveNonCloneableContent_RemovesWhatOneNoteRejects()
        {
            var page = XElement.Parse(PrintoutPage);

            TemporaryNotebook.RemoveNonCloneableContent(page);

            Assert.That(page.Attribute("isUnread"), Is.Null);
            Assert.That(page.Descendants(Ns + "XPSFile"), Is.Empty);
            Assert.That(page.DescendantsAndSelf().Attributes("xpsFileIndex"), Is.Empty, "The index is invalid without XPSFile");
            Assert.That(page.DescendantsAndSelf().Attributes("objectID"), Is.Empty);
        }

        [Test]
        public void RemoveNonCloneableContent_KeepsTheContentOfThePage()
        {
            var page = XElement.Parse(PrintoutPage);

            TemporaryNotebook.RemoveNonCloneableContent(page);

            Assert.That(page.Descendants(Ns + "Image").Single().Element(Ns + "Data")?.Value, Is.EqualTo("AAAA"));
            Assert.That(page.Descendants(Ns + "InsertedFile").Single().Attribute("preferredName")?.Value, Is.EqualTo("scan.pdf"));
            Assert.That(page.Descendants(Ns + "T").Select(t => t.Value), Is.EqualTo(new[] { "Scan", "folded" }));
            Assert.That(page.Descendants(Ns + "Tag").Count(), Is.EqualTo(1));
            Assert.That(page.Attribute("ID")?.Value, Is.EqualTo("{P}"));
        }

        [Test]
        public void RemoveNonCloneableContent_DoesNotChangeANormalPage()
        {
            var page = XElement.Parse("""
                <one:Page xmlns:one="http://schemas.microsoft.com/office/onenote/2013/onenote" ID="{P}" name="Normal">
                  <one:Outline><one:OEChildren><one:OE alignment="left"><one:T><![CDATA[text]]></one:T></one:OE></one:OEChildren></one:Outline>
                </one:Page>
                """);
            var expected = new XElement(page);

            TemporaryNotebook.RemoveNonCloneableContent(page);

            Assert.That(XNode.DeepEquals(page, expected), Is.True);
        }

        [TestCase(0x80042014u, true, TestName = "IsExpected_ObjectDoesNotExist")]
        [TestCase(0x8004202Bu, true, TestName = "IsExpected_UnreadDisabledForNotebook")]
        [TestCase(0x800706BAu, false, TestName = "IsExpected_RpcServerUnavailable_IsNot")]
        [TestCase(0x800706BEu, false, TestName = "IsExpected_RpcCallFailed_IsNot")]
        [TestCase(0x80042001u, false, TestName = "IsExpected_InvalidXml_IsNot")]
        [TestCase(0x80004005u, false, TestName = "IsExpected_UnspecifiedError_IsNot")]
        public void IsExpected_OnlyAcceptsTheObservedErrors(uint hresult, bool expected)
            => Assert.That(PageCloneException.IsExpected(new COMException("test", unchecked((int)hresult))), Is.EqualTo(expected));

        [Test]
        public void Result_Markdown_SeparatesNormalDegradedAndFailedPages() => CheckResult(TestMdExportService.Register);

        [Test]
        public void Result_Joplin_SeparatesNormalDegradedAndFailedPages() => CheckResult(TestJoplinExportService.Register);

        [TestCase("en")]
        [TestCase("fr")]
        [TestCase("es")]
        [TestCase("zh")]
        [TestCase("de", TestName = "SummaryMessage_FallsBackToEnglish")]
        public void SummaryMessage_ListsTheDegradedPages(string culture)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var notebook = CreateNotebook();
                var result = new NotebookExportResult();
                result.DegradedPages.Add(CreatePage(notebook, "Scan {1}"));
                result.DegradedPages.Add(CreatePage(notebook, "Invoice"));

                var message = Program.GetDegradedPagesMessage(notebook, result);

                Assert.That(message, Does.Contain("2 ").And.Contain("Scan {1}").And.Contain("Invoice").And.Contain(notebook.ExportFolder));
                Assert.That(message.Split('\n').Count(l => l.StartsWith("  - ")), Is.EqualTo(2));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        private static void CheckResult(Action<NotebookExportResult, Page, bool> register)
        {
            var notebook = CreateNotebook();
            var degraded = CreatePage(notebook, "Degraded", withoutPreProcessing: true);
            var result = new NotebookExportResult();

            register(result, CreatePage(notebook, "Normal"), true);
            register(result, degraded, true);
            register(result, CreatePage(notebook, "Failed"), false);
            register(result, CreatePage(notebook, "Failed after fallback", withoutPreProcessing: true), false);

            Assert.That(result.DegradedPages, Is.EqualTo(new[] { degraded }));
            Assert.That(result.PagesOnError, Is.EqualTo(2));
        }

        private static Notebook CreateNotebook() => new() { Title = "Notebook", ExportFolder = @"C:\Exports\md\Notebook" };

        private static Page CreatePage(Notebook notebook, string title, bool withoutPreProcessing = false)
            => new(new Section(notebook) { Title = "Section" }) { Title = title, ExportedWithoutPreProcessing = withoutPreProcessing };

        private class TestMdExportService : MdExportService
        {
            public static void Register(NotebookExportResult result, Page page, bool success) => RegisterPageResult(result, page, success);
        }

        private class TestJoplinExportService : JoplinExportService
        {
            public static void Register(NotebookExportResult result, Page page, bool success) => RegisterPageResult(result, page, success);
        }
    }
}
