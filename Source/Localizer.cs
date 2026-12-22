// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CodexSwitch
{
    public static class Localizer
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Localizer), new PropertyMetadata(null, Changed));
        public static readonly DependencyProperty TipProperty = DependencyProperty.RegisterAttached("Tip", typeof(string), typeof(Localizer), new PropertyMetadata(null, Changed));
        public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached("Name", typeof(string), typeof(Localizer), new PropertyMetadata(null, Changed));
        static readonly Dictionary<Window, Session> sessions = new Dictionary<Window, Session>();
#if DIAGNOSTICS
        public static bool? MotionOverride;
#endif
        public static void SetText(DependencyObject item, string value) { item.SetValue(TextProperty, value); }
        public static string GetText(DependencyObject item) { return (string)item.GetValue(TextProperty); }
        public static void SetTip(DependencyObject item, string value) { item.SetValue(TipProperty, value); }
        public static string GetTip(DependencyObject item) { return (string)item.GetValue(TipProperty); }
        public static void SetName(DependencyObject item, string value) { item.SetValue(NameProperty, value); }
        public static string GetName(DependencyObject item) { return (string)item.GetValue(NameProperty); }
        static void Changed(DependencyObject item, DependencyPropertyChangedEventArgs e) { Apply(item); }
        public static void Set(DependencyObject item, string text) { SetText(item, CodexSwitch.Language.Source(text)); Apply(item); }
        static void Apply(DependencyObject item)
        {
            var text = GetText(item);
            if (text != null)
            {
                var value = CodexSwitch.Language.Text(text);
                if (item is TextBlock) item.SetCurrentValue(TextBlock.TextProperty, value);
                else if (item is OpticalText) item.SetCurrentValue(OpticalText.TextProperty, value);
                else if (item is MenuItem) item.SetCurrentValue(HeaderedItemsControl.HeaderProperty, value);
                else if (item is ContentControl) item.SetCurrentValue(ContentControl.ContentProperty, value);
            }
            if (GetTip(item) != null) item.SetCurrentValue(FrameworkElement.ToolTipProperty, CodexSwitch.Language.Text(GetTip(item)));
            if (GetName(item) != null) AutomationProperties.SetName(item, CodexSwitch.Language.Text(GetName(item)));
            var email = item as PrivateEmail; if (email != null) email.RefreshLanguage();
        }
        static IEnumerable<DependencyObject> Walk(DependencyObject item, HashSet<DependencyObject> seen)
        {
            if (item == null || !seen.Add(item)) yield break;
            yield return item;
            if (item is Visual)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
                    foreach (var child in Walk(VisualTreeHelper.GetChild(item, i), seen)) yield return child;
            foreach (var value in LogicalTreeHelper.GetChildren(item))
                foreach (var child in Walk(value as DependencyObject, seen)) yield return child;
        }
        static void Refresh(Window window)
        {
            foreach (var item in Walk(window, new HashSet<DependencyObject>()).ToArray()) Apply(item);
            foreach (var item in Walk(window.FindResource("TrayMenu") as DependencyObject, new HashSet<DependencyObject>()).ToArray()) Apply(item);
            ((TextBlock)window.FindName("LanguageCode")).Text = CodexSwitch.Language.Code;
        }
        public static void Attach(Window window)
        {
            var child = (UIElement)window.Content; window.Content = null;
            window.Content = new AdornerDecorator { Child = child };
            sessions.Add(window, new Session(window));
            Refresh(window);
        }
        public static void Toggle(Window window, bool save = true) { sessions[window].Toggle(save); }
        public static bool IsAnimating(Window window) { return sessions.ContainsKey(window) && sessions[window].Animating; }
        public static void Complete(Window window) { sessions[window].Stop(); }

        sealed class Snapshot
        {
            public FrameworkElement Element;
            public Button Button;
            public Point Position;
            public string Text;
            public Size Size;
            public Typeface Face;
            public double FontSize, PixelsPerDip, LineHeight;
            public Brush Brush;
            public TextAlignment Alignment;
            public bool Optical, Wrap;
        }
        static string Value(FrameworkElement item)
        { return item is TextBlock ? ((TextBlock)item).Text : item is OpticalText ? ((OpticalText)item).Text : null; }
        static Button Owner(DependencyObject item)
        {
            while (item is Visual) { if (item is Button) return (Button)item; item = VisualTreeHelper.GetParent(item); }
            return null;
        }
        static List<Snapshot> Capture(Window window)
        {
            return Walk((DependencyObject)window.Content, new HashSet<DependencyObject>()).OfType<FrameworkElement>()
                .Where(x => x.IsVisible && x.ActualWidth > 1 && x.ActualHeight > 1 && !String.IsNullOrEmpty(Value(x)))
                .Select(x =>
                {
                    var text = x as TextBlock;
                    var optical = x as OpticalText;
                    return new Snapshot {
                        Element = x, Button = Owner(x), Position = x.TranslatePoint(new Point(), window), Text = Value(x), Size = x.RenderSize,
                        Face = text != null ? new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch) : new Typeface(optical.FontFamily, FontStyles.Normal, optical.FontWeight, FontStretches.Normal),
                        FontSize = text != null ? text.FontSize : optical.FontSize,
                        LineHeight = text != null ? text.LineHeight : Double.NaN,
                        Brush = text != null ? text.Foreground : optical.Foreground,
                        PixelsPerDip = VisualTreeHelper.GetDpi(x).PixelsPerDip,
                        Alignment = text != null ? text.TextAlignment : TextAlignment.Left, Optical = optical != null,
                        Wrap = text != null && text.TextWrapping != TextWrapping.NoWrap
                    };
                }).Where(x => new Rect(x.Position, x.Size).IntersectsWith(new Rect(window.RenderSize))).ToList();
        }
        sealed class Session
        {
            readonly Window window;
            readonly List<LetterTransition> rolls = new List<LetterTransition>();
            readonly List<UIElement> fades = new List<UIElement>();
            readonly Dictionary<Tuple<Typeface, double, Brush, double, char>, DrawingGroup> glyphs = new Dictionary<Tuple<Typeface, double, Brush, double, char>, DrawingGroup>();
            readonly DispatcherTimer finish = new DispatcherTimer();
            FrameworkElement moving;
            Transform originalTransform;
            int revision;
            public bool Animating { get { return rolls.Count > 0 || fades.Count > 0; } }
            public Session(Window window)
            {
                this.window = window;
                finish.Tick += (s, e) => Stop();
                CodexSwitch.Language.Changed += LanguageChanged;
                window.Loaded += (s, e) => Refresh(window);
                window.IsVisibleChanged += (s, e) => { if (!window.IsVisible) Stop(); };
                window.Closed += (s, e) => { Stop(); CodexSwitch.Language.Changed -= LanguageChanged; sessions.Remove(window); };
            }
            void LanguageChanged(object sender, EventArgs args) { Stop(); Refresh(window); }
            public void Toggle(bool save)
            {
                Stop(); window.UpdateLayout();
                var before = Capture(window);
                var theme = window.FindName("ThemeToggle") as FrameworkElement;
                var themeBefore = theme == null ? new Point() : theme.TranslatePoint(new Point(), window);
                CodexSwitch.Language.Set(CodexSwitch.Language.English ? "ru" : "en", save);
                int stamp = revision;
                bool motion = SystemParameters.ClientAreaAnimation;
#if DIAGNOSTICS
                if (MotionOverride.HasValue) motion = MotionOverride.Value;
#endif
                window.UpdateLayout();
                foreach (var next in Capture(window))
                {
                    var previous = before.FirstOrDefault(x => x.Element == next.Element)
                        ?? before.FirstOrDefault(x => next.Button != null && x.Button == next.Button)
                        ?? before.FirstOrDefault(x => x.Button == null && next.Button == null && Math.Abs(x.Position.X - next.Position.X) < 2 && Math.Abs(x.Position.Y - next.Position.Y) < 2);
                    if (previous == null || previous.Text == next.Text) continue;
                    if (next.Button != null)
                    {
                        fades.Add(next.Element);
                        next.Element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.8, 1, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop });
                        continue;
                    }
                    var layer = AdornerLayer.GetAdornerLayer(next.Element);
                    if (layer == null) continue;
                    var roll = new LetterTransition(previous, next, layer, motion, glyphs);
                    rolls.Add(roll); layer.Add(roll);
                }
                if (motion && theme != null)
                {
                    var shift = themeBefore - theme.TranslatePoint(new Point(), window);
                    if (shift.Length > .1)
                    {
                        moving = theme; originalTransform = theme.RenderTransform;
                        var translate = new TranslateTransform(shift.X, shift.Y);
                        var group = new TransformGroup(); group.Children.Add(originalTransform); group.Children.Add(translate); theme.RenderTransform = group;
                        translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(shift.X, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
                        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(shift.Y, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
                    }
                }
                if (!window.IsVisible || stamp != revision) { Stop(); return; }
                window.UpdateLayout();
                foreach (var roll in rolls) roll.Start();
                if (Animating) { finish.Interval = TimeSpan.FromMilliseconds(motion ? 220 : 150); finish.Start(); }
            }
            public void Stop()
            {
                revision++;
                finish.Stop();
                if (moving != null) { moving.RenderTransform = originalTransform; moving = null; originalTransform = null; }
                foreach (var element in fades) element.BeginAnimation(UIElement.OpacityProperty, null);
                fades.Clear();
                foreach (var roll in rolls) roll.Remove();
                if (rolls.Count > 0)
                    foreach (var element in Walk((DependencyObject)window.Content, new HashSet<DependencyObject>()).OfType<UIElement>()) element.InvalidateVisual();
                rolls.Clear();
            }
        }
        sealed class LetterTransition : Adorner
        {
            readonly FrameworkElement owner;
            readonly AdornerLayer layer;
            readonly double opacity;
            readonly DrawingGroup drawing = new DrawingGroup();
            readonly List<GlyphFrame> outgoing = new List<GlyphFrame>();
            readonly List<GlyphFrame> incoming = new List<GlyphFrame>();
            readonly bool motion;
            readonly Dictionary<Tuple<Typeface, double, Brush, double, char>, DrawingGroup> glyphs;
            bool started;
            sealed class GlyphFrame
            {
                public int Index;
                public Point Position;
                public DrawingGroup Drawing;
                public TranslateTransform Transform;
            }
            public LetterTransition(Snapshot previous, Snapshot target, AdornerLayer layer, bool motion, Dictionary<Tuple<Typeface, double, Brush, double, char>, DrawingGroup> glyphs) : base(target.Element)
            {
                owner = target.Element; this.layer = layer; this.motion = motion;
                this.glyphs = glyphs;
                opacity = owner.Opacity;
                IsHitTestVisible = false; Focusable = false;
                TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
                TextOptions.SetTextRenderingMode(this, TextRenderingMode.Auto);
                Build(previous, previous.Position - target.Position, outgoing, 1);
                Build(target, new Vector(), incoming, 0);
            }
            static FormattedText Format(Snapshot source, string value)
            { return new FormattedText(value, CodexSwitch.Language.Culture, FlowDirection.LeftToRight, source.Face, source.FontSize, source.Brush, source.PixelsPerDip); }
            void Build(Snapshot source, Vector offset, List<GlyphFrame> groups, double initialOpacity)
            {
                var formatted = Format(source, source.Text);
                formatted.MaxTextWidth = Math.Max(1, source.Size.Width);
                formatted.MaxTextHeight = Math.Max(source.Size.Height + 2, source.FontSize * 1.5);
                if (!Double.IsNaN(source.LineHeight)) formatted.LineHeight = source.LineHeight;
                formatted.Trimming = TextTrimming.CharacterEllipsis;
                formatted.TextAlignment = source.Alignment;
                if (!source.Wrap) formatted.MaxLineCount = 1;
                var bounds = formatted.BuildGeometry(new Point()).Bounds;
                double y = !source.Optical || bounds.IsEmpty ? 0 : (source.Size.Height - bounds.Height) / 2 - bounds.Y;
                if (!motion)
                {
                    var group = new DrawingGroup { Opacity = initialOpacity };
                    using (var context = group.Open()) context.DrawText(formatted, new Point(offset.X, offset.Y + y));
                    groups.Add(new GlyphFrame { Drawing = group }); drawing.Children.Add(group);
                    return;
                }
                for (int i = 0; i < source.Text.Length; i++)
                {
                    if (Char.IsWhiteSpace(source.Text[i])) continue;
                    var highlight = formatted.BuildHighlightGeometry(new Point(0, y), i, 1);
                    if (highlight == null) continue;
                    var cell = highlight.Bounds;
                    if (cell.IsEmpty || cell.Left >= source.Size.Width || cell.Top >= source.Size.Height) continue;
                    var key = Tuple.Create(source.Face, source.FontSize, source.Brush, source.PixelsPerDip, source.Text[i]);
                    DrawingGroup glyph;
                    if (!glyphs.TryGetValue(key, out glyph))
                    {
                        if (glyphs.Count >= 512) glyphs.Clear();
                        glyph = new DrawingGroup();
                        using (var context = glyph.Open()) context.DrawText(Format(source, source.Text[i].ToString()), new Point());
                        glyph.Freeze(); glyphs.Add(key, glyph);
                    }
                    var position = new Point(offset.X + cell.X, offset.Y + cell.Y);
                    var transform = new TranslateTransform(position.X, position.Y);
                    var group = new DrawingGroup { Opacity = initialOpacity, Transform = transform };
                    group.Children.Add(glyph);
                    groups.Add(new GlyphFrame { Index = i, Position = position, Transform = transform, Drawing = group }); drawing.Children.Add(group);
                }
            }
            public void Start()
            {
                if (outgoing.Count == 0 || incoming.Count == 0) return;
                started = true;
                owner.Opacity = 0;
                if (!motion)
                {
                    Fade(outgoing[0].Drawing, false, 0, 110);
                    Fade(incoming[0].Drawing, true, 0, 110);
                    return;
                }
                int count = Math.Max(outgoing.Select(x => x.Index).DefaultIfEmpty(0).Max(), incoming.Select(x => x.Index).DefaultIfEmpty(0).Max()) + 1;
                foreach (var glyph in outgoing)
                {
                    var next = incoming.FirstOrDefault(x => x.Index == glyph.Index);
                    double delay = 20 + 40.0 * glyph.Index / Math.Max(1, count - 1);
                    if (next == null) Fade(glyph.Drawing, false, 0, 120);
                    else
                    {
                        Move(glyph.Transform, glyph.Position, next.Position);
                        Move(next.Transform, glyph.Position, next.Position);
                        Fade(glyph.Drawing, false, delay, 45);
                        Fade(next.Drawing, true, delay, 45);
                    }
                }
                foreach (var glyph in incoming.Where(x => !outgoing.Any(y => y.Index == x.Index))) Fade(glyph.Drawing, true, 20 + 40.0 * glyph.Index / Math.Max(1, count - 1), 90);
            }
            static void Move(TranslateTransform transform, Point from, Point to)
            {
                transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.X, to.X, TimeSpan.FromMilliseconds(160)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
                transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Y, to.Y, TimeSpan.FromMilliseconds(160)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
            }
            static void Fade(DrawingGroup group, bool enter, double delay, double duration)
            {
                group.BeginAnimation(DrawingGroup.OpacityProperty, new DoubleAnimation(enter ? 0 : 1, enter ? 1 : 0, TimeSpan.FromMilliseconds(duration)) {
                    BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
            }
            protected override void OnRender(DrawingContext context) { context.DrawDrawing(drawing); }
            public void Remove()
            {
                foreach (var group in outgoing.Concat(incoming))
                {
                    group.Drawing.BeginAnimation(DrawingGroup.OpacityProperty, null);
                    if (group.Transform != null) { group.Transform.BeginAnimation(TranslateTransform.XProperty, null); group.Transform.BeginAnimation(TranslateTransform.YProperty, null); }
                }
                if (started) owner.Opacity = opacity;
                layer.Remove(this);
            }
        }
    }
}
