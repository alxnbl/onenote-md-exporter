using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace alxnbl.OneNoteMdExporter.Models
{
    public static class TagsDefMap
    {
        internal const string UncheckedTodoMarker = "«☐»";
        internal const string CheckedTodoMarker = "«☑»";

        /// <summary>
        /// KEY : id of symbol of OneNote Tag Defs
        /// VALUE : 
        ///     string[0] => default symbol
        ///     string[1] => symbol if tag completed
        /// </summary>
        private static Dictionary<string, string[]> map = new()
        {
            { "39", ["0"] },
            { "70", ["1"] },
            { "51", ["2"] },
            { "33", ["3"] },
            { "3", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "94", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "95", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "28", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "71", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "8", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "12", [UncheckedTodoMarker, CheckedTodoMarker] },
            { "13", ["★"] },
            { "15", ["?"] },
            { "0", ["=="] },
            { "136", ["🖍"] },
            { "118", ["📬"] },
            { "23", ["🏠"] },
            { "18", ["📞"] },
            { "125", ["🔗"] },
            { "21", ["💡"] },
            { "131", ["🔐"] },
            { "17", ["⚠"] },
            { "100", ["◼"] },
            { "101", ["◼"] },
            { "122", ["🎬"] },
            { "132", ["📖"] },
            { "121", ["🎵"] },
            { "106", ["✉"] },
            { "140", ["⚡"] },
            { "142", ["❤️"] },
            { "24", ["💬"] }
        };

        public static Dictionary<string, string[]> Map { get => map; }
    }
}
