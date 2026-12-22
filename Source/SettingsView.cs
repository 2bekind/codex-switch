// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace CodexSwitch
{
    public sealed partial class SettingsView
    {
        readonly Window window;
        readonly Preferences prefs;
        readonly FrameworkElement surface;
        readonly Grid overlay = new Grid { Background = Brushes.Transparent, Visibility = Visibility.Collapsed, Focusable = true };
        readonly FrostedBackdrop backdrop = new FrostedBackdrop();
        readonly Border panel = new Border { CornerRadius = new CornerRadius(26), Padding = new Thickness(22), Width = 512, VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel body = new StackPanel();
        readonly StackPanel content = new StackPanel();
        TextBlock titleLabel;
        readonly TranslateTransform tabMotion = new TranslateTransform();
        readonly TranslateTransform indicatorMotion = new TranslateTransform();
        readonly Border indicator = new Border { CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Left, Height = 40, IsHitTestVisible = false };
        readonly Grid tabStrip = new Grid { Height = 40, Margin = new Thickness(0, 18, 0, 16) };
        readonly UniformGrid tabButtons = new UniformGrid { Columns = 3 };
        readonly Button[] categories = new Button[3];
#if DIAGNOSTICS
        public static bool? MotionOverride;
#endif
        bool MotionEnabled
        {
            get
            {
#if DIAGNOSTICS
                if (MotionOverride.HasValue) return MotionOverride.Value;
#endif
                return SystemParameters.ClientAreaAnimation;
            }
        }
        readonly Button restore, data;
        readonly Action<Exception> report;
        readonly ScaleTransform panelScale = new ScaleTransform(1, 1);
        readonly TranslateTransform panelPosition = new TranslateTransform();
        int motionRevision;
        bool closing;
        int category;
        int indicatorRevision;
        IInputElement previousFocus;
        public Action<bool> AutoChanged;
        public bool IsOpen { get { return overlay.Visibility == Visibility.Visible; } }
        public SettingsView(Window window, Preferences prefs, Button restore, Button data, Action<Exception> report)
        {
            this.window = window; this.prefs = prefs; this.restore = restore; this.data = data; this.report = report;
            var host = (Grid)((Border)window.FindName("WindowFrame")).Child;
            surface = (FrameworkElement)host.Children[0];
            content.RenderTransform = tabMotion;
            indicator.RenderTransform = indicatorMotion;
            indicator.SetResourceReference(Border.BackgroundProperty, "Theme.Button");
            tabStrip.Children.Add(indicator); tabStrip.Children.Add(tabButtons);
            tabStrip.SizeChanged += (s, e) => MoveIndicator(false);
            var names = new[] { "Система", "Оформление", "Прочее" };
            for (int i = 0; i < 3; i++)
            {
                int selected = i; var tab = ActionButton(names[i]); tab.FontWeight = FontWeights.SemiBold;
                tab.Style = (Style)window.FindResource("Quiet"); tab.Background = Brushes.Transparent;
                tab.Margin = new Thickness(3, 0, 3, 0);
                tab.Click += (s, e) => SelectCategory(selected);
                categories[i] = tab; tabButtons.Children.Add(tab);
            }
            overlay.Children.Add(backdrop);

            var transform = new TransformGroup(); transform.Children.Add(panelScale); transform.Children.Add(panelPosition); panel.RenderTransform = transform;
            panel.SetResourceReference(Border.BackgroundProperty, "Theme.Background"); panel.Child = body; overlay.Children.Add(panel);
            overlay.MouseLeftButtonDown += (s, e) => { if (!panel.IsMouseOver) Close(); e.Handled = true; };
            host.Children.Add(overlay);
            host.SizeChanged += (s, e) => Clip(host);
            Clip(host);
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            window.IsVisibleChanged += (s, e) => { if (!window.IsVisible) Close(null, true); };
        }
        void Clip(FrameworkElement host)
        {
            if (host.ActualWidth <= 0 || host.ActualHeight <= 0) return;
            overlay.Clip = new RectangleGeometry(new Rect(host.RenderSize), 30, 30);
        }
        TextBlock Label(string value, double size = 14)
        {
            var text = new TextBlock { Text = Language.Text(value), FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text"); return text;
        }
        Button ActionButton(string value)
        {
            var b = new Button { Content = Language.Text(value), Style = (Style)window.FindResource("Quiet"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4), MinHeight = 40 };
            b.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
            return b;
        }
        void Toggle(string name, bool value, bool enabled, Action<bool> changed)
        {
            var row = new Grid { MinHeight = 42, Opacity = enabled ? 1 : .36 };
            row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = Label(name); text.Margin = new Thickness(0, 0, 14, 0); row.Children.Add(text);
            var toggle = new ToggleButton { IsChecked = value, IsEnabled = enabled, Width = 46, Height = 28, FocusVisualStyle = null, Cursor = Cursors.Hand };
            AutomationProperties.SetName(toggle, Language.Text(name));
            var track = new FrameworkElementFactory(typeof(Border)); track.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            track.SetResourceReference(Border.BackgroundProperty, value ? "Theme.Button" : "Theme.Badge");
            var thumb = new FrameworkElementFactory(typeof(Border), "Thumb"); thumb.SetValue(FrameworkElement.WidthProperty, 20.0); thumb.SetValue(FrameworkElement.HeightProperty, 20.0); thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); thumb.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 0, 0)); thumb.SetResourceReference(Border.BackgroundProperty, value ? "Theme.ButtonText" : "Theme.Text");
            var offset = new TranslateTransform(value ? 18 : 0, 0); thumb.SetValue(UIElement.RenderTransformProperty, offset);
            track.AppendChild(thumb); toggle.Template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = track };
            toggle.Click += (s, e) =>
            {
                try { changed(toggle.IsChecked == true); }
                catch (Exception ex) { report(ex); Render(); return; }
                toggle.IsEnabled = false;
                var target = (Border)toggle.Template.FindName("Thumb", toggle);
                var move = new TranslateTransform(value ? 18 : 0, 0); target.RenderTransform = move;
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(toggle.IsChecked == true ? 18 : 0, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 120 : 0)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(125) };
                timer.Tick += (a, b) => { timer.Stop(); if (IsOpen) Render(); }; timer.Start();
            };
            Grid.SetColumn(toggle, 1); row.Children.Add(toggle);
            var entry = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 1, 14, 1), Margin = new Thickness(0, 3, 0, 3), Child = row };
            entry.SetResourceReference(Border.BackgroundProperty, "Theme.Card"); content.Children.Add(entry);
        }
        void Render()
        {
            content.BeginAnimation(UIElement.OpacityProperty, null); content.Opacity = 1;
            tabMotion.BeginAnimation(TranslateTransform.XProperty, null); tabMotion.X = 0;
            content.Children.Clear();
            if (body.Children.Count == 0)
            {
            var titleRow = new DockPanel();
            var close = new Button { Style = (Style)window.FindResource("Icon"), Width = 36, Height = 36, MinHeight = 36, Padding = new Thickness(0), ContentTemplate = null };
            var closeIcon = new CoolIcon { Kind = "Close", Width = 22, Height = 22 }; closeIcon.SetResourceReference(CoolIcon.ForegroundProperty, "Theme.Text"); close.Content = closeIcon;
            AutomationProperties.SetName(close, Language.Text("Закрыть"));
            close.Click += (s, e) => Close(); DockPanel.SetDock(close, Dock.Right); titleRow.Children.Add(close);
            titleLabel = Label("Настройки", 24); titleLabel.FontWeight = FontWeights.SemiBold; titleRow.Children.Add(titleLabel); body.Children.Add(titleRow);
            body.Children.Add(tabStrip); body.Children.Add(content);
            }
            titleLabel.Text = Language.Text("Настройки");
            var names = new[] { "Система", "Оформление", "Прочее" };
            for (int i = 0; i < 3; i++) categories[i].Content = Language.Text(names[i]);
            if (category == 0)
            {
                Toggle("Автозагрузка", prefs.Autostart, true, x => prefs.SetAutostart(x));
                Toggle("Открывать скрытым", prefs.HiddenStartup, prefs.Autostart, x => { prefs.HiddenStartup = x; prefs.Save(); });
                var hint = Label("При автозагрузке приложение останется в трее", 11); hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted"); hint.Margin = new Thickness(14, 5, 0, 16); content.Children.Add(hint);
                Toggle("Автосмена", prefs.AutoSwitch, true, x => AutoChanged(x));
                var autoHint = Label("Автоматически переключаться на другой аккаунт, когда заканчиваются лимиты.", 11);
                autoHint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
                autoHint.Margin = new Thickness(14, 5, 14, 16); content.Children.Add(autoHint);
                Toggle("Анонсы сбросов от Tibo", prefs.ResetNews, true, x => { prefs.ResetNews = x; prefs.Save(); });
                Toggle("Уведомления", prefs.Notifications, true, x => { prefs.Notifications = x; prefs.Save(); });
                Toggle("Восстановление лимита на 5 часов", prefs.FiveHour, prefs.Notifications, x => { prefs.FiveHour = x; prefs.Save(); });
                Toggle("Восстановление недельного лимита", prefs.Weekly, prefs.Notifications, x => { prefs.Weekly = x; prefs.Save(); });
                Toggle("Окончание подписки", prefs.Subscription, prefs.Notifications, x => { prefs.Subscription = x; prefs.Save(); });
            }
            else if (category == 1)
            {
                foreach (bool light in new[] { false, true })
                {
                    var b = ActionButton(light ? "Светлая тема" : "Тёмная тема"); b.FontWeight = FontWeights.SemiBold;
                    b.Height = 52; b.Margin = new Thickness(0, 4, 0, 4);
                    bool chosen = Theme.IsLight(window) == light;
                    b.Style = (Style)window.FindResource(chosen ? "Primary" : "Quiet");
                    b.SetResourceReference(Control.ForegroundProperty, chosen ? "Theme.ButtonText" : "Theme.Text");
                    if (!chosen) b.SetResourceReference(Control.BackgroundProperty, "Theme.Card");
                    b.IsEnabled = !Theme.IsAnimating(window);
                    b.Click += (s, e) =>
                    {
                        if (Theme.IsAnimating(window)) return;
                        Theme.Set(window, light); Render(); MoveIndicator(false);
                        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                        timer.Tick += (a, b2) => { if (Theme.IsAnimating(window) && IsOpen) return; timer.Stop(); if (IsOpen && !closing) { CaptureBackdrop(); if (category == 1) { Render(); MoveIndicator(false); } } };
                        timer.Start();
                    }; content.Children.Add(b);
                }
            }
            else
            {
#if !PRIVATE
                Toggle(Language.English ? "Share anonymous usage counts" : "Анонимная статистика действий", prefs.ShareUsage, true, x => { prefs.ShareUsage = x; prefs.Save(); });
#endif
                var back = ActionButton("Вернуть предыдущий"); back.SetResourceReference(Control.BackgroundProperty, "Theme.Card"); back.Height = 48; back.IsEnabled = restore.IsEnabled; back.Click += (s, e) => Close(() => restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))); content.Children.Add(back);
                var folder = ActionButton("Открыть папку данных"); folder.SetResourceReference(Control.BackgroundProperty, "Theme.Card"); folder.Height = 48; folder.IsEnabled = data.IsEnabled; folder.Click += (s, e) => data.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); content.Children.Add(folder);
                var support = ActionButton("Поддержать :>");
                support.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A4E7BA"));
                support.Foreground = Brushes.Black; support.FontWeight = FontWeights.SemiBold; support.Height = 48;
                support.Margin = new Thickness(0, 16, 0, 4);
                support.Click += (s, e) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://boosty.to/swixhub") { UseShellExecute = true }); }
                    catch (Exception ex) { report(ex); }
                };
                content.Children.Add(support);
            }
        }
        void SelectCategory(int selected)
        {
            if (selected == category) return;
            int direction = selected > category ? 1 : -1;
            category = selected;
            Render();
            MoveIndicator(MotionEnabled);
            content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(MotionEnabled ? 180 : 90)) { FillBehavior = FillBehavior.Stop });
            if (MotionEnabled)
                tabMotion.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(direction * 12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        void MoveIndicator(bool animate)
        {
            double width = tabStrip.ActualWidth > 0 ? tabStrip.ActualWidth : panel.Width - panel.Padding.Left - panel.Padding.Right;
            indicator.Width = width / 3 - 6;
            double target = category * width / 3 + 3;
            double previous = indicatorMotion.X;
            int stamp = ++indicatorRevision;
            indicatorMotion.BeginAnimation(TranslateTransform.XProperty, null); indicatorMotion.X = animate ? previous : target;
            if (animate)
            {
                var animation = new DoubleAnimation(previous, target, TimeSpan.FromMilliseconds(235)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                animation.Completed += (s, e) => { if (stamp != indicatorRevision) return; indicatorMotion.X = target; indicatorMotion.BeginAnimation(TranslateTransform.XProperty, null); };
                indicatorMotion.BeginAnimation(TranslateTransform.XProperty, animation);
            }
            for (int i = 0; i < categories.Length; i++)
            {
                var color = ((SolidColorBrush)window.FindResource(i == category ? "Theme.ButtonText" : "Theme.Text")).Color;
                var old = categories[i].Foreground as SolidColorBrush;
                var brush = new SolidColorBrush(color); categories[i].Foreground = brush;
                if (animate && old != null) brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(old.Color, color, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
            }
        }
        public void Open()
        {
            if (IsOpen) return;
            Clip((FrameworkElement)overlay.Parent);
            category = 0; panel.MinHeight = 0;
            Render();
            panel.Measure(new Size(panel.Width, Double.PositiveInfinity));
            panel.MinHeight = panel.DesiredSize.Height;
            MoveIndicator(false);
            previousFocus = Keyboard.FocusedElement;
            CaptureBackdrop();
            surface.IsHitTestVisible = false; overlay.Visibility = Visibility.Visible; overlay.Focus();
            closing = false; panel.IsHitTestVisible = true; overlay.Opacity = 1; overlay.BeginAnimation(UIElement.OpacityProperty, null);
            panel.UpdateLayout();
            var destination = IconBounds();
            panelScale.ScaleX = MotionEnabled ? destination.Width / panel.ActualWidth : 1;
            panelScale.ScaleY = MotionEnabled ? destination.Height / panel.ActualHeight : 1;
            panelPosition.X = MotionEnabled ? destination.X : 0; panelPosition.Y = MotionEnabled ? destination.Y : 0;
            int duration = MotionEnabled ? 295 : 100;
            motionRevision++;
            if (MotionEnabled) panel.CacheMode = new BitmapCache();
            AnimatePanel(panelScale, ScaleTransform.ScaleXProperty, 1, duration);
            AnimatePanel(panelScale, ScaleTransform.ScaleYProperty, 1, duration);
            AnimatePanel(panelPosition, TranslateTransform.XProperty, 0, duration);
            AnimatePanel(panelPosition, TranslateTransform.YProperty, 0, duration);
            AnimatePanel(backdrop, UIElement.OpacityProperty, 1, duration, 0);
            AnimatePanel(panel, UIElement.OpacityProperty, 1, duration, 0);
        }
        void CaptureBackdrop()
        {
            var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32); var background = new DrawingVisual();
            using (var drawing = background.RenderOpen()) drawing.DrawRectangle((Brush)window.FindResource("Theme.Background"), null, new Rect(surface.RenderSize));
            bitmap.Render(background); bitmap.Render(surface); bitmap.Freeze(); backdrop.Source = bitmap;
        }
        Rect IconBounds()
        {
            var origin = window.FindName("Settings") as FrameworkElement;
            if (origin == null || origin.ActualWidth <= 0 || panel.ActualWidth <= 0) return new Rect(0, 0, 40, 40);
            var host = (FrameworkElement)overlay.Parent;
            var point = origin.TranslatePoint(new Point(), host);
            var panelPoint = panel.TranslatePoint(new Point(), host);
            panelPoint.X -= panelPosition.X; panelPoint.Y -= panelPosition.Y;
            return new Rect(point.X - panelPoint.X, point.Y - panelPoint.Y, origin.ActualWidth, origin.ActualHeight);
        }
        static void AnimatePanel(Animatable target, DependencyProperty property, double value, int duration, double? from = null)
        {
            var animation = new DoubleAnimation { To = value, Duration = TimeSpan.FromMilliseconds(duration), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            if (from.HasValue) animation.From = from.Value;
            target.BeginAnimation(property, animation);
        }
        void AnimatePanel(UIElement target, DependencyProperty property, double value, int duration, double? from = null)
        {
            var animation = new DoubleAnimation { To = value, Duration = TimeSpan.FromMilliseconds(duration), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            if (from.HasValue) animation.From = from.Value;
            if (target == panel && value == 1)
            {
                int stamp = motionRevision;
                animation.Completed += (s,e) => { if (stamp == motionRevision) panel.CacheMode = null; };
            }
            target.BeginAnimation(property, animation);
        }
        public void Close() { Close(null); }
        public void Close(Action after, bool immediate = false)
        {
            if (!IsOpen) { if (after != null) after(); return; }
            if (closing && !immediate) return;
            closing = true; panel.IsHitTestVisible = false;
            int stamp = ++motionRevision;
            Action finish = () =>
            {
                if (stamp != motionRevision) return;
                content.BeginAnimation(UIElement.OpacityProperty, null); content.Opacity = 1;
                tabMotion.BeginAnimation(TranslateTransform.XProperty, null); tabMotion.X = 0;
                indicatorRevision++; indicatorMotion.BeginAnimation(TranslateTransform.XProperty, null);
                overlay.Visibility = Visibility.Collapsed; surface.IsHitTestVisible = true; backdrop.Source = null;
                foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) panelScale.BeginAnimation(property, null);
                panelScale.ScaleX = panelScale.ScaleY = 1;
                panelPosition.BeginAnimation(TranslateTransform.XProperty, null); panelPosition.BeginAnimation(TranslateTransform.YProperty, null); panelPosition.X = panelPosition.Y = 0;
                panel.BeginAnimation(UIElement.OpacityProperty, null); panel.Opacity = 1;
                backdrop.BeginAnimation(UIElement.OpacityProperty, null); backdrop.Opacity = 1;
                panel.CacheMode = null;
                closing = false;
                if (previousFocus != null) Keyboard.Focus(previousFocus);
                if (after != null) after();
            };
            if (immediate) { finish(); return; }
            int duration = MotionEnabled ? 245 : 100;
            var destination = IconBounds();
            if (MotionEnabled)
            {
                panel.CacheMode = new BitmapCache();
                AnimatePanel(panelScale, ScaleTransform.ScaleXProperty, destination.Width / panel.ActualWidth, duration);
                AnimatePanel(panelScale, ScaleTransform.ScaleYProperty, destination.Height / panel.ActualHeight, duration);
                AnimatePanel(panelPosition, TranslateTransform.XProperty, destination.X, duration);
                AnimatePanel(panelPosition, TranslateTransform.YProperty, destination.Y, duration);
            }
            AnimatePanel(panel, UIElement.OpacityProperty, 0, duration);
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(duration));
            fade.Completed += (s, e) => finish(); backdrop.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }
}
