// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using Amount = CodexSwitch.ActivityHistory.Amount;

namespace CodexSwitch
{
    internal sealed partial class ActivityDrawer
    {
        Preferences prefs;
        readonly ActivityRates prices = new ActivityRates();
        Dictionary<DateTime,long> all = new Dictionary<DateTime,long>();
        Dictionary<DateTime,Amount> costs = new Dictionary<DateTime,Amount>();
        readonly Dictionary<string,string> labels = new Dictionary<string,string>();
        static readonly string[] currencies={"USD","RUB","EUR","GBP","CNY","JPY","CHF","CAD","AUD"};
        string selected="",currency="USD";
        Border menu,tour,shield;
        bool sectionMenu, currencyMenu,updating;
        DateTime nextCheck;
        int menuRevision;
        void Setup(Preferences settings)
        {
            prefs=settings;
            if(prefs!=null && prefs.ActivityTour==1) prefs.ActivityTour=2;
            if (prefs!=null && currencies.Contains(prefs.ActivityCurrency)) currency=prefs.ActivityCurrency;
            menu=Get<Border>("FilterMenu");
            tour=Get<Border>("TourCard");
            shield=Get<Border>("FilterShield");
            new SmoothScroll(window,Get<ScrollViewer>("FilterScroll"));
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==System.Windows.Input.Key.Escape && !IsOpen && tour.Visibility==Visibility.Visible) {FinishTour();e.Handled=true;}
            };
            Get<Button>("DismissTour").Click+=(s,e)=>{if(IsOpen)FinishTour();else SetOpen(true);};
            tour.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;FinishTour();};
            Get<Button>("SectionFilter").Click+=(s,e)=>OpenMenu(false,true);
            window.Closed+=(s,e)=>StopMind();
            window.IsVisibleChanged+=(s,e)=>{if(!window.IsVisible && mind)Close();};
            Get<Button>("AccountFilter").Click+=(s,e)=>OpenMenu(false);
            Get<Button>("PriceFilter").Click+=(s,e)=>OpenMenu(true);
            Get<Button>("PriceFilter").PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;OpenMenu(true);};
            shield.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;HideMenu();};
            window.Loaded+=(s,e)=>Tour(false);
            var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMinutes(15) };
            timer.Tick+=(s,e)=>{if(IsOpen && window.IsVisible)UpdateRates();};
            timer.Start();
            window.Closed+=(s,e)=>timer.Stop();
        }

        void Save()
        {
            if(prefs==null) return;
            try {prefs.Save();} catch(Exception) { Label("ActivityHint").ToolTip=L("Не удалось сохранить выбор","Could not save your selection"); }
        }

        void FinishTour()
        {
            tour.Visibility=Visibility.Collapsed;
            if(prefs!=null && prefs.ActivityTour!=2) { prefs.ActivityTour=2; Save(); }
        }

        static void Appear(FrameworkElement element)
        {
            element.Visibility=Visibility.Visible;
            if(!SystemParameters.ClientAreaAnimation) return;
            var move=new TranslateTransform();
            element.RenderTransform=move;
            var duration=TimeSpan.FromMilliseconds(185);
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-9,0,duration){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,duration));
        }

        void Tour(bool inside)
        {
            if(prefs==null || prefs.ActivityTour>=2) return;
            if(inside && prefs.ActivityTour==0) {prefs.ActivityTour=1;Save();}
            Label("TourTitle").Text=inside ? L("Активность токенов","Token activity") : L("Смотри!","Look!");
            Label("TourTitle").FontSize=inside?30:40;
            Get<FrameworkElement>("TourArrow").Visibility=inside ? Visibility.Collapsed : Visibility.Visible;
            Get<StackPanel>("TourBody").Margin=new Thickness(0,inside?398:47,0,0);
            Get<Button>("DismissTour").Content=inside ? L("Понятно","Got it") : L("Открыть шторку","Open drawer");
            Get<Border>("TourDim").Opacity=inside?.82:.94;
            Label("TourText").Text=inside ? L("Тут ты можешь посмотреть, сколько токенов и в какие дни ты потратил на своих аккаунтах.","See how many tokens you used each day across your accounts.") :
                L("А у нас тут появилась шторка,\nпопробуй её открыть.","We added a new drawer.\nTry opening it!");
            tour.Margin=new Thickness(0);
            tour.Visibility=Visibility.Visible;
            Appear(Get<StackPanel>("TourBody"));
        }

        public void Escape()
        {
            if(shield.Visibility==Visibility.Visible) HideMenu();
            else if(mind && mindExpanded) ResizeMind(false);
            else Close();
        }

        void Names()
        {
            labels.Clear();
            labels[""]=L("Все аккаунты","All accounts");
            var list=Get<ItemsControl>("Accounts").Items.OfType<Account>();
            foreach(var a in list)
                if(!String.IsNullOrEmpty(a.Id)) labels[a.Id]=a.Label;
            int n=0;
            if(history.Accounts!=null)
                foreach(var id in history.Accounts.Keys.OrderBy(x=>x,StringComparer.Ordinal))
                    if(!labels.ContainsKey(id)) labels[id]=id=="?" ? L("Без привязки","Unassigned") : L("Архив ","Archive ")+(++n);
            if(!labels.ContainsKey(selected)) selected="";
            Label("FilterName").Text=labels[selected];
            Get<Button>("AccountFilter").ToolTip=L("По создателю сессии · Архив — без сохранённого ника","Grouped by session creator · Archive means no saved nickname");
            AutomationProperties.SetName(Get<Button>("AccountFilter"),labels[selected]);
            data=selected=="" ? all : history.Accounts!=null && history.Accounts.ContainsKey(selected) ? history.Accounts[selected] : new Dictionary<DateTime,long>();
            if(!history.Costs.TryGetValue(selected,out costs)) costs=new Dictionary<DateTime,Amount>();
        }

        void Rotate(double angle)
        {
            var r=Get<RotateTransform>(sectionMenu?"SectionRotation":"FilterRotation");
            r.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(angle,TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?165:0)){EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
        }

        void HideMenu()
        {
            if(shield.Visibility!=Visibility.Visible)return;
            int rev=++menuRevision;
            shield.Visibility=Visibility.Collapsed;
            menu.IsHitTestVisible=false;
            Rotate(0);
            Get<Button>(sectionMenu?"SectionFilter":currencyMenu?"PriceFilter":"AccountFilter").Focus();
            var fade=new DoubleAnimation(0,TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?110:0));
            fade.Completed+=(s,e)=>{if(rev==menuRevision)menu.Visibility=Visibility.Collapsed;};
            menu.BeginAnimation(UIElement.OpacityProperty,fade);
        }

        void OpenMenu(bool money,bool section=false)
        {
            if((loading && !section) || !IsOpen)return;
            FinishTour();
            menuRevision++;
            sectionMenu=section;
            currencyMenu=money;
            menu.IsHitTestVisible=true;
            var stack=Get<StackPanel>("FilterItems");
            stack.Children.Clear();
            menu.HorizontalAlignment=HorizontalAlignment.Left;
            menu.Width=section?208:money?168:264;
            Get<ScrollViewer>("FilterScroll").MaxHeight=money?324:190;
            menu.Margin=new Thickness(18,section?54:money?272:300,18,0);
            var choices=section ? new Dictionary<string,string>{{"activity",L("Активность токенов","Token activity")},{"mind","Mind"}} : money ? currencies.Where(prices.Rates.Fx.ContainsKey).ToDictionary(x=>x,x=>CurrencyName(x)) : labels;
            Button active=null;
            foreach(var pair in choices)
            {
                string key=pair.Key;
                bool chosen=key==(section?(mind?"mind":"activity"):money?EffectiveCurrency:selected);
                var b=new Button { Style=(Style)window.FindResource("Quiet"),MinHeight=36,Height=36,Padding=new Thickness(12,0,12,0),HorizontalContentAlignment=HorizontalAlignment.Left,ContentTemplate=null };
                var text=new TextBlock {Text=pair.Value,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=218};
                b.Content=text;
                AutomationProperties.SetName(b,pair.Value);
                b.SetResourceReference(Control.ForegroundProperty,chosen?"Theme.ButtonText":"Theme.Text");
                if(chosen){b.SetResourceReference(Control.BackgroundProperty,"Theme.Button");active=b;}
                else
                {
                    b.MouseEnter+=(s,e)=>b.SetResourceReference(Control.BackgroundProperty,"Theme.MenuHover");
                    b.MouseLeave+=(s,e)=>b.ClearValue(Control.BackgroundProperty);
                }
                b.Click+=(s,e)=>{
                    if(section){HideMenu();SwitchSection(key=="mind");return;}
                    if(money) {currency=key;if(prefs!=null){prefs.ActivityCurrency=key;Save();}}
                    else selected=key;
                    HideMenu();Names();Draw();
                };
                stack.Children.Add(b);
            }
            shield.Visibility=Visibility.Visible;
            menu.BeginAnimation(UIElement.OpacityProperty,null);
            Appear(menu);
            if(!money)Rotate(180);
            if(active!=null) {active.Focus();active.BringIntoView();}
        }

        static string Symbol(string code)
        {
            switch(code){case "USD":return "$";case "RUB":return "₽";case "EUR":return "€";case "GBP":return "£";case "CNY":return "¥";case "JPY":return "¥";case "CAD":return "C$";case "AUD":return "A$";default:return code;}
        }
        static string CurrencyName(string code){return Symbol(code)==code?code:Symbol(code)+"   "+code;}
        string EffectiveCurrency {get{return prices.Rates.Fx.ContainsKey(currency)?currency:"USD";}}
        string Money(Amount amount)
        {
            if(amount.Missing && amount.Dollars==0)return L("Нет цены","Unpriced");
            string code=EffectiveCurrency;
            decimal value=amount.Dollars*prices.Rates.Fx[code];
            return (amount.Missing?"≥ ":"≈ ")+Symbol(code)+" "+value.ToString(value>0 && value<.01m?"N5":"N2",Language.Culture);
        }

        Amount DayCost(DateTime date)
        {
            Amount a;
            return costs.TryGetValue(date,out a)?a:new Amount();
        }

        void PriceSummary(DateTime start, DateTime end)
        {
            var sum=new Amount();
            foreach(var p in costs) if(p.Key>=start && p.Key<end && p.Key<=DateTime.Today)sum.Add(p.Value);
            var button=Get<Button>("PriceFilter");
            button.Visibility=Label("ActivityHint").Text=="" ? Visibility.Visible : Visibility.Collapsed;
            Label("PriceText").Text="API "+Money(sum);
            AutomationProperties.SetName(button,Label("PriceText").Text);
            var r=prices.Rates;
            button.ToolTip=L("Оценка API Standard · Нажми для выбора валюты","Standard API estimate · Click to change currency")+
                "\n"+(r.PriceTime==default(DateTime)?L("Встроенные тарифы","Built-in rates"):"Models.dev · "+r.PriceTime.ToLocalTime().ToString("d",Language.Culture))+
                (EffectiveCurrency=="USD"?"":"\n"+L("Курс ЦБ РФ · ","Bank of Russia · ")+r.FxDate)+
                (sum.Missing?"\n"+L("Часть токенов без цены","Some tokens are unpriced"):"");
        }

        async void UpdateRates()
        {
            if(updating || DateTime.UtcNow<nextCheck)return;
            nextCheck=DateTime.UtcNow.AddMinutes(15);
            updating=true;
            var fresh=await Task.Run(()=>{var r=new ActivityRates();return r.Update()?r.Rates:null;});
            if(window.Dispatcher.HasShutdownStarted)return;
            await window.Dispatcher.InvokeAsync(new Action(()=>{
                updating=false;
                if(fresh==null)return;
                prices.Rates=fresh;
                if(!loading){history.Reprice(prices);Names();Draw();}
            }));
        }
    }
}
