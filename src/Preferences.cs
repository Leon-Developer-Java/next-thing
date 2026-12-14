using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace NextThing
{
    internal enum ScrollMode { LoopRight, LoopLeft, Bounce }

    internal static class Themes
    {
        internal static readonly string[] Names = { "墨窗", "纸签", "浮标" };
        internal static readonly double[] Width = { 312, 288, 328 };
        internal static readonly double[] Height = { 88, 106, 56 };
        internal static readonly double[] MinWidth = { 158, 158, 154 };
        internal static readonly double[] MinHeight = { 66, 60, 42 };
    }

    internal sealed class Preferences
    {
        internal const string FirstText = "点托盘图标，再点齿轮编辑提醒";
        internal const int DefaultHeadPause = 60, MinHeadPause = 1, MaxHeadPause = 3600;
        internal string Text = FirstText;

        internal string CurrentTask
        {
            get
            {
                foreach (string item in (Text ?? "").Split('；'))
                    if (!String.IsNullOrWhiteSpace(item)) return item.Trim();
                return "";
            }
        }
        internal int Theme;
        internal int Opacity = 86;
        internal string Monitor = "";
        internal bool Docked = true;
        internal bool TaskbarLeft;
        internal ScrollMode Scrolling = ScrollMode.LoopLeft;
        internal int HeadPauseSeconds = DefaultHeadPause;
        internal double AnchorX = 1, AnchorY = 1;
        internal double[] Width = (double[])Themes.Width.Clone();
        internal double[] Height = (double[])Themes.Height.Clone();

        internal Preferences Copy()
        {
            Preferences copy = (Preferences)MemberwiseClone();
            copy.Width = (double[])Width.Clone();
            copy.Height = (double[])Height.Clone();
            return copy;
        }

        internal static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        private static double Number(XAttribute attr, double fallback, double min, double max)
        {
            double value;
            if (attr == null || !double.TryParse(attr.Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                return fallback;
            return Clamp(value, min, max);
        }

        internal static Preferences Load(string path)
        {
            Preferences result = new Preferences();
            if (!File.Exists(path)) return result;
            try
            {
                XmlReaderSettings safe = new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536 };
                XElement root;
                using (XmlReader reader = XmlReader.Create(path, safe)) root = XElement.Load(reader);
                if (root.Name != "nextThing") return result;
                string task = (string)root.Element("text");
                if (!String.IsNullOrWhiteSpace(task)) result.Text = task.Trim();
                result.Theme = (int)Number(root.Attribute("theme"), 0, 0, 2);
                result.Opacity = (int)Number(root.Attribute("opacity"), 86, 55, 95);
                result.Monitor = (string)root.Attribute("monitor") ?? "";
                bool docked;
                if (bool.TryParse((string)root.Attribute("docked"), out docked)) result.Docked = docked;
                bool taskbarLeft;
                if (bool.TryParse((string)root.Attribute("taskbarLeft"), out taskbarLeft)) result.TaskbarLeft = taskbarLeft;
                ScrollMode scrolling;
                if (Enum.TryParse((string)root.Attribute("scrollMode"), out scrolling) && Enum.IsDefined(typeof(ScrollMode), scrolling))
                    result.Scrolling = scrolling;
                int pause;
                if (int.TryParse((string)root.Attribute("headPauseSeconds"), out pause) &&
                    pause >= MinHeadPause && pause <= MaxHeadPause)
                    result.HeadPauseSeconds = pause;
                result.AnchorX = Number(root.Attribute("x"), 1, 0, 1);
                result.AnchorY = Number(root.Attribute("y"), 1, 0, 1);
                foreach (XElement size in root.Elements("size"))
                {
                    int theme;
                    if (!int.TryParse((string)size.Attribute("theme"), out theme) || theme < 0 || theme > 2) continue;
                    result.Width[theme] = Number(size.Attribute("width"), Themes.Width[theme], Themes.MinWidth[theme], 8192);
                    result.Height[theme] = Number(size.Attribute("height"), Themes.Height[theme], Themes.MinHeight[theme], 8192);
                }
            }
            catch (IOException) { return new Preferences(); }
            catch (UnauthorizedAccessException) { return new Preferences(); }
            catch (XmlException) { return new Preferences(); }
            return result;
        }

        internal void Save(string path)
        {
            XElement root = new XElement("nextThing", new XAttribute("version", 1),
                new XAttribute("theme", Theme), new XAttribute("opacity", Opacity),
                new XAttribute("monitor", Monitor), new XAttribute("docked", Docked),
                new XAttribute("taskbarLeft", TaskbarLeft),
                new XAttribute("scrollMode", Scrolling),
                new XAttribute("headPauseSeconds", HeadPauseSeconds),
                new XAttribute("x", AnchorX), new XAttribute("y", AnchorY), new XElement("text", Text),
                Enumerable.Range(0, Themes.Names.Length).Select(i => new XElement("size",
                    new XAttribute("theme", i), new XAttribute("width", Width[i]), new XAttribute("height", Height[i]))));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    root.Save(file);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
