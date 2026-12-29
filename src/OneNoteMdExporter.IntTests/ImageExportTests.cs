using alxnbl.OneNoteMdExporter.Infrastructure;
using alxnbl.OneNoteMdExporter.Models;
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

namespace alxnbl.OneNoteMdExporter.IntTests
{
    [Category("NoOffice")]
    [NonParallelizable]
    public class ImageExportTests
    {
        private string _root;
        private string _pandoc;
        private Page _page;
        private ILogger _previousLogger;
        private bool _previousPostProcessing;
        private string _previousResourceFolder;
        private WarningCollector _warnings;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "OneNoteMdExporterImages-" + Guid.NewGuid());
            _pandoc = Path.Combine(_root, "pandoc");
            Directory.CreateDirectory(Path.Combine(_pandoc, "media"));
            var notebook = new Notebook { Title = "Notebook", ExportFolder = Path.Combine(_root, "export") };
            var section = new Section(notebook) { Title = "Section" };
            notebook.Childs.Add(section);
            _page = new Page(section) { Title = "Page" };
            section.Childs.Add(_page);

            _previousLogger = Log.Logger;
            _warnings = new WarningCollector();
            Log.Logger = new LoggerConfiguration().WriteTo.Sink(_warnings).CreateLogger();
            _previousPostProcessing = AppSettings.PostProcessingMdImgRef;
            _previousResourceFolder = AppSettings.ResourceFolderName;
            AppSettings.PostProcessingMdImgRef = true;
            AppSettings.ResourceFolderName = "image resources";
        }

        [TearDown]
        public void TearDown()
        {
            Log.Logger = _previousLogger;
            AppSettings.PostProcessingMdImgRef = _previousPostProcessing;
            AppSettings.ResourceFolderName = _previousResourceFolder;
            Directory.Delete(_root, true);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConsecutiveImagesInAnHtmlTable_AreMovedAndLinkedIndependently(bool joplin)
        {
            var beforeTable = StageImage("above.png", "above");
            var one = StageImage("one.png", "first");
            var two = StageImage("two.png", "second");
            var markdown = $"{Tag(beforeTable, "Above")}\n\n<table><tr><td colspan=\"2\">{Tag(one, "First &amp; second")}\n{Tag(two, "Second", " width=\"20\"")}</td></tr></table>";
            var mdExporter = new ProbeMarkdown();
            var joplinExporter = new ProbeJoplin();
            ExportServiceBase exporter = joplin ? joplinExporter : mdExporter;

            exporter.ExtractImagesToResourceFolder(_page, ref markdown, _pandoc);

            var attachments = _page.ImageAttachements;
            Assert.That(attachments.Select(a => a.FriendlyFileName), Is.EqualTo(new[] { "above.png", "one.png", "two.png" }));
            var targets = VerifyCopiedImages(attachments, joplin, "above", "first", "second");
            Assert.That(markdown, Is.EqualTo($"![Above]({targets[0]})\n\n<table><tr><td colspan=\"2\">{Tag(targets[1], "First &amp; second")}\n{Tag(targets[2], "Second", " width=\"20\"")}</td></tr></table>"));
            Assert.That(_warnings.Messages, Is.Empty);
        }

        [Test]
        public void MarkdownAndHtmlReferencesToTheSameImage_UseOneCopy()
        {
            var image = StageImage("capture (part (2)) café & 100%.png", "pixels");
            var markdown = $"![]({image})\n![OCR \\[text\\]](<{image}> \"caption\")\n{Tag(image, "An &lt;image&gt;")}";

            new ProbeMarkdown().ExtractImagesToResourceFolder(_page, ref markdown, _pandoc);

            var targets = VerifyCopiedImages(_page.ImageAttachements, false, "pixels");
            Assert.That(markdown, Is.EqualTo($"![]({targets[0]})\n![OCR \\[text\\]](<{targets[0]}> \"caption\")\n![An \\<image\\>]({targets[0]})"));
            Assert.That(_warnings.Messages, Is.Empty);
        }

        [Test]
        public void MissingImageDoesNotBlockLaterImages_WithMultilineAltOrDifferentAttributeOrder()
        {
            const string malformed = "<img src=\"not closed";
            var missing = Tag(Path.Combine(_pandoc, "media", "missing.png"), "missing");
            var good = StageImage("good.png", "pixels");
            var markdown = $"{malformed}\n{missing}\n<img alt='OCR line one\nline two &amp; text' src='{good}'>";

            new ProbeMarkdown().ExtractImagesToResourceFolder(_page, ref markdown, _pandoc);

            var targets = VerifyCopiedImages(_page.ImageAttachements, false, "pixels");
            Assert.That(markdown, Is.EqualTo($"{malformed}\n{missing}\n![OCR line one line two & text]({targets[0]})"));
            Assert.That(_warnings.Messages.Single(), Does.Contain("missing.png"));
        }

        [Test]
        public void HtmlPreferenceAndNonExportedImageReferencesArePreserved()
        {
            AppSettings.PostProcessingMdImgRef = false;
            var image = StageImage("good.png", "pixels");
            var outside = Path.Combine(_root, "keep.png");
            File.WriteAllText(outside, "do not move");
            var unchanged = $"![remote](https://example.test/remote.png)\n{Tag(outside, "Keep")}\n\n```md\n![]({image})\n```\n\n`{Tag(image, "Literal")}`";
            var markdown = $"{unchanged}\n\n{Tag(image, "Actual")}";

            new ProbeMarkdown().ExtractImagesToResourceFolder(_page, ref markdown, _pandoc);

            var targets = VerifyCopiedImages(_page.ImageAttachements, false, "pixels");
            Assert.That(markdown, Is.EqualTo($"{unchanged}\n\n{Tag(targets[0], "Actual")}"));
            Assert.That(File.ReadAllText(outside), Is.EqualTo("do not move"));
            Assert.That(_warnings.Messages, Is.Empty);
        }

        private string StageImage(string name, string content)
        {
            var path = Path.Combine(_pandoc, "media", name);
            File.WriteAllText(path, content);
            return path;
        }

        private static string Tag(string source, string alt, string otherAttributes = "")
            => $"<img src=\"{WebUtility.HtmlEncode(source)}\" alt=\"{alt}\"{otherAttributes} />";

        private string[] VerifyCopiedImages(IList<Attachement> attachments, bool joplin, params string[] expectedContents)
        {
            var mdExporter = new ProbeMarkdown();
            var joplinExporter = new ProbeJoplin();
            Assert.That(attachments, Has.Count.EqualTo(expectedContents.Length));
            var paths = attachments.Select(a => joplin ? joplinExporter.PathFor(a) : mdExporter.PathFor(a)).ToArray();
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(paths[0])), Has.Length.EqualTo(expectedContents.Length));
            Assert.That(paths.Select(File.ReadAllText), Is.EqualTo(expectedContents));
            Assert.That(attachments.Select(a => File.Exists(a.ActualSourceFilePath)), Is.All.False);
            if (joplin)
            {
                joplinExporter.FinalizeImages(_page);
                foreach (var attachment in attachments)
                    Assert.That(File.ReadAllText(joplinExporter.MetadataPath(_page, attachment)), Does.Contain($"\nid: {attachment.Id}\n"));
            }
            return attachments.Select(a => joplin ? $":/{a.Id}" : $"../../image%20resources/{a.Id}.png").ToArray();
        }

        private class ProbeMarkdown : MdExportService
        {
            public string PathFor(Attachement attachment) => GetAttachmentFilePath(attachment);
        }

        private class ProbeJoplin : JoplinExportService
        {
            public string PathFor(Attachement attachment) => GetAttachmentFilePath(attachment);

            public string MetadataPath(Page page, Attachement attachment)
                => Path.Combine(Path.GetDirectoryName(GetPageMdFilePath(page)), attachment.Id + ".md");

            public void FinalizeImages(Page page)
            {
                var markdown = "";
                ExportPageAttachments(page, ref markdown);
            }
        }

        private class WarningCollector : ILogEventSink
        {
            public List<string> Messages { get; } = [];

            public void Emit(LogEvent logEvent)
            {
                if (logEvent.Level >= LogEventLevel.Warning)
                    Messages.Add(logEvent.RenderMessage());
            }
        }
    }
}
