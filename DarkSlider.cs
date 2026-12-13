using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameFilterStudio
{
    /// <summary>
    /// Apple iOS 26 Liquid Glass Slider (translucent frosted track + luminous white/sapphire active bar + glowing crystal droplet thumb).
    /// Supports click-to-jump, 60fps smooth dragging, mouse wheel nudge, and double-click to reset.
    /// </summary>
    public class DarkSlider : Control
    {
        private double _min = 0.0;
        private double _max = 100.0;
        private double _value = 50.0;
        private double _defaultValue = 50.0;
        private bool _dragging = false;
        private bool _hovered = false;

        public event EventHandler ValueChanged;

        public double Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        public double Maximum { get { return _max; } set { _max = value; Invalidate(); } }
        public double DefaultValue { get { return _defaultValue; } set { _defaultValue = value; Invalidate(); } }

        public double Value
        {
            get { return _value; }
            set
            {
                double clamped = Math.Max(_min, Math.Min(_max, value));
                if (Math.Abs(clamped - _value) > 1e-6)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        public DarkSlider()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.BackColor = LiquidTheme.BgCard;
            this.Cursor = Cursors.Hand;
            this.Height = 26;
        }

        private bool IsBipolar
        {
            get { return _defaultValue > _min + 1e-6 && _defaultValue < _max - 1e-6; }
        }

        private double ValueToRatio(double val)
        {
            double clamped = Math.Max(_min, Math.Min(_max, val));
            if (IsBipolar)
            {
                if (clamped <= _defaultValue)
                    return 0.5 * (clamped - _min) / Math.Max(1e-6, _defaultValue - _min);
                return 0.5 + 0.5 * (clamped - _defaultValue) / Math.Max(1e-6, _max - _defaultValue);
            }
            return (clamped - _min) / Math.Max(1e-6, _max - _min);
        }

        private double RatioToValue(double ratio)
        {
            if (ratio < 0.0) ratio = 0.0;
            if (ratio > 1.0) ratio = 1.0;
            if (IsBipolar)
            {
                if (Math.Abs(ratio - 0.5) < 0.008) return _defaultValue; // Crisp magnetic center snap
                if (ratio <= 0.5)
                    return _min + (ratio / 0.5) * (_defaultValue - _min);
                return _defaultValue + ((ratio - 0.5) / 0.5) * (_max - _defaultValue);
            }
            return _min + (_max - _min) * ratio;
        }

        private void SetValueFromMouseX(int mouseX)
        {
            int pad = 10;
            int trackW = Math.Max(1, this.Width - pad * 2);
            double ratio = (double)(mouseX - pad) / trackW;
            if (ratio < 0.0) ratio = 0.0;
            if (ratio > 1.0) ratio = 1.0;

            double newVal = RatioToValue(ratio);
            if (Math.Abs(newVal - _value) > 1e-6)
            {
                _value = newVal;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (e.Clicks == 2)
                {
                    _value = Math.Max(_min, Math.Min(_max, _defaultValue));
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                    return;
                }
                _dragging = true;
                this.Capture = true;
                SetValueFromMouseX(e.X);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) SetValueFromMouseX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; this.Capture = false; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            double step = (_max - _min) * 0.02;
            double newVal = Math.Max(_min, Math.Min(_max, _value + (e.Delta > 0 ? step : -step)));
            if (Math.Abs(newVal - _value) > 1e-6)
            {
                _value = newVal;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int pad = 10;
            int trackW = Math.Max(1, this.Width - pad * 2);
            int cy = this.Height / 2;
            float trackH = 6f;

            double valRatio = ValueToRatio(_value);
            double defRatio = IsBipolar ? 0.5 : 0.0;

            float valX = pad + (float)(valRatio * trackW);
            float defX = pad + (float)(defRatio * trackW);

            using (GraphicsPath bgPath = LiquidTheme.RoundedRect(pad, cy - trackH / 2f, trackW, trackH, 3f))
            using (SolidBrush bgBrush = new SolidBrush(LiquidTheme.TrackBg))
                g.FillPath(bgBrush, bgPath);

            float fillStart = IsBipolar ? Math.Min(defX, valX) : pad;
            float fillWidth = IsBipolar ? Math.Abs(valX - defX) : (valX - pad);
            if (fillWidth > 1.0f)
            {
                using (GraphicsPath fillPath = LiquidTheme.RoundedRect(fillStart, cy - trackH / 2f, fillWidth, trackH, 3f))
                using (SolidBrush fillBrush = new SolidBrush(LiquidTheme.TrackActive))
                    g.FillPath(fillBrush, fillPath);
            }

            if (IsBipolar)
            {
                using (Pen notch = new Pen(LiquidTheme.TextSecondary, 1.3f))
                    g.DrawLine(notch, defX, cy - 5.5f, defX, cy + 5.5f);
            }

            float r = (_dragging || _hovered) ? 8.2f : 7.0f;
            using (SolidBrush tb = new SolidBrush(LiquidTheme.ThumbBg))
                g.FillEllipse(tb, valX - r, cy - r, r * 2f, r * 2f);
            using (Pen tp = new Pen(LiquidTheme.ThumbBorder, 1.75f))
                g.DrawEllipse(tp, valX - r, cy - r, r * 2f, r * 2f);

            if (_dragging)
            {
                float ir = 2.4f;
                using (SolidBrush dot = new SolidBrush(LiquidTheme.ThumbBorder))
                    g.FillEllipse(dot, valX - ir, cy - ir, ir * 2f, ir * 2f);
            }
        }
    }
}
