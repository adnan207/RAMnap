using System.Drawing.Text;
using System.Drawing.Drawing2D;
using Ramnap.Native;

namespace Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

internal sealed class HeroPanel : Panel
    {
        public string Title = "RAM Terpakai";
        public string Detail = "Memuat data\u2026";
        public int Threshold = 90;
        public int CountAktif, CountSleep, CountDiam;

        private int _percent;
        private double _displayPercent;
        private double _fromPercent;
        private long _animStart;
        private bool _firstFrame = true;
        private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 33 };
        private readonly bool _reducedMotion = !NativeMethods.ClientAreaAnimationEnabled();

        public int Percent
        {
            get => _percent;
            set
            {
                _percent = Math.Clamp(value, 0, 100);
                if (_firstFrame || _reducedMotion) { _firstFrame = false; _displayPercent = _percent; return; }
                if (Math.Abs(_displayPercent - _percent) < 0.01) { _displayPercent = _percent; return; }
                _fromPercent = _displayPercent;
                _animStart = Environment.TickCount64;
                _animTimer.Start();
            }
        }
        public Action? RefreshClicked;

        private static readonly Font TitleFont = new("Segoe UI", 19f, FontStyle.Bold);
        private static readonly Font DetailFont = new("Segoe UI", 9.5f);
        private static readonly Font ValueFont = new("Segoe UI", 16f, FontStyle.Bold);
        private static readonly Font CaptionFont = new("Segoe UI", 8.5f);
        private static readonly Font RefreshFont = new("Segoe UI", 16f, FontStyle.Bold);
        private Rectangle _refreshRect;

        public HeroPanel()
        {
            DoubleBuffered = true;
            TabStop = true;
            AccessibleName = "RAM terpakai. Tekan Enter untuk memperbarui.";
            _animTimer.Tick += (_, _) =>
            {
                double t = Math.Clamp((Environment.TickCount64 - _animStart) / 300.0, 0, 1);
                if (t < 1)
                {
                    double eased = 1 - Math.Pow(1 - t, 3);
                    _displayPercent = _fromPercent + (_percent - _fromPercent) * eased;
                }
                else _displayPercent = _percent;
                Invalidate();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!_reducedMotion && Visible) _animTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_reducedMotion) return;
            if (Visible) _animTimer.Start(); else _animTimer.Stop();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
            base.OnHandleDestroyed(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 32 && Height > 32)
            {
                using var path = RoundedRectPath(new Rectangle(0, 0, Width, Height), 16);
                Region = new Region(path);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color baseColor = Color.FromArgb(24, 24, 24);
            float frac = Math.Clamp((float)(_displayPercent / 100.0), 0f, 1f);
            bool over = _displayPercent >= Threshold;
            Color wash = over ? Color.FromArgb(52, 40, 16) : Color.FromArgb(26, 58, 62);
            Color washMid = over ? Color.FromArgb(38, 30, 12) : Color.FromArgb(20, 44, 48);
            using (var brush = new LinearGradientBrush(ClientRectangle, wash, baseColor, LinearGradientMode.Horizontal)
            {
                InterpolationColors = new ColorBlend
                {
                    Positions = [0f, Math.Max(0.01f, frac * 0.85f), Math.Max(0.02f, frac), 1f],
                    Colors = [wash, washMid, baseColor, baseColor]
                }
            })
                g.FillRectangle(brush, ClientRectangle);
            int edgeX = (int)Math.Round(Width * frac);
            if (edgeX >= 2 && edgeX < Width)
            {
                Color edge = over ? Accent : Color.FromArgb(110, 170, 170);
                using var pen = new Pen(edge, 2f);
                g.DrawLine(pen, edgeX - 1, 0, edgeX - 1, Height);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_refreshRect.Contains(e.Location)) RefreshClicked?.Invoke();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = _refreshRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                RefreshClicked?.Invoke();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            int w = Width, h = Height;
            if (w < 200 || h < 60) return;

            using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var leftFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            int gap = 10, refreshS = 48, statW = 90, statH = 56;
            int statsTotalW = statW * 3 + gap * 3 + refreshS;
            int statsX = w - statsTotalW - 16;
            int leftBlockW = Math.Max(180, statsX - 36);
            int statY = (h - statH) / 2;
            var captions = new[] { "Aktif", "Deep-sleep", "Diam" };
            var values = new[] { CountAktif.ToString(), CountSleep.ToString(), CountDiam.ToString() };
            for (int i = 0; i < 3; i++)
            {
                int x = statsX + i * (statW + gap);
                if (i > 0)
                {
                    using var pen = new Pen(Color.FromArgb(64, 64, 64));
                    g.DrawLine(pen, x - gap / 2, statY + 6, x - gap / 2, statY + statH - 6);
                }
                var r = new Rectangle(x, statY, statW, statH);
                using (var brush = new SolidBrush(Ink))
                    g.DrawString(values[i], ValueFont, brush, new RectangleF(r.X, r.Y + 2, r.Width, 28), centerFmt);
                using (var brush = new SolidBrush(Muted))
                    g.DrawString(captions[i], CaptionFont, brush, new RectangleF(r.X, r.Y + 32, r.Width, 18), centerFmt);
            }
            _refreshRect = new Rectangle(statsX + 3 * statW + 3 * gap, statY + (statH - refreshS) / 2, refreshS, refreshS);
            using (var path = RoundedRectPath(_refreshRect, 8))
            {
                using (var brush = new SolidBrush(Color.FromArgb(48, 52, 54)))
                    g.FillPath(brush, path);
                if (Focused)
                {
                    using var pen = new Pen(Ink, 2f);
                    g.DrawPath(pen, path);
                }
            }
            using (var brush = new SolidBrush(Ink))
                g.DrawString("\u21BB", RefreshFont, brush, _refreshRect, centerFmt);

            int titleX = 16;
            string title = $"{(int)Math.Round(_displayPercent)}% {Title}";
            using (var brush = new SolidBrush(Ink))
                g.DrawString(title, TitleFont, brush, new RectangleF(titleX, 7, leftBlockW, 37), leftFmt);
            using (var brush = new SolidBrush(Muted))
                g.DrawString(Detail, DetailFont, brush, new RectangleF(titleX + 1, 45, leftBlockW, 22), leftFmt);

            int barX = titleX, barY = h - 27, barW = Math.Max(80, leftBlockW), barH = 19;
            int barCY = barY + barH / 2;
            var trackRect = new Rectangle(barX, barY, barW, barH);
            bool overBar = _displayPercent >= Threshold;
            Color gradLeft = overBar ? Color.FromArgb(120, 92, 40) : Color.FromArgb(30, 110, 124);
            Color gradRight = Color.FromArgb(176, 128, 62);
            int fillW = (int)Math.Round(barW * _displayPercent / 100.0);
            using (var trackPath = RoundedRectPath(trackRect, barH / 2))
            {
                using (var brush = new SolidBrush(Color.FromArgb(32, 36, 38)))
                    g.FillPath(brush, trackPath);
                using var clip = RoundedRectPath(trackRect, barH / 2);
                var state = g.Save();
                g.SetClip(clip);
                using (var grad = new LinearGradientBrush(trackRect, gradLeft, gradRight, LinearGradientMode.Horizontal))
                {
                    grad.InterpolationColors = new ColorBlend
                    {
                        Positions = [0f, 0.7f, 1f],
                        Colors = [gradLeft, gradLeft, gradRight]
                    };
                    g.FillRectangle(grad, new Rectangle(barX, barY, Math.Min(fillW, barW), barH));
                    using var dim = new SolidBrush(Color.FromArgb(120, 30, 32, 34));
                    g.FillRectangle(dim, new Rectangle(barX + Math.Min(fillW, barW), barY, barW, barH));
                }
                if (!_reducedMotion)
                {
                    double phase = Environment.TickCount64 / 1000.0 * (Math.PI * 2 / 6.0);
                    float wavelength = Math.Max(90f, barW / 2.5f);
                    var wavePts = new List<PointF>();
                    for (int x = 0; x <= barW; x += 6)
                    {
                        float y = barCY + (float)Math.Sin(x / wavelength * Math.PI * 2 + phase) * 4.5f;
                        wavePts.Add(new PointF(barX + x, y));
                    }
                    using var wavePath = new GraphicsPath();
                    wavePath.AddLines([.. wavePts]);
                    using (var dimPen = new Pen(Color.FromArgb(60, 170, 200, 205), 1.5f))
                        g.DrawPath(dimPen, wavePath);
                    var fillState = g.Save();
                    g.SetClip(new Rectangle(barX, barY, Math.Min(fillW, barW), barH));
                    using (var glowPen = new Pen(Color.FromArgb(70, 170, 235, 240), 4f))
                        g.DrawPath(glowPen, wavePath);
                    using (var wavePen = new Pen(Color.FromArgb(200, 215, 250, 252), 1.8f))
                        g.DrawPath(wavePen, wavePath);
                    g.Restore(fillState);
                }
                g.Restore(state);
                using (var border = new Pen(Color.FromArgb(78, 84, 86), 1f))
                    g.DrawPath(border, trackPath);
            }
            int tickX = barX + (int)Math.Round(barW * Math.Clamp(Threshold, 0, 100) / 100.0);
            using (var pen = new Pen(Ink, 2f))
                g.DrawLine(pen, tickX, barY - 3, tickX, barY + barH + 3);

            if (fillW > 6)
            {
                int badgeR = 15;
                int badgeX = Math.Clamp(barX + fillW, barX + badgeR, barX + barW - badgeR);
                double secs = Environment.TickCount64 / 1000.0;
                double pulse = _reducedMotion ? 0 : 0.5 + 0.5 * Math.Sin(secs * Math.PI * 2 / 5.0);
                Color glowColor = overBar ? Accent : Color.FromArgb(110, 220, 230);
                for (int i = 3; i >= 1; i--)
                {
                    int gr = badgeR + 3 + i * 3 + (int)Math.Round(pulse * 2);
                    using var gb = new SolidBrush(Color.FromArgb(10 + i * 6, glowColor));
                    g.FillEllipse(gb, badgeX - gr, barCY - gr, gr * 2, gr * 2);
                }
                var badgeRect = new Rectangle(badgeX - badgeR, barCY - badgeR, badgeR * 2, badgeR * 2);
                using (var bb = new SolidBrush(Color.FromArgb(16, 38, 44)))
                    g.FillEllipse(bb, badgeRect);
                using (var bp = new Pen(glowColor, 2.5f))
                    g.DrawEllipse(bp, badgeRect);
                using var tf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                using var tb = new SolidBrush(Ink);
                using var badgeFont = new Font("Segoe UI", 8f, FontStyle.Bold);
                var textRect = new Rectangle(badgeX - 22, badgeRect.Y, 44, badgeRect.Height);
                g.DrawString($"{(int)Math.Round(_displayPercent)}%", badgeFont, tb, textRect, tf);
            }
        }

    }
