using System;
using System.Drawing;
using System.Windows.Forms;

namespace NbtClassic.UI
{
    /// <summary>
    /// Holds the card of a page. When the page area is lower than the content needs, the content keeps
    /// the height it needs and scrolls (wheel, bar in the colours of the theme), instead of being squeezed
    /// until it disappears. With enough room there is no bar and the content fills the area.
    /// </summary>
    internal sealed class ScrollPane : Panel
    {
        private readonly Control _content;
        private readonly Func<int, int> _need;
        private readonly PaneBar _bar;
        private int _offset;
        private bool _placing;

        /// <param name="content">Control to show.</param>
        /// <param name="need">Height the content needs at a given width.</param>
        public ScrollPane(Control content, Func<int, int> need)
        {
            _content = content;
            _need = need;
            BackColor = Theme.Back;
            Margin = new Padding(0);
            content.Dock = DockStyle.None;
            _bar = new PaneBar(this) { Visible = false };
            Controls.Add(content);
            Controls.Add(_bar);
            HookFocus(content);
        }

        internal int ContentHeight { get; private set; }

        internal int Offset
        {
            get { return _offset; }
            set
            {
                int v = Math.Max(0, Math.Min(value, ContentHeight - ClientSize.Height));
                if (v != _offset)
                {
                    _offset = v;
                    _content.Top = -_offset;
                    _bar.Invalidate();
                    Update();
                }
            }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_placing || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }
            _placing = true;
            try
            {
                int width = ClientSize.Width;
                int need = _need(width);
                bool scroll = need > ClientSize.Height;
                if (scroll)
                {
                    width -= 14;
                    need = _need(width);
                }
                ContentHeight = Math.Max(need, ClientSize.Height);
                _offset = Math.Max(0, Math.Min(_offset, ContentHeight - ClientSize.Height));
                _content.Bounds = new Rectangle(0, -_offset, width, ContentHeight);
                _bar.Bounds = new Rectangle(ClientSize.Width - 10, 0, 10, ClientSize.Height);
                _bar.Visible = scroll;
                _bar.Invalidate();
            }
            finally
            {
                _placing = false;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_bar.Visible)
            {
                Offset -= Math.Sign(e.Delta) * 60;
                if (e is HandledMouseEventArgs h)
                {
                    h.Handled = true;
                }
                return;
            }
            base.OnMouseWheel(e);
        }

        /// <summary>A field reached with the Tab key is brought into view.</summary>
        private void HookFocus(Control c)
        {
            c.GotFocus += (s, e) =>
            {
                if (!_bar.Visible || MouseButtons != MouseButtons.None)
                {
                    return;
                }
                int top = _content.PointToClient(c.PointToScreen(Point.Empty)).Y;
                if (top < _offset)
                {
                    Offset = top - 10;
                }
                else if (top + Math.Min(c.Height, ClientSize.Height) > _offset + ClientSize.Height)
                {
                    Offset = top + Math.Min(c.Height, ClientSize.Height) - ClientSize.Height + 10;
                }
            };
            foreach (Control k in c.Controls)
            {
                HookFocus(k);
            }
        }

        private sealed class PaneBar : Control
        {
            private readonly ScrollPane _pane;
            private int _grab = -1;

            public PaneBar(ScrollPane pane)
            {
                _pane = pane;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = Theme.Back;
            }

            private Rectangle Thumb()
            {
                int total = Math.Max(1, _pane.ContentHeight);
                int h = Math.Max(30, (int)((long)Height * Height / total));
                int room = Math.Max(1, total - Height);
                return new Rectangle(2, (int)((long)(Height - h) * _pane.Offset / room), Width - 4, h);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Back);
                using var b = new SolidBrush(_grab >= 0 ? Theme.Accent : Theme.Dim);
                e.Graphics.FillRectangle(b, Thumb());
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                Rectangle t = Thumb();
                _grab = t.Contains(e.Location) ? e.Y - t.Y : t.Height / 2;
                MoveTo(e.Y);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (_grab >= 0)
                {
                    MoveTo(e.Y);
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                _grab = -1;
                Invalidate();
            }

            private void MoveTo(int y)
            {
                int track = Math.Max(1, Height - Thumb().Height);
                _pane.Offset = (int)((long)(y - _grab) * (_pane.ContentHeight - Height) / track);
                Invalidate();
            }
        }
    }
}
