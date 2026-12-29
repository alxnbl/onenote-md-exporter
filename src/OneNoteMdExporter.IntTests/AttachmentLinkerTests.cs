using alxnbl.OneNoteMdExporter.Models;
using alxnbl.OneNoteMdExporter.Services.Export;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace alxnbl.OneNoteMdExporter.IntTests
{
    /// <summary>
    /// Text transformation only: do not start OneNote nor the exporter. All names and contents are synthetic.
    /// Placeholders are written as PanDoc 3.8.3 escapes them with the gfm format.
    /// </summary>
    [Category("NoOffice")]
    public class AttachmentLinkerTests
    {
        private readonly Page _page = new(new Section(new Notebook { Title = "Notebook" }) { Title = "Section" }) { Title = "Page" };

        // The link target is the cache path, to identify which file is linked
        private Attachement File(string name, string cachePath)
            => new(_page) { Type = AttachementType.File, OneNotePreferredFileName = name, ActualSourceFilePath = cachePath };

        private static (string md, List<AttachmentLinkIssue> issues) InsertLinks(string md, Attachement[] files, params string[] missingNames)
        {
            var result = AttachmentLinker.InsertLinks(md, files, missingNames, a => a.ActualSourceFilePath, out var issues);
            return (result, issues);
        }

        [Test]
        public void SinglePlaceholder_IsLinked()
        {
            var (md, issues) = InsertLinks(@"before \<\<a.pdf\>\> after", [File("a.pdf", "res/1")]);

            Assert.That(md, Is.EqualTo("before [a.pdf](res/1) after"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void AdjacentPlaceholders_AreAllLinked_WithoutAddedLineBreak()
        {
            var (md, issues) = InsertLinks(@"\<\<a.pdf\>\>\<\<b.pdf\>\>", [File("a.pdf", "res/1"), File("b.pdf", "res/2")]);

            Assert.That(md, Is.EqualTo("[a.pdf](res/1)[b.pdf](res/2)"));
            Assert.That(issues, Is.Empty);
        }

        [TestCase("\n")]
        [TestCase("\r\n")]
        public void PlaceholdersInTableCell_KeepRowOnOneLine(string eol)
        {
            var (md, _) = InsertLinks(
                @"| files | notes |" + eol + "|---|---|" + eol + @"| \<\<a.pdf\>\>\<\<b.pdf\>\> | notes |" + eol,
                [File("a.pdf", "res/1"), File("b.pdf", "res/2")]);

            Assert.That(md, Is.EqualTo("| files | notes |" + eol + "|---|---|" + eol + "| [a.pdf](res/1)[b.pdf](res/2) | notes |" + eol));
        }

        [TestCase("b_c.pdf", @"b_c.pdf")]
        [TestCase("_u_.pdf", @"\_u\_.pdf")]
        [TestCase("x[1].pdf", @"x\[1\].pdf")]
        [TestCase("$x$ {k}=`q`.pdf", @"\$x\$ {k}=\`q\`.pdf")]
        [TestCase("ä+ö, (2)! & 100%~#1.pdf", @"ä+ö, (2)! & 100%~#1.pdf")]
        public void EscapedFileName_IsLinked_AndLabelStaysEscaped(string fileName, string escapedName)
        {
            var (md, issues) = InsertLinks($@"\<\<{escapedName}\>\>", [File(fileName, "res/1")]);

            Assert.That(md, Is.EqualTo($"[{escapedName}](res/1)"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void LiteralText_IsUntouched()
        {
            const string text = @"\<\<user_text\>\> and 1 \<\< 2, x \>\> y, **bold**, <<html>>";

            var (md, issues) = InsertLinks(text, []);

            Assert.That(md, Is.EqualTo(text));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void BackslashBeforeLetter_DoesNotMatchAnAttachmentName()
        {
            var (md, issues) = InsertLinks(@"\<\<re\port.pdf\>\> \<\<report.pdf\>\>", [File("report.pdf", "res/1")]);

            Assert.That(md, Is.EqualTo(@"\<\<re\port.pdf\>\> [report.pdf](res/1)"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void UnmatchedPlaceholder_IsUntouched_AndDoNotPreventOtherLinks()
        {
            var (md, issues) = InsertLinks(@"1 \<\< 2 \<\<user_text\>\> \<\<a.pdf\>\>", [File("a.pdf", "res/1")]);

            Assert.That(md, Is.EqualTo(@"1 \<\< 2 \<\<user_text\>\> [a.pdf](res/1)"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void RepeatedReferencesToOneFile_AreAllLinkedToIt()
        {
            var (md, issues) = InsertLinks("\\<\\<report.pdf\\>\\>\n\\<\\<report.pdf\\>\\>", [File("report.pdf", "res/1")]);

            Assert.That(md, Is.EqualTo("[report.pdf](res/1)\n[report.pdf](res/1)"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void SameCacheFileReportedTwice_IsNotAmbiguous()
        {
            var (md, issues) = InsertLinks(@"\<\<report.pdf\>\>", [File("report.pdf", @"C:\cache\1.bin"), File("report.pdf", @"c:\CACHE\1.bin")]);

            Assert.That(md, Is.EqualTo(@"[report.pdf](C:\cache\1.bin)"));
            Assert.That(issues, Is.Empty);
        }

        [Test]
        public void DistinctFilesWithSameName_AreLinkedInOrder_AndReported()
        {
            var (md, issues) = InsertLinks(@"\<\<report.pdf\>\> \<\<report.pdf\>\>", [File("report.pdf", "res/1"), File("report.pdf", "res/2")]);

            Assert.That(md, Is.EqualTo("[report.pdf](res/1) [report.pdf](res/2)"));
            Assert.That(issues.Single().Type, Is.EqualTo(AttachmentLinkIssueType.OrderAssumed));
            Assert.That(issues.Single().Attachements, Has.Count.EqualTo(2));
        }

        [TestCase(@"\<\<report.pdf\>\>")]
        [TestCase(@"\<\<report.pdf\>\> \<\<report.pdf\>\> \<\<report.pdf\>\>")]
        public void DistinctFilesWithSameName_AreNotGuessed_WhenCountsDiffer(string text)
        {
            var (md, issues) = InsertLinks(text, [File("report.pdf", "res/1"), File("report.pdf", "res/2")]);

            Assert.That(md, Is.EqualTo(text));
            Assert.That(issues.Single().Type, Is.EqualTo(AttachmentLinkIssueType.Unresolved));
        }

        [Test]
        public void FileSharingItsNameWithAMissingFile_IsNotGuessed()
        {
            const string text = @"\<\<report.pdf\>\> \<\<report.pdf\>\>";

            var (md, issues) = InsertLinks(text, [File("report.pdf", "res/1")], "report.pdf");

            Assert.That(md, Is.EqualTo(text));
            Assert.That(issues.Single().Type, Is.EqualTo(AttachmentLinkIssueType.Unresolved));
        }

        [Test]
        public void FileWithoutPlaceholder_IsReported()
        {
            var (md, issues) = InsertLinks("text", [File("a.pdf", "res/1")]);

            Assert.That(md, Is.EqualTo("text"));
            Assert.That(issues.Single(), Has.Property(nameof(AttachmentLinkIssue.Type)).EqualTo(AttachmentLinkIssueType.Unresolved)
                .And.Property(nameof(AttachmentLinkIssue.FileName)).EqualTo("a.pdf"));
        }
    }
}
