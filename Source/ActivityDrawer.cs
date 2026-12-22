// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace CodexSwitch
{
    internal sealed partial class ActivityDrawer
    {
        const double Travel = 302;
        readonly Window window;
        readonly Button grip;
        readonly Button[] modes;
        readonly RectangleGeometry highlight = new RectangleGeometry { RadiusX = 14, RadiusY = 14 };
        readonly Border shade, panel;
        readonly TranslateTransform shift;
        readonly Canvas chartHost;
        readonly Canvas[] charts = new Canvas[3];
        Canvas chart;
        int chartRevision;
        readonly ActivityHistory history = new ActivityHistory();
        Dictionary<DateTime,long> data = new Dictionary<DateTime,long>();
        int year = DateTime.Today.Year, mode;
        bool loading, dragging, gripMoved, failed;
        double start, origin;
        public bool IsOpen { get; private set; }
        T Get<T>(string name) where T:class { return (T)window.FindName(name); }
        TextBlock Label(string name) { return Get<TextBlock>(name); }
        static string L(string ru,string en) { return Language.English ? en : ru; }
        static string Number(long n) { return n.ToString("N0",Language.Culture); }

        public ActivityDrawer(Window owner) : this(owner,null) {}
        public ActivityDrawer(Window owner,Preferences settings)
        {
            window = owner;
            grip = Get<Button>("ActivityGrip");
            shift = Get<TranslateTransform>("ActivityShift");
            panel = Get<Border>("ActivityPanel");
            shade = Get<Border>("ActivityShade");
            chartHost = Get<Canvas>("ActivityChart");
            modes = new[] {Get<Button>("Daily"),Get<Button>("Weekly"),Get<Button>("Cumulative")};
            Get<StackPanel>("ActivityHighlight").Clip = highlight;
            foreach (var b in modes)
            {
                b.SizeChanged += (s,e) => PositionHighlight(false);
                b.Click += (s,e) =>
                {
                    int next = Array.IndexOf(modes,(Button)s);
                    if (mode == next) return;
                    mode = next;
                    PositionHighlight(true);
                    ShowChart();
                };
            }
            Get<Button>("PreviousYear").Click += (s,e) => { year--; Draw(); };
            Get<Button>("NextYear").Click += (s,e) => { year++; Draw(); };
            shade.MouseLeftButtonDown += (s,e) => { e.Handled = true; Close(); };
            grip.Click += (s,e) => SetOpen(!IsOpen);
            grip.PreviewMouseLeftButtonDown += (s,e) =>
            {
                e.Handled = true;
                grip.Focus();
                start = e.GetPosition(window).Y;
                origin = shift.Y + (mind ? Get<Grid>("ActivitySheet").Height - 328 : 0);
                gripMoved = false;
                dragging = grip.CaptureMouse();
                if (dragging) DragDrawer(origin);
            };
            grip.PreviewMouseMove += (s,e) =>
            {
                if (!dragging) return;
                double delta = e.GetPosition(window).Y - start;
                if (Math.Abs(delta) > 4) { gripMoved = true; Show(); }
                DragDrawer(origin + delta);
            };
            grip.PreviewMouseLeftButtonUp += (s,e) =>
            {
                if (!dragging) return;
                e.Handled = true;
                dragging = false;
                grip.ReleaseMouseCapture();
                double delta = e.GetPosition(window).Y - start;
                if (mind && (gripMoved || Math.Abs(delta) > 4) && (mindExpanded || delta > -38))
                {
                    if (shift.Y < 0) SetOpen(true);
                    ResizeMind(Math.Abs(delta) >= 38 ? !mindExpanded : mindExpanded);
                    if (browser != null) browser.Focus();
                    return;
                }
                SetOpen(Math.Abs(delta) <= 4 && !gripMoved ? !IsOpen : IsOpen ? delta > -38 : delta > 38);
            };
            grip.LostMouseCapture += (s,e) =>
            {
                if (!dragging) return;
                dragging = false;
                if (mind) ResizeMind(mindExpanded);
                SetOpen(IsOpen);
            };
            Setup(settings);
            Language.Changed += Translate;
            window.Closed += (s,e) => Language.Changed -= Translate;
            Translate(null,null);
        }

        void Translate(object sender,EventArgs args)
        {
            var title = mind ? "Mind" : L("Активность токенов","Token activity");
            Label("ActivityTitle").Text = title;
            AutomationProperties.SetName(grip,title);
            grip.ToolTip = title;
            Get<Button>("PreviousYear").ToolTip = L("Предыдущий год","Previous year");
            Get<Button>("NextYear").ToolTip = L("Следующий год","Next year");
            modes[0].Content = L("По дням","Daily");
            modes[1].Content = L("По неделям","Weekly");
            modes[2].Content = L("Нарастающим итогом","Cumulative");
            if(tour.Visibility==Visibility.Visible) Tour(IsOpen);
            if (!loading) Names();
            if (IsOpen) Draw();
        }

        void Show()
        {
            if (panel.Visibility == Visibility.Visible) return;
            shade.Visibility = panel.Visibility = Visibility.Visible;
            var layer = Get<Grid>("ActivityLayer");
            KeyboardNavigation.SetTabNavigation(layer,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(layer,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(layer,KeyboardNavigationMode.Cycle);
            grip.Focus();
            Refresh();
        }

        void DragDrawer(double y)
        {
            if (mind)
            {
                SetMindExtent(y, false);
                if (mindExpanded) y = Math.Max(0, y);
            }
            Move(y);
        }

        void Move(double y)
        {
            shift.BeginAnimation(TranslateTransform.YProperty,null);
            shade.BeginAnimation(UIElement.OpacityProperty,null);
            shift.Y = Math.Max(-Travel,Math.Min(0,y));
            shade.Opacity = 1 + shift.Y / Travel;
        }

        public void Close() { SetOpen(false); }

        static DoubleAnimation DrawerMotion(double from, double to, bool opening)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(opening ? 310 : 280))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        void SetOpen(bool open)
        {
            IsOpen = open;
            if (open) {Show();Tour(true);}
            else
            {
                HideMenu();
                if(mind)SwitchSection(false);
                if(prefs!=null && prefs.ActivityTour==1)FinishTour();
            }
            double from = shift.Y, to = open ? 0 : -Travel;
            Move(to);
            Action finish = () =>
            {
                if (open || IsOpen) return;
                panel.Visibility = Visibility.Hidden;
                shade.Visibility = Visibility.Collapsed;
                var layer = Get<Grid>("ActivityLayer");
                layer.ClearValue(KeyboardNavigation.TabNavigationProperty);
                layer.ClearValue(KeyboardNavigation.ControlTabNavigationProperty);
                layer.ClearValue(KeyboardNavigation.DirectionalNavigationProperty);
                grip.Focus();
            };
            if (!SystemParameters.ClientAreaAnimation || Math.Abs(from-to)<1) { finish(); return; }
            var motion = DrawerMotion(from,to,open);
            motion.Completed += (s,e) => finish();
            shift.BeginAnimation(TranslateTransform.YProperty,motion);
            shade.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1+from/Travel,1+to/Travel,motion.Duration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop });
        }

        public async void Refresh()
        {
            if (loading) return;
            HideMenu();
            loading = true;
            UpdateRates();
            failed = false;
            Draw();
            Dictionary<DateTime,long> result = null;
            try
            {
                string home = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
                result = await Task.Run(() => history.Load(home));
            }
            catch (Exception) { result = null; }
            if (window.Dispatcher.HasShutdownStarted) return;
            await window.Dispatcher.InvokeAsync(new Action(() =>
            {
                if (result != null) all = result;
                history.Reprice(prices);
                Names();
                failed = result == null || history.Partial;
                loading = false;
                Draw();
            }));
        }

        void Place(FrameworkElement element,double x,double y)
        {
            Canvas.SetLeft(element,x);
            Canvas.SetTop(element,y);
            chart.Children.Add(element);
        }

        void PositionHighlight(bool animate)
        {
            var target = modes[mode];
            if (target.ActualWidth <= 0) return;
            var point = target.TranslatePoint(new Point(),Get<StackPanel>("ActivityModes"));
            var to = new Rect(point,target.RenderSize);
            var from = highlight.Rect;
            highlight.BeginAnimation(RectangleGeometry.RectProperty,null);
            highlight.Rect = to;
            if (!animate || from.IsEmpty || from == to || !SystemParameters.ClientAreaAnimation) return;
            var slide = new RectAnimation(from,to,TimeSpan.FromMilliseconds(205 + Math.Min(55,Math.Abs(from.X-to.X)*.3)))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            highlight.BeginAnimation(RectangleGeometry.RectProperty,slide);
        }

        void Draw()
        {
            chartRevision++;
            chartHost.Children.Clear();
            Array.Clear(charts,0,charts.Length);
            Label("ActivityYear").Text = year.ToString();
            Get<Button>("PreviousYear").IsEnabled = year > data.Keys.Select(d=>d.Year).DefaultIfEmpty(DateTime.Today.Year).Min();
            Get<Button>("NextYear").IsEnabled = year < DateTime.Today.Year;
            var first = new DateTime(year,1,1);
            var end = first.AddYears(1);
            var days = data.Where(p=>p.Key>=first && p.Key<end && p.Key<=DateTime.Today).ToDictionary(p=>p.Key,p=>p.Value);
            long total = days.Values.Sum();
            bool waiting = loading && data.Count == 0;
            Label("ActivityTotal").Text = waiting ? "…" : Number(total)+L(" токенов"," tokens");
            Label("ActivityDays").Text = waiting ? "" : L("Дней с активностью · ","Active days · ")+days.Count;
            Label("ActivityHint").Text = loading ? L("Читаю историю…","Reading history…") : failed ? L("Не удалось прочитать часть истории","Some history could not be read") :
                total == 0 ? L("За этот год нет локальных данных","No local data for this year") :
                "";
            PriceSummary(first,end);
            ShowChart();
            if (loading) return;
            int revision = chartRevision;
            for (int i=0;i<charts.Length;i++)
            {
                int index = i;
                if (index == mode) continue;
                window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(() =>
                {
                    if (revision == chartRevision && charts[index] == null && IsOpen) BuildChart(index);
                }));
            }
        }

        void ShowChart()
        {
            if (charts[mode] == null) BuildChart(mode);
            for (int i=0;i<charts.Length;i++)
                if (charts[i] != null) charts[i].Visibility = i == mode ? Visibility.Visible : Visibility.Hidden;
        }

        void BuildChart(int index)
        {
            chart = charts[index] = new Canvas { Width=552, Height=96, Visibility=index==mode ? Visibility.Visible : Visibility.Hidden };
            chartHost.Children.Add(chart);
            var first = new DateTime(year,1,1);
            var end = first.AddYears(1);
            var monday = first.AddDays(-(((int)first.DayOfWeek+6)%7));
            var days = data.Where(p=>p.Key>=first && p.Key<end && p.Key<=DateTime.Today).ToDictionary(p=>p.Key,p=>p.Value);
            long total = days.Values.Sum();
            int weeks = ((end-monday).Days+6)/7;
            double step = 552.0/weeks;
            for (int m=1;m<=12;m++)
            {
                var month = new DateTime(year,m,1);
                var label = new TextBlock { Text = month.ToString("MMM",Language.Culture).TrimEnd('.'), FontSize=11 };
                label.SetResourceReference(TextBlock.ForegroundProperty,"Theme.Muted");
                Place(label,Math.Floor((month-monday).Days/7.0)*step,78);
            }
            var buckets = new long[weeks];
            foreach (var pair in days) buckets[(pair.Key-monday).Days/7]+=pair.Value;
            long peak = index==0 ? days.Values.DefaultIfEmpty().Max() : buckets.Max();
            long running = 0;
            var runningCost=new ActivityHistory.Amount();
            var curve = new Polyline { StrokeThickness=2, StrokeLineJoin=PenLineJoin.Round, IsHitTestVisible=false };
            curve.SetResourceReference(Shape.StrokeProperty,"Theme.Text");
            curve.Points.Add(new Point(0,70));
            for (int w=0;w<weeks;w++)
            {
                var week = monday.AddDays(w*7);
                double x = w*step;
                if (index==0)
                {
                    for (int r=0;r<7;r++)
                    {
                        var date = week.AddDays(r);
                        if (date<first || date>=end) continue;
                        long value;
                        days.TryGetValue(date,out value);
                        Cell(x,r*10.4,step-2,8.4,value,peak,DayCost(date),date>DateTime.Today ? null : date.ToString("D",Language.Culture));
                    }
                }
                else if (index==1)
                {
                    double h = Math.Max(3,70.0*buckets[w]/Math.Max(1,peak));
                    var last = week.AddDays(6);
                    if (last>=end) last=end.AddDays(-1);
                    if (last>DateTime.Today) last=DateTime.Today;
                    var weekCost=new ActivityHistory.Amount();
                    for(var d=week<first?first:week;d<=last;d=d.AddDays(1)) weekCost.Add(DayCost(d));
                    Cell(x,70-h,step-2,h,buckets[w],peak,weekCost,week>DateTime.Today ? null :
                        (week<first ? first : week).ToString("d MMM",Language.Culture)+" – "+last.ToString("d MMM",Language.Culture));
                }
                else
                {
                    for (int i=0;i<7;i++)
                    {
                        var day = week.AddDays(i);
                        if (day<first || day>=end || day>DateTime.Today) continue;
                        long amount;
                        days.TryGetValue(day,out amount);
                        running += amount;
                        runningCost.Add(DayCost(day));
                        double dx=x+step*i/7;
                        curve.Points.Add(new Point(dx+step/7,70-68.0*running/Math.Max(total,1)));
                        Place(new Border { Background=Brushes.Transparent,Width=step/7,Height=73,ToolTip=day.ToString("D",Language.Culture)+" · "+Number(running)+" · API "+Money(runningCost) },dx,0);
                    }
                }
            }
            if (index==2) chart.Children.Add(curve);
        }

        void Cell(double x,double y,double width,double height,long amount,long peak,ActivityHistory.Amount cost,string date)
        {
            var cell = new Border { Width=width,Height=height,CornerRadius=new CornerRadius(2.6),
                Opacity=date==null ? .28 : amount==0 ? .68 : .24+.76*Math.Sqrt((double)amount/peak) };
            cell.SetResourceReference(Border.BackgroundProperty,amount==0 ? "Theme.Selection" : "Theme.Text");
            if (date!=null) { cell.ToolTip=date+" · "+Number(amount)+" · API "+Money(cost); ToolTipService.SetInitialShowDelay(cell,100); }
            Place(cell,x,y);
        }
    }
}
