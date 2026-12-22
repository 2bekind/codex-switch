// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CodexSwitch
{
    public sealed class UpdatePrompt
    {
        readonly Window window;
        readonly FrameworkElement surface;
        readonly Grid overlay = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent, Focusable = true };
        readonly FrostedBackdrop frost = new FrostedBackdrop();
        readonly Border panel = new Border { Width = 438, Padding = new Thickness(30), CornerRadius = new CornerRadius(26), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5) };
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TextBlock title = new TextBlock { FontSize = 27, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 16, 0, 26) };
        readonly TextBlock detail = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 18), Visibility = Visibility.Collapsed };
        readonly Button update = new Button { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Button later = new Button { MinWidth = 120, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        IInputElement focus;
        string version;
        bool working;
        int revision;
        public bool IsOpen { get { return overlay.Visibility == Visibility.Visible; } }
        public event Action Accept;
        public event Action Later;
        public UpdatePrompt(Window window)
        {
            this.window = window;
            var host = (Grid)((Border)window.FindName("WindowFrame")).Child;
            surface = (FrameworkElement)host.Children[0];
            panel.RenderTransform = scale;
            panel.SetResourceReference(Border.BackgroundProperty, "Theme.Dialog");
            title.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
            detail.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
            later.Style = (Style)window.FindResource("Quiet");
            later.SetResourceReference(Control.ForegroundProperty, "Theme.Muted");
            var content = new StackPanel();
            content.Children.Add(new Image { Source = window.Icon, Width = 52, Height = 52 });
            content.Children.Add(title); content.Children.Add(detail); content.Children.Add(update); content.Children.Add(later);
            panel.Child = content;
            overlay.Children.Add(frost); overlay.Children.Add(panel); host.Children.Add(overlay);
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            overlay.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && later.IsEnabled) { Defer(); e.Handled = true; } };
            update.Click += (s, e) => { if (!working && Accept != null) Accept(); };
            later.Click += (s, e) => Defer();
            host.SizeChanged += (s, e) => overlay.Clip = new RectangleGeometry(new Rect(host.RenderSize), 30, 30);
            Language.Changed += Changed;
            window.Closed += (s, e) => Language.Changed -= Changed;
        }
        void Changed(object sender, EventArgs args) { if (IsOpen && !working) Labels(); }
        void Labels()
        {
            title.Text = (Language.English ? "A new update is available " : "Вышло новое обновление ") + version;
            update.Content = Language.English ? "Update" : "Обновить";
            later.Content = Language.English ? "Later" : "Попозже";
        }
        void Defer() { if (Later != null) Later(); Close(); }
        public void Open(UpdatePackage package)
        {
            if (IsOpen) return;
            revision++; working = false; version = package.Version; Labels(); detail.Visibility = Visibility.Collapsed;
            update.IsEnabled = later.IsEnabled = true;
            focus = Keyboard.FocusedElement;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth * 2), (int)Math.Ceiling(surface.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen()) dc.DrawRectangle((Brush)window.FindResource("Theme.Background"), null, new Rect(surface.RenderSize));
            bitmap.Render(drawing); bitmap.Render(surface); bitmap.Freeze(); frost.Source = bitmap;
            overlay.Clip = new RectangleGeometry(new Rect(((FrameworkElement)overlay.Parent).RenderSize), 30, 30);
            surface.IsHitTestVisible = false; overlay.Visibility = Visibility.Visible;
            int duration = SystemParameters.ClientAreaAnimation ? 220 : 100;
            overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(duration)));
            if (SystemParameters.ClientAreaAnimation)
            {
                var animation = new DoubleAnimation(.96, 1, TimeSpan.FromMilliseconds(duration)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation); scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
            }
            overlay.Focus();
        }
        public void Progress(double fraction)
        {
            working = true; update.IsEnabled = false;
            update.Content = (Language.English ? "Downloading… " : "Скачивание… ") + Math.Round(fraction * 100) + "%";
        }
        public void Installing()
        {
            working = true; update.IsEnabled = later.IsEnabled = false;
            update.Content = Language.English ? "Installing…" : "Установка…";
        }
        public void Failed()
        {
            working = false; update.IsEnabled = later.IsEnabled = true; Labels();
            detail.Text = Language.English ? "Could not update. Check your connection and access to the app folder, then try again." : "Не удалось обновить. Проверь подключение и доступ к папке приложения, затем попробуй ещё раз.";
            detail.Visibility = Visibility.Visible;
        }
        public void Close()
        {
            int stamp = ++revision;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 150 : 80));
            fade.Completed += (s, e) => { if (revision == stamp) { overlay.Visibility = Visibility.Collapsed; surface.IsHitTestVisible = true; frost.Source = null; if (focus != null) Keyboard.Focus(focus); } };
            overlay.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    public sealed class AppUpdates : IDisposable
    {
        readonly Window window;
        readonly Func<bool> available;
        readonly Action exit;
        readonly UpdateClient client = new UpdateClient();
        readonly UpdatePrompt prompt;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        CancellationTokenSource download;
        UpdatePackage pending, presented;
        DateTimeOffset checkedAt, deferred;
        bool checking, installing;
        public bool IsOpen { get { return prompt.IsOpen; } }
        public bool Installing { get { return installing; } }
        public AppUpdates(Window window, Func<bool> available, Action exit)
        {
            this.window = window; this.available = available; this.exit = exit;
            prompt = new UpdatePrompt(window);
            prompt.Accept += async () => await Install();
            prompt.Later += () => { deferred = DateTimeOffset.UtcNow.AddHours(6); if (download != null) download.Cancel(); };
            timer.Tick += async (s, e) => { await Check(); Present(); };
            window.ContentRendered += async (s, e) => { timer.Start(); await Check(); Present(); };
            window.Activated += async (s, e) => { await Check(); Present(); };
        }
        async Task Check()
        {
            if (checking || stop.IsCancellationRequested || DateTimeOffset.UtcNow - checkedAt < TimeSpan.FromMinutes(15)) return;
            checking = true; checkedAt = DateTimeOffset.UtcNow;
            try
            {
                var update = await client.Check(stop.Token);
                if (update != null && (pending == null || pending.Version != update.Version)) { pending = update; deferred = DateTimeOffset.MinValue; }
            }
            catch (Exception ex) { if (!(ex is OperationCanceledException)) LocalFiles.LogFailure("update_check", ex); }
            finally { checking = false; }
        }
        void Present()
        {
            if (pending != null && !prompt.IsOpen && !installing && DateTimeOffset.UtcNow >= deferred && window.IsVisible && window.WindowState != WindowState.Minimized && available()) { presented = pending; prompt.Open(presented); }
        }
        async Task Install()
        {
            if (installing || pending == null) return;
            installing = true;
            string folder = null;
            var package = presented ?? pending;
            download = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            try
            {
                prompt.Progress(0);
                folder = UpdateInstaller.CreateStage();
                await client.Download(package, Path.Combine(folder, "package.exe"), new Progress<double>(prompt.Progress), download.Token);
                download.Token.ThrowIfCancellationRequested();
                prompt.Installing();
                await UpdateInstaller.Prepare(folder, package);
                exit();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { LocalFiles.LogFailure("update_install", ex); if (!stop.IsCancellationRequested && prompt.IsOpen) prompt.Failed(); }
            finally
            {
                installing = false; download.Dispose(); download = null;
                if (folder != null && !File.Exists(Path.Combine(folder, "ready"))) { try { File.Delete(Path.Combine(folder, "package.exe")); } catch (IOException) { } }
            }
        }
        public void Dispose() { timer.Stop(); stop.Cancel(); if (download != null) download.Cancel(); client.Dispose(); }
    }
}
