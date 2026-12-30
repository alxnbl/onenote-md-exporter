using System;
using System.Runtime.InteropServices;

namespace alxnbl.OneNoteMdExporter.Models
{
    /// <summary>
    /// OneNote rejected the content of one page when writing it to the temporary notebook.
    /// Only raised for the errors observed at this stage: the other pages are not affected and the original page can still be exported.
    /// </summary>
    public class PageCloneException(COMException innerException) : Exception(innerException.Message, innerException)
    {
        /// <summary>hrObjectDoesNotExist: the page XML references an object that OneNote cannot resolve</summary>
        public const int ObjectDoesNotExist = unchecked((int)0x80042014);

        /// <summary>hrUnreadDisabledForNotebook: the page XML has an unread state, not supported by the temporary notebook</summary>
        public const int UnreadDisabledForNotebook = unchecked((int)0x8004202B);

        public static bool IsExpected(COMException ex)
            => ex.HResult is ObjectDoesNotExist or UnreadDisabledForNotebook;
    }
}
