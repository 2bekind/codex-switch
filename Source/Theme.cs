// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace CodexSwitch
{
    public static class Theme
    {
        static readonly Dictionary<Window, Session> sessions = new Dictionary<Window, Session>();
#if DIAGNOSTICS
        public static bool? MotionOverride;
#endif
        static bool MotionEnabled
        {
            get
            {
#if DIAGNOSTICS
                if (MotionOverride.HasValue) return MotionOverride.Value;
#endif
                return SystemParameters.ClientAreaAnimation;
            }
        }
        static readonly Dictionary<string, string[]> colors = new Dictionary<string, string[]> {
            { "Background", new[] { "#000000", "#FFFFFF" } },
            { "Text", new[] { "#F5F5F6", "#171719" } },
            { "TitleText", new[] { "#D2D3D8", "#38383D" } },
            { "Muted", new[] { "#A7A9B0", "#5F5F65" } },
            { "Secondary", new[] { "#C4C4C4", "#505056" } },
            { "Subtle", new[] { "#929292", "#626268" } },
            { "Placeholder", new[] { "#999999", "#616167" } },
            { "Icon", new[] { "#A9ABB2", "#56565E" } },
            { "Card", new[] { "#0B0B0B", "#F3F3F5" } },
            { "CardActive", new[] { "#141414", "#E9E9ED" } },
            { "Button", new[] { "#FFFFFF", "#171719" } },
            { "ButtonText", new[] { "#000000", "#FFFFFF" } },
            { "Badge", new[] { "#1B1B1B", "#DFDFE5" } },
            { "Plus", new[] { "#78BFFF", "#075A9F" } },
            { "Pro", new[] { "#EBC56B", "#775000" } },
            { "Free", new[] { "#FFFFFF", "#38383D" } },
            { "BadgeCheck", new[] { "#0D1117", "#FFFFFF" } },
            { "MeterTrack", new[] { "#686868", "#808088" } },
            { "MeterFill", new[] { "#FFFFFF", "#171719" } },
            { "Dialog", new[] { "#0D0D0D", "#FFFFFF" } },
            { "Scrim", new[] { "#D9000000", "#66000000" } },
            { "Field", new[] { "#171717", "#EFEFF2" } },
            { "FieldFocus", new[] { "#202020", "#E4E4E9" } },
            { "Selection", new[] { "#484848", "#B9D9FA" } },
            { "Stroke", new[] { "#42454D", "#B8B8C0" } },
            { "Tooltip", new[] { "#181818", "#FFFFFF" } },
            { "Menu", new[] { "#111111", "#F7F7F9" } },
            { "MenuHover", new[] { "#292929", "#E3E3E8" } },
            { "Focus", new[] { "#78BFFF", "#075A9F" } },
            { "Status", new[] { "#060606", "#F3F3F5" } },
            { "Error", new[] { "#F3B3AC", "#A02318" } },
            { "Glass", new[] { "#73121216", "#66FFFFFF" } }
        };
        static string SettingsPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch", "theme.txt"); } }
        public static void Attach(Window window)
        {
            var session = new Session(window);
            sessions.Add(window, session);
            session.Initialize();
        }
        public static bool IsLight(Window window) { return sessions[window].Light; }
        public static bool IsAnimating(Window window) { return sessions[window].Animating; }
        public static void Toggle(Window window, bool save = true) { sessions[window].Set(!sessions[window].Light, save, true); }
        public static void Set(Window window, bool light, bool save = true, bool animate = true) { sessions[window].Set(light, save, animate); }
        public static void Complete(Window window) { sessions[window].Finish(); }
        public static string Color(string key, bool light) { return colors[key][light ? 1 : 0]; }

        sealed class Session
        {
            readonly Window window;
            readonly Grid host;
            readonly Image cover;
            readonly Button button;
            int revision;
            public bool Light { get; private set; }
            public bool Animating { get { return cover.Source != null; } }
            [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x, int y, int right, int bottom, int dx, int dy);
            [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr region);
            [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
            void RoundWindow()
            {
                var source = PresentationSource.FromVisual(window) as HwndSource;
                if (source == null || source.CompositionTarget == null || window.WindowState == WindowState.Minimized) return;
                var scale = source.CompositionTarget.TransformToDevice;
                int w = (int)Math.Round(window.ActualWidth * scale.M11);
                int h = (int)Math.Round(window.ActualHeight * scale.M22);
                if (w <= 0 || h <= 0) return;
                // Clip the native surface too, including the compositor background outside the WPF frame.
                var region = CreateRoundRectRgn(0, 0, w + 1, h + 1, (int)Math.Round(60 * scale.M11), (int)Math.Round(60 * scale.M22));
                if (region != IntPtr.Zero && SetWindowRgn(source.Handle, region, true) == 0) DeleteObject(region);
            }
            public Session(Window window)
            {
                this.window = window;
                var frame = (Border)window.FindName("WindowFrame");
                frame.CornerRadius = new CornerRadius(30);
                var content = (UIElement)window.Content;
                window.Content = null;
                host = new Grid { Background = Brushes.Transparent }; host.Children.Add(content);
                cover = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, Focusable = false };
                RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality);
                host.Children.Add(cover); window.Content = host;
                Rect lastBounds = Rect.Empty;
                Action mask = () =>
                {
                    if (host.ActualWidth <= 0 || host.ActualHeight <= 0 || frame.ActualWidth <= 0 || frame.ActualHeight <= 0) return;
                    var bounds = new Rect(frame.TranslatePoint(new Point(), host), frame.RenderSize);
                    if (bounds == lastBounds) return;
                    lastBounds = bounds;
                    var clip = new RectangleGeometry(bounds, 30, 30);
                    clip.Freeze(); host.Clip = clip; host.OpacityMask = null;
                };
                frame.SizeChanged += (s, e) => mask();
                host.SizeChanged += (s, e) => mask();
                host.LayoutUpdated += (s, e) => mask();
                window.Loaded += (s, e) => RoundWindow();
                window.SizeChanged += (s, e) => RoundWindow();
                window.StateChanged += (s, e) => RoundWindow();
                window.DpiChanged += (s, e) => window.Dispatcher.BeginInvoke(new Action(RoundWindow));
                button = (Button)window.FindName("ThemeToggle");
                button.Click += (s, e) => Toggle(window);
                Language.Changed += LanguageChanged;
                SystemParameters.StaticPropertyChanged += SystemChanged;
                window.IsVisibleChanged += (s, e) => { if (!window.IsVisible) Finish(); };
                window.StateChanged += (s, e) => { if (window.WindowState == WindowState.Minimized) Finish(); };
                window.Closed += (s, e) => { Finish(); Language.Changed -= LanguageChanged; SystemParameters.StaticPropertyChanged -= SystemChanged; sessions.Remove(window); };
            }
            public void Initialize()
            {
                try { Light = LocalFiles.ReadText(SettingsPath).Trim() == "light"; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Apply();
            }
            void LanguageChanged(object sender, EventArgs args) { Finish(); Labels(); }
            void SystemChanged(object sender, PropertyChangedEventArgs args)
            {
                if (args.PropertyName == "HighContrast" || args.PropertyName == "ClientAreaAnimation")
                    window.Dispatcher.BeginInvoke(new Action(() => { Finish(); Apply(); }));
            }
            void Labels()
            {
                ((CoolIcon)window.FindName("ThemeIcon")).Kind = Light ? "Sun" : "Moon";
                var action = Language.Text(Light ? "Включить тёмную тему" : "Включить светлую тему");
                button.ToolTip = action;
                AutomationProperties.SetName(button, action);
                AutomationProperties.SetHelpText(button, Language.Text(Light ? "Светлая тема" : "Тёмная тема"));
            }
            void Apply()
            {
                var menu = window.FindResource("TrayMenu") as ContextMenu;
                foreach (var pair in colors)
                {
                    var color = (System.Windows.Media.Color)ColorConverter.ConvertFromString(pair.Value[Light ? 1 : 0]);
                    if (SystemParameters.HighContrast)
                    {
                        switch (pair.Key)
                        {
                            case "Button": case "MeterFill": case "Focus": color = SystemColors.HighlightColor; break;
                            case "ButtonText": color = SystemColors.HighlightTextColor; break;
                            case "BadgeCheck": color = SystemColors.WindowColor; break;
                            case "Background": case "Card": case "CardActive": case "Dialog": case "Status": case "Menu": case "Tooltip": case "Field": case "FieldFocus": case "Badge": color = SystemColors.WindowColor; break;
                            case "Scrim": case "Glass": break;
                            default: color = SystemColors.WindowTextColor; break;
                        }
                    }
                    var brush = new SolidColorBrush(color); brush.Freeze();
                    window.Resources["Theme." + pair.Key] = brush;
                    if (menu != null) menu.Resources["Theme." + pair.Key] = brush;
                }
                Labels();
                Repaint(host);
            }
            static void Repaint(DependencyObject item)
            {
                var element = item as UIElement; if (element != null) element.InvalidateVisual();
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++) Repaint(VisualTreeHelper.GetChild(item, i));
            }
            BitmapSource Capture()
            {
                var dpi = VisualTreeHelper.GetDpi(host);
                var snapshot = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(host.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                var background = new DrawingVisual();
                using (var context = background.RenderOpen()) context.DrawRectangle(window.FindResource("Theme.Background") as Brush, null, new Rect(host.RenderSize));
                snapshot.Render(background);
                var clip = host.Clip;
                var mask = host.OpacityMask;
                try { host.Clip = null; host.OpacityMask = null; snapshot.Render(host); }
                finally { host.Clip = clip; host.OpacityMask = mask; }
                snapshot.Freeze();
                return snapshot;
            }
            public void Set(bool light, bool save, bool animate)
            {
                if (animate && Animating) return;
                if (light == Light) return;
                Localizer.Complete(window);
                if (save) LocalFiles.SaveSetting(SettingsPath, light ? "light" : "dark");
                window.UpdateLayout();
                var snapshot = animate && window.IsVisible && host.ActualWidth > 0 && host.ActualHeight > 0 ? Capture() : null;
                Finish(); Light = light; Apply(); window.UpdateLayout();
                if (snapshot == null) return;
                cover.Source = snapshot; cover.Opacity = 1; button.IsEnabled = false;
                int stamp = revision;
                var duration = TimeSpan.FromMilliseconds(MotionEnabled ? 380 : 120);
                if (!MotionEnabled)
                {
                    var fade = new DoubleAnimation(1, 0, duration);
                    fade.Completed += (s, e) => { if (stamp == revision) Finish(); };
                    cover.BeginAnimation(UIElement.OpacityProperty, fade);
                    return;
                }
                var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), host);
                double x = Math.Max(center.X, host.ActualWidth - center.X), y = Math.Max(center.Y, host.ActualHeight - center.Y);
                double radius = Math.Sqrt(x * x + y * y) + 2;
                var circle = new EllipseGeometry(center, 0, 0);
                cover.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(host.RenderSize)), circle);
                var grow = new DoubleAnimation(0, radius, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
                var finish = grow.Clone();
                finish.Completed += (s, e) => { if (stamp == revision) Finish(); };
                circle.BeginAnimation(EllipseGeometry.RadiusXProperty, grow);
                circle.BeginAnimation(EllipseGeometry.RadiusYProperty, finish);
            }
            public void Finish()
            {
                revision++;
                cover.BeginAnimation(UIElement.OpacityProperty, null);
                cover.Source = null; cover.Clip = null; cover.Opacity = 1; button.IsEnabled = true;
                Repaint(host);
            }
        }
    }
}
