// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CodexSwitch
{
    public sealed class MeterBar : FrameworkElement
    {
        public static readonly DependencyProperty FractionProperty = DependencyProperty.Register("Fraction", typeof(double), typeof(MeterBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty KnownProperty = DependencyProperty.Register("Known", typeof(bool), typeof(MeterBar), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Fraction { get { return (double)GetValue(FractionProperty); } set { SetValue(FractionProperty, value); } }
        public bool Known { get { return (bool)GetValue(KnownProperty); } set { SetValue(KnownProperty, value); } }
        protected override void OnRender(DrawingContext drawing)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            double radius = ActualHeight / 2;
            drawing.DrawRoundedRectangle(TryFindResource("Theme.MeterTrack") as Brush ?? Brushes.DimGray, null, new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
            double value = Double.IsNaN(Fraction) ? 0 : Math.Max(0, Math.Min(1, Fraction));
            if (Known && value > 0) drawing.DrawRoundedRectangle(TryFindResource("Theme.MeterFill") as Brush ?? Brushes.White, null, new Rect(0, 0, ActualWidth * value, ActualHeight), radius, radius);
        }
    }

    public sealed class OpticalText : FrameworkElement
    {
        const FrameworkPropertyMetadataOptions Flags = FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender;
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(OpticalText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(OpticalText), new FrameworkPropertyMetadata(Brushes.White, Flags));
        public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(OpticalText), new FrameworkPropertyMetadata(13.0, Flags));
        public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(OpticalText), new FrameworkPropertyMetadata(new FontFamily("SF Pro Text, Segoe UI"), Flags));
        public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(OpticalText), new FrameworkPropertyMetadata(FontWeights.Normal, Flags));
        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }
        public double FontSize { get { return (double)GetValue(FontSizeProperty); } set { SetValue(FontSizeProperty, value); } }
        public FontFamily FontFamily { get { return (FontFamily)GetValue(FontFamilyProperty); } set { SetValue(FontFamilyProperty, value); } }
        public FontWeight FontWeight { get { return (FontWeight)GetValue(FontWeightProperty); } set { SetValue(FontWeightProperty, value); } }
        FormattedText Format()
        { return new FormattedText(Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal), FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        protected override Size MeasureOverride(Size available)
        {
            var text = Format();
            return new Size(Math.Min(text.WidthIncludingTrailingWhitespace + 2, available.Width), Math.Min(FontSize + 5, available.Height));
        }
        protected override void OnRender(DrawingContext drawing)
        {
            if (String.IsNullOrEmpty(Text) || ActualWidth < 1 || ActualHeight < 1) return;
            var text = Format();
            text.MaxTextWidth = Math.Max(1, ActualWidth);
            text.Trimming = TextTrimming.CharacterEllipsis;
            var bounds = text.BuildGeometry(new Point()).Bounds;
            if (bounds.IsEmpty) return;
            drawing.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
            drawing.DrawText(text, new Point(0, (ActualHeight - bounds.Height) / 2 - bounds.Y));
            drawing.Pop();
        }
    }

    public sealed class PrivateEmail : Grid
    {
        public static readonly DependencyProperty AddressProperty = DependencyProperty.Register("Address", typeof(string), typeof(PrivateEmail), new PropertyMetadata("", Changed));
        public static readonly DependencyProperty IsHiddenProperty = DependencyProperty.Register("IsHidden", typeof(bool), typeof(PrivateEmail), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, Changed));
        public static readonly RoutedEvent PrivacyChangedEvent = EventManager.RegisterRoutedEvent("PrivacyChanged", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(PrivateEmail));
        readonly OpticalText address;
        readonly Button eye;
        readonly CoolIcon eyeIcon;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform position = new TranslateTransform();
        double travel;
        bool ready;
        public string Address { get { return (string)GetValue(AddressProperty); } set { SetValue(AddressProperty, value); } }
        public bool IsHidden { get { return (bool)GetValue(IsHiddenProperty); } set { SetValue(IsHiddenProperty, value); } }
        public event RoutedEventHandler PrivacyChanged { add { AddHandler(PrivacyChangedEvent, value); } remove { RemoveHandler(PrivacyChangedEvent, value); } }
        public void RefreshLanguage() { if (eye != null) Apply(false); }
        public PrivateEmail()
        {
            Height = 26;
            ClipToBounds = true;
            address = new OpticalText { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(167, 169, 176)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, RenderTransform = scale, IsHitTestVisible = false };
            eyeIcon = new CoolIcon { Foreground = new SolidColorBrush(Color.FromRgb(155, 159, 168)) };
            address.SetResourceReference(OpticalText.ForegroundProperty, "Theme.Muted");
            eyeIcon.SetResourceReference(CoolIcon.ForegroundProperty, "Theme.Icon");
            eye = new Button { Content = eyeIcon, ContentTemplate = null, Width = 28, Height = 26, MinHeight = 26, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, RenderTransform = position };
            eye.SetResourceReference(StyleProperty, "Icon");
            eye.Click += (s, e) => { SetCurrentValue(IsHiddenProperty, !IsHidden); RaiseEvent(new RoutedEventArgs(PrivacyChangedEvent, this)); e.Handled = true; };
            Children.Add(address); Children.Add(eye);
            Loaded += (s, e) => { ready = true; LayoutAddress(); Apply(false); };
            SizeChanged += (s, e) => { LayoutAddress(); Apply(false); };
        }
        static void Changed(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var control = (PrivateEmail)sender;
            if (control.address == null) return;
            if (args.Property == AddressProperty) { control.LayoutAddress(); control.Apply(false); }
            else control.Apply(control.ready);
        }
        void LayoutAddress()
        {
            address.Text = Address ?? "";
            var text = new FormattedText(address.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("SF Pro Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            address.Width = Math.Max(0, Math.Min(text.WidthIncludingTrailingWhitespace + 2, Math.Max(0, ActualWidth - 36)));
            travel = address.Width + 6;
        }
        static void Move(Animatable element, DependencyProperty property, double to, double milliseconds, bool animate)
        {
            double from = (double)element.GetValue(property);
            element.BeginAnimation(property, null);
            element.SetValue(property, to);
            if (animate) element.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        void Apply(bool animate)
        {
            bool motion = animate && SystemParameters.ClientAreaAnimation;
            Move(scale, ScaleTransform.ScaleXProperty, IsHidden ? 0.02 : 1, IsHidden ? 210 : 240, motion);
            Move(position, TranslateTransform.XProperty, IsHidden ? -5 : travel, IsHidden ? 210 : 240, motion);
            double from = address.Opacity;
            address.BeginAnimation(OpacityProperty, null);
            address.Opacity = IsHidden ? 0 : 1;
            if (animate) address.BeginAnimation(OpacityProperty, new DoubleAnimation(from, address.Opacity, TimeSpan.FromMilliseconds(motion ? 180 : 100)) { FillBehavior = FillBehavior.Stop });
            eyeIcon.Kind = IsHidden ? "Hide" : "Show";
            eye.ToolTip = IsHidden ? CodexSwitch.Language.Text("Показать почту") : CodexSwitch.Language.Text("Скрыть почту");
            System.Windows.Automation.AutomationProperties.SetName(eye, IsHidden ? CodexSwitch.Language.Text("Показать почту") : CodexSwitch.Language.Text("Скрыть почту"));
        }
    }
}
