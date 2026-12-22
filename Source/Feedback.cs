// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Diagnostics;

using System.Net.Http;
using System.Threading.Tasks;
namespace CodexSwitch {

 public sealed class FeedbackForm {
    public string Id, Title, Body, Prompt, Submit;
    public bool Stars, Text, Git, RequireStars, RequireText, Required;
 }
 public sealed class FeedbackState {
    public string Last, Seen, Client, UsageId;
    public Dictionary<string,int> Counts = new Dictionary<string,int>();
 }
 public sealed class Feedback {
    readonly Window win;
    readonly Grid shade = new Grid { Visibility=Visibility.Collapsed, Focusable=true };
    readonly Border box = new Border { CornerRadius=new CornerRadius(25), Padding=new Thickness(24), VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center, BorderThickness=new Thickness(1) };
    readonly HashSet<string> allowed = new HashSet<string>("Settings Add Refresh AccountView ThemeToggle LanguageToggle Daily Weekly Cumulative AccountFilter PriceFilter Restore DataFolder ActivityGrip avatar rename note remove switch ResetSource ResetHide".Split(' '));
    int score;
    TextBox input;
    Button submit;
    readonly List<Button> stars = new List<Button>();
    public bool Opened { get { return shade.Visibility==Visibility.Visible; } }

    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(6)};
    static readonly HttpClient http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){BaseAddress=new Uri("https://switch-feedback.toterkabluki.workers.dev/"),Timeout=TimeSpan.FromSeconds(10)};
    readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexSwitch");
    string FileName {get{return Path.Combine(folder,"feedback.json");}}
    FeedbackState state = new FeedbackState();
    FeedbackForm active;
    Action escape;
    bool sending,failed,asking,dirty,launched;
    TextBlock error;
    Func<bool> ready;
    Preferences prefs;
    public Feedback(Window window,Preferences options,Func<bool> available){
        win=window;prefs=options;ready=available;
        try{
            var saved=Identity.Json.Deserialize<FeedbackState>(File.ReadAllText(FileName));
            if(saved!=null && saved.Counts!=null)state=saved;
        }catch{}
        var host=(Grid)((Border)win.FindName("WindowFrame")).Child;
        Grid.SetRowSpan(shade,2); Panel.SetZIndex(shade,900);
        shade.Clip=new RectangleGeometry(new Rect(0,0,600,710),30,30);
        shade.SetResourceReference(Panel.BackgroundProperty,"Theme.Scrim");
        box.SetResourceReference(Border.BackgroundProperty,"Theme.Dialog");
        box.SetResourceReference(Border.BorderBrushProperty,"Theme.Badge");
        shade.Children.Add(frost);shade.Children.Add(box);host.Children.Add(shade);
        KeyboardNavigation.SetTabNavigation(shade,KeyboardNavigationMode.Cycle);
        win.PreviewKeyDown+=(s,e)=>{ if(Opened && e.Key==Key.Escape){e.Handled=true;escape();} };
        win.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((s,e)=>{
            var b=e.OriginalSource as Button;
            if(b==null || shade.IsAncestorOf(b))return;
            string k=String.IsNullOrEmpty(b.Name)? b.Tag as string:b.Name;
            if(k!=null && allowed.Contains(k)) Count(k);
        }),true);

        shade.MouseLeftButtonDown+=(s,e)=>{if(!box.IsMouseOver)escape();};
        timer.Tick+=async(s,e)=>{
            timer.Stop();
            try{await Poll();}catch{}
            timer.Interval=TimeSpan.FromMinutes(15);
            if(win.IsLoaded)timer.Start();
        };
        win.Loaded+=(s,e)=>timer.Start();
        win.Closed+=(s,e)=>{timer.Stop();if(dirty)Save();};
        Count("Launch");
    }
    void Save(){try{LocalFiles.AtomicWrite(FileName,Encoding.UTF8.GetBytes(Identity.Json.Serialize(state)));}catch{}}
    void Count(string key){
        if(!prefs.ShareUsage)return;
        if(!launched){launched=true;if(key!="Launch")Count("Launch");}
        int n;state.Counts.TryGetValue(key,out n);state.Counts[key]=n+1;dirty=true;
    }
    static async Task<bool> Send(string path,object item){
        try{
            using(var body=new StringContent(Identity.Json.Serialize(item),Encoding.UTF8,"application/json"))
            using(var response=await http.PostAsync(path,body))return response.IsSuccessStatusCode;
        }catch{return false;}
    }
    async Task Poll(){
        if(!win.IsActive || !ready() || asking || sending)return;
        if(prefs.ShareUsage){
            if(!launched)Count("Launch");
            if(dirty){
                if(state.UsageId==null)state.UsageId=Guid.NewGuid().ToString("N");
                Save();dirty=false;
                if(!await Send("usage",new{Client=state.UsageId,Counts=state.Counts}))dirty=true;
            }
        }
        var f=Identity.Json.Deserialize<FeedbackForm>(await http.GetStringAsync("current"));
        if(!win.IsActive||!ready()||asking||sending)return;
        if(f==null||String.IsNullOrEmpty(f.Id)){
            if(active!=null)Hide();
            return;
        }
        if(state.Last==f.Id || (active!=null && active.Id==f.Id))return;
        if(state.Seen!=f.Id || state.Client==null){
            state.Seen=f.Id;state.Client=Guid.NewGuid().ToString("N");Save();
        }
        Show(f);
        await Send("answer",new{f.Id,state.Client,Kind="shown"});
    }
    TextBlock T(string str,double size=13,string color="Text",bool bold=false){
        var t=new TextBlock {Text=str,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        t.SetResourceReference(TextBlock.ForegroundProperty,"Theme."+color);return t;
    }
    Button B(string label,Action click,bool primary=false){
        var b=new Button{Content=label,Style=(Style)win.FindResource(primary?"Primary":"Quiet"),Padding=new Thickness(12,0,12,0),Height=36,MinHeight=36,FontSize=13};
        b.Click+=(s,e)=>click();return b;
    }
    static void Add(Panel p,FrameworkElement child,double top=0){
        if(top!=0)child.Margin=new Thickness(0,top,0,0);p.Children.Add(child);
    }
    static DockPanel Row(UIElement left,UIElement right){
        var r=new DockPanel();DockPanel.SetDock(right,Dock.Right);r.Children.Add(right);r.Children.Add(left);return r;
    }
    readonly FrostedBackdrop frost=new FrostedBackdrop();
    
    bool Motion {get{return SystemParameters.ClientAreaAnimation && !testing;}}
    bool testing=false;
    void Tween(Animatable target,DependencyProperty key,double start,double end,int ms){
        if(!Motion)return;
        target.BeginAnimation(key,new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void Enter(FrameworkElement v,double x,double scale,int ms){
        if(!Motion)return;
        var zoom=new ScaleTransform();var shift=new TranslateTransform();
        var group=new TransformGroup();group.Children.Add(zoom);group.Children.Add(shift);
        v.RenderTransformOrigin=new Point(.5,.5);v.RenderTransform=group;
        Tween(zoom,ScaleTransform.ScaleXProperty,scale,1,ms);Tween(zoom,ScaleTransform.ScaleYProperty,scale,1,ms);
        Tween(shift,TranslateTransform.XProperty,x,0,ms);
        v.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(ms*.72)){FillBehavior=FillBehavior.Stop});
    }
    StackPanel Page(int width,Action close){
        escape=close;
        bool show=!Opened, resize=show||box.Width!=width;
        if(show){
            var host=(FrameworkElement)shade.Parent;
            if(host.ActualWidth>0 && host.ActualHeight>0){
                var bmp=new RenderTargetBitmap((int)host.ActualWidth,(int)host.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(host);bmp.Freeze();frost.Source=bmp;
            }
        }
        box.Width=width;var stack=new StackPanel();
        box.Child=new ScrollViewer{MaxHeight=620,Content=stack,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        shade.Visibility=Visibility.Visible;shade.Focus();
        if(resize){Enter(box,0,show?.89:.94,260);}
        if(show && Motion)shade.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(185)){FillBehavior=FillBehavior.Stop});
        return stack;
    }
    void Hide(){
        active=null;asking=false;
        Action finish=()=>{shade.Visibility=Visibility.Collapsed;box.Child=null;frost.Source=null;win.Focus();box.IsHitTestVisible=true;};
        if(!box.IsHitTestVisible)return;
        if(!Motion || !win.IsVisible){finish();return;}
        box.IsHitTestVisible=false;
        var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(145)){FillBehavior=FillBehavior.Stop};
        fade.Completed+=(s,e)=>finish();shade.BeginAnimation(UIElement.OpacityProperty,fade);
        var zoom=new ScaleTransform();box.RenderTransform=zoom;
        Tween(zoom,ScaleTransform.ScaleXProperty,1,.95,155);Tween(zoom,ScaleTransform.ScaleYProperty,1,.95,155);
    }
    Button Cross(Action close){
        var b=B("",close);b.Style=(Style)win.FindResource("Icon");b.ContentTemplate=null;
        b.Content=new CoolIcon{Kind="Close",Width=18,Height=18,Foreground=(Brush)win.FindResource("Theme.Icon")};b.ToolTip=Language.English?"Close":"Закрыть";b.Padding=new Thickness(0);return b;
    }
    TextBox Field(string text,int limit,int height,Action<string> changed){
        var b=new TextBox{Text=text,MaxLength=limit,Height=height,FontSize=13,Padding=new Thickness(12,9,12,8),TextWrapping=height>45?TextWrapping.Wrap:TextWrapping.NoWrap,AcceptsReturn=height>45,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        b.TextChanged+=(s,e)=>{changed(b.Text);};return b;
    }
    static readonly Geometry StarShape=Geometry.Parse("M14.05,4.27 Q16,0.35 17.95,4.27 L20.25,8.94 Q20.82,10.1 22.12,10.28 L27.27,11.03 Q31.6,11.66 28.47,14.71 L24.74,18.35 Q23.8,19.26 24.03,20.56 L24.91,25.69 Q25.65,30 21.78,27.97 L17.17,25.54 Q16,24.93 14.83,25.54 L10.22,27.97 Q6.35,30 7.09,25.69 L7.97,20.56 Q8.2,19.26 7.26,18.35 L3.53,14.71 Q0.4,11.66 4.73,11.03 L9.88,10.28 Q11.18,10.1 11.75,8.94 Z");
    System.Windows.Shapes.Path Star(double size){
        return new System.Windows.Shapes.Path{Data=StarShape,Width=size,Height=size,Stretch=Stretch.Uniform,StrokeThickness=size>20?2:1,StrokeLineJoin=PenLineJoin.Round};
    }

#if DIAGNOSTICS
    public static void Check(Window w,Action<string> shot){
        var c=new Feedback(w,new Preferences(),()=>false);
        c.testing=true;
        c.Show(new FeedbackForm{Id="sample",Title="Как вам Codex Switch?",Body="",Prompt="Ваш отзыв",Submit="Отправить",Required=true,Stars=true,Text=true});
        c.escape();if(!c.Opened||c.submit.IsEnabled)throw new Exception("dismissed");
        c.Rate(5);if(!c.submit.IsEnabled)throw new Exception("stars");
        shot("required");
        c.Hide();
    }
#endif
    void Show(FeedbackForm f){
        active=f;score=0;input=null;stars.Clear();failed=asking=false;
        var p=Page(452,Close);
        var title=T(f.Title,23,"Text",true);
        if(f.Required)Add(p,title);else Add(p,Row(title,Cross(Close)));
        if(!String.IsNullOrWhiteSpace(f.Body))Add(p,T(f.Body.Trim(),14,"Secondary"),9);
        if(f.Stars){
            var group=new UniformGrid{Rows=1,Width=268,HorizontalAlignment=HorizontalAlignment.Center};
            for(int i=1;i<=5;i++){
                int n=i;var b=B("",()=>Rate(n));b.ContentTemplate=null;b.Padding=new Thickness(0);b.Height=48;
                b.Content=Star(30);
                b.ToolTip=n+" / 5";System.Windows.Automation.AutomationProperties.SetName(b,n+" / 5");b.MouseEnter+=(s,e)=>Paint(n);b.MouseLeave+=(s,e)=>Paint(score);
                stars.Add(b);Add(group,b);
            }
            Add(p,group,16);Paint(0);
        }
        if(f.Text){
            string label=String.IsNullOrWhiteSpace(f.Prompt)?(Language.English?"Your feedback":"Ваш отзыв"):f.Prompt.Trim();
            Add(p,T(label+(f.RequireText?" *":""),12,"Muted"),12);
            input=Field("",600,92,x=>Validate());Add(p,input,6);
        }

        error=T(Language.English?"Couldn’t send feedback":"Не удалось отправить",13,"Muted");error.Visibility=Visibility.Collapsed;Add(p,error,10);
        var buttons=new UniformGrid{Rows=1};
        var close=B(Language.English?"Close":"Закрыть",Close);
        close.Visibility=f.Required?Visibility.Collapsed:Visibility.Visible;Add(buttons,close);
        submit=B(f.Submit,()=>Submit(close),true);Add(buttons,submit);Add(p,buttons,20);Validate();
    }
    void Close(){
        if(active==null||sending||(!asking&&active.Required&&!failed))return;
        state.Last=active.Id;Save();
        if(!asking)Report("closed");
        Hide();
    }
    async void Report(string kind){await Send("answer",new{active.Id,state.Client,Kind=kind});}
    async void Submit(Button close){
        if(sending||active==null||!submit.IsEnabled)return;
        sending=true;box.IsEnabled=false;
        string since="";
        try{since=Directory.GetCreationTime(folder).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);}catch{}
        var ok=await Send("answer",new{active.Id,state.Client,Kind="sent",Stars=score,Message=input==null?"":input.Text.Trim(),Since=since});
        sending=false;box.IsEnabled=true;
        if(!ok){failed=true;error.Visibility=close.Visibility=Visibility.Visible;return;}
        state.Last=active.Id;Save();
        if(!active.Git||score<4){Hide();return;}
        asking=true;
        var p=Page(438,Close);
        Add(p,Row(T(Language.English?"Star Codex Switch on GitHub?":"Поставите звезду на GitHub?",21,"Text",true),Cross(Close)));
        var row=new UniformGrid{Rows=1};Add(row,B(Language.English?"No, thanks":"Нет, спасибо",Close));
        Add(row,B(Language.English?"Yes, please!":"Да, хочу!",()=>{
            try{Process.Start(new ProcessStartInfo("https://github.com/2bekind/codex-switch"){UseShellExecute=true});Report("link");Close();}catch{}
        },true));Add(p,row,22);
    }
    void Paint(int n){
        for(int i=0;i<stars.Count;i++){
            var star=(System.Windows.Shapes.Path)stars[i].Content;
            star.Stroke=(Brush)win.FindResource(i<n?"Theme.Pro":"Theme.Muted");
            star.Fill=i<n?star.Stroke:Brushes.Transparent;
        }
    }
    void Rate(int n){score=n==score?0:n;Paint(score);Enter(stars[n-1],0,.74,200);Validate();}
    void Validate(){
        var f=active;bool text=input!=null && !String.IsNullOrWhiteSpace(input.Text);
        submit.IsEnabled=(!f.Stars||!f.RequireStars||score>0)&&(!f.Text||!f.RequireText||text)&&(!(f.Stars||f.Text)||score>0||text);
        submit.ToolTip=submit.IsEnabled?null:(Language.English?"Enter a rating or feedback":"Оставьте оценку или отзыв");
    }
 }
}
