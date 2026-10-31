using System.Collections.Generic;
using System.Text;

namespace AuscultaVR.Study
{
    /// <summary>Formats CSV rows with RFC 4180 quoting.</summary>
    public static class CsvWriter
    {
        public static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            bool quote = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
            return quote ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }

        public static string Row(IEnumerable<string> values)
        {
            var row = new StringBuilder();
            bool first = true;
            foreach (var value in values)
            {
                if (!first) row.Append(',');
                row.Append(Escape(value));
                first = false;
            }
            return row.ToString();
        }
    }
}
