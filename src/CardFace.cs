using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace NextThing
{
    // The desktop window and the design illustrations use the same vector renderer.
    internal sealed class CardFace : FrameworkElement
    {
        private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        private static readonly FontFamily Sans = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        private static readonly FontFamily Song = new FontFamily("SimSun, Microsoft YaHei UI");
        internal Preferences State = new Preferences();
        internal bool Unlocked;
        internal bool Overflow { get; private set; }
        internal event EventHandler FitChanged;
        private readonly Stopwatch scroll = new Stopwatch();
        private readonly DispatcherTimer frames;
        private string scrollingText;
        private Rect scrollingBounds;
        private double scrollingWidth;

        internal CardFace()
        {
            frames = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) {
                Interval = TimeSpan.FromMilliseconds(1000.0 / 60)
            };
            frames.Tick += delegate { InvalidateVisual(); };
            Loaded += delegate { InvalidateVisual(); };
            Unloaded += delegate { StopScroll(); };
            IsVisibleChanged += delegate {
                if (IsVisible) InvalidateVisual();
                else StopScroll();
            };
        }

        private static SolidColorBrush Ink(string html, double opacity)
        {
            Color color = (Color)ColorConverter.ConvertFromString(html);
            color.A = (byte)Math.Round(255 * opacity);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        private static Pen Stroke(string color, double alpha, double width)
        {
            return new Pen(Ink(color, alpha), width);
        }
        private FormattedText Type(string text, FontFamily face, FontWeight weight, double size, Brush ink)
        {
            return new FormattedText(text, Chinese, FlowDirection.LeftToRight,
                new Typeface(face, FontStyles.Normal, weight, FontStretches.Normal),
                size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        private static StreamGeometry Shape(params Point[] points)
        {
            StreamGeometry path = new StreamGeometry();
            using (StreamGeometryContext ctx = path.Open())
            {
                ctx.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Length; ++i) ctx.LineTo(points[i], true, false);
            }
            path.Freeze();
            return path;
        }
        private static void Line(DrawingContext dc, Pen p, double x, double y, double xx, double yy)
        {
            dc.DrawLine(p, new Point(x, y), new Point(xx, yy));
        }

        private string SingleLineText()
        {
            string message = String.Join(" ", (State.Text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return message.Length == 0 ? "…" : message;
        }
        private FormattedText CompactText(Brush ink)
        {
            return Type(SingleLineText(), State.Theme == 1 ? Song : Sans, FontWeights.SemiBold, 14, ink);
        }
        internal double CompactWidth()
        {
            return Math.Ceiling(CompactText(Brushes.Black).WidthIncludingTrailingWhitespace + 36);
        }
        private void DrawCompact(DrawingContext dc, double w, double h, double alpha)
        {
            int theme = State.Theme;
            string fill = theme == 0 ? "#18272D" : theme == 1 ? "#FFF2D5" : "#E8E5FA";
            string ink = theme == 0 ? "#F6FBF8" : theme == 1 ? "#3F3028" : "#342F48";
            string accent = theme == 0 ? "#A4E1CD" : theme == 1 ? "#994F34" : "#756596";
            double radius = theme == 0 ? 7 : theme == 1 ? 3 : h / 2 - 1;
            dc.DrawRoundedRectangle(Ink(fill, alpha), Stroke(accent, .55, 1),
                new Rect(1, 1, w - 2, h - 2), radius, radius);
            dc.DrawEllipse(Ink(accent, 1), null, new Point(12, h / 2), 2.6, 2.6);
            DrawReminder(dc, CompactText(Ink(ink, 1)), new Rect(23, 0, Math.Max(1, w - 32), h));
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 8 || h < 8) { StopScroll(); return; }
            double alpha = State.Opacity / 100.0;
            if (State.TaskbarLeft) { DrawCompact(dc, w, h, alpha); return; }
            Rect body;
            FontFamily font = Sans;
            FontWeight weight = FontWeights.Medium;
            string textColor;
            double startSize;
            if (State.Theme == 1)
            {
                const double fold = 15;
                StreamGeometry paper = Shape(new Point(1, 1), new Point(w - fold, 1), new Point(w - 1, fold),
                    new Point(w - 1, h - 1), new Point(1, h - 1));
                dc.DrawGeometry(Ink("#FFF2D5", alpha), Stroke("#A28668", 0.72, 1), paper);
                dc.DrawGeometry(Ink("#C5A47D", Math.Min(1, alpha * .82)), null,
                    Shape(new Point(w - fold, 1), new Point(w - 1, fold), new Point(w - fold, fold)));
                Line(dc, Stroke("#A76751", .55, 1), 42.5, 1, 42.5, h - 1);
                Brush seal = Ink("#8A422B", 1);
                dc.DrawText(Type("待", Song, FontWeights.Bold, 14, seal), new Point(14, h / 2 - 20));
                dc.DrawText(Type("办", Song, FontWeights.Bold, 14, seal), new Point(14, h / 2 + 2));
                body = new Rect(57, 10, Math.Max(1, w - 74), Math.Max(1, h - 20));
                font = Song; weight = FontWeights.Bold; startSize = 23; textColor = "#3F3028";
            }
            else if (State.Theme == 2)
            {
                double radius = Math.Min(34, h / 2 - 1), cy = h / 2;
                dc.DrawRoundedRectangle(Ink("#E8E5FA", alpha), Stroke("#8D88B0", .80, 1),
                    new Rect(1, 1, w - 2, h - 2), radius, radius);
                dc.DrawEllipse(null, Stroke("#756596", .92, 1.5), new Point(24, cy), 7, 7);
                dc.DrawEllipse(Ink("#62527C", 1), null, new Point(24, cy), 2.4, 2.4);
                Line(dc, Stroke("#9082AA", .55, 1), 43, cy - 8, 43, cy + 8);
                body = new Rect(56, 6, Math.Max(1, w - 77), Math.Max(1, h - 12));
                startSize = 19; textColor = "#342F48";
            }
            else
            {
                dc.DrawRoundedRectangle(Ink("#18272D", alpha), Stroke("#BBD7D1", .36, 1),
                    new Rect(1, 1, w - 2, h - 2), 11, 11);
                Brush mint = Ink("#A4E1CD", 1);
                dc.DrawEllipse(mint, null, new Point(21, 19.5), 3, 3);
                dc.DrawText(Type("下一件事", Sans, FontWeights.Normal, 12, mint), new Point(32, 10));
                body = new Rect(17, 32, Math.Max(1, w - 34), Math.Max(1, h - 40));
                startSize = 21; weight = FontWeights.SemiBold; textColor = "#F6FBF8";
            }

            DrawReminder(dc, Type(SingleLineText(), font, weight, startSize, Ink(textColor, 1)), body);
            if (Unlocked) DrawHandles(dc, w, h);
        }
        private void StopScroll()
        {
            frames.Stop();
            scroll.Reset();
        }
        private void DrawReminder(DrawingContext dc, FormattedText task, Rect body)
        {
            double width = task.WidthIncludingTrailingWhitespace;
            bool overflow = width > body.Width;
            double offset = 0, period = width + 32;
            if (overflow)
            {
                if (IsLoaded && IsVisible)
                {
                    if (!scroll.IsRunning || scrollingText != State.Text || scrollingBounds != body || scrollingWidth != width)
                    {
                        scrollingText = State.Text;
                        scrollingBounds = body;
                        scrollingWidth = width;
                        scroll.Restart();
                    }
                    frames.Start();
                    offset = Math.Max(0, scroll.Elapsed.TotalSeconds - 0.9) * 40 % period;
                }
            }
            else StopScroll();
            double y = body.Top + (body.Height - task.Height) / 2;
            dc.PushClip(new RectangleGeometry(body));
            dc.DrawText(task, new Point(body.X + offset, y));
            if (overflow) dc.DrawText(task, new Point(body.X + offset - period, y));
            dc.Pop();
            ReportOverflow(overflow);
        }
        private void ReportOverflow(bool overflow)
        {
            if (Overflow != overflow)
            {
                Overflow = overflow;
                Dispatcher.BeginInvoke(new Action(delegate {
                    if (FitChanged != null) FitChanged(this, EventArgs.Empty);
                }));
            }
        }

        private static void DrawHandles(DrawingContext dc, double w, double h)
        {
            Pen edge = Stroke("#007E66", 1, 1.5);
            edge.DashStyle = DashStyles.Dash;
            dc.DrawRectangle(Ink("#FFFFFF", .008), edge, new Rect(3, 3, w - 6, h - 6));
            Pen border = Stroke("#005849", 1, 1.5);
            foreach (double x in new[] { 4.0, w - 4 })
                foreach (double y in new[] { 4.0, h - 4 })
                    dc.DrawRoundedRectangle(Brushes.White, border, new Rect(x - 3, y - 3, 6, 6), 1, 1);
        }
    }
}
