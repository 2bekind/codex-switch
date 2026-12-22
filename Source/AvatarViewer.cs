// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace CodexSwitch
{
    public sealed class AvatarViewer
    {
        readonly Window window;
        readonly FrameworkElement surface;
        readonly Grid overlay;
        readonly Grid glass;
        readonly FrostedBackdrop backdrop;
        readonly Canvas canvas;
        readonly Border photo;
        readonly ScaleTransform scale = new ScaleTransform();
        readonly TranslateTransform position = new TranslateTransform();
        FrameworkElement origin;
        IInputElement previousFocus;
        double originOpacity;
        double startX, startY, startScale;
        bool closing;
        int revision;
        public bool IsOpen { get { return overlay.Visibility == Visibility.Visible; } }

        public AvatarViewer(Window window)
        {
            this.window = window;
            var frame = (Border)window.FindName("WindowFrame");
            surface = (FrameworkElement)frame.Child;
            frame.Child = null;
            var host = new Grid();
            host.Children.Add(surface);
            frame.Child = host;
            backdrop = new FrostedBackdrop();
            glass = new Grid { IsHitTestVisible = false };
            glass.Children.Add(backdrop);

            canvas = new Canvas();
            photo = new Border { Background = Brushes.Black };
            RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
            var transform = new TransformGroup();
            transform.Children.Add(scale); transform.Children.Add(position);
            photo.RenderTransform = transform;
            photo.MouseLeftButtonDown += (s, e) => e.Handled = true;
            canvas.Children.Add(photo);
            overlay = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent, Focusable = true };
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            overlay.Children.Add(glass); overlay.Children.Add(canvas);
            overlay.PreviewMouseLeftButtonDown += (s, e) =>
            {
                var bounds = new RectangleGeometry(new Rect(photo.RenderSize), photo.CornerRadius.TopLeft, photo.CornerRadius.TopLeft);
                if (!bounds.FillContains(e.GetPosition(photo))) Close(false);
                e.Handled = true;
            };
            overlay.MouseLeftButtonDown += (s, e) => { Close(false); e.Handled = true; };
            overlay.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { Close(false); e.Handled = true; } };
            host.Children.Add(overlay);
            host.SizeChanged += (s, e) => overlay.Clip = new RectangleGeometry(new Rect(host.RenderSize), 30, 30);
            window.IsVisibleChanged += (s, e) => { if (!window.IsVisible) Close(true); };
            window.StateChanged += (s, e) => { if (window.WindowState == WindowState.Minimized) Close(true); };
            window.Closed += (s, e) => Close(true);
        }

        public void Open(FrameworkElement source, string path)
        {
            if (IsOpen || !source.IsVisible || !File.Exists(path)) return;
            BitmapSource image;
            try
            {
                using (var stream = File.OpenRead(path)) image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                image.Freeze();
            }
            catch (IOException) { return; }
            catch (NotSupportedException) { return; }
            catch (System.IO.FileFormatException) { return; }
            var location = source.TranslatePoint(new Point(), surface);
            var size = Math.Min(360, Math.Min(surface.ActualWidth - 96, surface.ActualHeight - 120));
            if (size <= 0) return;
            origin = source; originOpacity = source.Opacity; previousFocus = Keyboard.FocusedElement;
            startScale = source.ActualWidth / size;
            var left = (surface.ActualWidth - size) / 2;
            var top = (surface.ActualHeight - size) / 2;
            startX = location.X - left; startY = location.Y - top;
            origin.Opacity = 0;
            try
            {
                var dpi = PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice;
                var snapshot = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth * dpi.M11), (int)Math.Ceiling(surface.ActualHeight * dpi.M22), 96 * dpi.M11, 96 * dpi.M22, PixelFormats.Pbgra32);
                var drawing = new DrawingVisual();
                using (var context = drawing.RenderOpen())
                {
                    context.DrawRectangle(window.FindResource("Theme.Background") as Brush, null, new Rect(surface.RenderSize));
                }
                snapshot.Render(drawing); snapshot.Render(surface);
                snapshot.Freeze(); backdrop.Source = snapshot;
            }
            catch { Reset(); throw; }
            photo.Width = photo.Height = size;
            photo.CornerRadius = new CornerRadius(size * 19 / 58);
            photo.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            Canvas.SetLeft(photo, left); Canvas.SetTop(photo, top);
            bool motion = SystemParameters.ClientAreaAnimation;
            scale.ScaleX = scale.ScaleY = motion ? startScale : 1;
            position.X = motion ? startX : 0; position.Y = motion ? startY : 0;
            glass.Opacity = 0; photo.Opacity = motion ? 1 : 0;
            surface.IsHitTestVisible = false;
            overlay.Visibility = Visibility.Visible; overlay.Focus();
            closing = false; revision++;
            int duration = motion ? 280 : 120;
            Animate(glass, UIElement.OpacityProperty, 1, duration);
            Animate(photo, UIElement.OpacityProperty, 1, duration);
            if (motion)
            {
                Animate(scale, ScaleTransform.ScaleXProperty, 1, duration);
                Animate(scale, ScaleTransform.ScaleYProperty, 1, duration);
                Animate(position, TranslateTransform.XProperty, 0, duration);
                Animate(position, TranslateTransform.YProperty, 0, duration);
            }
        }

        public void Close(bool immediate)
        {
            if (!IsOpen) return;
            if (immediate) { Reset(); return; }
            if (closing) return;
            closing = true;
            int stamp = ++revision;
            bool motion = SystemParameters.ClientAreaAnimation && origin != null && origin.IsVisible;
            int duration = motion ? 200 : 100;
            Animate(glass, UIElement.OpacityProperty, 0, duration);
            if (motion)
            {
                Animate(scale, ScaleTransform.ScaleXProperty, startScale, duration);
                Animate(scale, ScaleTransform.ScaleYProperty, startScale, duration);
                Animate(position, TranslateTransform.XProperty, startX, duration);
                Animate(position, TranslateTransform.YProperty, startY, duration, () => { if (revision == stamp) Reset(); });
            }
            else Animate(photo, UIElement.OpacityProperty, 0, duration, () => { if (revision == stamp) Reset(); });
        }

        static void Animate(IAnimatable target, DependencyProperty property, double value, int milliseconds, Action done = null)
        {
            var animation = new DoubleAnimation(value, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (done != null) animation.Completed += (s, e) => done();
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        void Reset()
        {
            revision++;
            overlay.Visibility = Visibility.Collapsed;
            glass.BeginAnimation(UIElement.OpacityProperty, null);
            photo.BeginAnimation(UIElement.OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            position.BeginAnimation(TranslateTransform.XProperty, null); position.BeginAnimation(TranslateTransform.YProperty, null);
            backdrop.Source = null; photo.Background = Brushes.Black;
            surface.IsHitTestVisible = true;
            if (origin != null) origin.Opacity = originOpacity;
            origin = null; closing = false;
            var focus = previousFocus; previousFocus = null;
            if (window.IsVisible && focus != null) Keyboard.Focus(focus);
        }
    }
}
