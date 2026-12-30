using alxnbl.OneNoteMdExporter.Infrastructure;
using alxnbl.OneNoteMdExporter.Models;
using alxnbl.OneNoteMdExporter.Services;
using alxnbl.OneNoteMdExporter.Services.Export;
using NUnit.Framework;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace alxnbl.OneNoteMdExporter.IntTests
{
    /// <summary>
    /// Export the attachments of a synthetic OneNote page XML with both export services, without starting OneNote:
    /// check that links resolve to the right copied file and that link problems are logged.
    /// </summary>
    [Category("NoOffice")]
    [NonParallelizable]
    public class AttachmentExportTests
    {
        private static readonly XNamespace Ns = "http://schemas.microsoft.com/office/onenote/2013/onenote";

        private string _rootFolder;
        private ILogger _previousLogger;
        private LogCollector _logs;

        [SetUp]
        public void SetUp()
        {
            _rootFolder = Path.Combine(Path.GetTempPath(), "OneNoteMdExporterTests-" + Guid.NewGuid());
            Directory.CreateDirectory(_rootFolder);

            _previousLogger = Log.Logger;
            _logs = new LogCollector();
            Log.Logger = new LoggerConfiguration().WriteTo.Sink(_logs).CreateLogger();
        }

        [TearDown]
        public void TearDown()
        {
            Log.Logger = _previousLogger;
            AppSettings.UseOriginalAttachmentFileNames = false;
            AppSettings.ResourceFolderLocation = ResourceFolderLocationEnum.RootFolder;
            Directory.Delete(_rootFolder, true);
        }

        [Test]
        public void Markdown_LinksResolveToTheCopiedFiles()
        {
            var service = new TestMdExportService();
            var page = CreatePage();
            var pageMdPath = service.PageMdFilePath(page);

            var md = service.Export(page, PageXml(File("a.pdf", "content a"), File("b_1.pdf", "content b")), @"\<\<b_1.pdf\>\>\<\<a.pdf\>\>");

            var links = Regex.Matches(md, @"\[(?<label>[^\]]+)\]\((?<target>[^)]+)\)");
            var linkedContents = links.Select(l => System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(pageMdPath), l.Groups["target"].Value)));

            Assert.That(links.Select(l => l.Groups["label"].Value), Is.EqualTo(new[] { "b_1.pdf", "a.pdf" }));
            Assert.That(linkedContents, Is.EqualTo(new[] { "content b", "content a" }));
            Assert.That(page.Attachements.Select(a => links.Count(l => Path.GetFileName(l.Groups["target"].Value) == a.Id + ".pdf")), Is.All.EqualTo(1), "Files are stored under their GUID");
            Assert.That(_logs.Warnings, Is.Empty);
        }

        [Test]
        public void Joplin_LinksResolveToTheResourceAndItsMetadata()
        {
            var service = new TestJoplinExportService();
            var page = CreatePage();

            var md = service.Export(page, PageXml(File("a.pdf", "content a"), File("b_1.pdf", "content b")), @"\<\<b_1.pdf\>\>\<\<a.pdf\>\>");

            var ids = Regex.Matches(md, @"\[[^\]]+\]\(:/(?<id>[0-9a-f]{32})\)").Select(l => l.Groups["id"].Value).ToList();
            var notebookFolder = Path.GetDirectoryName(service.PageMdFilePath(page));

            Assert.That(ids.Select(id => System.IO.File.ReadAllText(Path.Combine(service.ResourceFolderPath(page), id + ".pdf"))), Is.EqualTo(new[] { "content b", "content a" }));

            var metadata = ids.Select(id => System.IO.File.ReadAllText(Path.Combine(notebookFolder, id + ".md"))).ToList();
            Assert.That(metadata[0], Does.Contain($"\nid: {ids[0]}\n").And.Contain("\nfilename: b_1.pdf\n"));
            Assert.That(metadata[1], Does.Contain($"\nid: {ids[1]}\n").And.Contain("\nfilename: a.pdf\n"));
            Assert.That(_logs.Warnings, Is.Empty);
        }

        [Test]
        public void DistinctFilesWithSameName_FollowDocumentOrder_AndAreLogged()
        {
            var service = new TestMdExportService();
            var page = CreatePage();

            // The recording is before the inserted file in the page
            var md = service.Export(page, PageXml(File("x.mp3", "first", "MediaFile"), File("x.mp3", "second")), @"\<\<x.mp3\>\> \<\<x.mp3\>\>");

            var contents = Regex.Matches(md, @"\((?<target>[^)]+)\)")
                .Select(l => System.IO.File.ReadAllText(Path.Combine(Path.GetDirectoryName(service.PageMdFilePath(page)), l.Groups["target"].Value)));

            Assert.That(contents, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(_logs.Warnings.Single(), Does.Contain("x.mp3").And.Contain(page.Attachements[0].Id).And.Contain(page.Attachements[1].Id));
        }

        [Test]
        public void FileNotInOneNoteCache_KeepsPlaceholder_AndIsLogged()
        {
            const string text = @"\<\<missing.pdf\>\>";
            var xml = PageXml(new XElement(Ns + "InsertedFile", new XAttribute("preferredName", "missing.pdf")));

            var md = new TestMdExportService().Export(CreatePage(), xml, text);

            Assert.That(md, Is.EqualTo(text));
            Assert.That(_logs.Warnings.Single(), Does.Contain("missing.pdf"));
        }

        [Test]
        public void PageProcessedAgainAfterAnError_DoNotDuplicateAttachments()
        {
            var service = new TestMdExportService();
            var page = CreatePage();
            var xml = PageXml(File("a.pdf", "content a"));

            service.Export(page, xml, "");
            service.Export(page, xml, "");

            Assert.That(page.Attachements, Has.Count.EqualTo(1));
        }

        [TestCase("Report (final), v+1.pdf", "Report (final), v+1.pdf")]
        [TestCase("Größe_1[2].pdf", "Größe_1[2].pdf")]
        [TestCase("README", "README")]
        [TestCase("C# 100%20.pdf", "C_ 100_20.pdf")]
        [TestCase("Q&amp;A R&D.pdf", "Q_amp;A R&D.pdf")]
        [TestCase("a:b?.pdf", "a_b_.pdf")]
        [TestCase("non\u00A0breaking.pdf", "non breaking.pdf")]
        [TestCase("trailing. ", "trailing")]
        public void OriginalFileNames_LinkResolvesAfterPostConversion(string name, string expectedFileName)
        {
            AppSettings.UseOriginalAttachmentFileNames = true;
            var service = new TestMdExportService();
            var page = CreatePage();

            var md = service.Export(page, PageXml(File(name, "content")), Placeholder(name));
            ConverterService.PageMdPostConversion(ref md);

            var exportedFile = LinkedFiles(service, page, md).Single();
            Assert.That(Path.GetFileName(exportedFile), Is.EqualTo(expectedFileName));
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(exportedFile)).Select(Path.GetFileName), Is.EqualTo(new[] { expectedFileName }));
            Assert.That(System.IO.File.ReadAllText(exportedFile), Is.EqualTo("content"));
            Assert.That(_logs.Warnings, Is.Empty);
        }

        [TestCase(ResourceFolderLocationEnum.RootFolder)]
        [TestCase(ResourceFolderLocationEnum.PageParentFolder)]
        public void OriginalFileNames_SameNameInSeveralPages_KeepsEveryFile(ResourceFolderLocationEnum location)
        {
            AppSettings.UseOriginalAttachmentFileNames = true;
            AppSettings.ResourceFolderLocation = location;
            var service = new TestMdExportService();
            var page1 = CreatePage();
            var page2 = new Page((Section)page1.Parent) { Title = "Page 2" };
            page1.Parent.Childs.Add(page2);

            var md1 = service.Export(page1, PageXml(File("report.pdf", "1"), File("report-1.pdf", "2")), Placeholder("report-1.pdf") + Placeholder("report.pdf"));
            // Windows file names are case-insensitive
            var md2 = service.Export(page2, PageXml(File("REPORT.pdf", "3"), File("other.pdf", "4")), Placeholder("REPORT.pdf") + Placeholder("other.pdf"));

            var files = LinkedFiles(service, page1, md1).Concat(LinkedFiles(service, page2, md2)).ToList();
            Assert.That(files.Select(Path.GetFileName), Is.EqualTo(new[] { "report-1.pdf", "report.pdf", "REPORT-2.pdf", "other.pdf" }));
            Assert.That(files.Select(System.IO.File.ReadAllText), Is.EqualTo(new[] { "2", "1", "3", "4" }));
        }

        [Test]
        public void OriginalFileNames_PageProcessedAgainAfterAnError_IsExported()
        {
            AppSettings.UseOriginalAttachmentFileNames = true;
            var service = new TestMdExportService();
            var page = CreatePage();

            service.Export(page, PageXml(File("a.pdf", "first attempt")), Placeholder("a.pdf"));
            var md = service.Export(page, PageXml(File("a.pdf", "second attempt")), Placeholder("a.pdf"));

            Assert.That(System.IO.File.ReadAllText(LinkedFiles(service, page, md).Single()), Is.EqualTo("second attempt"));
        }

        [Test]
        public void OriginalFileNames_DoNotApplyToJoplin()
        {
            AppSettings.UseOriginalAttachmentFileNames = true;
            var service = new TestJoplinExportService();
            var page = CreatePage();

            var md = service.Export(page, PageXml(File("a.pdf", "content a")), Placeholder("a.pdf"));

            var id = page.Attachements.Single().Id;
            Assert.That(md, Is.EqualTo($"[a.pdf](:/{id})"));
            Assert.That(System.IO.File.Exists(Path.Combine(service.ResourceFolderPath(page), id + ".pdf")));
        }

        /// <summary>
        /// Attachment reference as written by PanDoc
        /// </summary>
        private static string Placeholder(string fileName) => $@"\<\<{Regex.Replace(fileName, @"[\[\]_&]", @"\$0")}\>\>";

        /// <summary>
        /// Resolve the links like a markdown reader: HTML entities and encoded characters are decoded, '#' starts an anchor
        /// </summary>
        private static List<string> LinkedFiles(TestMdExportService service, Page page, string md)
            => Regex.Matches(md, @"\]\(<(?<target>[^<>]+)>\)")
                .Select(l => Uri.UnescapeDataString(WebUtility.HtmlDecode(l.Groups["target"].Value).Split('#')[0]))
                .Select(target => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(service.PageMdFilePath(page)), target)))
                .ToList();

        private Page CreatePage()
        {
            var notebook = new Notebook { Title = "Notebook", ExportFolder = Path.Combine(_rootFolder, "export") };
            var section = new Section(notebook) { Title = "Section" };
            notebook.Childs.Add(section);
            var page = new Page(section) { Title = "Page" };
            section.Childs.Add(page);
            return page;
        }

        private static XElement PageXml(params XElement[] files)
            => new(Ns + "Page", new XElement(Ns + "Outline", new XElement(Ns + "OEChildren", files.Select(f => new XElement(Ns + "OE", f)))));

        private XElement File(string name, string content, string elementName = "InsertedFile")
        {
            var cachePath = Path.Combine(_rootFolder, Guid.NewGuid() + ".bin");
            System.IO.File.WriteAllText(cachePath, content);
            return new XElement(Ns + elementName, new XAttribute("pathCache", cachePath), new XAttribute("preferredName", name));
        }

        private class TestMdExportService : MdExportService
        {
            public string PageMdFilePath(Page page) => GetPageMdFilePath(page);

            public string Export(Page page, XElement pageXml, string md)
            {
                ProcessPageAttachments(Ns, page, pageXml);
                ExportPageAttachments(page, ref md);
                return md;
            }
        }

        private class TestJoplinExportService : JoplinExportService
        {
            public string PageMdFilePath(Page page) => GetPageMdFilePath(page);

            public string ResourceFolderPath(Page page) => GetResourceFolderPath(page);

            public string Export(Page page, XElement pageXml, string md)
            {
                ProcessPageAttachments(Ns, page, pageXml);
                ExportPageAttachments(page, ref md);
                return md;
            }
        }

        private class LogCollector : ILogEventSink
        {
            public List<string> Warnings { get; } = [];

            public void Emit(LogEvent logEvent)
            {
                if (logEvent.Level >= LogEventLevel.Warning)
                    Warnings.Add(logEvent.RenderMessage());
            }
        }
    }
}
