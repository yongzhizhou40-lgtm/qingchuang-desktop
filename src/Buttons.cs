using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace QingChuang
{
    // Native WPF controls provide keyboard focus, tooltips, and automation for each visible action.
    sealed partial class Board
    {
        readonly Dictionary<string, Button> controls = new Dictionary<string, Button>();
        static readonly ControlTemplate clearTemplate = PlainButton();
        bool scheduled;
        Button held;
        Point pressPoint;
        static ControlTemplate PlainButton()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            return new ControlTemplate(typeof(Button))
            {
                VisualTree = border
            };
        }

        public Button ButtonFor(string id)
        {
            Button b;
            return controls.TryGetValue(id, out b) ? b : null;
        }

        void FocusButton(string id)
        {
            var el = ButtonFor(id);
            if (el != null)
                el.Focus();
        }

        void QueueButtons()
        {
            if (scheduled || !IsLoaded)
                return;
            scheduled = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncButtons));
        }

        void SyncButtons()
        {
            scheduled = false;
            if (!IsLoaded)
                return;
            var ids = new HashSet<string>(Hits.Select(t => t.Id));
            foreach (string k in controls.Keys.Where(k => !ids.Contains(k)).ToArray())
            {
                Children.Remove(controls[k]);
                controls.Remove(k);
            }

            int tab = 0;
            foreach (var h in Hits)
            {
                var id = h.Id;
                Button ctrl;
                if (!controls.TryGetValue(id, out ctrl))
                {
                    ctrl = new Button
                    {
                        Template = clearTemplate,
                        Cursor = Cursors.Hand,
                        Focusable = true,
                        FocusVisualStyle = null,
                        IsTabStop = true
                    };
                    controls.Add(id, ctrl);
                    Children.Add(ctrl);
                    bool face = id.StartsWith("face-") && WorkItem.ValidId(id.Substring(5));
                    ToolTipService.SetInitialShowDelay(ctrl, face ? 130 : 560);
                    ToolTipService.SetShowDuration(ctrl, face || id == "work-status" ? 30000 : 4500);
                    if (face)
                        ctrl.PreviewMouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
                        {
                            FaceDown(id, e.ClickCount, e.Timestamp);
                        };
                    ctrl.Click += delegate
                    {
                        held = null;
                        var hit = Find(id);
                        if (hit == null)
                            return;
                        hover = focusId = "";
                        if (face)
                            FaceClick(id);
                        else
                            hit.Click();
                        InvalidateVisual();
                    };
                    ctrl.GotKeyboardFocus += delegate
                    {
                        focusId = id;
                        InvalidateVisual();
                    };
                    ctrl.LostKeyboardFocus += delegate
                    {
                        if (focusId == id)
                        {
                            focusId = "";
                            InvalidateVisual();
                        }
                    };
                    ctrl.PreviewMouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
                    {
                        var loc = e.GetPosition(this);
                        if (loc.Y < Pad + 50 || Current == Page.Home)
                        {
                            held = (Button)sender;
                            pressPoint = loc;
                        }
                    };
                    ctrl.PreviewMouseLeftButtonUp += delegate
                    {
                        held = null;
                    };
                    ctrl.LostMouseCapture += delegate
                    {
                        held = null;
                    };
                    ctrl.PreviewMouseMove += delegate (object sender, MouseEventArgs e)
                    {
                        if (held == sender && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - pressPoint).Length > 4)
                        {
                            var parent = held;
                            held = null;
                            ResetFacePress();
                            parent.ReleaseMouseCapture();
                            ResetMouse();
                            Host.MoveByMouse();
                            e.Handled = true;
                        }
                    };
                }

                if (ctrl.TabIndex != tab)
                    ctrl.TabIndex = tab;
                tab++;
                if (ctrl.ToolTip as string != h.Hint)
                {
                    ctrl.ToolTip = h.Hint;
                    AutomationProperties.SetName(ctrl, h.Hint ?? id);
                }

                if (ctrl.Width != h.R.Width)
                    ctrl.Width = h.R.Width;
                if (ctrl.Height != h.R.Height)
                    ctrl.Height = h.R.Height;
                double left = h.R.Left + Pad, top = h.R.Top + Pad;
                if (Canvas.GetLeft(ctrl) != left)
                    Canvas.SetLeft(ctrl, left);
                if (Canvas.GetTop(ctrl) != top)
                    Canvas.SetTop(ctrl, top);
            }
        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            Loaded += delegate
            {
                InvalidateVisual();
                QueueButtons();
            };
        }
    }
}
