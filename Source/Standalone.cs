// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace CodexSwitch
{
    public static class Standalone
    {
        [StructLayout(LayoutKind.Sequential)] struct StartupInfo
        {
            public int Size; public IntPtr Reserved, Desktop, Title;
            public int X, Y, Width, Height, XCount, YCount, Fill, Flags;
            public short Show, ReservedSize; public IntPtr ReservedData, Input, Output, Error;
        }
        [StructLayout(LayoutKind.Sequential)] struct StartupEx { public StartupInfo Info; public IntPtr Attributes; }
        [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr Process, Thread; public int Id, ThreadId; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string directory, ref StartupEx startup, out ProcessInfo process);
        public static bool Packaged { get { int size = 0; return GetCurrentPackageFullName(ref size, null) != 15700; } }
        public static bool Ensure(string[] args)
        {
            if (args.Contains("--exit")) return false;
#if DIAGNOSTICS
            if (args.Length > 0 && args[0] != "--standalone") return false;
#endif
            if (args.Contains("--standalone"))
            {
                if (Packaged) throw new InvalidOperationException("Could not start Codex Switch outside the Codex application environment.");
                return false;
            }
            Launch(Process.GetCurrentProcess().MainModule.FileName, "--standalone" + (args.Contains("--autostart") ? " --autostart" : ""));
            return true;
        }
        public static int Launch(string path, string arguments)
        {
            var shell = Process.GetProcessesByName("explorer").FirstOrDefault(p => p.SessionId == Process.GetCurrentProcess().SessionId);
            if (shell == null) throw new InvalidOperationException("Windows Explorer is not running.");
            IntPtr parent = IntPtr.Zero, list = IntPtr.Zero, parentValue = IntPtr.Zero, policy = IntPtr.Zero;
            bool initialized = false;
            try
            {
                using (shell) parent = OpenProcess(0x0080, false, shell.Id);
                if (parent == IntPtr.Zero) throw new Win32Exception();
                IntPtr size = IntPtr.Zero;
                InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
                list = Marshal.AllocHGlobal(size);
                if (!InitializeProcThreadAttributeList(list, 2, 0, ref size)) throw new Win32Exception();
                initialized = true;
                parentValue = Marshal.AllocHGlobal(IntPtr.Size); Marshal.WriteIntPtr(parentValue, parent);
                policy = Marshal.AllocHGlobal(4); Marshal.WriteInt32(policy, 1);
                if (!UpdateProcThreadAttribute(list, 0, new IntPtr(0x20000), parentValue, new IntPtr(IntPtr.Size), IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception();
                if (!UpdateProcThreadAttribute(list, 0, new IntPtr(0x20012), policy, new IntPtr(4), IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception();
                var startup = new StartupEx(); startup.Info.Size = Marshal.SizeOf(startup); startup.Attributes = list;
                ProcessInfo info;
                if (!CreateProcess(path, new StringBuilder("\"" + path + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, 0x08080000, IntPtr.Zero, System.IO.Path.GetDirectoryName(path), ref startup, out info)) throw new Win32Exception();
                CloseHandle(info.Thread); CloseHandle(info.Process);
                return info.Id;
            }
            finally
            {
                if (initialized) DeleteProcThreadAttributeList(list);
                if (list != IntPtr.Zero) Marshal.FreeHGlobal(list);
                if (policy != IntPtr.Zero) Marshal.FreeHGlobal(policy);
                if (parentValue != IntPtr.Zero) Marshal.FreeHGlobal(parentValue);
                if (parent != IntPtr.Zero) CloseHandle(parent);
            }
        }
    }
}

