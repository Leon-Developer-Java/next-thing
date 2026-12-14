using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace NextThing
{
    // Only manage files created by this app. Keep the original text for conflict checks.
    internal sealed class Note
    {
        internal string FileName;
        internal string Original = "";
        internal DateTime Edited = DateTime.Now;
        public string Title { get; set; }
        public string When { get { return Edited.ToString("yyyy.MM.dd   HH:mm"); } }
    }

    internal sealed class NoteStore
    {
        internal readonly string Folder;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal NoteStore(string folder) { Folder = folder; }

        private IEnumerable<FileInfo> Recent()
        {
            return Directory.CreateDirectory(Folder).GetFiles("Note-*.md")
                .Where(f => f.Extension.Equals(".md", StringComparison.OrdinalIgnoreCase) &&
                    (f.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name);
        }

        internal Note Latest() { return Read(Recent().FirstOrDefault()); }

        internal Note Read(FileInfo file)
        {
            if (file == null) return new Note();
            return new Note { FileName = file.FullName, Original = File.ReadAllText(file.FullName, Utf8),
                Edited = file.LastWriteTime };
        }

        internal static string TitleOf(string text)
        {
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    line = System.Text.RegularExpressions.Regex.Replace(line, @"^(?:#{1,6}|[-*+])\s+", "");
                    // Use the first separator in a short title. Keep URL and time colons intact.
                    for (int i = 1; i < line.Length && i <= 32; i++)
                    {
                        if (line[i] == '：' || (line[i] == ':' && i + 1 < line.Length && Char.IsWhiteSpace(line[i + 1])))
                        {
                            line = line.Substring(0, i).TrimEnd();
                            break;
                        }
                    }
                    return line.Length > 0 ? line : "未命名笔记";
                }
            }
            return "未命名笔记";
        }

        internal List<Note> Search(string query, CancellationToken token, out int unreadable)
        {
            unreadable = 0;
            List<Note> matches = new List<Note>();
            foreach (FileInfo file in Recent())
            {
                token.ThrowIfCancellationRequested();
                Note note;
                try { note = Read(file); }
                catch (Exception ex)
                {
                    if (!IsFileError(ex)) throw;
                    unreadable++;
                    continue;
                }
                string text = note.Original;
                if (text.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                note.Title = TitleOf(text);
                note.Original = null; // The history list retains titles, not note bodies.
                matches.Add(note);
            }
            return matches;
        }

        internal static bool IsFileError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException || ex is ArgumentException;
        }

        private static void CheckUnchanged(Note note)
        {
            if (File.ReadAllText(note.FileName, Utf8) != note.Original)
                throw new IOException("文件已被其他程序修改。");
        }

        internal void Save(Note note, string text)
        {
            if (text == note.Original || (note.FileName == null && String.IsNullOrWhiteSpace(text))) return;
            Directory.CreateDirectory(Folder);
            string id = Guid.NewGuid().ToString("N");
            string path = note.FileName ?? Path.Combine(Folder,
                "Note-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + id.Substring(0, 8) + ".md");
            string temporary = Path.Combine(Folder, id + ".tmp");
            try
            {
                File.WriteAllText(temporary, text, Utf8);
                if (note.FileName == null) File.Move(temporary, path);
                else
                {
                    CheckUnchanged(note);
                    File.Replace(temporary, path, null);
                }
                note.FileName = path;
                note.Original = text;
                note.Edited = DateTime.Now;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal void Remove(Note note)
        {
            CheckUnchanged(note);
            string trash = Directory.CreateDirectory(Path.Combine(Folder, "Trash")).FullName;
            File.Move(note.FileName, Path.Combine(trash, Path.GetFileName(note.FileName)));
        }
    }
}
