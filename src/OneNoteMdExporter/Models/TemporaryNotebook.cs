using alxnbl.OneNoteMdExporter.Infrastructure;
using Microsoft.Office.Interop.OneNote;
using Microsoft.VisualBasic.FileIO;
using Serilog;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace alxnbl.OneNoteMdExporter.Models
{
    /// <summary>
    /// TemporaryNotebook used to temporary store XML OneNote pages at temporary section for pre-processing such as:
    /// Sections unfold, Convert OneNote tags to #hash-tags, Keep checkboxes, etc.
    /// Reference - https://github.com/idvorkin/onom/blob/master/OneNoteObjectModelTests/TemporaryNoteBookHelper.cs
    /// </summary>
    public class TemporaryNotebook : Notebook
    {
        public static new string Title { get; } = "__TempExporterNotebook__";

        private static new string OneNoteId { get; set; }

        private static new string OneNotePath { get; set; }

        private static string SectionOneNoteId { get; set; }

        /// <summary>
        /// Create page clone at temporary notebook
        /// Reference - https://github.com/idvorkin/onom/blob/master/OneNoteObjectModel/OneNoteApplication.cs#L160
        /// </summary>
        /// <param name="xmlPageContent">Page to clone</param>
        /// <returns>Temporary OneNote ID of cloned page</returns>
        /// <exception cref="PageCloneException">OneNote rejected the content of this page</exception>
        public static string ClonePage(XElement xmlPageContent)
        {
            Log.Debug($"Start cloning page {xmlPageContent.Attribute("ID")}");

            var oneNoteApp = OneNoteApp.Instance;

            if (OneNoteId == null)
            {
                OneNotePath = Path.GetFullPath(@$"{Localizer.GetString("ExportFolder")}\{Title}");

                // Create Temporary notebook if not exists and open at OneNote
                oneNoteApp.OpenHierarchy(OneNotePath, null, out string tempNotebookId, CreateFileType.cftNotebook);
                OneNoteId = tempNotebookId;

                // Create new Section at Temporary notebook if not exists and open at OneNote
                var sectionName = $"{DateTime.Now:yyyy-MM-dd HH-mm}.one";
                oneNoteApp.OpenHierarchy(sectionName, OneNoteId, out string tempSectionId, CreateFileType.cftSection);
                SectionOneNoteId = tempSectionId;

                Log.Debug(@$"Created temporary section: {OneNotePath}\{sectionName}");
            }

            RemoveNonCloneableContent(xmlPageContent);

            // Create the new Page and write it to OneNote
            oneNoteApp.CreateNewPage(SectionOneNoteId, out string tempPageId);

            // Update the XML as it still points to the page to clone
            xmlPageContent.Attribute("ID").Value = tempPageId;

            // Replace created temp page with our page content
            // Only this call depends on the content of the page: other errors, like a missing temporary section, would affect all pages
            try
            {
                oneNoteApp.UpdatePageContent(xmlPageContent.ToString(SaveOptions.DisableFormatting));
            }
            catch (COMException ex) when (PageCloneException.IsExpected(ex))
            {
                throw new PageCloneException(ex);
            }

            Log.Debug($"Page successfully cloned to the temp page {tempPageId}");

            return tempPageId;
        }

        /// <summary>
        /// Remove from the page XML what OneNote returns but does not accept when the page is written to another notebook
        /// </summary>
        /// <param name="xmlPageContent">Page to clone</param>
        public static void RemoveNonCloneableContent(XElement xmlPageContent)
        {
            var ns = xmlPageContent.Name.Namespace;

            // Unread state is not supported by the temporary notebook (0x8004202B)
            xmlPageContent.Attribute("isUnread")?.Remove();

            // Source document of file printouts: OneNote only returns a reference that is not valid in another page (0x80042014).
            // The printed pages are kept, as they are also stored as images
            xmlPageContent.Elements(ns + "XPSFile").Remove();

            foreach (var xmlElement in xmlPageContent.Descendants())
            {
                xmlElement.Attribute("xpsFileIndex")?.Remove();

                // OneNote needs to write out new object ID's
                xmlElement.Attribute("objectID")?.Remove();
            }
        }

        /// <summary>
        /// Close temporary notebook and move its folder to Recycle Bin
        /// </summary>
        public static void CleanUp()
        {
            if (OneNoteId != null)
            {
                OneNoteApp.Instance.CloseNotebook(OneNoteId, true);
                FileSystem.DeleteDirectory(OneNotePath, UIOption.OnlyErrorDialogs, RecycleOption.DeletePermanently);
                
                OneNoteId = null;
            }
        }
    }
}
