// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CodexSwitch
{
    public sealed class SmoothScroll
    {
        readonly ScrollViewer viewer;
        double position, target, requested;
        TimeSpan lastFrame;
        bool running;
#if DIAGNOSTICS
        public bool? MotionOverride;
#endif
        public bool IsAnimating { get { return running; } }
        public double Target { get { return target; } }
        bool Motion
        {
            get
            {
#if DIAGNOSTICS
                if (MotionOverride.HasValue) return MotionOverride.Value;
#endif
                return SystemParameters.ClientAreaAnimation;
            }
        }
        public SmoothScroll(Window window, ScrollViewer viewer)
        {
            this.viewer = viewer;
            viewer.PreviewMouseWheel += Wheel;
            viewer.PreviewKeyDown += Key;
            viewer.ScrollChanged += Changed;
            window.IsVisibleChanged += (s, e) => { if (!window.IsVisible) Stop(); };
            window.StateChanged += (s, e) => { if (window.WindowState == WindowState.Minimized) Stop(); };
            window.Closed += (s, e) => { Stop(); viewer.PreviewMouseWheel -= Wheel; viewer.PreviewKeyDown -= Key; viewer.ScrollChanged -= Changed; };
        }
        double Clamp(double value) { return Math.Max(0, Math.Min(viewer.ScrollableHeight, value)); }
        void Wheel(object sender, MouseWheelEventArgs e)
        {
            if (viewer.ScrollableHeight <= 0 || SystemParameters.WheelScrollLines == 0) return;
            double step = SystemParameters.WheelScrollLines < 0 ? viewer.ViewportHeight * .9 : SystemParameters.WheelScrollLines * 32;
            ScrollBy(-e.Delta * step / 120.0);
            e.Handled = true;
        }
        void Key(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None || viewer.ScrollableHeight <= 0) return;
            if (e.Key == System.Windows.Input.Key.PageDown) ScrollBy(viewer.ViewportHeight * .85);
            else if (e.Key == System.Windows.Input.Key.PageUp) ScrollBy(-viewer.ViewportHeight * .85);
            else if (e.Key == System.Windows.Input.Key.Home) ScrollBy(-viewer.ScrollableHeight);
            else if (e.Key == System.Windows.Input.Key.End) ScrollBy(viewer.ScrollableHeight);
            else return;
            e.Handled = true;
        }
        public void ScrollBy(double distance)
        {
            if (Double.IsNaN(distance) || Double.IsInfinity(distance)) return;
            if (!running) position = target = viewer.VerticalOffset;
            target = Clamp(target + distance);
            if (!Motion) { viewer.ScrollToVerticalOffset(target); return; }
            if (running || Math.Abs(target - position) < .1) return;
            requested = position;
            running = true; lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += Frame;
        }
        void Changed(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource != viewer) return;
            target = Clamp(target);
            if (!running) position = target = viewer.VerticalOffset;
            else if (e.VerticalChange != 0 && Math.Abs(viewer.VerticalOffset - requested) > 1.1) Stop();
        }
        void Frame(object sender, EventArgs args)
        {
            var frame = (RenderingEventArgs)args;
            if (frame.RenderingTime == lastFrame) return;
            double delta = lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Min(.05, (frame.RenderingTime - lastFrame).TotalSeconds);
            lastFrame = frame.RenderingTime;
            target = Clamp(target);
            position += (target - position) * (1 - Math.Exp(-delta / .065));
            if (!Motion || Math.Abs(target - position) < .15)
            {
                requested = position = target;
                viewer.ScrollToVerticalOffset(target);
                Stop(false);
                return;
            }
            requested = position;
            viewer.ScrollToVerticalOffset(position);
        }
        void Stop(bool reset = true)
        {
            CompositionTarget.Rendering -= Frame;
            running = false; lastFrame = TimeSpan.Zero;
            if (reset) position = target = viewer.VerticalOffset;
        }
    }
}
