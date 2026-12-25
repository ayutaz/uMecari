#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UMecari
{
    /// <summary>Strict quoted CSV or TSV, including empty records. Column values are never trimmed.</summary>
    public static class ScenarioTable
    {
        public static List<string[]> Parse(string input, char delimiter = ',')
        {
            if (delimiter != ',' && delimiter != '\t') throw new ArgumentOutOfRangeException(nameof(delimiter));
            var rows = new List<string[]>();
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false, closed = false, started = false;
            FormatException Invalid() => new FormatException($"Malformed quote in record {rows.Count + 1}, column {fields.Count + 1}.");
            for (int i = input.StartsWith("\uFEFF", StringComparison.Ordinal) ? 1 : 0; i <= input.Length; i++)
            {
                bool eof = i == input.Length;
                char c = eof ? '\n' : input[i];
                if (quoted)
                {
                    if (eof) throw Invalid();
                    if (c != '"') field.Append(c);
                    else if (i + 1 < input.Length && input[i + 1] == '"') { field.Append(c); i++; }
                    else { closed = true; quoted = false; }
                }
                else if (c == delimiter || c == '\r' || c == '\n')
                {
                    if (eof && !started && fields.Count == 0) break;
                    fields.Add(field.ToString());
                    field.Clear();
                    closed = started = false;
                    if (c == delimiter) continue;
                    rows.Add(fields.ToArray());
                    fields.Clear();
                    if (c == '\r' && i + 1 < input.Length && input[i + 1] == '\n') i++;
                }
                else
                {
                    if (closed || (started && c == '"')) throw Invalid();
                    started = true;
                    if (c == '"') quoted = true;
                    else field.Append(c);
                }
            }
            return rows;
        }

        public static string Write(IEnumerable<string[]> rows, char delimiter = ',', bool spreadsheet = false)
        {
            if (delimiter != ',' && delimiter != '\t') throw new ArgumentOutOfRangeException(nameof(delimiter));
            var output = new StringBuilder();
            foreach (var row in rows)
            {
                for (int i = 0; i < row.Length; i++)
                {
                    if (i > 0) output.Append(delimiter);
                    string value = row[i];
                    string start = value.TrimStart();
                    if (spreadsheet && ((start.Length > 0 && "=+-@＝＋－＠".IndexOf(start[0]) >= 0) ||
                        (value.Length > 0 && "\t\r\n".IndexOf(value[0]) >= 0))) value = "'" + value;
                    output.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
                }
                output.Append('\n');
            }
            return output.ToString();
        }

        public static string ReadUtf8(string path) => new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path));

        public static void Save(string path, string content, bool replace = false)
        {
            // File.Move without overwrite can race on Unix. Acquire an exclusive
            // marker before checking the destination, including across processes.
            // A trailing ~ also keeps the transient marker out of Unity imports.
            path = Path.GetFullPath(path);
            string marker = path + ".umecari-lock~";
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".partial";
            FileStream lease;
            try
            {
                lease = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (UnauthorizedAccessException error)
            {
                // Windows can report access denied while a previous writer's marker
                // is pending deletion. Never clean up a marker we did not acquire.
                throw new IOException("Cannot create the output lock. Check other writers and directory permissions.", error);
            }
            try
            {
                using (lease)
                {
                    if (!replace && File.Exists(path))
                        throw new IOException("Output already exists. Choose a new file.");
                    File.WriteAllText(temp, content, new UTF8Encoding(false, true));
                    if (replace && File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
            }
            finally
            {
                try { File.Delete(temp); }
                finally { File.Delete(marker); }
            }
        }
    }
}
