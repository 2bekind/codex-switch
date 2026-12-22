// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Forms = System.Windows.Forms;

namespace CodexSwitch
{
    public sealed class TrayHost : IDisposable
    {
        readonly Window window;
        readonly Forms.NotifyIcon icon;
        readonly System.Drawing.Icon image;
        readonly ContextMenu menu;
        readonly EventWaitHandle openEvent;
        readonly EventWaitHandle exitEvent;
        readonly RegisteredWaitHandle openWait;
        readonly RegisteredWaitHandle exitWait;
        bool disposed;
        static string EventName(string action) { return "Local\\CodexSwitch-" + action + "-" + WindowsIdentity.GetCurrent().User.Value; }
        public static bool Signal(string action)
        {
            for (int i = 0; i < 10; i++)
            {
                try { using (var signal = EventWaitHandle.OpenExisting(EventName(action))) signal.Set(); return true; }
                catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(100); }
            }
            return false;
        }
        public TrayHost(Window window, Action exit)
        {
            this.window = window;
            menu = (ContextMenu)window.FindResource("TrayMenu");
            ((MenuItem)menu.Items[0]).Click += (s, e) => Show();
            ((MenuItem)menu.Items[1]).Click += (s, e) => exit();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.ico")) image = new System.Drawing.Icon(stream, 32, 32);
            icon = new Forms.NotifyIcon { Text = "Codex Switch", Icon = image, Visible = true };
            icon.MouseUp += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left) Show();
                else if (e.Button == Forms.MouseButtons.Right) { menu.Placement = PlacementMode.MousePoint; menu.IsOpen = true; }
            };
            openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName("Open"));
            exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName("Exit"));
            openWait = ThreadPool.RegisterWaitForSingleObject(openEvent, (s, t) => Dispatch(Show), null, Timeout.Infinite, false);
            exitWait = ThreadPool.RegisterWaitForSingleObject(exitEvent, (s, t) => Dispatch(exit), null, Timeout.Infinite, false);
            window.Closed += (s, e) => Dispose();
        }
        void Dispatch(Action action) { if (!disposed && !window.Dispatcher.HasShutdownStarted) window.Dispatcher.BeginInvoke(action); }
        public void Show()
        {
            if (disposed) return;
            menu.IsOpen = false;
            window.ShowInTaskbar = true;
            window.ShowActivated = true;
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            openWait.Unregister(null); exitWait.Unregister(null);
            menu.IsOpen = false;
            icon.Visible = false; icon.Dispose(); image.Dispose();
            openEvent.Dispose(); exitEvent.Dispose();
        }
    }
}
